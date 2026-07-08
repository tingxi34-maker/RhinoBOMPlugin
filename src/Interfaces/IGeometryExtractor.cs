using System;
using System.Collections.Generic;
using System.Threading;
using Rhino;
using Rhino.DocObjects;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 几何体提取器接口 — 处理用户选择的任意 Rhino 对象（块实例或散件），
    /// 提取所有叶子几何体及其世界坐标包围盒。
    /// <list type="bullet">
    /// <item>块实例：递归爆炸，累积变换矩阵</item>
    /// <item>普通几何体：直通，直接计算世界包围盒</item>
    /// <item>混合选择：分流处理，合并结果</item>
    /// </list>
    /// </summary>
    public interface IGeometryExtractor
    {
        /// <summary>
        /// 异步提取所有叶子几何体及其世界坐标包围盒。
        /// </summary>
        /// <param name="objects">用户选择的 Rhino 对象（支持块实例、散件、混合选择）。</param>
        /// <param name="progress">进度回调 (0.0 ~ 1.0)。可为 null。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>提取结果项列表。每个项包含几何体元数据和世界包围盒。</returns>
        System.Threading.Tasks.Task<List<ExplodeResultItem>> ExtractAsync(
            RhinoObject[] objects,
            IProgress<double> progress,
            CancellationToken cancellationToken);
    }
}
