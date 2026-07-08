using System.Collections.Generic;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// BOM 校验引擎接口 — 执行所有校验规则，
    /// 覆盖 15 个错误码（V_NO_PANELS, V_DIM_MIN_WIDTH 等）。
    /// </summary>
    public interface IBOMValidator
    {
        /// <summary>
        /// 执行所有校验规则。
        /// </summary>
        /// <param name="bom">待校验的 BOM 结果。</param>
        /// <returns>校验结果列表。空列表表示全部通过。</returns>
        List<ValidationResult> Validate(BOMResult bom);
    }
}
