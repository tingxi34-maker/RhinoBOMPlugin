using System;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 分类规则引擎 — 封装体积+边长规则的纯逻辑判定，无 Rhino 依赖。
    /// <para>
    /// 职责：
    /// <list type="bullet">
    ///   <item>根据体积阈值将几何体判定为板件或五金件</item>
    ///   <item>对灰色地带（50k ~ 500k mm³）应用最长边规则</item>
    ///   <item>检测退化几何体</item>
    ///   <item>返回分类原因（Reason）供日志与测试使用</item>
    /// </list>
    /// </para>
    /// <para>
    /// 此类为纯计算类，不持有状态，可安全地多线程并发调用。
    /// 所有阈值由 <see cref="ClassificationRuleConfig"/> 统一管理。
    /// </para>
    /// </summary>
    public class ClassificationRuleEngine
    {
        // ====================================================================
        // 静态常量 — 五金件关键词（供 ObjectClassifier 共享引用）
        // ====================================================================

        /// <summary>常见五金件关键词列表（中文 + 英文），供分类器共享使用。</summary>
        public static readonly string[] HardwareKeywords =
        {
            "三合一", "connector", "cam", "偏心轮",
            "木榫", "dowel", "榫",
            "铰链", "hinge", "合页",
            "滑轨", "slide", "rail",
            "拉手", "handle", "knob",
            "螺丝", "screw", "bolt",
            "螺母", "nut",
            "层板托", "shelf", "support",
            "磁吸", "magnet",
            "缓冲", "buffer", "damper",
            "气撑", "gas", "strut",
            "连接杆", "连杆",
            " overseer", "过山丝"
        };

        /// <summary>金属类材质关键词列表。</summary>
        public static readonly string[] MetalKeywords =
        {
            "钢", "steel", "铁", "iron", "铝", "aluminum",
            "金属", "metal", "铜", "copper", "锌", "zinc"
        };

        // ====================================================================
        // 字段
        // ====================================================================

        private readonly ClassificationRuleConfig _config;

        // ====================================================================
        // 构造
        // ====================================================================

        /// <summary>
        /// 使用默认配置（从 Constants 硬编码值）创建规则引擎实例。
        /// </summary>
        public ClassificationRuleEngine()
            : this(ClassificationRuleConfig.FromConstants())
        {
        }

        /// <summary>
        /// 使用指定配置创建规则引擎实例。
        /// </summary>
        /// <param name="config">分类规则配置；为 null 时使用默认常量值。</param>
        /// <exception cref="InvalidOperationException">配置校验不通过时抛出。</exception>
        public ClassificationRuleEngine(ClassificationRuleConfig config)
        {
            _config = config ?? ClassificationRuleConfig.FromConstants();
            _config.Validate();
        }

        // ====================================================================
        // 属性 — 暴露当前配置（便于日志输出）
        // ====================================================================

        /// <summary>当前使用的分类规则配置。</summary>
        public ClassificationRuleConfig Config => _config;

        // ====================================================================
        // ClassifyByVolume — 体积阈值判定（第一步）
        // ====================================================================

        /// <summary>
        /// 根据体积进行第一步分类判定。
        /// <para>
        /// 判定规则：
        /// <list type="bullet">
        ///   <item>volume &gt; PanelVolumeThreshold → <see cref="ClassificationCategory.Panel"/>
        ///         + <see cref="ClassificationReason.VolumeAbovePanelThreshold"/></item>
        ///   <item>volume &lt; HardwareVolumeThreshold → <see cref="ClassificationCategory.Hardware"/>
        ///         + <see cref="ClassificationReason.VolumeBelowHardwareThreshold"/></item>
        ///   <item>否则为不确定（返回 null），需要进入第二步灰色地带判定</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="volumeMm3">包围盒体积 (mm³)。</param>
        /// <returns>
        /// 若能确定分类则返回对应的 (Category, Reason) 元组；
        /// 若处于灰色地带则返回 null，需继续调用 <see cref="ResolveGreyZone"/>。
        /// </returns>
        public (ClassificationCategory category, ClassificationReason reason)? ClassifyByVolume(double volumeMm3)
        {
            if (volumeMm3 > _config.PanelVolumeThreshold)
            {
                return (ClassificationCategory.Panel,
                        ClassificationReason.VolumeAbovePanelThreshold);
            }

            if (volumeMm3 < _config.HardwareVolumeThreshold)
            {
                return (ClassificationCategory.Hardware,
                        ClassificationReason.VolumeBelowHardwareThreshold);
            }

            // 处于灰色地带，需要边长规则进一步判定
            return null;
        }

        // ====================================================================
        // ResolveGreyZone — 灰色地带边长判定（第二步）
        // ====================================================================

        /// <summary>
        /// 对灰色地带内的几何体应用最长边规则。
        /// <para>
        /// 判定规则：
        /// <list type="bullet">
        ///   <item>maxEdgeMm ≥ GreyZoneEdgeThreshold → <see cref="ClassificationCategory.Panel"/>
        ///         + <see cref="ClassificationReason.GreyZoneLongEdge"/></item>
        ///   <item>maxEdgeMm &lt; GreyZoneEdgeThreshold → <see cref="ClassificationCategory.Hardware"/>
        ///         + <see cref="ClassificationReason.GreyZoneShortEdge"/></item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="maxEdgeMm">包围盒最长边 (mm)。</param>
        /// <returns>分类结果元组 (Category, Reason)。</returns>
        public (ClassificationCategory category, ClassificationReason reason) ResolveGreyZone(
            double maxEdgeMm)
        {
            if (maxEdgeMm >= _config.GreyZoneEdgeThreshold)
            {
                return (ClassificationCategory.Panel,
                        ClassificationReason.GreyZoneLongEdge);
            }
            else
            {
                return (ClassificationCategory.Hardware,
                        ClassificationReason.GreyZoneShortEdge);
            }
        }

        // ====================================================================
        // Classify — 一步完成完整分类（体积 + 灰色地带）
        // ====================================================================

        /// <summary>
        /// 根据体积和最长边，一步完成完整分类判定。
        /// 内部先调用 <see cref="ClassifyByVolume"/>，若为灰色地带则自动调用
        /// <see cref="ResolveGreyZone"/>。
        /// </summary>
        /// <param name="volumeMm3">包围盒体积 (mm³)。</param>
        /// <param name="maxEdgeMm">包围盒最长边 (mm)。</param>
        /// <returns>分类结果元组 (Category, Reason)。</returns>
        public (ClassificationCategory category, ClassificationReason reason) Classify(
            double volumeMm3, double maxEdgeMm)
        {
            var direct = ClassifyByVolume(volumeMm3);
            if (direct.HasValue)
                return direct.Value;

            return ResolveGreyZone(maxEdgeMm);
        }

        /// <summary>
        /// 根据元信息（图层名、块名、材质名）增强分类。
        /// <para>
        /// 规则优先级（从高到低）：
        /// <list type="number">
        ///   <item>图层名包含 "五金"/"hardware"/"配件" → 五金件</item>
        ///   <item>块名匹配已知五金件库 → 五金件</item>
        ///   <item>材质名为金属类 → 五金件</item>
        ///   <item>否则返回 null，使用默认体积/尺寸规则</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="volumeMm3">体积 (mm³)。</param>
        /// <param name="maxEdgeMm">最长边 (mm)。</param>
        /// <param name="layerName">图层名（可为 null）。</param>
        /// <param name="blockName">块名（可为 null）。</param>
        /// <param name="materialName">材质名（可为 null）。</param>
        /// <param name="objectName">对象名（可为 null）。</param>
        /// <returns>分类结果，若元信息无法判定则返回 null。</returns>
        public (ClassificationCategory category, ClassificationReason reason)? ClassifyWithMetadata(
            double volumeMm3, double maxEdgeMm,
            string layerName, string blockName, string materialName, string objectName)
        {
            // 规则1: 图层名匹配
            if (!string.IsNullOrEmpty(layerName))
            {
                var layerLower = layerName.ToLowerInvariant();
                if (layerLower.Contains("五金") || layerLower.Contains("hardware") ||
                    layerLower.Contains("配件") || layerLower.Contains("fitting") ||
                    layerLower.Contains("connector") || layerLower.Contains("连接件"))
                {
                    return (ClassificationCategory.Hardware,
                            ClassificationReason.MetadataLayerMatch);
                }
            }

            // 规则2: 块名匹配已知五金件库
            if (!string.IsNullOrEmpty(blockName))
            {
                var blockLower = blockName.ToLowerInvariant();
                foreach (var keyword in HardwareKeywords)
                {
                    if (blockLower.Contains(keyword.ToLowerInvariant()))
                    {
                        return (ClassificationCategory.Hardware,
                                ClassificationReason.MetadataBlockMatch);
                    }
                }
            }

            // 规则3: 材质名为金属类
            if (!string.IsNullOrEmpty(materialName))
            {
                var materialLower = materialName.ToLowerInvariant();
                foreach (var keyword in MetalKeywords)
                {
                    if (materialLower.Contains(keyword))
                    {
                        return (ClassificationCategory.Hardware,
                                ClassificationReason.MetadataMaterialMatch);
                    }
                }
            }

            // 规则4: 对象名匹配
            if (!string.IsNullOrEmpty(objectName))
            {
                var objectLower = objectName.ToLowerInvariant();
                if (objectLower.Contains("五金") || objectLower.Contains("hardware") ||
                    objectLower.Contains("配件"))
                {
                    return (ClassificationCategory.Hardware,
                            ClassificationReason.MetadataObjectNameMatch);
                }
            }

            // 元信息无法判定，返回 null，使用默认规则
            return null;
        }

        // ====================================================================
        // IsDegenerate — 退化检测
        // ====================================================================

        /// <summary>
        /// 检测几何体是否为退化（零维/极小）。
        /// 当体积小于 epsilon 或任意维度小于 epsilon 时视为退化。
        /// </summary>
        /// <param name="volumeMm3">包围盒体积 (mm³)。</param>
        /// <param name="dimX">X 方向跨度 (mm)。</param>
        /// <param name="dimY">Y 方向跨度 (mm)。</param>
        /// <param name="dimZ">Z 方向跨度 (mm)。</param>
        /// <returns>true 表示退化，应跳过分类。</returns>
        public bool IsDegenerate(double volumeMm3, double dimX, double dimY, double dimZ)
        {
            double eps = _config.DegenerateEpsilon;
            return volumeMm3 < eps || dimX < eps || dimY < eps || dimZ < eps;
        }

        // ====================================================================
        // IsInGreyZone — 判断体积是否处于灰色地带
        // ====================================================================

        /// <summary>
        /// 判断给定体积是否处于灰色地带（HardwareThreshold ~ PanelThreshold）。
        /// </summary>
        /// <param name="volumeMm3">体积 (mm³)。</param>
        /// <returns>true 表示处于灰色地带。</returns>
        public bool IsInGreyZone(double volumeMm3)
        {
            return volumeMm3 >= _config.HardwareVolumeThreshold
                && volumeMm3 <= _config.PanelVolumeThreshold;
        }

        // ====================================================================
        // FormatRuleDescription — 规则描述格式化
        // ====================================================================

        /// <summary>
        /// 格式化当前规则配置为可读描述字符串（用于日志输出）。
        /// </summary>
        /// <returns>规则描述字符串。</returns>
        public string FormatRuleDescription()
        {
            return $"分类规则: " +
                   $"板件>{_config.PanelVolumeThreshold:N0}mm³, " +
                   $"五金<{_config.HardwareVolumeThreshold:N0}mm³, " +
                   $"灰色地带边长≥{_config.GreyZoneEdgeThreshold:F0}mm→板件";
        }

        /// <summary>
        /// 格式化分类原因的可读描述。
        /// </summary>
        /// <param name="reason">分类原因枚举值。</param>
        /// <returns>中文描述字符串。</returns>
        public static string FormatReason(ClassificationReason reason)
        {
            switch (reason)
            {
                case ClassificationReason.VolumeAbovePanelThreshold:
                    return "体积超过板件阈值";
                case ClassificationReason.VolumeBelowHardwareThreshold:
                    return "体积低于五金阈值";
                case ClassificationReason.GreyZoneLongEdge:
                    return "灰色地带→最长边≥阈值→板件";
                case ClassificationReason.GreyZoneShortEdge:
                    return "灰色地带→最长边<阈值→五金";
                case ClassificationReason.DegenerateGeometry:
                    return "退化几何体→忽略";
                case ClassificationReason.NullItem:
                    return "空输入项→忽略";
                case ClassificationReason.BBoxExtractionFailed:
                    return "包围盒提取失败→忽略";
                case ClassificationReason.PlanarGeometry:
                    return "平面几何体→强制五金";
                default:
                    return reason.ToString();
            }
        }
    }
}
