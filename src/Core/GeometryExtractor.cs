// ============================================================================
// sp02-GeometryExtractor.cs
// SP-02 块爆炸引擎 — 实现 IGeometryExtractor 接口
//
// 核心职责:
//   1. 块实例 → 递归爆炸 + 累积变换
//   2. 散件 → 直通，直接取世界包围盒
//   3. 混合选择 → 分流处理，合并结果
//
// v7.0 升级:
//   - 异步执行 (ExtractAsync)
//   - 取消支持 (CancellationToken)
//   - 进度回调 (IProgress<double>)
//   - 深度限制 (防无限递归, MaxDepth=10)
//   - 去重 (HashSet<int>)
//   - 三种包围盒来源 (直接提取 / JSON解析 / 矩阵估算)
//   - 变换特征分析 (TransformCharacter 枚举)
//   - 结构化日志 (IDiagnosticsLogger)
//
// 依赖: SP-01 (Models, Interfaces, Constants)
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 几何体提取器 — SP-02 块爆炸引擎核心实现。
    /// <para>
    /// 处理用户选择的任意 Rhino 对象（块实例、散件、混合选择），
    /// 递归爆炸块实例提取所有叶子几何体及其世界坐标包围盒。
    /// </para>
    /// <para>
    /// 设计要点:
    /// <list type="bullet">
    /// <item>块实例: 递归爆炸，累积变换矩阵，追踪嵌套深度</item>
    /// <item>散件: 直通模式，直接计算世界包围盒</item>
    /// <item>混合选择: 分流处理，合并结果，去重</item>
    /// <item>支持 CancellationToken 和 IProgress&lt;double&gt;</item>
    /// </list>
    /// </para>
    /// </summary>
    public class GeometryExtractor : IGeometryExtractor
    {
        // ====================================================================
        // 常量定义
        // ====================================================================

        /// <summary>日志模块标签。</summary>
        private const string Tag = "GeometryExtractor";

        /// <summary>
        /// 最大递归嵌套深度。超过此值安全退出，防止无限递归。
        /// 对应 SP-09 验收标准: "多层嵌套深度超限（>10 层）→ 安全退出"。
        /// </summary>
        private const int MaxNestingDepth = 10;

        /// <summary>
        /// 非等比缩放判定阈值: 任意两轴缩放因子偏差 ≥ 1% 即判定为 NonUniform。
        /// 引用 <see cref="Constants.NON_UNIFORM_SCALE_TOLERANCE"/>。
        /// </summary>
        private readonly double _nonUniformThreshold = Constants.NON_UNIFORM_SCALE_TOLERANCE;

        /// <summary>
        /// 退化判定 epsilon。包围盒三轴跨度全小于此值判定为零维/点对象。
        /// 引用 <see cref="Constants.DEGENERATE_EPSILON"/>。
        /// </summary>
        private readonly double _degenerateEpsilon = Constants.DEGENERATE_EPSILON;

        // ====================================================================
        // 依赖注入
        // ====================================================================

        /// <summary>诊断日志记录器。可为 null（静默模式）。</summary>
        private readonly IDiagnosticsLogger _logger;

        /// <summary>OBB计算器</summary>
        private readonly OBBCalculator _obbCalculator;

        // ====================================================================
        // 构造函数
        // ====================================================================

        /// <summary>
        /// 初始化 <see cref="GeometryExtractor"/> 新实例。
        /// </summary>
        /// <param name="logger">
        /// 诊断日志记录器。传入 null 时所有日志操作静默跳过。
        /// </param>
        public GeometryExtractor(IDiagnosticsLogger logger = null)
        {
            _logger = logger;
            _obbCalculator = new OBBCalculator();
        }

        // ====================================================================
        // 公开方法 — IGeometryExtractor 接口实现
        // ====================================================================

        /// <summary>
        /// 异步提取所有叶子几何体及其世界坐标包围盒。
        /// <para>
        /// 处理逻辑:
        /// <list type="number">
        /// <item>遍历输入对象，分流为块实例和散件</item>
        /// <item>块实例 → 递归爆炸（累积变换，追踪深度）</item>
        /// <item>散件 → 直通模式（直接计算世界包围盒）</item>
        /// <item>合并结果，通过 SourceObjectId 去重</item>
        /// <item>过滤非体积对象（曲线/点/注释等）</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="objects">
        /// 用户选择的 Rhino 对象。支持块实例、散件、混合选择。
        /// 不可为 null。
        /// </param>
        /// <param name="progress">
        /// 进度回调 (0.0 ~ 1.0)。可为 null。
        /// </param>
        /// <param name="cancellationToken">
        /// 取消令牌。支持在任意阶段取消操作。
        /// </param>
        /// <returns>
        /// 提取结果项列表。每个项包含几何体元数据和世界包围盒。
        /// 即使部分块爆炸失败，仍返回成功提取的部分。
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="objects"/> 为 null 时抛出。
        /// </exception>
        public Task<List<ExplodeResultItem>> ExtractAsync(
            RhinoObject[] objects,
            IProgress<double> progress,
            CancellationToken cancellationToken)
        {
            // ── 参数验证 ──
            if (objects == null)
                throw new ArgumentNullException(nameof(objects));

            // ── 空输入快速退出 ──
            if (objects.Length == 0)
            {
                _logger?.Info(Tag, "输入对象为空，提取 0 项几何体");
                progress?.Report(1.0);
                return Task.FromResult(new List<ExplodeResultItem>());
            }

            // ── 分流: 块实例 vs 散件 ──
            var blockInstances = new List<InstanceObject>();
            var directObjects = new List<RhinoObject>();
            int skippedCount = 0;

            for (int i = 0; i < objects.Length; i++)
            {
                // 取消检查
                cancellationToken.ThrowIfCancellationRequested();

                var obj = objects[i];
                if (obj == null)
                {
                    skippedCount++;
                    continue;
                }

                if (obj is InstanceObject instanceObj)
                {
                    blockInstances.Add(instanceObj);
                }
                else if (IsVolumetricObject(obj))
                {
                    directObjects.Add(obj);
                }
                else
                {
                    // 非体积对象（曲线/点/注释等）→ 跳过
                    skippedCount++;
                    _logger?.Info(Tag,
                        $"跳过非体积对象: {obj.GetType().Name} (ID: {obj.Id})");
                }
            }

            _logger?.Info(Tag,
                $"分流完成: {blockInstances.Count} 个块实例, " +
                $"{directObjects.Count} 个散件, {skippedCount} 个跳过");

            // ── 计算总工作量（用于进度回调）──
            int totalWork = blockInstances.Count + directObjects.Count;
            int completedWork = 0;

            // ── 去重集合: 防止块内子对象重复计算 ──
            var processedIds = new HashSet<int>();
            var results = new List<ExplodeResultItem>();

            // ── 处理块实例 ──
            for (int i = 0; i < blockInstances.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var block = blockInstances[i];
                string blockName = GetBlockDisplayName(block);

                try
                {
                    // 获取块实例的变换矩阵
                    Transform instanceXform = block.InstanceXform;

                    // 诊断: 输出块基本信息
                    var transformAnalysis = AnalyzeTransform(instanceXform);
                    LogTransformDiagnostic(blockName, transformAnalysis, depth: 0);

                    // 递归爆炸
                    int beforeCount = results.Count;
                    ExplodeBlockRecursive(
                        block,
                        instanceXform,
                        depth: 0,
                        processedIds,
                        results,
                        cancellationToken,
                        () =>
                        {
                            completedWork++;
                            progress?.Report((double)completedWork / Math.Max(totalWork, 1));
                        });

                    int itemsExtracted = results.Count - beforeCount;

                    if (itemsExtracted == 0)
                    {
                        // 空块定义 → Info 日志
                        _logger?.Info(Tag,
                            $"块 '{blockName}' 提取 0 项几何体 — 块定义可能为空或仅含嵌套子块");
                    }
                    else
                    {
                        _logger?.Info(Tag,
                            $"块 '{blockName}' 爆炸成功，提取 {itemsExtracted} 项");
                    }
                }
                catch (OperationCanceledException)
                {
                    throw; // 取消异常直接向上抛
                }
                catch (Exception ex)
                {
                    _logger?.Error(Tag,
                        $"块 '{blockName}' (ID: {block.Id}) 爆炸失败: {ex.Message}");

                    if (ex is MissingMethodException)
                    {
                        _logger?.Error(Tag,
                            "可能是 Rhino 版本不兼容！插件目标: RhinoCommon 7.38");
                    }
                }
            }

            // ── 处理散件（直通模式）──
            for (int i = 0; i < directObjects.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var obj = directObjects[i];

                // 去重检查
                int objHash = obj.Id.GetHashCode();
                if (processedIds.Contains(objHash))
                {
                    _logger?.Info(Tag,
                        $"散件 (ID: {obj.Id}) 已在块爆炸中处理，跳过重复");
                    completedWork++;
                    progress?.Report((double)completedWork / Math.Max(totalWork, 1));
                    continue;
                }

                processedIds.Add(objHash);

                // 提取世界包围盒
                var bboxResult = ExtractWorldBoundingBox(obj.Geometry, Transform.Identity);

                if (bboxResult == null)
                {
                    _logger?.Warning(Tag,
                        $"散件 (ID: {obj.Id}) 包围盒提取失败，跳过");
                    completedWork++;
                    progress?.Report((double)completedWork / Math.Max(totalWork, 1));
                    continue;
                }

                // 构建结果项
                var item = new ExplodeResultItem
                {
                    ObjectId = obj.Id,
                    BlockName = "(散件)",  // 散件无名称
                    NestingDepth = 0,
                    Geometry = SerializeGeometry(obj.Geometry),
                    Transform = TransformToRowMajorArray(Transform.Identity),
                    ScaleType = ScaleType.Uniform,
                    ScaleFactors = new[] { 1.0, 1.0, 1.0 },
                    BoundingBox = bboxResult.Values,

                    // v7.0 语义化字段
                    BBoxSource = bboxResult.Source,
                    WorldLength = bboxResult.Length,
                    WorldWidth = bboxResult.Width,
                    WorldHeight = bboxResult.Height,
                    WorldVolume = bboxResult.Volume,
                    IsPlanar = bboxResult.IsPlanar,
                    IsDegenerate = bboxResult.IsDegenerate,
                    TransformChar = TransformCharacter.Rigid,
                    ExtractionMode = ExtractionMode.Direct,
                    SourceObjectId = objHash,
                    GeometryType = obj.Geometry?.GetType().Name ?? "Unknown"
                };

                results.Add(item);

                completedWork++;
                progress?.Report((double)completedWork / Math.Max(totalWork, 1));
            }

            // ── 汇总日志 ──
            _logger?.Info(Tag,
                $"━━━ 提取汇总 ━━━ " +
                $"块爆炸: {results.Count(r => r.ExtractionMode == ExtractionMode.BlockExplode)} 项, " +
                $"散件直通: {results.Count(r => r.ExtractionMode == ExtractionMode.Direct)} 项, " +
                $"总计: {results.Count} 项, " +
                $"跳过: {skippedCount} 个非体积对象");

            progress?.Report(1.0);
            return Task.FromResult(results);
        }

        // ====================================================================
        // 私有方法 — 递归爆炸
        // ====================================================================

        /// <summary>
        /// 递归爆炸单个块实例。
        /// <para>
        /// 处理流程:
        /// <list type="number">
        /// <item>深度检查 — 超过 MaxNestingDepth 时安全退出</item>
        /// <item>调用 InstanceObject.Explode 展开直接子几何体</item>
        /// <item>子项为 InstanceObject → 递归深入</item>
        /// <item>子项为普通几何体 → 提取包围盒，记录结果</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="block">当前待爆炸的块实例。</param>
        /// <param name="accumulatedXform">从根块到当前块的累积变换矩阵。</param>
        /// <param name="depth">当前嵌套深度（顶层块 depth = 0）。</param>
        /// <param name="processedIds">已处理对象的哈希集合（去重用）。</param>
        /// <param name="results">输出结果列表（原地追加）。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <param name="onItemProcessed">每处理完一个对象后的回调（用于进度更新）。</param>
        private void ExplodeBlockRecursive(
            InstanceObject block,
            Transform accumulatedXform,
            int depth,
            HashSet<int> processedIds,
            List<ExplodeResultItem> results,
            CancellationToken cancellationToken,
            Action onItemProcessed)
        {
            // ── 深度限制检查 ──
            if (depth > MaxNestingDepth)
            {
                string blockName = GetBlockDisplayName(block);
                _logger?.Warning(Tag,
                    $"块 '{blockName}' 嵌套深度 {depth} 超过上限 {MaxNestingDepth}，" +
                    "安全退出，不再递归深入");
                return;
            }

            // ── 取消检查 ──
            cancellationToken.ThrowIfCancellationRequested();

            string name = GetBlockDisplayName(block);

            // ── 爆炸当前块 ──
            // explodeNestedInstances: false → 不递归展开嵌套块，由本方法手动处理以追踪深度
            // Rhino 7.38 Explode 签名:
            //   InstanceObject.Explode(bool, out RhinoObject[], out ObjectAttributes[], out Transform[])
            RhinoObject[] pieces;
            ObjectAttributes[] pieceAttrs;
            Transform[] pieceTransforms;

            try
            {
                block.Explode(
                    explodeNestedInstances: false,
                    out pieces,
                    out pieceAttrs,
                    out pieceTransforms);
            }
            catch (Exception ex)
            {
                _logger?.Error(Tag,
                    $"块 '{name}' (深度 {depth}) Explode 调用失败: {ex.Message}");
                return;
            }

            if (pieces == null || pieces.Length == 0)
                return;

            // ── 遍历所有爆炸产物 ──
            for (int i = 0; i < pieces.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var piece = pieces[i];
                if (piece == null)
                    continue;

                // 若为嵌套块实例 → 递归深入
                if (piece is InstanceObject nestedInstance)
                {
                    var nestedDef = nestedInstance.InstanceDefinition;
                    if (nestedDef == null)
                        continue;

                    // 累积变换: 父累积 × 子实例变换
                    Transform childAccumulatedXform = accumulatedXform * pieceTransforms[i];

                    // 分析子块变换特征
                    var childTransformAnalysis = AnalyzeTransform(pieceTransforms[i]);
                    string childName = nestedDef.Name ?? "(匿名块)";
                    LogTransformDiagnostic(childName, childTransformAnalysis, depth + 1);

                    // 递归处理嵌套块
                    ExplodeBlockRecursive(
                        nestedInstance,
                        childAccumulatedXform,
                        depth + 1,
                        processedIds,
                        results,
                        cancellationToken,
                        onItemProcessed);
                }
                else if (IsVolumetricObject(piece))
                {
                    // 普通体积对象 → 提取包围盒，记录结果
                    int objHash = piece.Id.GetHashCode();

                    // 去重检查
                    if (processedIds.Contains(objHash))
                    {
                        _logger?.Info(Tag,
                            $"对象 (ID: {piece.Id}) 已处理，跳过重复 (深度 {depth})");
                        onItemProcessed?.Invoke();
                        continue;
                    }

                    processedIds.Add(objHash);

                    // 提取世界包围盒
                    var bboxResult = ExtractWorldBoundingBox(piece.Geometry, accumulatedXform);

                    if (bboxResult == null)
                    {
                        _logger?.Warning(Tag,
                            $"对象 (ID: {piece.Id}) 包围盒提取失败，跳过");
                        onItemProcessed?.Invoke();
                        continue;
                    }

                    // 分析当前累积变换的特征
                    var transformAnalysis = AnalyzeTransform(accumulatedXform);

                    // 计算OBB（定向包围盒）— 带异常保护
                    OBBResult obbResult = null;
                    try
                    {
                        obbResult = _obbCalculator.Calculate(piece.Geometry, accumulatedXform);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warning(Tag,
                            $"对象 (ID: {piece.Id}) OBB 计算失败: {ex.Message}，使用 AABB 回退");
                    }

                    // 获取SourceBrep（用于封边检测）— 带 null 检查
                    Brep sourceBrep = null;
                    try
                    {
                        if (piece.Geometry is Brep brepGeo)
                        {
                            sourceBrep = brepGeo.DuplicateBrep();
                        }
                        else if (piece.Geometry is Extrusion extrusionGeo)
                        {
                            sourceBrep = extrusionGeo.ToBrep();
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warning(Tag,
                            $"对象 (ID: {piece.Id}) SourceBrep 获取失败: {ex.Message}");
                    }

                    // 获取元信息
                    string layerName = null;
                    string materialName = null;
                    string objectName = piece.Attributes?.Name;
                    try
                    {
                        var doc = RhinoDoc.ActiveDoc;
                        if (doc != null && piece.Attributes != null)
                        {
                            var layerIndex = piece.Attributes.LayerIndex;
                            if (layerIndex >= 0 && layerIndex < doc.Layers.Count)
                            {
                                layerName = doc.Layers[layerIndex]?.Name;
                            }
                            var materialIndex = piece.Attributes.MaterialIndex;
                            if (materialIndex >= 0 && materialIndex < doc.Materials.Count)
                            {
                                materialName = doc.Materials[materialIndex]?.Name;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warning(Tag,
                            $"对象 (ID: {piece.Id}) 元信息获取失败: {ex.Message}");
                    }

                    // 构建结果项
                    var item = new ExplodeResultItem
                    {
                        ObjectId = piece.Id,
                        BlockName = block.InstanceDefinition?.Name ?? block.Name ?? "(匿名块)",
                        NestingDepth = depth,
                        Geometry = SerializeGeometry(piece.Geometry),
                        Transform = TransformToRowMajorArray(accumulatedXform),
                        ScaleType = TransformCharacterToScaleType(transformAnalysis.Character),
                        ScaleFactors = transformAnalysis.AbsoluteScales,
                        BoundingBox = bboxResult.Values,

                        // v7.0 语义化字段
                        BBoxSource = bboxResult.Source,
                        WorldLength = bboxResult.Length,
                        WorldWidth = bboxResult.Width,
                        WorldHeight = bboxResult.Height,
                        WorldVolume = bboxResult.Volume,
                        IsPlanar = bboxResult.IsPlanar,
                        IsDegenerate = bboxResult.IsDegenerate,
                        TransformChar = transformAnalysis.Character,
                        ExtractionMode = ExtractionMode.BlockExplode,
                        SourceObjectId = objHash,
                        GeometryType = piece.Geometry?.GetType().Name ?? "Unknown",

                        // v7.1 OBB 和元信息字段
                        OrientedBoundingBox = obbResult,
                        SourceBrep = sourceBrep,
                        LayerName = layerName,
                        MaterialName = materialName,
                        ObjectName = objectName
                    };

                    // 几何诊断日志
                    _logger?.LogGeometryDiagnostics(item);

                    results.Add(item);
                    onItemProcessed?.Invoke();
                }
                else
                {
                    // 非体积对象（曲线/点/注释等）→ 跳过
                    _logger?.Info(Tag,
                        $"跳过非体积对象: {piece.GetType().Name} (ID: {piece.Id}) 在块 '{name}' 内");
                    onItemProcessed?.Invoke();
                }
            }
        }

        // ====================================================================
        // 公开方法 — 变换分析 (AnalyzeTransform)
        // ====================================================================

        /// <summary>
        /// 变换分析结果。
        /// </summary>
        public class TransformAnalysisResult
        {
            /// <summary>变换特征枚举。</summary>
            public TransformCharacter Character { get; set; }

            /// <summary>绝对缩放因子 { |sX|, |sY|, |sZ| }。</summary>
            public double[] AbsoluteScales { get; set; }

            /// <summary>含符号缩放因子 { sX, sY, sZ }（用于日志诊断）。</summary>
            public double[] SignedScales { get; set; }

            /// <summary>3×3 子矩阵行列式值。</summary>
            public double Determinant { get; set; }
        }

        /// <summary>
        /// 分析变换矩阵的数学特征。
        /// <para>
        /// 判定顺序（优先级递减）:
        /// <list type="number">
        /// <item>行列式 &lt; 0 → Mirrored（镜像变换，优先级最高）</item>
        /// <item>任意两轴绝对缩放偏差 ≥ 1% → NonUniform</item>
        /// <item>三轴缩放一致且接近 1.0 → Rigid</item>
        /// <item>三轴缩放一致但偏离 1.0 → UniformScale</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="xform">待分析的变换矩阵。</param>
        /// <returns>变换分析结果，包含特征枚举和缩放因子。</returns>
        public TransformAnalysisResult AnalyzeTransform(Transform xform)
        {
            var result = new TransformAnalysisResult
            {
                AbsoluteScales = ExtractAbsoluteScaleFactors(xform),
                SignedScales = ExtractSignedScaleFactors(xform),
                Determinant = ComputeDeterminant3x3(xform)
            };

            double absSx = result.AbsoluteScales[0];
            double absSy = result.AbsoluteScales[1];
            double absSz = result.AbsoluteScales[2];

            // ── 优先级 1: 镜像检测（行列式 < 0）──
            if (result.Determinant < 0)
            {
                result.Character = TransformCharacter.Mirrored;
                return result;
            }

            // ── 优先级 2: 非等比缩放检测 ──
            double maxScale = Math.Max(absSx, Math.Max(absSy, absSz));
            if (maxScale > _degenerateEpsilon)
            {
                double devXY = Math.Abs(absSx - absSy) / maxScale;
                double devXZ = Math.Abs(absSx - absSz) / maxScale;
                double devYZ = Math.Abs(absSy - absSz) / maxScale;

                if (devXY >= _nonUniformThreshold ||
                    devXZ >= _nonUniformThreshold ||
                    devYZ >= _nonUniformThreshold)
                {
                    result.Character = TransformCharacter.NonUniform;
                    return result;
                }
            }

            // ── 优先级 3: 判断 Rigid vs UniformScale ──
            // 如果缩放因子接近 1.0（偏差 < 1%），视为 Rigid（纯平移+旋转）
            double scaleDeviation = Math.Abs(maxScale - 1.0);
            if (scaleDeviation < _nonUniformThreshold)
            {
                result.Character = TransformCharacter.Rigid;
            }
            else
            {
                result.Character = TransformCharacter.UniformScale;
            }

            return result;
        }

        // ====================================================================
        // 公开方法 — 包围盒提取 (ExtractWorldBoundingBox)
        // ====================================================================

        /// <summary>
        /// 包围盒提取结果。
        /// </summary>
        public class BoundingBoxExtractionResult
        {
            /// <summary>包围盒值 [MinX, MinY, MinZ, MaxX, MaxY, MaxZ]。</summary>
            public double[] Values { get; set; }

            /// <summary>包围盒来源。</summary>
            public BoundingBoxSource Source { get; set; }

            /// <summary>世界坐标 X 方向跨度 (mm)。</summary>
            public double Length { get; set; }

            /// <summary>世界坐标 Y 方向跨度 (mm)。</summary>
            public double Width { get; set; }

            /// <summary>世界坐标 Z 方向跨度 (mm)。</summary>
            public double Height { get; set; }

            /// <summary>世界坐标体积 (mm³)。</summary>
            public double Volume { get; set; }

            /// <summary>是否为平面几何体（任一轴跨度为零）。</summary>
            public bool IsPlanar { get; set; }

            /// <summary>是否为退化几何体（三轴跨度全为零）。</summary>
            public bool IsDegenerate { get; set; }
        }

        /// <summary>
        /// 从几何体提取世界坐标包围盒。
        /// <para>
        /// 三种来源（优先级递减）:
        /// <list type="number">
        /// <item>直接提取: GeometryBase.GetBoundingBox + 变换 → 最准确</item>
        /// <item>JSON 解析: 从序列化 JSON 中提取包围盒 → 回退方案</item>
        /// <item>矩阵估算: 从单位包围盒 + 变换矩阵估算 → 最后手段</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="geometry">Rhino 几何体对象。可为 null。</param>
        /// <param name="xform">累积变换矩阵（本地→世界）。</param>
        /// <returns>
        /// 包围盒提取结果。几何体为 null 或完全失败时返回 null。
        /// </returns>
        public BoundingBoxExtractionResult ExtractWorldBoundingBox(
            GeometryBase geometry,
            Transform xform)
        {
            if (geometry == null)
                return null;

            // ── 来源 1: 直接提取（最准确）──
            try
            {
                var localBbox = geometry.GetBoundingBox(true);
                if (localBbox.IsValid)
                {
                    return ComputeBoundingBoxFromLocal(localBbox, xform,
                        BoundingBoxSource.DirectExtraction);
                }
            }
            catch
            {
                // 直接提取失败，尝试矩阵估算
            }

            // ── 来源 2: JSON 解析（回退方案）──
            // TODO: TryParseBoundingBoxFromJson 尚未实现（始终返回 null），
            // 暂时跳过 ToJSON 序列化以避免昂贵的 CPU 开销。
            // 待实现后恢复此分支。

            // ── 来源 3: 矩阵估算（最后手段）──
            try
            {
                // 使用几何体类型特定的包围盒估算
                var estimatedBbox = EstimateBoundingBoxByType(geometry);
                if (estimatedBbox != null)
                {
                    return ComputeBoundingBoxFromLocal(estimatedBbox.Value, xform,
                        BoundingBoxSource.MatrixEstimation);
                }
            }
            catch
            {
                // 所有方法均失败
            }

            // ── 完全失败 ──
            return null;
        }

        // ====================================================================
        // 私有方法 — 包围盒计算辅助
        // ====================================================================

        /// <summary>
        /// 从本地包围盒计算世界坐标包围盒。
        /// 将 8 个顶点变换到世界空间，取各轴极值。
        /// </summary>
        /// <param name="localBbox">本地坐标包围盒。</param>
        /// <param name="xform">累积变换矩阵。</param>
        /// <param name="source">包围盒来源标识。</param>
        /// <returns>包围盒提取结果。退化或无效时返回 null。</returns>
        private BoundingBoxExtractionResult ComputeBoundingBoxFromLocal(
            BoundingBox localBbox,
            Transform xform,
            BoundingBoxSource source)
        {
            double ldx = localBbox.Max.X - localBbox.Min.X;
            double ldy = localBbox.Max.Y - localBbox.Min.Y;
            double ldz = localBbox.Max.Z - localBbox.Min.Z;

            // ── 检测退化包围盒（三轴跨度全为零）──
            if (Math.Abs(ldx) < _degenerateEpsilon &&
                Math.Abs(ldy) < _degenerateEpsilon &&
                Math.Abs(ldz) < _degenerateEpsilon)
            {
                // 点/零维对象 → 返回 null
                return null;
            }

            // ── 检测平面几何体（任一轴跨度为零）──
            bool isPlanar = Math.Abs(ldx) < _degenerateEpsilon ||
                           Math.Abs(ldy) < _degenerateEpsilon ||
                           Math.Abs(ldz) < _degenerateEpsilon;

            // 将 8 个顶点变换到世界空间，取各轴极值
            var corners = localBbox.GetCorners();
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

            foreach (var corner in corners)
            {
                corner.Transform(xform);
                minX = Math.Min(minX, corner.X);
                minY = Math.Min(minY, corner.Y);
                minZ = Math.Min(minZ, corner.Z);
                maxX = Math.Max(maxX, corner.X);
                maxY = Math.Max(maxY, corner.Y);
                maxZ = Math.Max(maxZ, corner.Z);
            }

            double wdx = maxX - minX;
            double wdy = maxY - minY;
            double wdz = maxZ - minZ;
            double volume = wdx * wdy * wdz;

            return new BoundingBoxExtractionResult
            {
                Values = new[] { minX, minY, minZ, maxX, maxY, maxZ },
                Source = source,
                Length = wdx,
                Width = wdy,
                Height = wdz,
                Volume = volume,
                IsPlanar = isPlanar,
                IsDegenerate = false  // 已在上方检查过
            };
        }

        /// <summary>
        /// 尝试从 JSON 字符串中解析包围盒。
        /// </summary>
        /// <param name="json">几何体 JSON 序列化字符串。</param>
        /// <returns>解析出的包围盒。解析失败返回 null。</returns>
        private static BoundingBox? TryParseBoundingBoxFromJson(string json)
        {
            // 简化实现: 从 JSON 中查找 "BoundingBox" 相关字段
            // 实际实现可能需要更复杂的 JSON 解析
            // 这里返回 null，让调用方使用下一种来源
            // TODO: 根据实际 JSON 格式实现解析逻辑
            return null;
        }

        /// <summary>
        /// 根据几何体类型估算包围盒。
        /// </summary>
        /// <param name="geometry">几何体对象。</param>
        /// <returns>估算的包围盒。无法估算返回 null。</returns>
        private static BoundingBox? EstimateBoundingBoxByType(GeometryBase geometry)
        {
            // 对特定几何体类型使用专门的估算方法
            switch (geometry)
            {
                case Brep brep:
                    // Brep 的包围盒可以从其顶点估算
                    if (brep.Vertices != null && brep.Vertices.Count > 0)
                    {
                        var bbox = new BoundingBox(
                            new Point3d(double.MaxValue, double.MaxValue, double.MaxValue),
                            new Point3d(double.MinValue, double.MinValue, double.MinValue));

                        foreach (var vertex in brep.Vertices)
                        {
                            bbox.Union(vertex.Location);
                        }
                        return bbox.IsValid ? bbox : (BoundingBox?)null;
                    }
                    break;

                case Mesh mesh:
                    if (mesh.Vertices != null && mesh.Vertices.Count > 0)
                    {
                        return mesh.GetBoundingBox(true);
                    }
                    break;

                case Extrusion extrusion:
                    var brepFromExt = extrusion.ToBrep();
                    if (brepFromExt != null)
                    {
                        return brepFromExt.GetBoundingBox(true);
                    }
                    break;
            }

            return null;
        }

        // ====================================================================
        // 私有方法 — 缩放分析辅助
        // ====================================================================

        /// <summary>
        /// 提取各轴绝对缩放因子。
        /// 计算方法: 取 3×3 线性变换部分各列向量的欧氏长度。
        /// </summary>
        /// <param name="xform">变换矩阵。</param>
        /// <returns>double[3]: { |sX|, |sY|, |sZ| }。</returns>
        private static double[] ExtractAbsoluteScaleFactors(Transform xform)
        {
            // 第 0 列 (X 轴方向)
            double c0x = xform.M00, c0y = xform.M10, c0z = xform.M20;
            // 第 1 列 (Y 轴方向)
            double c1x = xform.M01, c1y = xform.M11, c1z = xform.M21;
            // 第 2 列 (Z 轴方向)
            double c2x = xform.M02, c2y = xform.M12, c2z = xform.M22;

            double absSx = Math.Sqrt(c0x * c0x + c0y * c0y + c0z * c0z);
            double absSy = Math.Sqrt(c1x * c1x + c1y * c1y + c1z * c1z);
            double absSz = Math.Sqrt(c2x * c2x + c2y * c2y + c2z * c2z);

            return new[] { absSx, absSy, absSz };
        }

        /// <summary>
        /// 提取含符号的缩放因子（用于日志诊断输出）。
        /// 通过各列向量与其余两列叉积的点积符号确定该轴缩放正负。
        /// </summary>
        /// <param name="xform">变换矩阵。</param>
        /// <returns>double[3]: { sX, sY, sZ }，含符号。</returns>
        private static double[] ExtractSignedScaleFactors(Transform xform)
        {
            double[] abs = ExtractAbsoluteScaleFactors(xform);

            Vector3d c0 = new Vector3d(xform.M00, xform.M10, xform.M20);
            Vector3d c1 = new Vector3d(xform.M01, xform.M11, xform.M21);
            Vector3d c2 = new Vector3d(xform.M02, xform.M12, xform.M22);

            double signX = Vector3d.Multiply(c0, Vector3d.CrossProduct(c1, c2)) >= 0 ? 1.0 : -1.0;
            double signY = Vector3d.Multiply(c1, Vector3d.CrossProduct(c2, c0)) >= 0 ? 1.0 : -1.0;
            double signZ = Vector3d.Multiply(c2, Vector3d.CrossProduct(c0, c1)) >= 0 ? 1.0 : -1.0;

            return new[] { abs[0] * signX, abs[1] * signY, abs[2] * signZ };
        }

        /// <summary>
        /// 计算 4×4 齐次变换矩阵左上角 3×3 子矩阵的行列式。
        /// 行列式符号用于判断是否存在镜像反射。
        /// </summary>
        /// <param name="xform">变换矩阵。</param>
        /// <returns>3×3 子矩阵的行列式值。</returns>
        private static double ComputeDeterminant3x3(Transform xform)
        {
            return xform.M00 * (xform.M11 * xform.M22 - xform.M12 * xform.M21)
                 - xform.M01 * (xform.M10 * xform.M22 - xform.M12 * xform.M20)
                 + xform.M02 * (xform.M10 * xform.M21 - xform.M11 * xform.M20);
        }

        /// <summary>
        /// 将 TransformCharacter 转换为 ScaleType（v6.0 兼容）。
        /// </summary>
        /// <param name="character">v7.0 变换特征。</param>
        /// <returns>对应的 v6.0 ScaleType。</returns>
        private static ScaleType TransformCharacterToScaleType(TransformCharacter character)
        {
            switch (character)
            {
                case TransformCharacter.Rigid:
                case TransformCharacter.UniformScale:
                    return ScaleType.Uniform;
                case TransformCharacter.NonUniform:
                    return ScaleType.NonUniform;
                case TransformCharacter.Mirrored:
                    return ScaleType.Mirrored;
                default:
                    return ScaleType.Uniform;
            }
        }

        // ====================================================================
        // 私有方法 — 日志辅助
        // ====================================================================

        /// <summary>
        /// 输出变换特征诊断日志。
        /// </summary>
        /// <param name="blockName">块名称。</param>
        /// <param name="analysis">变换分析结果。</param>
        /// <param name="depth">嵌套深度。</param>
        private void LogTransformDiagnostic(
            string blockName,
            TransformAnalysisResult analysis,
            int depth)
        {
            switch (analysis.Character)
            {
                case TransformCharacter.Mirrored:
                    _logger?.Warning(Tag,
                        $"块 '{blockName}' (深度 {depth}) 检测到镜像变换: " +
                        $"sX={analysis.SignedScales[0]:F4}, " +
                        $"sY={analysis.SignedScales[1]:F4}, " +
                        $"sZ={analysis.SignedScales[2]:F4}, " +
                        $"det={analysis.Determinant:F4}");
                    break;

                case TransformCharacter.NonUniform:
                    _logger?.Warning(Tag,
                        $"块 '{blockName}' (深度 {depth}) 检测到非等比缩放: " +
                        $"sX={analysis.AbsoluteScales[0]:F4}, " +
                        $"sY={analysis.AbsoluteScales[1]:F4}, " +
                        $"sZ={analysis.AbsoluteScales[2]:F4}");
                    break;

                case TransformCharacter.UniformScale:
                    _logger?.Info(Tag,
                        $"块 '{blockName}' (深度 {depth}) 等比缩放: " +
                        $"s={analysis.AbsoluteScales[0]:F4}");
                    break;

                // Rigid 不输出日志（正常情况）
            }
        }

        // ====================================================================
        // 私有方法 — 对象类型判断
        // ====================================================================

        /// <summary>
        /// 判断 Rhino 对象是否为体积对象（可提取包围盒的三维几何体）。
        /// 非体积对象（曲线、点、注释等）返回 false。
        /// </summary>
        /// <param name="obj">Rhino 对象。</param>
        /// <returns>true 表示为体积对象，false 表示非体积对象。</returns>
        private static bool IsVolumetricObject(RhinoObject obj)
        {
            if (obj == null || obj.Geometry == null)
                return false;

            // 体积对象类型: Brep, Mesh, Extrusion, SubD
            // 非体积对象: Curve, Point, TextEntity, Annotation, Dimension, Leader, etc.
            var geomType = obj.Geometry.ObjectType;

            switch (geomType)
            {
                case ObjectType.Brep:
                case ObjectType.Mesh:
                case ObjectType.Extrusion:
                case ObjectType.SubD:
                    return true;

                // 明确排除的类型
                case ObjectType.Curve:
                case ObjectType.Point:
                case ObjectType.PointSet:
                case ObjectType.TextDot:
                case ObjectType.Annotation:
                case ObjectType.Hatch:
                case ObjectType.Light:
                case ObjectType.ClipPlane:
                    return false;

                default:
                    // 其他类型尝试检查是否有有效包围盒
                    try
                    {
                        var bbox = obj.Geometry.GetBoundingBox(false);
                        return bbox.IsValid && bbox.Volume > 0;
                    }
                    catch
                    {
                        return false;
                    }
            }
        }

        // ====================================================================
        // 私有方法 — 格式转换 / 序列化
        // ====================================================================

        /// <summary>
        /// 将 Rhino Transform 转换为行优先排列的 double[16] 数组。
        /// </summary>
        /// <param name="xform">Rhino 变换矩阵。</param>
        /// <returns>行优先 double[16] 数组。</returns>
        private static double[] TransformToRowMajorArray(Transform xform)
        {
            return new double[]
            {
                xform.M00, xform.M01, xform.M02, xform.M03,
                xform.M10, xform.M11, xform.M12, xform.M13,
                xform.M20, xform.M21, xform.M22, xform.M23,
                xform.M30, xform.M31, xform.M32, xform.M33
            };
        }

        /// <summary>
        /// 将 Rhino 几何体序列化为 JSON 字符串（仅 DEBUG 模式）。
        /// 生产环境返回类型名称即可，避免昂贵的 ToJSON 开销。
        /// </summary>
        private static string SerializeGeometry(GeometryBase geometry)
        {
            if (geometry == null)
                return string.Empty;

#if DEBUG
            try
            {
                return geometry.ToJSON(new Rhino.FileIO.SerializationOptions());
            }
            catch
            {
                return geometry.GetType().FullName ?? geometry.GetType().Name;
            }
#else
            return geometry.GetType().FullName ?? geometry.GetType().Name;
#endif
        }

        /// <summary>
        /// 获取块实例的显示名称。
        /// 优先级: 块定义名 > 实例名 > 匿名占位符。
        /// </summary>
        /// <param name="block">块实例。</param>
        /// <returns>可读名称字符串。</returns>
        private static string GetBlockDisplayName(InstanceObject block)
        {
            return block.InstanceDefinition?.Name
                ?? block.Name
                ?? "(匿名块)";
        }
    }
}

// ============================================================================
// 文件结束 — sp02-GeometryExtractor.cs
// ============================================================================
