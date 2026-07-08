using System.Collections.Generic;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// 对象分类器接口 — 根据体积和边长规则，
    /// 将几何体项分类为板件（Panel）或五金件（Hardware）。
    /// <para>
    /// 分类规则（v7.0 硬编码）：
    /// - 体积 &gt; 500,000 mm³ → 板件
    /// - 体积 &lt; 50,000 mm³ → 五金件
    /// - 灰色地带（50,000 ~ 500,000 mm³）→ 最长边 ≥ 80mm 判定为板件，否则五金
    /// </para>
    /// </summary>
    public interface IObjectClassifier
    {
        /// <summary>
        /// 将几何体项分类为板件和五金件。
        /// </summary>
        /// <param name="items">待分类的几何体项列表（已完成单位转换到 mm）。</param>
        /// <returns>分类结果元组：板件列表、五金件列表、分类统计摘要。</returns>
        (List<PanelInfo> panels, List<HardwareInfo> hardware, ClassificationSummary summary)
            Classify(List<ExplodeResultItem> items);
    }
}
