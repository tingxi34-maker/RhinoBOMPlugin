using System;
using System.Collections.Generic;
using System.Linq;
using RhinoBOMPlugin.Infrastructure;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// SP-04 对象分类器 — 实现 <see cref="IObjectClassifier"/> 接口。
    /// <para>
    /// 将块爆炸后的几何体项（已完成单位转换到 mm）分类为板件或五金件。
    /// 核心判定逻辑委托给 <see cref="ClassificationRuleEngine"/>，
    /// 此类负责包围盒提取、对象工厂创建、事件发布和诊断日志。
    /// </para>
    /// <para>
    /// 分类规则（v7.0 硬编码，参见 <see cref="Constants"/>）：
    /// <list type="bullet">
    ///   <item>体积 &gt; 500,000 mm³ → 板件</item>
    ///   <item>体积 &lt; 50,000 mm³ → 五金件</item>
    ///   <item>灰色地带（50,000 ~ 500,000 mm³）→ 最长边 ≥ 80mm 判定为板件，否则五金</item>
    ///   <item>平面几何体（IsPlanar=true）→ 强制分类为五金件</item>
    /// </list>
    /// </para>
    /// <para>
    /// L/W/T 分配（SP-09 §8 降级版）：无正面法线时按纯尺寸排序：最长→L，次长→W，最短→T。
    /// 等比例立方体取 Z 为厚度。
    /// </para>
    /// <para>
    /// 行业板厚吸附（SP-09 §5-7）：标准单板优先、假边备选、容差 ±0.5mm、非标留空。
    /// </para>
    /// </summary>
    public class ObjectClassifierV7 : IObjectClassifier
    {
        // ====================================================================
        // 常量
        // ====================================================================

        /// <summary>诊断日志标签。</summary>
        private const string Tag = "SP04-Classifier";

        // ====================================================================
        // 字段
        // ====================================================================

        private readonly ClassificationRuleEngine _ruleEngine;
        private readonly IDiagnosticsLogger _logger;
        private readonly ThicknessConfig _thicknessConfig;

        // ====================================================================
        // 构造
        // ====================================================================

        /// <summary>
        /// 使用默认配置创建分类器实例。
        /// </summary>
        /// <param name="logger">诊断日志记录器；为 null 时使用空日志（静默模式）。</param>
        public ObjectClassifierV7(IDiagnosticsLogger logger = null)
            : this(ClassificationRuleConfig.FromConstants(), null, logger)
        {
        }

        /// <summary>
        /// 使用自定义分类规则配置创建分类器实例。
        /// </summary>
        /// <param name="config">分类规则配置；为 null 时使用默认常量值。</param>
        /// <param name="logger">诊断日志记录器；为 null 时使用空日志（静默模式）。</param>
        public ObjectClassifierV7(ClassificationRuleConfig config, IDiagnosticsLogger logger = null)
            : this(config, null, logger)
        {
        }

        /// <summary>
        /// 使用自定义分类规则和板厚配置创建分类器实例。
        /// </summary>
        /// <param name="config">分类规则配置；为 null 时使用默认常量值。</param>
        /// <param name="thicknessConfig">板厚配置；为 null 时使用默认标准板厚列表。</param>
        /// <param name="logger">诊断日志记录器；为 null 时使用空日志（静默模式）。</param>
        public ObjectClassifierV7(
            ClassificationRuleConfig config,
            ThicknessConfig thicknessConfig,
            IDiagnosticsLogger logger = null)
        {
            _ruleEngine = new ClassificationRuleEngine(config);
            _thicknessConfig = thicknessConfig ?? new ThicknessConfig();
            _logger = logger ?? new NullDiagnosticsLogger();
        }

        /// <summary>
        /// 使用 AppConfig 创建分类器实例（v8.0 迁移路径）。
        /// </summary>
        /// <param name="appConfig">应用配置；为 null 时回退到常量值。</param>
        /// <param name="logger">诊断日志记录器。</param>
        public static ObjectClassifierV7 FromAppConfig(
            Infrastructure.AppConfig appConfig,
            IDiagnosticsLogger logger = null)
        {
            var config = ClassificationRuleConfig.FromAppConfig(appConfig);
            var thicknessConfig = appConfig?.Thickness ?? new ThicknessConfig();
            return new ObjectClassifierV7(config, thicknessConfig, logger);
        }

        // ====================================================================
        // IObjectClassifier 实现
        // ====================================================================

        /// <summary>
        /// 将几何体项分类为板件和五金件（接口实现）。
        /// </summary>
        /// <param name="items">待分类的几何体项列表（已完成单位转换到 mm）。</param>
        /// <returns>分类结果元组：板件列表、五金件列表、分类统计摘要。</returns>
        public (List<PanelInfo> panels, List<HardwareInfo> hardware, ClassificationSummary summary)
            Classify(List<ExplodeResultItem> items)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));

            var result = ClassifyDetailed(items);

            // 从 Details 构建 PanelInfo / HardwareInfo 列表
            var panels = new List<PanelInfo>();
            var hardwares = new List<HardwareInfo>();

            foreach (var detail in result.Details)
            {
                if (detail.Item == null) continue;

                switch (detail.Category)
                {
                    case ClassificationCategory.Panel:
                        panels.Add(CreatePanelInfo(detail.Item, detail));
                        break;

                    case ClassificationCategory.Hardware:
                        hardwares.Add(CreateHardwareInfo(detail.Item, detail));
                        break;

                    // Ignored 项不产生输出
                }
            }

            // 按体积降序排列
            panels.Sort((a, b) => b.Volume.CompareTo(a.Volume));
            hardwares.Sort((a, b) => b.Volume.CompareTo(a.Volume));

            // 方案C: 几何特征分析 — 对非标厚度板件进行分析
            var standardThicknesses = _thicknessConfig?.StandardThicknesses ?? new List<StandardThickness>();
            foreach (var panel in panels)
            {
                AnalyzePanelGeometry(panel, standardThicknesses);
            }

            var summary = result.ToSummary();
            PopulateBoundingBoxSourceDistribution(items, summary);

            // 发布事件
            PublishClassifiedEvent(result);

            // 输出诊断日志
            LogDiagnostics(result, summary);

            return (panels, hardwares, summary);
        }

        /// <summary>
        /// 执行分类并返回完整的分类明细结果（含每项的 Reason、Volume、MaxEdge 等）。
        /// 供单元测试和高级诊断使用。
        /// </summary>
        /// <param name="items">待分类的几何体项列表。</param>
        /// <returns>完整的分类结果集合。</returns>
        public ClassifierOutput ClassifyDetailed(List<ExplodeResultItem> items)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));

            var result = new ClassifierOutput();

            _logger.Info(Tag, "━━━ 开始分类 ━━━");
            _logger.Info(Tag, $"  待分类项数: {items.Count}");
            _logger.Info(Tag, $"  {_ruleEngine.FormatRuleDescription()}");

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var detail = ClassifySingleItem(item, i);
                result.Details.Add(detail);
            }

            return result;
        }

        // ====================================================================
        // ClassifySingleItem — 分类单个项
        // ====================================================================

        /// <summary>
        /// 分类单个几何体项，返回分类明细。
        /// </summary>
        private ClassificationDetail<ExplodeResultItem> ClassifySingleItem(
            ExplodeResultItem item, int index)
        {
            var detail = new ClassificationDetail<ExplodeResultItem>
            {
                Item = item,
                SourceIndex = index
            };

            // ── 步骤 1: 检查 null ──
            if (item == null)
            {
                detail.Category = ClassificationCategory.Ignored;
                detail.Reason = ClassificationReason.NullItem;
                detail.Volume = double.NaN;
                detail.MaxEdge = double.NaN;
                detail.MinEdge = double.NaN;
                return detail;
            }

            // ── 步骤 2: 提取包围盒尺寸 ──
            double dimX, dimY, dimZ, volume;
            ExtractDimensions(item, out dimX, out dimY, out dimZ, out volume);

            detail.Volume = volume;
            detail.MaxEdge = Math.Max(dimX, Math.Max(dimY, dimZ));
            detail.MinEdge = Math.Min(dimX, Math.Min(dimY, dimZ));

            // ── 步骤 3: 退化检测 ──
            if (item.IsDegenerate || _ruleEngine.IsDegenerate(volume, dimX, dimY, dimZ))
            {
                detail.Category = ClassificationCategory.Ignored;
                detail.Reason = ClassificationReason.DegenerateGeometry;
                return detail;
            }

            // ── 步骤 4: 包围盒提取失败检查 ──
            if (volume <= 0)
            {
                detail.Category = ClassificationCategory.Ignored;
                detail.Reason = ClassificationReason.BBoxExtractionFailed;
                return detail;
            }

            // ── 步骤 4.5: 平面几何体强制五金（SP-09 §9）──
            // 即使体积符合板件条件，IsPlanar=true 的几何体（零厚度）也分类为五金
            if (item.IsPlanar)
            {
                detail.Category = ClassificationCategory.Hardware;
                detail.Reason = ClassificationReason.PlanarGeometry;
                return detail;
            }

            // ── 步骤 5: 规则引擎分类 ──
            var (category, reason) = _ruleEngine.Classify(volume, detail.MaxEdge);
            detail.Category = category;
            detail.Reason = reason;

            return detail;
        }

        // ====================================================================
        // ExtractDimensions — 提取包围盒尺寸
        // ====================================================================

        /// <summary>
        /// 从 ExplodeResultItem 提取三轴尺寸和体积。
        /// 优先使用 v7.0 语义化字段（WorldLength/WorldWidth/WorldHeight），
        /// 回退到 v6.0 的 BoundingBox double[] 数组。
        /// </summary>
        private void ExtractDimensions(ExplodeResultItem item,
            out double dimX, out double dimY, out double dimZ, out double volume)
        {
            // 优先使用 v7.0 字段
            if (item.WorldLength > 0 || item.WorldWidth > 0 || item.WorldHeight > 0)
            {
                dimX = Math.Max(0, item.WorldLength);
                dimY = Math.Max(0, item.WorldWidth);
                dimZ = Math.Max(0, item.WorldHeight);
                volume = item.WorldVolume > 0
                    ? item.WorldVolume
                    : dimX * dimY * dimZ;
                return;
            }

            // 回退到 BoundingBox double[] 数组
            if (item.BoundingBox != null && item.BoundingBox.Length == 6)
            {
                dimX = Math.Max(0, item.BoundingBox[3] - item.BoundingBox[0]);
                dimY = Math.Max(0, item.BoundingBox[4] - item.BoundingBox[1]);
                dimZ = Math.Max(0, item.BoundingBox[5] - item.BoundingBox[2]);
                volume = dimX * dimY * dimZ;
                return;
            }

            // 所有来源均失败
            dimX = 0;
            dimY = 0;
            dimZ = 0;
            volume = 0;
        }

        // ====================================================================
        // AssignLWTByDimensions — L/W/T 降级排序
        // ====================================================================

        /// <summary>
        /// 无正面法线时的 L/W/T 降级分配规则（SP-09 §8）。
        /// <para>
        /// 规则：
        /// <list type="bullet">
        ///   <item>最长边 → L（长度）</item>
        ///   <item>次长边 → W（宽度）</item>
        ///   <item>最短边 → T（厚度）</item>
        ///   <item>等比例立方体（三轴偏差 &lt; 1%）→ 取 Z 为厚度</item>
        /// </list>
        /// </para>
        /// </summary>
        internal static void AssignLWTByDimensions(
            double dimX, double dimY, double dimZ,
            out double length, out double width, out double thickness)
        {
            // 检测等比例立方体：三轴偏差 < 1%
            double maxDim = Math.Max(dimX, Math.Max(dimY, dimZ));
            double minDim = Math.Min(dimX, Math.Min(dimY, dimZ));

            if (maxDim > 0 && (maxDim - minDim) / maxDim < 0.01)
            {
                // 等比例立方体 → 取 Z 为厚度，X/Y 为 L/W
                length = dimX;
                width = dimY;
                thickness = dimZ;
                return;
            }

            // 非等比例 → 最长→L, 次长→W, 最短→T
            double[] dims = { dimX, dimY, dimZ };
            Array.Sort(dims); // 升序: dims[0]=最短, dims[1]=次长, dims[2]=最长

            thickness = dims[0]; // 最短 → T
            width = dims[1];     // 次长 → W
            length = dims[2];    // 最长 → L
        }

        // ====================================================================
        // SnapToStandardThickness — 行业板厚吸附
        // ====================================================================

        /// <summary>
        /// 行业板厚吸附（SP-09 §5-7）。
        /// <para>
        /// 规则：
        /// <list type="bullet">
        ///   <item>标准单板优先（3/5/8/9/12/15/16/18/20/22/25mm）</item>
        ///   <item>假边备选（13/24/27/30/32/36mm）</item>
        ///   <item>吸附容差 ±0.5mm（偏差 ≤ 0.5mm 则吸附）</item>
        ///   <item>非标板厚 → 保持原值，SuggestedMaterial 留空</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="rawThicknessMm">原始测量厚度 (mm)。</param>
        /// <returns>板厚吸附结果。</returns>
        internal ThicknessSnapResult SnapToStandardThickness(double rawThicknessMm)
        {
            var result = new ThicknessSnapResult
            {
                RawThickness = rawThicknessMm,
                SnappedThickness = rawThicknessMm,
                Deviation = 0,
                Snapped = false
            };

            double tolerance = _thicknessConfig?.SnapTolerance ?? 0.5;
            var standards = _thicknessConfig?.StandardThicknesses;

            if (standards == null || standards.Count == 0)
            {
                var defaultConfig = new ThicknessConfig();
                standards = defaultConfig.StandardThicknesses;
                tolerance = defaultConfig.SnapTolerance;
            }

            // 第一轮：匹配非假边的标准单板
            StandardThickness bestMatch = null;
            double bestDeviation = double.MaxValue;

            foreach (var st in standards)
            {
                if (st.IsFalseEdge) continue;

                double dev = Math.Abs(rawThicknessMm - st.Thickness);
                if (dev <= tolerance && dev < bestDeviation)
                {
                    bestDeviation = dev;
                    bestMatch = st;
                }
            }

            // 第二轮：若单板无匹配，尝试假边
            if (bestMatch == null)
            {
                foreach (var st in standards)
                {
                    if (!st.IsFalseEdge) continue;

                    double dev = Math.Abs(rawThicknessMm - st.Thickness);
                    if (dev <= tolerance && dev < bestDeviation)
                    {
                        bestDeviation = dev;
                        bestMatch = st;
                    }
                }
            }

            if (bestMatch != null)
            {
                result.Snapped = true;
                result.SnappedThickness = bestMatch.Thickness;
                result.Deviation = bestDeviation;
                result.MatchedDescription = bestMatch.Description ?? string.Empty;
                result.MatchedStandard = bestMatch;

                // 建议材质：若只匹配一种材质则填入，否则留空
                var mat = bestMatch.Materials;
                if (mat == MaterialType.MDF)
                    result.SuggestedMaterial = "MDF";
                else if (mat == MaterialType.ParticleBoard)
                    result.SuggestedMaterial = "PB";
                else if (mat == MaterialType.Plywood)
                    result.SuggestedMaterial = "PLY";
                else
                    result.SuggestedMaterial = string.Empty; // 多种材质 → 留空
            }

            return result;
        }

        // ====================================================================
        // CreatePanelInfo — 从分类明细创建板件信息
        // ====================================================================

        /// <summary>
        /// 从 ExplodeResultItem 和分类明细创建 PanelInfo 实例。
        /// 设置分类阶段可确定的基础属性（Group C），后续由下游模块填充。
        /// <para>
        /// L/W/T 分配规则（SP-09 §8 降级版）：
        /// 无正面法线时按纯尺寸排序：最长→L，次长→W，最短→T。
        /// 等比例立方体取 Z 为厚度。
        /// </para>
        /// <para>
        /// 行业板厚吸附（SP-09 §5-7）：
        /// 标准板厚优先匹配，假边备选，容差 ±0.5mm，非标留空。
        /// </para>
        /// </summary>
        private PanelInfo CreatePanelInfo(ExplodeResultItem item,
            ClassificationDetail<ExplodeResultItem> detail)
        {
            double dimX, dimY, dimZ, volume;
            ExtractDimensions(item, out dimX, out dimY, out dimZ, out volume);

            // ── L/W/T 降级排序（SP-09 §8）──
            double length, width, thickness;
            AssignLWTByDimensions(dimX, dimY, dimZ, out length, out width, out thickness);

            double developedArea = length * width;

            // ── 行业板厚吸附（SP-09 §5-7）──
            var snapResult = SnapToStandardThickness(thickness);
            double snappedThickness = snapResult.Snapped
                ? snapResult.SnappedThickness
                : thickness;

            // 非标板厚输出 Warning
            if (!snapResult.Snapped)
            {
                _logger.Warning(Tag,
                    $"板件 '{item.BlockName ?? $"idx_{detail.SourceIndex}"}' " +
                    $"厚度 {thickness:F1}mm 非标准板厚，保持原值。");
            }

            var panel = new PanelInfo
            {
                // 标识
                Id = item.ObjectId != Guid.Empty
                    ? item.ObjectId.ToString()
                    : $"panel_{detail.SourceIndex}",
                Name = !string.IsNullOrWhiteSpace(item.BlockName)
                    ? item.BlockName
                    : $"Panel_{detail.SourceIndex}",

                // 几何尺寸 (mm) — 使用吸附后的厚度
                Length = length,
                Width = width,
                Thickness = snappedThickness,
                DevelopedArea = developedArea,
                Volume = length * width * snappedThickness,
                WorldVolume = volume,

                // 包围盒
                BoundingBox = item.BoundingBox != null
                    ? (object)item.BoundingBox.Clone()
                    : null,

                // 来源信息
                BlockName = item.BlockName ?? string.Empty,
                ComponentName = item.BlockName ?? string.Empty,
                CabinetNumber = string.Empty,

                // 变换特征
                TransformChar = item.TransformChar,

                // 材质 — 若板厚吸附成功且只匹配一种材质，则填入建议材质
                Material = snapResult.Snapped && !string.IsNullOrEmpty(snapResult.SuggestedMaterial)
                    ? snapResult.SuggestedMaterial
                    : string.Empty,

                // 分类阶段尚未确定的属性
                Code = string.Empty,
                PartType = string.Empty,
                DirectionPrefix = string.Empty,
                Density = 0.0,
                Weight = 0.0,
                IsFalseEdge = false,
                IsIrregular = false,
                IsNameLocked = false,
                ManualName = null,

                // 集合属性初始化
                Holes = new List<HoleInfo>(),
                Grooves = new List<GrooveInfo>(),
                SubPanels = new List<PanelInfo>(),
                EdgeBanding = null,
                ShelfPins = null,
                FalseEdge = null,
                Quantity = 1
            };

            return panel;
        }

        // ====================================================================
        // CreateHardwareInfo — 从分类明细创建五金件信息
        // ====================================================================

        /// <summary>
        /// 从 ExplodeResultItem 和分类明细创建 HardwareInfo 实例。
        /// </summary>
        private HardwareInfo CreateHardwareInfo(ExplodeResultItem item,
            ClassificationDetail<ExplodeResultItem> detail)
        {
            double dimX, dimY, dimZ, volume;
            ExtractDimensions(item, out dimX, out dimY, out dimZ, out volume);

            // 构建包围盒数组
            double[] bbox = null;
            double[] center = null;

            if (item.BoundingBox != null && item.BoundingBox.Length == 6)
            {
                bbox = (double[])item.BoundingBox.Clone();
                center = new double[]
                {
                    (bbox[0] + bbox[3]) / 2.0,
                    (bbox[1] + bbox[4]) / 2.0,
                    (bbox[2] + bbox[5]) / 2.0
                };
            }

            var hardware = new HardwareInfo
            {
                Id = item.ObjectId != Guid.Empty
                    ? item.ObjectId.ToString()
                    : $"hw_{detail.SourceIndex}",
                Name = !string.IsNullOrWhiteSpace(item.BlockName)
                    ? item.BlockName
                    : $"HW_{detail.SourceIndex}",
                NameEn = string.Empty,
                Specification = string.Empty,
                Quantity = 1,
                UnitPrice = 0m,
                Volume = volume,
                AssociatedPanelIds = new List<string>(),
                MatchedRule = string.Empty,
                BoundingBox = bbox,
                Center = center
            };

            return hardware;
        }

        // ====================================================================
        // PopulateBoundingBoxSourceDistribution — 填充包围盒来源分布
        // ====================================================================

        /// <summary>
        /// 统计输入项的包围盒来源分布，填充到 ClassificationSummary。
        /// </summary>
        private void PopulateBoundingBoxSourceDistribution(
            List<ExplodeResultItem> items, ClassificationSummary summary)
        {
            if (items == null) return;

            foreach (var item in items)
            {
                if (item == null) continue;
                var source = item.BBoxSource;
                if (summary.BoundingBoxSourceDistribution.ContainsKey(source))
                    summary.BoundingBoxSourceDistribution[source]++;
                else
                    summary.BoundingBoxSourceDistribution[source] = 1;
            }
        }

        // ====================================================================
        // PublishClassifiedEvent — 发布分类完成事件
        // ====================================================================

        /// <summary>
        /// 发布 ObjectsClassifiedEvent 到事件总线。
        /// </summary>
        private void PublishClassifiedEvent(ClassifierOutput result)
        {
            try
            {
                var evt = new ObjectsClassifiedEvent(
                    totalItems: result.Details.Count,
                    panelCount: result.PanelCount,
                    hardwareCount: result.HardwareCount,
                    greyZoneCount: result.GreyZoneCount,
                    greyResolvedAsPanel: result.GreyZoneAsPanelCount,
                    greyResolvedAsHardware: result.GreyZoneAsHardwareCount,
                    totalPanelVolume: result.TotalPanelVolume,
                    totalHardwareVolume: result.TotalHardwareVolume);

                EventBus.Instance.Publish(EventNames.ObjectsClassified, evt);
            }
            catch (Exception ex)
            {
                _logger.Warning(Tag, $"事件发布失败（不影响分类结果）: {ex.Message}");
            }
        }

        // ====================================================================
        // LogDiagnostics — 输出诊断日志
        // ====================================================================

        /// <summary>
        /// 输出分类汇总的诊断日志。
        /// </summary>
        private void LogDiagnostics(ClassifierOutput result, ClassificationSummary summary)
        {
            _logger.Info(Tag, "━━━ 分类汇总 ━━━");
            _logger.Info(Tag, $"  总项数: {result.Details.Count}");
            _logger.Info(Tag, $"  → 板件: {result.PanelCount} 块 (总体积 {result.TotalPanelVolume:N0} mm³)");
            _logger.Info(Tag, $"  → 五金: {result.HardwareCount} 件 (总体积 {result.TotalHardwareVolume:N0} mm³)");
            _logger.Info(Tag, $"  → 忽略: {result.IgnoredCount} 项");

            if (result.GreyZoneCount > 0)
            {
                _logger.Info(Tag,
                    $"  灰色地带: {result.GreyZoneCount} 项 " +
                    $"(→板件 {result.GreyZoneAsPanelCount}, →五金 {result.GreyZoneAsHardwareCount})");
            }

            _logger.Info(Tag,
                $"  体积范围: {summary.MinVolume:N0} ~ {summary.MaxVolume:N0} mm³");

            // 包围盒来源分布
            if (summary.BoundingBoxSourceDistribution.Count > 0)
            {
                var parts = summary.BoundingBoxSourceDistribution
                    .Select(kv => $"{kv.Key}={kv.Value}");
                _logger.Info(Tag, $"  包围盒来源: {string.Join(", ", parts)}");
            }

            // 零板件警告（SP-09 §11）
            if (result.PanelCount == 0 && result.Details.Count > 0)
            {
                _logger.Warning(Tag,
                    $"所有物品均被分类为五金件或忽略！" +
                    $" 最大体积仅 {summary.MaxVolume:N0} mm³，" +
                    $"远低于板件阈值 {_ruleEngine.Config.PanelVolumeThreshold:N0} mm³。");
                _logger.Warning(Tag,
                    "可能原因：1) 包围盒提取失败；2) 确实不含板件；" +
                    "3) 模型单位未正确转换到 mm。");
            }

            // 逐项原因日志（灰色地带和异常项）
            foreach (var detail in result.Details)
            {
                if (detail.Category == ClassificationCategory.Ignored ||
                    detail.Reason == ClassificationReason.GreyZoneLongEdge ||
                    detail.Reason == ClassificationReason.GreyZoneShortEdge)
                {
                    string itemName = detail.Item != null
                        ? (detail.Item.BlockName ?? $"item_{detail.SourceIndex}")
                        : $"null_item_{detail.SourceIndex}";

                    _logger.Info(Tag,
                        $"  [{detail.SourceIndex}] {itemName}: " +
                        $"{ClassificationRuleEngine.FormatReason(detail.Reason)}" +
                        $" (体积={detail.Volume:N0}mm³, 最长边={detail.MaxEdge:F1}mm)");
                }
            }
        }

        // ====================================================================
        // AnalyzePanelGeometry — 几何特征分析（仅对非标厚度板件）
        // ====================================================================

        /// <summary>
        /// 方案C: 几何特征分析 — 对非标厚度板件进行分析。
        /// 流程：几何识别 → 再次匹配厚度表 → 仍不匹配则标记异常
        /// </summary>
        public static void AnalyzePanelGeometry(PanelInfo panel, List<StandardThickness> standardThicknesses)
        {
            if (panel == null) return;

            // 第一步：检查厚度是否符合标准
            double tolerance = 0.5; // 容差 ±0.5mm
            bool isStandard = false;
            StandardThickness matchedStandard = null;

            foreach (var std in standardThicknesses)
            {
                if (Math.Abs(panel.Thickness - std.Thickness) <= tolerance)
                {
                    string material = panel.Material ?? "";
                    bool materialMatch = false;

                    if ((std.Materials & MaterialType.MDF) != 0 && material.Contains("MDF"))
                        materialMatch = true;
                    if ((std.Materials & MaterialType.ParticleBoard) != 0 &&
                        (material.Contains("PB") || material.Contains("刨花")))
                        materialMatch = true;
                    if ((std.Materials & MaterialType.Plywood) != 0 &&
                        (material.Contains("多层") || material.Contains("PLY")))
                        materialMatch = true;

                    if (materialMatch || string.IsNullOrEmpty(material))
                    {
                        isStandard = true;
                        matchedStandard = std;
                        break;
                    }
                }
            }

            panel.IsStandardThickness = isStandard;

            // 如果符合标准厚度
            if (isStandard)
            {
                if (matchedStandard.IsFalseEdge)
                {
                    panel.Type = PanelType.FalseEdge;
                    panel.IsFalseEdge = true;
                }
                else
                {
                    panel.Type = PanelType.Flat;
                }
                return;
            }

            // 第二步：非标厚度 → 几何特征识别
            bool isArcPanel = IsArcPanel(panel);

            if (isArcPanel)
            {
                // 是折弯板 → 计算展开尺寸
                var (developedLength, developedWidth) = CalculateArcPanelDimensions(panel);
                panel.DevelopedArea = developedLength * developedWidth;
                panel.Length = developedLength;
                panel.Width = developedWidth;
                // 重新计算体积和重量
                panel.Volume = panel.Length * panel.Width * panel.Thickness;
                panel.Weight = panel.Volume / 1000000000.0 * 700; // 密度 700kg/m³

                // 再次匹配厚度表（使用展开后的厚度）
                bool matchedAfterDevelop = false;
                foreach (var std in standardThicknesses)
                {
                    if (Math.Abs(panel.Thickness - std.Thickness) <= tolerance)
                    {
                        matchedAfterDevelop = true;
                        panel.Type = PanelType.Arc;
                        panel.Name = $"折弯板-{panel.Length:F0}x{panel.Width:F0}-{panel.Thickness:F1}";
                        break;
                    }
                }

                // 展开后仍不匹配
                if (!matchedAfterDevelop)
                {
                    panel.Type = PanelType.Unknown;
                    panel.Name = $"异常板-{panel.Length:F0}x{panel.Width:F0}-{panel.Thickness:F1}";
                }
            }
            else
            {
                // 不是折弯板 → 标记异常
                panel.Type = PanelType.Unknown;
                panel.Name = $"异常板-{panel.Length:F0}x{panel.Width:F0}-{panel.Thickness:F1}";
            }
        }

        /// <summary>
        /// 检查是否为折弯板（有曲面/圆弧特征）。
        /// </summary>
        private static bool IsArcPanel(PanelInfo panel)
        {
            if (panel.SourceBrep == null) return false;

            // 检查是否有非平面的面
            foreach (var face in panel.SourceBrep.Faces)
            {
                try
                {
                    var surface = face.UnderlyingSurface();
                    if (surface == null) continue;

                    // 检查 NURBS 曲面是否有曲率
                    var nurbs = surface.ToNurbsSurface();
                    if (nurbs != null)
                    {
                        // 检查是否有多个控制点或阶数大于1（表示有曲率）
                        if (nurbs.Points.CountU > 2 || nurbs.Points.CountV > 2 ||
                            nurbs.OrderU > 1 || nurbs.OrderV > 1)
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // 转换失败，继续检查下一个面
                }
            }

            return false;
        }

        /// <summary>
        /// 计算折弯板的展开尺寸。
        /// 对于折弯板，长度=展开弧长，宽度=板材宽度，厚度=板材厚度（最小维度）
        /// </summary>
        public static (double developedLength, double developedWidth) CalculateArcPanelDimensions(PanelInfo panel)
        {
            if (panel.SourceBrep == null) return (panel.Length, panel.Width);

            double developedLength = 0;
            double developedWidth = 0;

            // 遍历所有面，计算曲面长度
            foreach (var face in panel.SourceBrep.Faces)
            {
                try
                {
                    // 获取面的 UV 参数范围
                    var domainU = face.Domain(0);
                    var domainV = face.Domain(1);

                    // 计算面的实际长度（沿 U 方向）
                    var pt1 = face.PointAt(domainU.Min, (domainV.Min + domainV.Max) / 2);
                    var pt2 = face.PointAt(domainU.Max, (domainV.Min + domainV.Max) / 2);
                    double faceLength = pt1.DistanceTo(pt2);

                    // 计算面的实际宽度（沿 V 方向）
                    var pt3 = face.PointAt((domainU.Min + domainU.Max) / 2, domainV.Min);
                    var pt4 = face.PointAt((domainU.Min + domainU.Max) / 2, domainV.Max);
                    double faceWidth = pt3.DistanceTo(pt4);

                    developedLength = Math.Max(developedLength, faceLength);
                    developedWidth = Math.Max(developedWidth, faceWidth);
                }
                catch
                {
                    // 计算失败，使用默认值
                }
            }

            // 如果计算结果无效，使用原始尺寸
            if (developedLength <= 0) developedLength = panel.Length;
            if (developedWidth <= 0) developedWidth = panel.Width;

            // 对于折弯板，厚度应该是最小维度（板材厚度）
            double minDim = Math.Min(panel.Length, Math.Min(panel.Width, panel.Thickness));
            if (minDim < panel.Thickness && minDim > 0)
            {
                panel.Thickness = minDim;
            }

            return (developedLength, developedWidth);
        }
    }

    // ========================================================================
    // NullDiagnosticsLogger — 空日志实现（静默模式）
    // ========================================================================

    /// <summary>
    /// 空诊断日志实现 — 所有方法均为空操作。
    /// 用于在不提供日志记录器时的默认回退。
    /// </summary>
    internal class NullDiagnosticsLogger : IDiagnosticsLogger
    {
        public void Info(string tag, string message) { }
        public void Warning(string tag, string message) { }
        public void Error(string tag, string message) { }
        public void LogClassificationSummary(ClassificationSummary summary) { }
        public void LogGeometryDiagnostics(ExplodeResultItem item) { }
    }
}
