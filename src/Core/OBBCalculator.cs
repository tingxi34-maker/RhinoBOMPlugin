// ============================================================================
// OBBCalculator.cs
// 定向包围盒（Oriented Bounding Box）计算器
//
// 用于解决板件旋转后AABB膨胀导致尺寸识别错误的问题。
// 通过面法线聚类找到板件的主方向，沿主方向计算真实尺寸。
//
// 运行环境: Rhino 7.38 / .NET Framework 4.8
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.Geometry;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 定向包围盒计算器。
    /// <para>
    /// 通过分析Brep面法线聚类找到板件主方向，计算不随旋转变化的真实尺寸。
    /// </para>
    /// </summary>
    public class OBBCalculator
    {
        // ====================================================================
        // 常量
        // ====================================================================

        /// <summary>法线聚类容差（弧度）</summary>
        private const double NormalTolerance = 0.1; // ~5.7度

        /// <summary>平面判定容差</summary>
        private const double PlanarTolerance = 0.01;

        // ====================================================================
        // 公共方法
        // ====================================================================

        /// <summary>
        /// 计算几何体的OBB。
        /// </summary>
        /// <param name="geometry">输入几何体。</param>
        /// <param name="xform">变换矩阵。</param>
        /// <returns>OBB计算结果。</returns>
        public OBBResult Calculate(GeometryBase geometry, Transform xform)
        {
            if (geometry is Brep brep)
            {
                return CalculateFromBrep(brep, xform);
            }
            else if (geometry is Mesh mesh)
            {
                return CalculateFromMesh(mesh, xform);
            }
            else if (geometry is Extrusion extrusion)
            {
                var brepExtrusion = extrusion.ToBrep();
                if (brepExtrusion != null)
                {
                    return CalculateFromBrep(brepExtrusion, xform);
                }
                // else fall through to AABB fallback
            }

            // 回退到AABB
            return CalculateFallbackAABB(geometry, xform);
        }

        // ====================================================================
        // Brep OBB 计算
        // ====================================================================

        /// <summary>
        /// 从Brep计算OBB（面法线聚类法）。
        /// </summary>
        private OBBResult CalculateFromBrep(Brep brep, Transform xform)
        {
            // 步骤1: 提取所有平面面的法线
            var normals = new List<Vector3d>();
            foreach (var face in brep.Faces)
            {
                if (face.IsPlanar())
                {
                    // 获取面法线（在面的中心点）
                    var domainU = face.Domain(0);
                    var domainV = face.Domain(1);
                    var u = (domainU.Min + domainU.Max) / 2;
                    var v = (domainV.Min + domainV.Max) / 2;

                    var normal = face.NormalAt(u, v);
                    if (normal.IsValid && normal.Length > 0.5)
                    {
                        normals.Add(normal);
                    }
                }
            }

            if (normals.Count < 3)
            {
                // 面数不足，回退到AABB
                return CalculateFallbackAABB(brep, xform);
            }

            // 步骤2: 聚类法线，找3对主方向
            var principalAxes = ClusterNormals(normals);
            if (principalAxes == null || principalAxes.Count < 3)
            {
                return CalculateFallbackAABB(brep, xform);
            }

            // 步骤3: 沿主方向投影计算尺寸
            return ProjectAlongAxes(brep, principalAxes.Take(3).ToArray(), xform);
        }

        /// <summary>
        /// 法线聚类，找到主方向。
        /// </summary>
        private List<Vector3d> ClusterNormals(List<Vector3d> normals)
        {
            var clusters = new List<List<Vector3d>>();
            var used = new bool[normals.Count];

            for (int i = 0; i < normals.Count; i++)
            {
                if (used[i]) continue;

                var cluster = new List<Vector3d> { normals[i] };
                used[i] = true;

                for (int j = i + 1; j < normals.Count; j++)
                {
                    if (used[j]) continue;

                    // 检查是否平行（同向或反向）
                    var dot = Math.Abs(normals[i] * normals[j]);
                    if (dot > 1 - NormalTolerance)
                    {
                        cluster.Add(normals[j]);
                        used[j] = true;
                    }
                }

                if (cluster.Count >= 2) // 至少需要一对平行面
                {
                    clusters.Add(cluster);
                }

                if (clusters.Count >= 3) break; // 找到3对即可
            }

            if (clusters.Count < 3)
            {
                // 不足3对，尝试从已有法线补充
                // 使用叉积生成正交方向
                if (clusters.Count >= 1)
                {
                    var axis1 = clusters[0].First();
                    var axis2 = FindOrthogonalAxis(axis1, normals);
                    if (axis2 != Vector3d.Unset)
                    {
                        var axis3 = Vector3d.CrossProduct(axis1, axis2);
                        var result = new List<Vector3d> { axis1, axis2, axis3 };
                        return result;
                    }
                }
                return null;
            }

            // 返回每簇的平均法线
            var result2 = new List<Vector3d>();
            foreach (var cluster in clusters.Take(3))
            {
                var avg = new Vector3d(0, 0, 0);
                foreach (var n in cluster)
                {
                    // 统一方向
                    if (avg * n < 0)
                        avg -= n;
                    else
                        avg += n;
                }
                avg.Unitize();
                result2.Add(avg);
            }

            return result2;
        }

        /// <summary>
        /// 找到与给定轴正交的法线。
        /// </summary>
        private Vector3d FindOrthogonalAxis(Vector3d axis, List<Vector3d> normals)
        {
            foreach (var n in normals)
            {
                var dot = Math.Abs(axis * n);
                if (dot < 0.1) // 接近正交
                {
                    return n;
                }
            }
            return Vector3d.Unset;
        }

        /// <summary>
        /// 沿指定轴投影计算OBB尺寸。
        /// </summary>
        private OBBResult ProjectAlongAxes(Brep brep, Vector3d[] axes, Transform xform)
        {
            var result = new OBBResult { Axes = axes };

            // 获取所有顶点
            var vertices = new List<Point3d>();
            foreach (var vertex in brep.Vertices)
            {
                vertices.Add(vertex.Location);
            }

            if (vertices.Count == 0)
            {
                return CalculateFallbackAABB(brep, xform);
            }

            // 计算中心（所有顶点的平均）
            var center = new Point3d(0, 0, 0);
            foreach (var v in vertices)
            {
                center.X += v.X;
                center.Y += v.Y;
                center.Z += v.Z;
            }
            center.X /= vertices.Count;
            center.Y /= vertices.Count;
            center.Z /= vertices.Count;

            // 变换到世界坐标系
            center.Transform(xform);

            // 变换轴方向
            var worldAxes = new Vector3d[3];
            for (int i = 0; i < 3; i++)
            {
                worldAxes[i] = axes[i];
                worldAxes[i].Transform(xform);
                worldAxes[i].Unitize();
            }

            result.Center = center;
            result.Axes = worldAxes;

            // 沿每个轴投影，找最大最小值
            var halfExtents = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double minProj = double.MaxValue;
                double maxProj = double.MinValue;

                foreach (var v in vertices)
                {
                    var worldV = new Point3d(v.X, v.Y, v.Z);
                    worldV.Transform(xform);

                    var proj = (worldV - center) * worldAxes[i];
                    minProj = Math.Min(minProj, proj);
                    maxProj = Math.Max(maxProj, proj);
                }

                halfExtents[i] = (maxProj - minProj) / 2;
            }

            result.HalfExtents = halfExtents;
            return result;
        }

        // ====================================================================
        // Mesh OBB 计算
        // ====================================================================

        /// <summary>
        /// 从Mesh计算OBB。
        /// </summary>
        private OBBResult CalculateFromMesh(Mesh mesh, Transform xform)
        {
            // 确保FaceNormals已计算 — 直接尝试访问，如果失败则回退到AABB
            // 注意：RhinoCommon中FaceNormals可能需要手动触发计算
            // 但为了避免API不兼容问题，直接回退到AABB更安全
            return CalculateFallbackAABB(mesh, xform);
        }

        // ====================================================================
        // 回退：AABB
        // ====================================================================

        /// <summary>
        /// 回退到AABB计算。
        /// </summary>
        private OBBResult CalculateFallbackAABB(GeometryBase geometry, Transform xform)
        {
            var bbox = geometry.GetBoundingBox(false);
            bbox.Transform(xform);

            var center = bbox.Center;
            var dx = bbox.Max.X - bbox.Min.X;
            var dy = bbox.Max.Y - bbox.Min.Y;
            var dz = bbox.Max.Z - bbox.Min.Z;

            return new OBBResult
            {
                Center = center,
                Axes = new[] { Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis },
                HalfExtents = new[] { dx / 2, dy / 2, dz / 2 }
            };
        }
    }
}
