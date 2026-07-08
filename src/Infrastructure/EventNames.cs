// ============================================================================
// EventNames.cs
// 事件名称常量 — 集中管理所有事件总线的事件名称
//
// 版本: v7.0
// ============================================================================

namespace RhinoBOMPlugin.Infrastructure
{
    /// <summary>
    /// 事件名称常量 — 集中管理所有通过 EventBus 发布/订阅的事件名称。
    /// </summary>
    public static class EventNames
    {
        /// <summary>分类完成事件</summary>
        public const string ObjectsClassified = "ObjectsClassified";

        /// <summary>块爆炸完成事件</summary>
        public const string BlockExploded = "BlockExploded";

        /// <summary>单位转换完成事件</summary>
        public const string UnitConverted = "UnitConverted";

        /// <summary>BOM 生成完成事件</summary>
        public const string BOMGenerated = "BOMGenerated";

        /// <summary>BOM 校验完成事件</summary>
        public const string BOMValidated = "BOMValidated";

        /// <summary>管线完成事件</summary>
        public const string PipelineCompleted = "PipelineCompleted";
    }

    /// <summary>
    /// 分类完成事件数据
    /// </summary>
    public class ObjectsClassifiedEvent
    {
        /// <summary>总项目数</summary>
        public int TotalItems { get; }

        /// <summary>板件数量</summary>
        public int PanelCount { get; }

        /// <summary>五金件数量</summary>
        public int HardwareCount { get; }

        /// <summary>灰色地带项目数</summary>
        public int GreyZoneCount { get; }

        /// <summary>灰色地带中判定为板件的数量</summary>
        public int GreyResolvedAsPanel { get; }

        /// <summary>灰色地带中判定为五金件的数量</summary>
        public int GreyResolvedAsHardware { get; }

        /// <summary>板件总体积 (mm³)</summary>
        public double TotalPanelVolume { get; }

        /// <summary>五金件总体积 (mm³)</summary>
        public double TotalHardwareVolume { get; }

        public ObjectsClassifiedEvent(
            int totalItems, int panelCount, int hardwareCount,
            int greyZoneCount, int greyResolvedAsPanel, int greyResolvedAsHardware,
            double totalPanelVolume, double totalHardwareVolume)
        {
            TotalItems = totalItems;
            PanelCount = panelCount;
            HardwareCount = hardwareCount;
            GreyZoneCount = greyZoneCount;
            GreyResolvedAsPanel = greyResolvedAsPanel;
            GreyResolvedAsHardware = greyResolvedAsHardware;
            TotalPanelVolume = totalPanelVolume;
            TotalHardwareVolume = totalHardwareVolume;
        }
    }
}
