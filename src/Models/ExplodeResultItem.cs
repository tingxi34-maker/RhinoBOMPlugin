// ============================================================================
// ExplodeResultItem.cs
// 块爆炸后每个几何体项的结果数据 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-02 实际使用字段
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Generic;
using Rhino.Geometry;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 块爆炸后每个几何体项的结果数据。
    /// 包含几何体元数据、世界坐标包围盒、变换特征等信息。
    /// </summary>
    public class ExplodeResultItem
    {
        // ── SP-01 设计字段 ──

        /// <summary>几何体类型名称 (如 "Brep", "Extrusion")</summary>
        public string GeometryType { get; set; }

        /// <summary>本地坐标系包围盒（块定义坐标系内）</summary>
        /// <remarks>⚠ 当前未被 GeometryExtractor 赋值，仅为 API 兼容保留。</remarks>
        [Obsolete("未被赋值，请使用 BoundingBox (double[]) 代替。")]
        public BoundingBox LocalBoundingBox { get; set; }

        /// <summary>世界坐标系包围盒（经实例变换后）</summary>
        /// <remarks>⚠ 当前未被 GeometryExtractor 赋值，仅为 API 兼容保留。</remarks>
        [Obsolete("未被赋值，请使用 BoundingBox (double[]) 代替。")]
        public BoundingBox WorldBoundingBox { get; set; }

        /// <summary>包围盒计算来源</summary>
        /// <remarks>⚠ 当前未被 GeometryExtractor 赋值，请使用 BBoxSource 代替。</remarks>
        [Obsolete("未被赋值，请使用 BBoxSource 代替。")]
        public BoundingBoxSource Source { get; set; }

        /// <summary>世界坐标系下的尺寸 (mm): Length (X方向跨度)</summary>
        public double WorldLength { get; set; }

        /// <summary>世界坐标系下的尺寸 (mm): Width (Y方向跨度)</summary>
        public double WorldWidth { get; set; }

        /// <summary>世界坐标系下的尺寸 (mm): Height (Z方向跨度)</summary>
        public double WorldHeight { get; set; }

        /// <summary>世界坐标系下的体积 (mm³)</summary>
        public double WorldVolume { get; set; }

        /// <summary>所属块定义名称</summary>
        public string BlockName { get; set; }

        /// <summary>嵌套深度（0 = 顶层块的直接子几何体）</summary>
        public int NestingDepth { get; set; }

        /// <summary>实例变换矩阵</summary>
        public Transform InstanceTransform { get; set; }

        /// <summary>是否为平面几何体（零厚度）</summary>
        public bool IsPlanar { get; set; }

        /// <summary>是否为点/零维几何体</summary>
        public bool IsDegenerate { get; set; }

        /// <summary>变换特征</summary>
        public TransformCharacter TransformChar { get; set; }

        /// <summary>提取来源模式</summary>
        public ExtractionMode ExtractionMode { get; set; }

        /// <summary>来源 Rhino 对象的哈希值（用于混合选择去重）</summary>
        public int SourceObjectId { get; set; }

        // ── SP-02 实际使用扩展字段 ──

        /// <summary>Rhino 对象的唯一标识符</summary>
        public Guid ObjectId { get; set; } = Guid.Empty;

        /// <summary>
        /// 几何体序列化 JSON 字符串。
        /// 用于调试和未来高级分析，生产环境可为空。
        /// </summary>
        public string Geometry { get; set; }

        /// <summary>
        /// 变换矩阵的行优先 double[16] 数组表示。
        /// 用于序列化存储和回传。
        /// </summary>
        public double[] Transform { get; set; }

        /// <summary>缩放类型（v6.0 兼容）</summary>
        public ScaleType ScaleType { get; set; }

        /// <summary>三轴缩放因子 { sX, sY, sZ }</summary>
        public double[] ScaleFactors { get; set; }

        /// <summary>
        /// 世界坐标包围盒 double[6]: [MinX, MinY, MinZ, MaxX, MaxY, MaxZ]。
        /// 与 WorldBoundingBox 互补，用于序列化场景。
        /// </summary>
        public double[] BoundingBox { get; set; }

        /// <summary>包围盒来源标识（v7 语义化字段）</summary>
        public BoundingBoxSource BBoxSource { get; set; }

        // ── v7.1 OBB 和元信息字段 ──

        /// <summary>定向包围盒（OBB）计算结果</summary>
        public OBBResult OrientedBoundingBox { get; set; }

        /// <summary>原始Brep几何体引用（用于封边检测）</summary>
        public Brep SourceBrep { get; set; }

        /// <summary>图层名称</summary>
        public string LayerName { get; set; }

        /// <summary>材质名称</summary>
        public string MaterialName { get; set; }

        /// <summary>对象名称</summary>
        public string ObjectName { get; set; }
    }

    /// <summary>
    /// 缩放类型枚举 — v6.0 兼容，SP-02 中使用。
    /// </summary>
    public enum ScaleType
    {
        /// <summary>等比缩放或无缩放</summary>
        Uniform = 0,

        /// <summary>非等比缩放</summary>
        NonUniform = 1,

        /// <summary>镜像变换</summary>
        Mirrored = 2
    }
}
