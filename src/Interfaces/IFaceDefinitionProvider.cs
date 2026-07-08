using System.Collections.Generic;
using Rhino.Geometry;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 正面定义提供者接口 — 通过用户点击的两个点定义产品正面方向，
    /// 支持全局定义和逐块覆盖定义两种模式。
    /// <para>
    /// P1 = 顶面参考点，P2 = 底面参考点，方向向量 = P1 - P2（从底指向顶）。
    /// </para>
    /// </summary>
    public interface IFaceDefinitionProvider
    {
        /// <summary>
        /// 定义全局正面方向。所有板件默认使用此方向。
        /// </summary>
        /// <param name="panels">所有板件列表。</param>
        /// <param name="topPoint">第 1 点（顶面参考点，世界坐标）。</param>
        /// <param name="bottomPoint">第 2 点（底面参考点，世界坐标）。</param>
        /// <returns>正面定义结果。</returns>
        FaceDefinition DefineGlobal(
            List<PanelInfo> panels,
            Point3d topPoint,
            Point3d bottomPoint);

        /// <summary>
        /// 为指定板件单独覆盖正面定义。
        /// </summary>
        /// <param name="faceDef">当前正面定义（将被修改）。</param>
        /// <param name="panelId">目标板件 ID。</param>
        /// <param name="topPoint">该板件的顶面参考点。</param>
        /// <param name="bottomPoint">该板件的底面参考点。</param>
        void OverridePanelFace(
            FaceDefinition faceDef,
            string panelId,
            Point3d topPoint,
            Point3d bottomPoint);

        /// <summary>
        /// 根据正面定义，计算每个板件的正面法线。
        /// </summary>
        /// <param name="panels">板件列表（将更新每个板件的 <see cref="PanelInfo.FaceNormal"/>）。</param>
        /// <param name="faceDef">正面定义（全局 + 逐块覆盖）。</param>
        void ApplyFaceNormals(List<PanelInfo> panels, FaceDefinition faceDef);
    }
}
