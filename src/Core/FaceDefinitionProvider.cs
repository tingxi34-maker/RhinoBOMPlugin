// ============================================================================
// FaceDefinitionProvider.cs
// 正面定义提供者 — 实现 IFaceDefinitionProvider 接口
//
// 通过用户点击的两个点确定产品正面方向，
// 支持全局定义和逐块覆盖定义两种模式。
//
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Rhino.Geometry;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 正面定义提供者 — 实现 <see cref="IFaceDefinitionProvider"/>。
    /// <para>
    /// P1 = 顶面参考点，P2 = 底面参考点，方向向量 = P1 - P2（从底指向顶）。
    /// </para>
    /// </summary>
    public class FaceDefinitionProvider : IFaceDefinitionProvider
    {
        private const string Tag = "FaceDefinition";

        /// <summary>
        /// 定义全局正面方向。
        /// </summary>
        public FaceDefinition DefineGlobal(
            List<PanelInfo> panels,
            Point3d topPoint,
            Point3d bottomPoint)
        {
            if (panels == null)
                throw new ArgumentNullException(nameof(panels));

            var direction = topPoint - bottomPoint;
            if (direction.Length < 1e-9)
            {
                // 退化方向 → 使用默认 Z 轴
                direction = new Vector3d(0, 0, 1);
            }
            direction.Unitize();

            return new FaceDefinition
            {
                TopPoint = topPoint,
                BottomPoint = bottomPoint,
                Direction = direction,
                PanelOverrides = new Dictionary<string, (Point3d, Point3d)>()
            };
        }

        /// <summary>
        /// 为指定板件单独覆盖正面定义。
        /// </summary>
        public void OverridePanelFace(
            FaceDefinition faceDef,
            string panelId,
            Point3d topPoint,
            Point3d bottomPoint)
        {
            if (faceDef == null || string.IsNullOrEmpty(panelId))
                return;

            faceDef.PanelOverrides[panelId] = (topPoint, bottomPoint);
        }

        /// <summary>
        /// 根据正面定义，计算每个板件的正面法线。
        /// <para>
        /// 对每个板件，根据正面定义方向向量和板件包围盒轴对齐关系，
        /// 确定板件正面法线。
        /// </para>
        /// </summary>
        public void ApplyFaceNormals(List<PanelInfo> panels, FaceDefinition faceDef)
        {
            if (panels == null || faceDef == null)
                return;

            foreach (var panel in panels)
            {
                if (panel == null) continue;

                Vector3d normal;

                // 检查是否有逐块覆盖
                if (faceDef.PanelOverrides.ContainsKey(panel.Id))
                {
                    var (top, bottom) = faceDef.PanelOverrides[panel.Id];
                    normal = top - bottom;
                    panel.FaceSource = FaceDefinitionSource.Override;
                }
                else
                {
                    normal = faceDef.Direction;
                    panel.FaceSource = FaceDefinitionSource.Global;
                }

                // 确保法线为单位向量
                if (normal.Length > 1e-9)
                    normal.Unitize();
                else
                    normal = new Vector3d(0, 0, 1); // 降级默认

                panel.FaceNormal = normal;
            }
        }
    }
}
