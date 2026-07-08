// ============================================================================
// PanelInfo.cs
// 板件信息 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-04/SP-05/SP-06 实际使用字段
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Generic;
using Rhino.Geometry;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 板件类型 — 用于标识板件的几何特征。
    /// </summary>
    public enum PanelType
    {
        /// <summary>标准平板</summary>
        Flat,
        /// <summary>折弯板（弧形/曲面）</summary>
        Arc,
        /// <summary>假边板（双层叠加）</summary>
        FalseEdge,
        /// <summary>异常板（无法识别，需用户确认）</summary>
        Unknown
    }

    /// <summary>
    /// 板件信息 — 包含几何尺寸、材质、封边、孔位、槽位等完整数据。
    /// </summary>
    public class PanelInfo
    {
        // ── 标识 ──

        /// <summary>板件唯一 ID</summary>
        public string Id { get; set; }

        /// <summary>工艺编码</summary>
        public string Code { get; set; }

        /// <summary>板件名称</summary>
        public string Name { get; set; }

        /// <summary>部件类型（侧板/层板/背板/踢脚板 等）</summary>
        public string PartType { get; set; }

        /// <summary>方向前缀（左/右/前/后 等，用于命名）</summary>
        public string DirectionPrefix { get; set; }

        // ── 几何尺寸 (mm) ──

        /// <summary>长度 (mm)</summary>
        public double Length { get; set; }

        /// <summary>宽度 (mm)</summary>
        public double Width { get; set; }

        /// <summary>厚度 (mm)</summary>
        public double Thickness { get; set; }

        /// <summary>板件类型（平板/折弯板/假边板/异常）</summary>
        public PanelType Type { get; set; } = PanelType.Flat;

        /// <summary>厚度是否符合标准厚度表</summary>
        public bool IsStandardThickness { get; set; } = true;

        /// <summary>展开面积 (mm²) = Length × Width</summary>
        public double DevelopedArea { get; set; }

        /// <summary>实际体积 (mm³) = Length × Width × Thickness</summary>
        public double Volume { get; set; }

        /// <summary>世界坐标包围盒体积 (mm³) — 原始提取值</summary>
        public double WorldVolume { get; set; }

        /// <summary>包围盒 (object 类型，可能是 double[] 或 BoundingBox)</summary>
        public object BoundingBox { get; set; }

        // ── 材质与物理属性 ──

        /// <summary>材质名称</summary>
        public string Material { get; set; }

        /// <summary>密度 (kg/m³)</summary>
        public double Density { get; set; }

        /// <summary>重量 (kg)</summary>
        public double Weight { get; set; }

        // ── 封边 ──

        /// <summary>封边信息</summary>
        public EdgeBandingInfo EdgeBanding { get; set; }

        // ── 孔位与槽位 ──

        /// <summary>孔位列表</summary>
        public List<HoleInfo> Holes { get; set; } = new List<HoleInfo>();

        /// <summary>槽位列表</summary>
        public List<GrooveInfo> Grooves { get; set; } = new List<GrooveInfo>();

        /// <summary>排孔信息</summary>
        public ShelfPinInfo ShelfPins { get; set; }

        // ── 假边 ──

        /// <summary>是否为假边板件</summary>
        public bool IsFalseEdge { get; set; }

        /// <summary>假边详细信息</summary>
        public FalseEdgeInfo FalseEdge { get; set; }

        /// <summary>是否为异形板件</summary>
        public bool IsIrregular { get; set; }

        // ── 子板件（嵌套结构）──

        /// <summary>子板件列表</summary>
        public List<PanelInfo> SubPanels { get; set; } = new List<PanelInfo>();

        // ── 来源信息 ──

        /// <summary>所属块名称</summary>
        public string BlockName { get; set; }

        /// <summary>组件名称</summary>
        public string ComponentName { get; set; }

        /// <summary>柜体编号</summary>
        public string CabinetNumber { get; set; }

        // ── 正面法线 ──

        /// <summary>正面法线方向（指向产品正面/外观面的向量）</summary>
        public Vector3d FaceNormal { get; set; }

        /// <summary>正面定义来源</summary>
        public FaceDefinitionSource FaceSource { get; set; } = FaceDefinitionSource.Global;

        // ── 变换特征 ──

        /// <summary>变换特征（v7.0）</summary>
        public TransformCharacter TransformChar { get; set; }

        // ── 名称锁定 ──

        /// <summary>是否锁定名称（用户手动修改后锁定）</summary>
        public bool IsNameLocked { get; set; }

        /// <summary>用户手动指定的名称（优先级高于自动生成）</summary>
        public string ManualName { get; set; }

        // ── 数量 ──

        /// <summary>数量</summary>
        public int Quantity { get; set; } = 1;

        // ── 几何引用（用于封边检测等高级分析）──

        /// <summary>原始Brep几何体引用（用于封边检测等）</summary>
        public Brep SourceBrep { get; set; }

        /// <summary>图层名称</summary>
        public string LayerName { get; set; }

        /// <summary>材质名称</summary>
        public string MaterialName { get; set; }

        /// <summary>对象名称</summary>
        public string ObjectName { get; set; }
    }

    /// <summary>
    /// 孔位信息
    /// </summary>
    public class HoleInfo
    {
        /// <summary>孔中心 X 坐标 (mm)</summary>
        public double CenterX { get; set; }

        /// <summary>孔中心 Y 坐标 (mm)</summary>
        public double CenterY { get; set; }

        /// <summary>孔中心 Z 坐标 (mm)</summary>
        public double CenterZ { get; set; }

        /// <summary>孔直径 (mm)</summary>
        public double Diameter { get; set; }

        /// <summary>孔深度 (mm)</summary>
        public double Depth { get; set; }

        /// <summary>孔所在面</summary>
        public FaceSide Face { get; set; }

        /// <summary>孔类型描述（如 "三合一"、"木榫孔"）</summary>
        public string Type { get; set; }
    }

    /// <summary>
    /// 槽位信息
    /// </summary>
    public class GrooveInfo
    {
        /// <summary>槽位起始点</summary>
        public double StartX { get; set; }

        /// <summary>槽位结束点</summary>
        public double EndX { get; set; }

        /// <summary>槽宽 (mm)</summary>
        public double Width { get; set; }

        /// <summary>槽深 (mm)</summary>
        public double Depth { get; set; }

        /// <summary>槽所在面</summary>
        public FaceSide Face { get; set; }

        /// <summary>槽类型描述（如 "背板槽"、"层板插槽"）</summary>
        public string Type { get; set; }
    }

    /// <summary>
    /// 排孔信息（System 32 层板托排孔）
    /// </summary>
    public class ShelfPinInfo
    {
        /// <summary>是否为 System 32 排孔</summary>
        public bool IsSystemPin { get; set; }

        /// <summary>排孔数量</summary>
        public int PinCount { get; set; }

        /// <summary>孔间距 (mm)</summary>
        public double PinSpacing { get; set; }

        /// <summary>起始偏移 (mm)</summary>
        public double StartOffset { get; set; }
    }

    /// <summary>
    /// 假边详细信息
    /// </summary>
    public class FalseEdgeInfo
    {
        /// <summary>第一块板厚度 (mm)</summary>
        public double FirstThickness { get; set; }

        /// <summary>第二块板厚度 (mm)</summary>
        public double SecondThickness { get; set; }

        /// <summary>总厚度 (mm)</summary>
        public double TotalThickness { get; set; }

        /// <summary>描述（如 "12+18=30"）</summary>
        public string Description { get; set; }
    }
}
