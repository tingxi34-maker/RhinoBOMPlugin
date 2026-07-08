// ============================================================================
// SP-05 分析管线编排器 — 核心实现
// 文件: sp05-AnalysisPipeline.cs
// 版本: v7.0
// 日期: 2026-07-02
//
// 依赖: SP-01 (数据模型/接口), SP-02 (块爆炸), SP-03 (单位转换),
//       SP-04 (对象分类器), SP-07 (诊断日志)
// 实现接口: IAnalysisPipeline (来自 SP-01)
//
// 编排 15 阶段管线：
//   1. BlockExploding    (0%→5%)    递归爆炸块实例 / 散件直通
//   2. Classifying        (5%→10%)   体积+边长分类
//   3. FaceDefinition     (10%→12%)  正面定义（全局两点+逐块覆盖）
//   4. Naming             (12%→17%)  板件命名
//   5. HardwareConfig     (17%→22%)  五金件配置
//   6. MaterialApplying   (22%→27%)  材质匹配
//   7. FalseEdgeDetect    (27%→32%)  假边检测
//   8. CacheChecking      (32%→34%)  缓存检查
//   9. HoleEdgeParallel   (34%→54%)  孔位+封边并行分析
//  10. ShelfPinDetect     (54%→62%)  排孔检测
//  11. GrooveAnalyze      (62%→70%)  槽位分析
//  12. BOMValidate        (70%→74%)  BOM 校验（V_NO_PANELS 最高优先级）
//  13. BOMGenerate        (74%→82%)  BOM 生成
//  14. CostCalculate      (82%→90%)  成本计算
//  15. DimValidate        (90%→100%) 尺寸校验
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Rhino;
using Rhino.Geometry;
using Rhino.DocObjects;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

