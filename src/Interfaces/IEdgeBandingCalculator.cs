// ============================================================================
// IEdgeBandingCalculator.cs
// 封边计算器接口
// ============================================================================

using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 封边计算器接口。
    /// <para>
    /// 从板件几何体识别哪些边需要封边，计算封边长度和位置。
    /// </para>
    /// </summary>
    public interface IEdgeBandingCalculator
    {
        /// <summary>
        /// 计算板件的封边信息。
        /// </summary>
        /// <param name="panel">板件信息（包含SourceBrep）。</param>
        /// <param name="faceNormal">板件正面法线方向。</param>
        /// <returns>封边信息，如果无法计算则返回null。</returns>
        EdgeBandingInfo Calculate(PanelInfo panel, Rhino.Geometry.Vector3d? faceNormal);
    }
}
