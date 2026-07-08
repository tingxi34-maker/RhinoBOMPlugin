using System.Collections.Generic;
using Rhino;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 单位转换接口 — 检测 Rhino 文档的模型单位，
    /// 并将所有几何数据统一转换到毫米 (mm) 基准。
    /// </summary>
    public interface IUnitConverter
    {
        /// <summary>
        /// 检测当前文档单位并计算到 mm 的转换因子。
        /// </summary>
        /// <param name="doc">Rhino 文档实例。</param>
        /// <returns>转换因子（模型单位 × factor = mm）。
        /// 例如：mm → 1.0, cm → 10.0, m → 1000.0。</returns>
        double GetScaleToMillimeters(RhinoDoc doc);

        /// <summary>
        /// 将包围盒列表从模型单位转换到 mm。
        /// 转换后各项的尺寸字段（WorldLength/Width/Height/Volume）同步更新。
        /// </summary>
        /// <param name="items">待转换的几何体项列表。</param>
        /// <param name="scaleFactor">转换因子（由 <see cref="GetScaleToMillimeters"/> 返回）。</param>
        void ConvertBoundingBoxesToMm(
            List<ExplodeResultItem> items,
            double scaleFactor);
    }
}