// 消除与旧版 AnalysisPipeline.cs 中 Core.PipelineStage (17值) 的命名冲突，
// 强制使用 SP-01 定义的 Models.PipelineStage (15值，与 SP-05 §2 进度表一致)。
using PipelineStage = RhinoBOMPlugin.Models.PipelineStage;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// SP-05 分析管线编排器 — 实现 <see cref="IAnalysisPipeline"/>。
    /// <para>
    /// 编排 15 阶段分析流水线，从用户选择的 Rhino 对象到最终 BOM 结果。
    /// 所有子模块通过构造函数接口注入（DI），支持 <see cref="IProgress{T}"/> 进度回调
    /// 与 <see cref="CancellationToken"/> 取消。
    /// </para>
    /// <para><b>设计原则（SP-05 §1）：</b></para>
    /// <list type="bullet">
    /// <item>本类不执行具体计算，仅决定何时、以什么顺序、调用哪个模块</item>
    /// <item>阶段间数据通过参数/返回值显式传递，无隐式全局状态</item>
    /// <item>异常安全：单阶段异常不导致全管线崩溃</item>
    /// <item>支持早期退出（块爆炸空结果、V_NO_PANELS 触发）</item>
    /// </list>
    ///
    /// <para><b>使用示例：</b></para>
    /// <code>
    /// var pipeline = new sp05_AnalysisPipeline(
    ///     geometryExtractor, unitConverter, objectClassifier,
    ///     faceDefinitionProvider, diagnosticsLogger,
    ///     bomValidator, bomGenerator);
    ///
    /// pipeline.FaceTopPoint = new Point3d(0, 0, 1000);
    /// pipeline.FaceBottomPoint = new Point3d(0, 0, 0);
    ///
    /// var result = await pipeline.RunAsync(selectedObjects, progress, ct);
    /// </code>
    /// </summary>
    public class sp05_AnalysisPipeline : IAnalysisPipeline, IDisposable
    {
        // ====================================================================
        // 常量 — 日志标签
        // ====================================================================

        /// <summary>诊断日志标签</summary>
        private const string Tag = "AnalysisPipeline";

        // ====================================================================
        // DI 依赖字段（只读，通过构造函数注入）
        // ====================================================================

        /// <summary>SP-02 几何体提取器（块爆炸 + 散件直通）</summary>
        private readonly IGeometryExtractor _geometryExtractor;

        /// <summary>SP-03 单位转换器</summary>
        private readonly IUnitConverter _unitConverter;

        /// <summary>SP-04 对象分类器</summary>
        private readonly IObjectClassifier _objectClassifier;

        /// <summary>正面定义提供者（全局两点 + 逐块覆盖）</summary>
        private readonly IFaceDefinitionProvider _faceDefinitionProvider;

        /// <summary>SP-07 诊断日志</summary>
        private readonly IDiagnosticsLogger _diagnosticsLogger;

        /// <summary>SP-06 BOM 校验器</summary>
        private readonly IBOMValidator _bomValidator;

        /// <summary>SP-06 BOM 生成器</summary>
        private readonly IBOMGenerator _bomGenerator;

        // ====================================================================
        // 可选配置
        // ====================================================================

        /// <summary>
        /// 正面定义 — 顶面参考点（第 1 点）。
        /// 若为 null，阶段 3 将使用默认 Z 轴方向构建正面定义。
        /// <para>用户在执行 BOM 命令前通过 Rhino 点击两点设置。</para>
        /// </summary>
        public Point3d? FaceTopPoint { get; set; }

        /// <summary>
        /// 正面定义 — 底面参考点（第 2 点）。
        /// 若为 null，阶段 3 将使用默认 Z 轴方向构建正面定义。
        /// </summary>
        public Point3d? FaceBottomPoint { get; set; }

        /// <summary>
        /// 逐块正面覆盖定义（可选）。
        /// Key = 板件 ID，Value = (顶面点, 底面点)。
        /// </summary>
        public Dictionary<string, (Point3d top, Point3d bottom)> FaceOverrides { get; set; }

        // ====================================================================
        // 公开状态属性
        // ====================================================================

        /// <summary>
        /// 最近一次 RunAsync 的总耗时。
        /// </summary>
        public TimeSpan Elapsed { get; private set; }

        /// <summary>
        /// 管线进度变更事件（可选，补充 IProgress 的事件模式）。
        /// </summary>
        public event EventHandler<sp05_PipelineProgressEventArgs> ProgressChanged;

        // ====================================================================
        // 私有字段
        // ====================================================================

        private bool _disposed;

        // ====================================================================
        // 构造函数 — DI 注入
        // ====================================================================

        /// <summary>
        /// 初始化 SP-05 分析管线编排器。
        /// 所有依赖通过接口注入，最终整合版不再直接 new 内部实例。
        /// </summary>
        /// <param name="geometryExtractor">SP-02 几何体提取器。不可为 null。</param>
        /// <param name="unitConverter">SP-03 单位转换器。不可为 null。</param>
        /// <param name="objectClassifier">SP-04 对象分类器。不可为 null。</param>
        /// <param name="faceDefinitionProvider">正面定义提供者。不可为 null。</param>
        /// <param name="diagnosticsLogger">SP-07 诊断日志。不可为 null。</param>
        /// <param name="bomValidator">SP-06 BOM 校验器。不可为 null。</param>
        /// <param name="bomGenerator">SP-06 BOM 生成器。不可为 null。</param>
        /// <exception cref="ArgumentNullException">任何参数为 null 时抛出。</exception>
        public sp05_AnalysisPipeline(
            IGeometryExtractor geometryExtractor,
            IUnitConverter unitConverter,
            IObjectClassifier objectClassifier,
            IFaceDefinitionProvider faceDefinitionProvider,
            IDiagnosticsLogger diagnosticsLogger,
            IBOMValidator bomValidator,
            IBOMGenerator bomGenerator)
        {
            _geometryExtractor = geometryExtractor
                ?? throw new ArgumentNullException(nameof(geometryExtractor));
            _unitConverter = unitConverter
                ?? throw new ArgumentNullException(nameof(unitConverter));
            _objectClassifier = objectClassifier
                ?? throw new ArgumentNullException(nameof(objectClassifier));
            _faceDefinitionProvider = faceDefinitionProvider
                ?? throw new ArgumentNullException(nameof(faceDefinitionProvider));
            _diagnosticsLogger = diagnosticsLogger
                ?? throw new ArgumentNullException(nameof(diagnosticsLogger));
            _bomValidator = bomValidator
                ?? throw new ArgumentNullException(nameof(bomValidator));
            _bomGenerator = bomGenerator
                ?? throw new ArgumentNullException(nameof(bomGenerator));
        }

        // ====================================================================
        // 主入口 — RunAsync（实现 IAnalysisPipeline）
        // ====================================================================

        /// <summary>
        /// 异步执行完整的 15 阶段分析管线。
        /// </summary>
        /// <param name="selectedObjects">用户选择的 Rhino 对象（块实例/散件/混合）。</param>
        /// <param name="progress">进度回调 (0.0 ~ 1.0)。可为 null。</param>
        /// <param name="cancellationToken">取消令牌。支持任意阶段取消。</param>
        /// <returns>完整的 BOM 结果。</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="selectedObjects"/> 为 null 时抛出。
        /// </exception>
        /// <exception cref="OperationCanceledException">
        /// 用户请求取消时抛出。
        /// </exception>
        public async Task<BOMResult> RunAsync(
            RhinoObject[] selectedObjects,
            IProgress<double> progress,
            CancellationToken cancellationToken)
        {
            if (selectedObjects == null)
                throw new ArgumentNullException(nameof(selectedObjects));

            var sw = Stopwatch.StartNew();
            var doc = RhinoDoc.ActiveDoc;

            try
            {
                _diagnosticsLogger.Info(Tag, "═══ 分析管线启动 ═══");
                _diagnosticsLogger.Info(Tag,
                    $"所选对象: {selectedObjects.Length} 个");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 1: BlockExploding (0% → 5%)
                // 递归爆炸块实例 / 散件直通，提取几何体与世界包围盒
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.0, PipelineStage.BlockExploding,
                    "开始分解块实例…");

                var explodedItems = await _geometryExtractor.ExtractAsync(
                    selectedObjects, progress, cancellationToken)
                    .ConfigureAwait(false);

                ReportProgress(progress, 0.05, PipelineStage.BlockExploding,
                    $"块爆炸完成，共提取 {explodedItems?.Count ?? 0} 项几何体");

                // ─── v7 新增: 早期空检测（SP-05 §5.1, SP-09 验收标准）───
                if (explodedItems == null || explodedItems.Count == 0)
                {
                    _diagnosticsLogger.Error(Tag,
                        "严重警告：块爆炸阶段未提取到任何几何体！");
                    _diagnosticsLogger.Warning(Tag,
                        "所选块定义内部可能为空，请在 Rhino 中手动 Explode 验证");
                    _diagnosticsLogger.Warning(Tag,
                        "可能原因: (1)块内无叶子几何体 (2)Rhino 版本不兼容 (3)所有块爆炸异常");

                    sw.Stop();
                    return CreateEmptyResult(doc, sw.Elapsed);
                }

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 1→2 之间: 单位自适应转换（SP-05 §3, SP-09 验收标准）
                // 检测模型单位 → 将所有包围盒统一转换到 mm
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();

                double toMm = 1.0;
                UnitSystem modelUnit = UnitSystem.Millimeters;

                if (doc != null)
                {
                    modelUnit = doc.ModelUnitSystem;
                    toMm = _unitConverter.GetScaleToMillimeters(doc);
                }
                else
                {
                    _diagnosticsLogger.Warning(Tag,
                        "无法获取活动 Rhino 文档，假设当前单位为毫米");
                }

                _diagnosticsLogger.Info(Tag,
                    $"模型单位: {modelUnit}，到毫米转换因子: {toMm:F6}");

                if (Math.Abs(toMm - 1.0) > 1e-9)
                {
                    _diagnosticsLogger.Info(Tag,
                        $"模型单位非毫米，正在将所有包围盒 ×{toMm:F4} 转换为毫米…");
                }

                _unitConverter.ConvertBoundingBoxesToMm(explodedItems, toMm);

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 2: Classifying (5% → 10%)
                // 体积+边长规则分类板件/五金
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.05, PipelineStage.Classifying,
                    "开始分类板件与五金…");

                var (panels, hardware, summary) = _objectClassifier.Classify(explodedItems);

                // SP-09 验收标准: 阶段 2 分类结果通过 LogClassificationSummary 输出到诊断日志
                _diagnosticsLogger.LogClassificationSummary(summary);
                _diagnosticsLogger.Info(Tag,
                    $"分类完成：板件 {panels.Count} 块、五金 {hardware.Count} 件");

                ReportProgress(progress, 0.10, PipelineStage.Classifying,
                    $"分类完成：板件 {panels.Count} 块、五金 {hardware.Count} 件");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 3: FaceDefinition (10% → 12%)
                // 正面定义（全局两点 + 逐块覆盖）
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.10, PipelineStage.FaceDefinition,
                    "开始正面定义…");

                FaceDefinition faceDef = BuildFaceDefinition(panels);

                _diagnosticsLogger.Info(Tag,
                    $"正面定义完成：方向=({faceDef.Direction.X:F2}, {faceDef.Direction.Y:F2}, {faceDef.Direction.Z:F2})，" +
                    $"逐块覆盖 {faceDef.PanelOverrides.Count} 块");

                ReportProgress(progress, 0.12, PipelineStage.FaceDefinition,
                    "正面定义完成");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 4~11: 中间处理阶段（SP-05 §3.5）
                // 当前原型为 stub，整合时通过 DI 注入具体实现
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

                await RunNamingStage(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 4

                await RunHardwareConfig(hardware, panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 5

                await RunMaterialApplying(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 6

                await RunFalseEdgeDetect(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 7

                await RunCacheChecking(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 8

                await RunHoleEdgeParallel(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 9

                await RunShelfPinDetect(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 10

                await RunGrooveAnalyze(panels, progress, cancellationToken)
                    .ConfigureAwait(false);                                           // 阶段 11

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 12: BOMValidate (70% → 74%)
                // BOM 校验 — V_NO_PANELS 为最高优先级，触发后立即返回
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.70, PipelineStage.BOMValidate,
                    "开始 BOM 校验…");

                var bom = new BOMResult
                {
                    Panels = panels,
                    HardwareItems = hardware,
                    OriginalUnit = modelUnit,
                    UnitScaleFactor = toMm,
                    FaceDefinition = faceDef,
                    ClassificationSummary = summary,
                    GeneratedAt = DateTime.UtcNow,
                    CabinetNumber = panels?.FirstOrDefault()?.CabinetNumber ?? string.Empty,
                    SourceFile = doc?.Path ?? string.Empty
                };

                var validationResults = _bomValidator.Validate(bom);
                bom.ValidationResults = validationResults;

                // 合并校验结果到单个 Validation（供下游模块使用）
                bom.Validation = MergeValidationResults(validationResults);

                // SP-09 验收标准: V_NO_PANELS 触发后立即返回，不执行阶段 13~15
                // 检查所有 ValidationResult 的 Errors 列表中是否存在 V_NO_PANELS
                if (validationResults != null &&
                    validationResults.Any(vr =>
                        vr.Errors != null &&
                        vr.Errors.Any(e => e.Code == "V_NO_PANELS")))
                {
                    _diagnosticsLogger.Warning(Tag,
                        "V_NO_PANELS 校验触发 — 无板件，跳过后续阶段");
                    sw.Stop();
                    bom.ElapsedTime = sw.Elapsed;
                    ReportProgress(progress, 0.74, PipelineStage.BOMValidate,
                        "BOM 校验完成 — V_NO_PANELS 触发，提前退出");
                    return bom;
                }

                _diagnosticsLogger.Info(Tag,
                    $"BOM 校验完成：{validationResults?.Count ?? 0} 项校验结果");

                ReportProgress(progress, 0.74, PipelineStage.BOMValidate,
                    "BOM 校验完成");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 13: BOMGenerate (74% → 82%)
                // BOM 生成 — 生成行项目与汇总表
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.74, PipelineStage.BOMGenerate,
                    "开始生成 BOM…");

                var generatedBom = _bomGenerator.Generate(panels, hardware);
                // 合并生成结果到主 BOM
                bom.PanelRows = generatedBom?.PanelRows ?? bom.PanelRows;
                bom.HardwareRows = generatedBom?.HardwareRows ?? bom.HardwareRows;

                _diagnosticsLogger.Info(Tag,
                    $"BOM 生成完成：板材 {bom.PanelRows?.Count ?? 0} 行、" +
                    $"五金 {bom.HardwareRows?.Count ?? 0} 行");

                ReportProgress(progress, 0.82, PipelineStage.BOMGenerate,
                    "BOM 生成完成");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 14: CostCalculate (82% → 90%)
                // 成本计算 — 物料/加工/封边/损耗成本汇总
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.82, PipelineStage.CostCalculate,
                    "开始成本计算…");

                // 成本计算 — 当前阶段 stub（整合时由 CostCalculator 实现）
                bom.Cost = bom.Cost ?? new CostSummary { Currency = "CNY" };

                _diagnosticsLogger.Info(Tag,
                    $"成本计算完成：总成本 {bom.Cost.TotalCost:F2} {bom.Cost.Currency}");

                ReportProgress(progress, 0.90, PipelineStage.CostCalculate,
                    "成本计算完成");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 阶段 15: DimValidate (90% → 100%)
                // 尺寸校验 — 板件尺寸合规性最终校验
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                cancellationToken.ThrowIfCancellationRequested();
                ReportProgress(progress, 0.90, PipelineStage.DimValidate,
                    "开始尺寸校验…");

                // 尺寸校验 — 当前阶段 stub（整合时由 DimensionValidator 实现）

                ReportProgress(progress, 1.00, PipelineStage.DimValidate,
                    "尺寸校验完成");

                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                // 全管线完成
                // ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
                sw.Stop();
                bom.ElapsedTime = sw.Elapsed;
                Elapsed = sw.Elapsed;

                _diagnosticsLogger.Info(Tag,
                    $"全管线执行完成，共 {panels.Count} 块板件，" +
                    $"耗时 {sw.Elapsed.TotalSeconds:F1}s");

                ReportProgress(progress, 1.0, PipelineStage.DimValidate,
                    $"全管线完成，耗时 {sw.Elapsed.TotalSeconds:F1}s");

                return bom;
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                Elapsed = sw.Elapsed;
                _diagnosticsLogger.Warning(Tag,
                    $"用户取消操作，管线中止（已耗时 {sw.Elapsed.TotalSeconds:F1}s）");
                throw;
            }
            catch (Exception ex)
            {
                sw.Stop();
                Elapsed = sw.Elapsed;
                _diagnosticsLogger.Error(Tag,
                    $"管线执行失败: {ex.Message}");
                throw;
            }
        }

        // ====================================================================
        // 阶段 3 辅助 — 正面定义构建
        // ====================================================================

        /// <summary>
        /// 构建正面定义。
        /// 若 <see cref="FaceTopPoint"/> 和 <see cref="FaceBottomPoint"/> 均已设置，
        /// 使用 <see cref="IFaceDefinitionProvider.DefineGlobal"/> 构建全局定义；
        /// 否则使用默认 Z 轴方向。
        /// </summary>
        private FaceDefinition BuildFaceDefinition(List<PanelInfo> panels)
        {
            FaceDefinition faceDef;

            if (FaceTopPoint.HasValue && FaceBottomPoint.HasValue)
            {
                // 用户已通过点击两点设置正面方向
                faceDef = _faceDefinitionProvider.DefineGlobal(
                    panels, FaceTopPoint.Value, FaceBottomPoint.Value);
            }
            else
            {
                // 降级：使用默认 Z 轴方向（从底指向顶）
                _diagnosticsLogger.Info(Tag,
                    "未设置正面定义参考点，使用默认 Z 轴方向");

                faceDef = new FaceDefinition
                {
                    TopPoint = new Point3d(0, 0, 1),
                    BottomPoint = new Point3d(0, 0, 0),
                    Direction = new Vector3d(0, 0, 1),
                    PanelOverrides = new Dictionary<string, (Point3d, Point3d)>()
                };
            }

            // 应用正面法线到每个板件
            _faceDefinitionProvider.ApplyFaceNormals(panels, faceDef);

            // 处理逐块覆盖
            if (FaceOverrides != null)
            {
                foreach (var kvp in FaceOverrides)
                {
                    if (panels.Any(p => p.Id == kvp.Key))
                    {
                        _faceDefinitionProvider.OverridePanelFace(
                            faceDef, kvp.Key, kvp.Value.top, kvp.Value.bottom);
                    }
                }
            }

            return faceDef;
        }

        // ====================================================================
        // 阶段 4~11 — Stub 方法（整合时替换为具体实现）
        // ====================================================================

        /// <summary>
        /// 阶段 4: 板件命名（12% → 17%）。
        /// 基于块名称和尺寸生成编码；侧板/层板/背板等类型识别。
        /// <para>当前原型 stub — 整合时通过 DI 注入 PanelNamer。</para>
        /// </summary>
        private async Task RunNamingStage(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.12, PipelineStage.Naming,
                "开始板件命名…");

            await Task.Run(() =>
            {
                // ── STUB: 整合时调用 IPanelNamer.NameAll(panels, directionData) ──
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();

                    if (string.IsNullOrEmpty(panel.Code))
                    {
                        panel.Code = panel.Name ?? $"P_{panel.Id?.Substring(0, 6) ?? "????"}";
                    }
                    if (string.IsNullOrEmpty(panel.PartType))
                    {
                        panel.PartType = InferPartType(panel);
                    }
                }
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag,
                $"命名完成：{panels.Count} 块板件");

            ReportProgress(progress, 0.17, PipelineStage.Naming,
                "板件命名完成");
        }

        /// <summary>
        /// 阶段 5: 五金件配置（17% → 22%）。
        /// 根据孔位/槽位信息关联五金到板件。
        /// <para>当前原型 stub — 整合时通过 DI 注入 HardwareRuleEngine。</para>
        /// </summary>
        private async Task RunHardwareConfig(
            List<HardwareInfo> hardware,
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.17, PipelineStage.HardwareConfig,
                "开始五金件配置…");

            await Task.Run(() =>
            {
                // ── STUB: 整合时调用 IHardwareRuleEngine.MatchAndAssociate ──
                if (hardware == null) return;

                foreach (var hw in hardware)
                {
                    ct.ThrowIfCancellationRequested();
                    // 五金关联逻辑 — 整合时实现
                }
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag,
                $"五金配置完成：{hardware?.Count ?? 0} 件");

            ReportProgress(progress, 0.22, PipelineStage.HardwareConfig,
                "五金件配置完成");
        }

        /// <summary>
        /// 阶段 6: 材质应用（22% → 27%）。
        /// 基于 SuggestedMaterial + 用户配置分配材质。
        /// <para>当前原型 stub — 整合时通过 DI 注入 MaterialManager。</para>
        /// </summary>
        private async Task RunMaterialApplying(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.22, PipelineStage.MaterialApplying,
                "开始材质匹配…");

            await Task.Run(() =>
            {
                // ── STUB: 整合时调用 IMaterialManager.ApplyToPanels ──
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();
                    if (string.IsNullOrEmpty(panel.Material))
                    {
                        panel.Material = "MDF"; // 默认材质
                    }
                }
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag, "材质应用完成");

            ReportProgress(progress, 0.27, PipelineStage.MaterialApplying,
                "材质匹配完成");
        }

        /// <summary>
        /// 阶段 7: 假边检测（27% → 32%）。
        /// 检测假边结构（如 12+18=30），标记假边板件。
        /// <para>当前原型 stub — 整合时通过 DI 注入 FalseEdgeDetector。</para>
        /// </summary>
        private async Task RunFalseEdgeDetect(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.27, PipelineStage.FalseEdgeDetect,
                "开始假边检测…");

            await Task.Run(() =>
            {
                // ── STUB: 整合时调用 IFalseEdgeDetector.Detect ──
                // 假边检测逻辑 — 整合时实现
            }, ct).ConfigureAwait(false);

            int falseEdgeCount = panels.Count(p => p.IsFalseEdge);
            _diagnosticsLogger.Info(Tag,
                $"假边检测完成，发现 {falseEdgeCount} 个假边板件");

            ReportProgress(progress, 0.32, PipelineStage.FalseEdgeDetect,
                $"假边检测完成，{falseEdgeCount} 个假边板件");
        }

        /// <summary>
        /// 阶段 8: 缓存检查（32% → 34%）。
        /// 基于板件 Id + 几何特征哈希，复用缓存结果。
        /// <para>当前原型 stub — 整合时通过 DI 注入 BOMCache。</para>
        /// </summary>
        private async Task RunCacheChecking(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.32, PipelineStage.CacheChecking,
                "查询 BOM 缓存…");

            await Task.Run(() =>
            {
                // ── STUB: 整合时调用 IBOMCache.TryGet ──
                // 缓存查询逻辑 — 整合时实现
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag, "缓存检查完成（未命中）");

            ReportProgress(progress, 0.34, PipelineStage.CacheChecking,
                "缓存未命中，继续完整分析");
        }

        /// <summary>
        /// 阶段 9: 孔位/封边并行分析（34% → 54%）。
        /// 孔位分析（三合一、木榫孔等）+ 封边长度计算，并行执行。
        /// <para>当前原型 stub — 整合时通过 DI 注入 HoleAnalyzer + EdgeBandingCalculator。</para>
        /// </summary>
        private async Task RunHoleEdgeParallel(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.34, PipelineStage.HoleEdgeParallel,
                "孔位与封边并行分析中…");

            // 并行执行孔位分析与封边计算
            var holeTask = Task.Run(() =>
            {
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();
                    // ── STUB: 整合时调用 IHoleAnalyzer.Analyze(panel) ──
                    panel.Holes = panel.Holes ?? new List<HoleInfo>();
                }
            }, ct);

            var edgeTask = Task.Run(() =>
            {
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();
                    // ── STUB: 整合时调用 IEdgeBandingCalculator.Calculate(panel) ──
                    // 封边计算逻辑 — 整合时实现
                }
            }, ct);

            await Task.WhenAll(holeTask, edgeTask).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag,
                $"孔位/封边并行分析完成：{panels.Count} 块板件");

            ReportProgress(progress, 0.54, PipelineStage.HoleEdgeParallel,
                "孔位与封边并行分析完成");
        }

        /// <summary>
        /// 阶段 10: 排孔检测（54% → 62%）。
        /// 识别规律排列的孔位模式，判定为层板托。
        /// <para>当前原型 stub — 整合时通过 DI 注入 ShelfPinDetector。</para>
        /// </summary>
        private async Task RunShelfPinDetect(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.54, PipelineStage.ShelfPinDetect,
                "开始排孔检测…");

            await Task.Run(() =>
            {
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();
                    // ── STUB: 整合时调用 IShelfPinDetector.Detect(panel) ──
                }
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag, "排孔检测完成");

            ReportProgress(progress, 0.62, PipelineStage.ShelfPinDetect,
                "排孔检测完成");
        }

        /// <summary>
        /// 阶段 11: 槽位分析（62% → 70%）。
        /// 检测并标记槽位（背板槽、抽屉槽等）。
        /// <para>当前原型 stub — 整合时通过 DI 注入 GrooveAnalyzer。</para>
        /// </summary>
        private async Task RunGrooveAnalyze(
            List<PanelInfo> panels,
            IProgress<double> progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ReportProgress(progress, 0.62, PipelineStage.GrooveAnalyze,
                "开始槽位分析…");

            await Task.Run(() =>
            {
                foreach (var panel in panels)
                {
                    ct.ThrowIfCancellationRequested();
                    // ── STUB: 整合时调用 IGrooveAnalyzer.Analyze(panel) ──
                    panel.Grooves = panel.Grooves ?? new List<GrooveInfo>();
                }
            }, ct).ConfigureAwait(false);

            _diagnosticsLogger.Info(Tag, "槽位分析完成");

            ReportProgress(progress, 0.70, PipelineStage.GrooveAnalyze,
                "槽位分析完成");
        }

        // ====================================================================
        // 辅助方法
        // ====================================================================

        /// <summary>
        /// 进度报告：同时触发 IProgress 回调和 ProgressChanged 事件，
        /// 并输出诊断日志。
        /// </summary>
        private void ReportProgress(
            IProgress<double> progress,
            double value,
            PipelineStage stage,
            string description)
        {
            // IProgress<double> 回调
            progress?.Report(value);

            // 事件模式回调（可选）
            var handler = ProgressChanged;
            if (handler != null)
            {
                var args = new sp05_PipelineProgressEventArgs
                {
                    Progress = value,
                    CurrentStage = stage,
                    StepDescription = description,
                    Timestamp = DateTime.UtcNow
                };
                handler(this, args);
            }

            // 诊断日志
            _diagnosticsLogger.Info(Tag,
                $"阶段 {(int)stage} ({stage}): {value:P0} — {description}");
        }

        /// <summary>
        /// 合并多个 ValidationResult 为一个 ValidationResult。
        /// 汇总所有 Errors/Warnings/Infos，IsValid = 无 Error 级别问题。
        /// </summary>
        private static ValidationResult MergeValidationResults(
            List<ValidationResult> results)
        {
            if (results == null || results.Count == 0)
            {
                return new ValidationResult
                {
                    IsValid = true,
                    Errors = new List<ValidationError>(),
                    Warnings = new List<ValidationError>(),
                    Infos = new List<ValidationError>()
                };
            }

            var merged = new ValidationResult
            {
                Errors = new List<ValidationError>(),
                Warnings = new List<ValidationError>(),
                Infos = new List<ValidationError>()
            };

            foreach (var vr in results)
            {
                if (vr.Errors != null) merged.Errors.AddRange(vr.Errors);
                if (vr.Warnings != null) merged.Warnings.AddRange(vr.Warnings);
                if (vr.Infos != null) merged.Infos.AddRange(vr.Infos);
            }

            merged.IsValid = merged.Errors.Count == 0;
            return merged;
        }

        /// <summary>
        /// 创建空结果（早期退出时使用）。
        /// </summary>
        private static BOMResult CreateEmptyResult(RhinoDoc doc, TimeSpan elapsed)
        {
            return new BOMResult
            {
                Panels = new List<PanelInfo>(),
                HardwareItems = new List<HardwareInfo>(),
                PanelRows = new List<BOMRow>(),
                HardwareRows = new List<BOMRow>(),
                OriginalUnit = doc?.ModelUnitSystem ?? UnitSystem.Millimeters,
                UnitScaleFactor = 1.0,
                GeneratedAt = DateTime.UtcNow,
                CabinetNumber = string.Empty,
                SourceFile = doc?.Path ?? string.Empty,
                ElapsedTime = elapsed,
                Validation = new ValidationResult
                {
                    IsValid = false,
                    Errors = new List<ValidationError>
                    {
                        new ValidationError
                        {
                            Severity = ValidationSeverity.Error,
                            Code = "V_NO_PANELS",
                            Message = "块爆炸阶段未提取到任何几何体，无法生成 BOM。"
                        }
                    },
                    Warnings = new List<ValidationError>()
                },
                ValidationResults = new List<ValidationResult>()
            };
        }

        /// <summary>
        /// 根据板件尺寸推断部件类型（简易启发式）。
        /// 整合时由 PanelNamer 的完整逻辑替代。
        /// </summary>
        private static string InferPartType(PanelInfo panel)
        {
            if (panel == null) return "未分类";

            if (panel.Thickness <= 5)
                return "背板";
            if (Math.Min(panel.Length, panel.Width) >= 500)
                return "顶底板";
            if (panel.Thickness >= 16 && Math.Min(panel.Length, panel.Width) < 200)
                return "侧板";

            return "层板";
        }

        // ====================================================================
        // IDisposable 实现
        // ====================================================================

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// 释放资源。
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed) return;

            if (disposing)
            {
                // 释放内部持有的可释放资源
                // 注意：DI 注入的接口实例由外部管理生命周期，此处不释放
                FaceOverrides = null;
            }

            _disposed = true;
        }
    }
}
