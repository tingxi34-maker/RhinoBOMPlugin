// ============================================================================
// SP-06 校验引擎 — 核心实现
// 文件: sp06-BOMValidator.cs
// 版本: v7.0
// 日期: 2026-07-02
//
// 依赖: SP-01 (数据模型/接口)
// 实现接口: IBOMValidator (来自 SP-01)
//
// 覆盖 SP-06 §2.1 全部 14 个错误码:
//   V_NO_PANELS       (Error)   无板件 — 最高优先级，触发后立即 return
//   V_NO_CODE         (Warning) 缺少工艺编码
//   V_INVALID_DIM     (Error)   尺寸非法 (L/W/T ≤ 0)
//   V_OVERSIZE        (Warning) 尺寸过大 (L>6000 或 W>3000)
//   V_NO_MATERIAL     (Warning) 未匹配材质
//   V_NO_TYPE         (Warning) 未判定部件类型
//   V_HW_NO_ASSOC     (Warning) 五金未关联板件
//   V_HW_ORPHAN       (Warning) 五金引用不存在的板件
//   V_HO_OUT_OF_BOUNDS(Error)  孔心超出板件范围
//   V_EB_DEVIATION    (Warning) 封边长度偏差 ≥ 5%
//   V_CO_IMBALANCE    (Warning) 成本计算不平衡
//   V_PC_DUPLICATE    (Warning) 重复板件编码
//   V_DIM_MIN_WIDTH   (Error)   宽度 < 45mm
//   V_DIM_DRILL_WIDTH (Error)   宽度 < 50mm 且需钻孔
//   V_DIM_SHORT_LENGTH(Warning) 长度 < 80mm
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// SP-06 BOM 校验引擎 — 实现 <see cref="IBOMValidator"/>。
    /// <para>
    /// 对 <see cref="BOMResult"/> 执行全部 14 项校验规则，
    /// 按 SP-06 §2.2 定义的优先级顺序执行。
    /// <see cref="V_NO_PANELS"/> 为最高优先级，触发后立即返回，不执行后续校验。
    /// </para>
    /// <para><b>校验执行顺序（SP-06 §2.2）：</b></para>
    /// <list type="number">
    /// <item>V_NO_PANELS — 最高优先级，触发后 return</item>
    /// <item>板件级校验 — V_INVALID_DIM → V_OVERSIZE → V_NO_CODE → V_NO_MATERIAL → V_NO_TYPE → V_PC_DUPLICATE</item>
    /// <item>五金件校验 — V_HW_NO_ASSOC → V_HW_ORPHAN</item>
    /// <item>尺寸校验 — V_DIM_MIN_WIDTH → V_DIM_DRILL_WIDTH → V_DIM_SHORT_LENGTH</item>
    /// <item>后校验 — V_HO_OUT_OF_BOUNDS → V_EB_DEVIATION → V_CO_IMBALANCE</item>
    /// </list>
    ///
    /// <para><b>使用示例：</b></para>
    /// <code>
    /// var validator = new sp06_BOMValidator();
    /// var results = validator.Validate(bomResult);
    /// var aggregated = results.FirstOrDefault();
    /// if (aggregated != null &amp;&amp; !aggregated.Passed) { /* 处理错误 */ }
    /// </code>
    /// </summary>
    public class sp06_BOMValidator : IBOMValidator
    {
        // ====================================================================
        // 常量 — 日志标签与错误码
        // ====================================================================

        /// <summary>日志/来源标签</summary>
        private const string SRC = "sp06-BOMValidator";

        // ── 错误码 ──

        /// <summary>无板件 (Error) — 最高优先级</summary>
        public const string V_NO_PANELS = "V_NO_PANELS";

        /// <summary>缺少工艺编码 (Warning)</summary>
        public const string V_NO_CODE = "V_NO_CODE";

        /// <summary>尺寸非法 (Error) — L/W/T ≤ 0</summary>
        public const string V_INVALID_DIM = "V_INVALID_DIM";

        /// <summary>尺寸过大 (Warning) — L>6000 或 W>3000</summary>
        public const string V_OVERSIZE = "V_OVERSIZE";

        /// <summary>未匹配材质 (Warning)</summary>
        public const string V_NO_MATERIAL = "V_NO_MATERIAL";

        /// <summary>未判定部件类型 (Warning)</summary>
        public const string V_NO_TYPE = "V_NO_TYPE";

        /// <summary>五金未关联板件 (Warning)</summary>
        public const string V_HW_NO_ASSOC = "V_HW_NO_ASSOC";

        /// <summary>五金引用不存在的板件 (Warning)</summary>
        public const string V_HW_ORPHAN = "V_HW_ORPHAN";

        /// <summary>孔心超出板件范围 (Error)</summary>
        public const string V_HO_OUT_OF_BOUNDS = "V_HO_OUT_OF_BOUNDS";

        /// <summary>封边长度偏差 ≥ 5% (Warning)</summary>
        public const string V_EB_DEVIATION = "V_EB_DEVIATION";

        /// <summary>成本计算不平衡 (Warning)</summary>
        public const string V_CO_IMBALANCE = "V_CO_IMBALANCE";

        /// <summary>重复板件编码 (Warning)</summary>
        public const string V_PC_DUPLICATE = "V_PC_DUPLICATE";

        /// <summary>宽度 < 45mm (Error) — 低于最小加工宽度</summary>
        public const string V_DIM_MIN_WIDTH = "V_DIM_MIN_WIDTH";

        /// <summary>宽度 < 50mm 且需钻孔 (Error) — 钻孔最小板宽限制</summary>
        public const string V_DIM_DRILL_WIDTH = "V_DIM_DRILL_WIDTH";

        /// <summary>长度 < 80mm (Warning) — 过短板件</summary>
        public const string V_DIM_SHORT_LENGTH = "V_DIM_SHORT_LENGTH";

        // ====================================================================
        // Validate — 执行全部校验规则
        // ====================================================================

        /// <summary>
        /// 对指定的 <see cref="BOMResult"/> 执行全部校验规则。
        /// <para>
        /// 返回包含单个聚合 <see cref="ValidationResult"/> 的列表。
        /// 列表中所有 Error/Warning/Info 级别的校验问题分别归入
        /// <see cref="ValidationResult.Errors"/>/<see cref="ValidationResult.Warnings"/>/<see cref="ValidationResult.Infos"/>。
        /// </para>
        /// </summary>
        /// <param name="bom">待校验的 BOM 结果。</param>
        /// <returns>
        /// 包含单个聚合校验结果的列表。<see cref="ValidationResult.Passed"/> 为
        /// <see langword="true"/> 当且仅当无 Error 级别问题。
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="bom"/> 为 null。</exception>
        public List<ValidationResult> Validate(BOMResult bom)
        {
            if (bom == null)
                throw new ArgumentNullException(nameof(bom));

            var errors = new List<ValidationError>();
            var warnings = new List<ValidationError>();

            // ── 第一优先级: V_NO_PANELS ──
            if (bom.Panels == null || bom.Panels.Count == 0)
            {
                errors.Add(new ValidationError
                {
                    Severity = ValidationSeverity.Error,
                    Code = V_NO_PANELS,
                    Source = SRC,
                    Message = "未检测到任何板件，BOM 将为空。"
                });

                return new List<ValidationResult>
                {
                    new ValidationResult
                    {
                        IsValid = false,
                        Errors = errors,
                        Warnings = warnings
                    }
                };
                // 立即 return，不执行后续校验
            }

            // ── 板件级校验 ──
            var panelIds = new HashSet<string>(bom.Panels.Select(p => p.Id));
            var codeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var panel in bom.Panels)
            {
                // V_INVALID_DIM — 尺寸非法
                if (panel.Length <= 0 || panel.Width <= 0 || panel.Thickness <= 0)
                {
                    errors.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Error,
                        Code = V_INVALID_DIM,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 尺寸非法: L={panel.Length} W={panel.Width} T={panel.Thickness}",
                        PartCode = panel.Id
                    });
                }

                // V_OVERSIZE — 尺寸过大
                if (panel.Length > Constants.OVERSIZE_LENGTH || panel.Width > Constants.OVERSIZE_WIDTH)
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_OVERSIZE,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 尺寸异常偏大: {panel.Length}×{panel.Width}mm",
                        PartCode = panel.Id
                    });
                }

                // V_NO_CODE — 缺少工艺编码
                if (string.IsNullOrEmpty(panel.Code))
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_NO_CODE,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 缺少工艺编码",
                        PartCode = panel.Id
                    });
                }

                // V_NO_MATERIAL — 未匹配材质
                if (string.IsNullOrEmpty(panel.Material))
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_NO_MATERIAL,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 未匹配材质",
                        PartCode = panel.Id
                    });
                }

                // V_NO_TYPE — 未判定部件类型
                if (string.IsNullOrEmpty(panel.PartType))
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_NO_TYPE,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 未判定部件类型",
                        PartCode = panel.Id
                    });
                }

                // V_PC_DUPLICATE — 重复板件编码
                if (!string.IsNullOrEmpty(panel.Code) && !codeSet.Add(panel.Code))
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_PC_DUPLICATE,
                        Source = SRC,
                        Message = $"重复的板件编码: {panel.Code}",
                        PartCode = panel.Id
                    });
                }
            }

            // ── 五金件校验 ──
            var hardwareItems = bom.HardwareItems ?? bom.Hardwares;
            if (hardwareItems != null)
            {
                foreach (var hw in hardwareItems)
                {
                    // V_HW_NO_ASSOC — 五金未关联板件
                    if (hw.AssociatedPanelIds == null || hw.AssociatedPanelIds.Count == 0)
                    {
                        warnings.Add(new ValidationError
                        {
                            Severity = ValidationSeverity.Warning,
                            Code = V_HW_NO_ASSOC,
                            Source = SRC,
                            Message = $"五金 {hw.Name ?? hw.Id} 未关联任何板件",
                            PartCode = hw.Id
                        });
                    }
                    else
                    {
                        // V_HW_ORPHAN — 五金引用不存在的板件
                        foreach (var pid in hw.AssociatedPanelIds)
                        {
                            if (!panelIds.Contains(pid))
                            {
                                warnings.Add(new ValidationError
                                {
                                    Severity = ValidationSeverity.Warning,
                                    Code = V_HW_ORPHAN,
                                    Source = SRC,
                                    Message = $"五金 {hw.Name ?? hw.Id} 引用不存在的板件 ID: {pid}",
                                    PartCode = hw.Id
                                });
                            }
                        }
                    }
                }
            }

            // ── 尺寸校验 (SP-06 §2.3) ──
            ValidateDimensions(bom.Panels, errors, warnings);

            // ── 后校验: 孔位越界 ──
            ValidateHoleBounds(bom.Panels, errors);

            // ── 后校验: 封边偏差 ──
            ValidateEdgeBandingDeviation(bom.Panels, warnings);

            // ── 后校验: 成本不平衡 ──
            ValidateCostBalance(bom, warnings);

            // ── 组装结果 ──
            var validationResult = new ValidationResult
            {
                IsValid = errors.Count == 0,
                Errors = errors,
                Warnings = warnings,
                Infos = new List<ValidationError>()
            };

            // 同步写入 BOMResult.ValidationResults（供管线下游使用）
            bom.ValidationResults = new List<ValidationResult> { validationResult };

            // 兼容旧版：同步写入 BOMResult.Validation
            bom.Validation = validationResult;

            return new List<ValidationResult> { validationResult };
        }

        // ====================================================================
        // 尺寸校验 — V_DIM_MIN_WIDTH / V_DIM_DRILL_WIDTH / V_DIM_SHORT_LENGTH
        // ====================================================================

        /// <summary>
        /// 尺寸校验（SP-06 §2.3）。
        /// 检查板件宽度/长度是否低于加工限制阈值。
        /// </summary>
        private void ValidateDimensions(
            List<PanelInfo> panels,
            List<ValidationError> errors,
            List<ValidationError> warnings)
        {
            if (panels == null || panels.Count == 0) return;

            foreach (var panel in panels)
            {
                // V_DIM_MIN_WIDTH — 宽度 < 45mm (最小加工宽度)
                if (panel.Width < Constants.MIN_MACHINING_WIDTH)
                {
                    errors.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Error,
                        Code = V_DIM_MIN_WIDTH,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 宽度 {panel.Width}mm < 最小加工宽度 {Constants.MIN_MACHINING_WIDTH}mm",
                        PartCode = panel.Id
                    });
                }

                // V_DIM_DRILL_WIDTH — 宽度 < 50mm 且需钻孔
                if (panel.Width < Constants.MIN_DRILL_WIDTH && RequiresDrilling(panel))
                {
                    errors.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Error,
                        Code = V_DIM_DRILL_WIDTH,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 需钻孔但宽度 {panel.Width}mm < {Constants.MIN_DRILL_WIDTH}mm",
                        PartCode = panel.Id
                    });
                }

                // V_DIM_SHORT_LENGTH — 长度 < 80mm
                if (panel.Length < Constants.SHORT_LENGTH_WARNING)
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_DIM_SHORT_LENGTH,
                        Source = SRC,
                        Message = $"板件 {panel.Id} 长度 {panel.Length}mm < {Constants.SHORT_LENGTH_WARNING}mm",
                        PartCode = panel.Id
                    });
                }
            }
        }

        // ====================================================================
        // 辅助判定 — 是否需钻孔
        // ====================================================================

        /// <summary>
        /// 判断板件是否需要钻孔（存在孔位或排孔信息）。
        /// </summary>
        /// <param name="panel">板件信息。</param>
        /// <returns>板件有孔位或排孔信息时返回 <see langword="true"/>。</returns>
        private static bool RequiresDrilling(PanelInfo panel)
        {
            if (panel.Holes != null && panel.Holes.Count > 0)
                return true;

            if (panel.ShelfPins != null && panel.ShelfPins.IsSystemPin)
                return true;

            return false;
        }

        // ====================================================================
        // 后校验 — 孔心越界 (V_HO_OUT_OF_BOUNDS)
        // ====================================================================

        /// <summary>
        /// 孔位越界校验。
        /// 每个孔位的中心坐标应在对应板件的包围盒范围内（含容差 0.5mm）。
        /// </summary>
        private void ValidateHoleBounds(List<PanelInfo> panels, List<ValidationError> errors)
        {
            if (panels == null || panels.Count == 0) return;

            foreach (var panel in panels)
            {
                if (panel.Holes == null || panel.Holes.Count == 0) continue;

                // 确定板件包围盒范围
                double minX = 0, minY = 0, minZ = 0;
                double maxX = panel.Length, maxY = panel.Width, maxZ = panel.Thickness;

                if (panel.BoundingBox != null)
                {
                    try
                    {
                        // 尝试通过反射获取 Rhino.Geometry.BoundingBox 的 Min/Max
                        var bbType = panel.BoundingBox.GetType();
                        var minProp = bbType.GetProperty("Min");
                        var maxProp = bbType.GetProperty("Max");
                        if (minProp != null && maxProp != null)
                        {
                            var min = minProp.GetValue(panel.BoundingBox);
                            var max = maxProp.GetValue(panel.BoundingBox);
                            if (min != null && max != null)
                            {
                                var minType = min.GetType();
                                var maxType = max.GetType();
                                minX = (double)minType.GetProperty("X").GetValue(min);
                                minY = (double)minType.GetProperty("Y").GetValue(min);
                                minZ = (double)minType.GetProperty("Z").GetValue(min);
                                maxX = (double)maxType.GetProperty("X").GetValue(max);
                                maxY = (double)maxType.GetProperty("Y").GetValue(max);
                                maxZ = (double)maxType.GetProperty("Z").GetValue(max);
                            }
                        }
                    }
                    catch
                    {
                        // 反射失败时回退到尺寸构造的包围盒
                    }
                }

                // 容差 0.5mm（允许微小浮点误差）
                const double tolerance = 0.5;

                foreach (var hole in panel.Holes)
                {
                    bool withinX = hole.CenterX >= minX - tolerance &&
                                   hole.CenterX <= maxX + tolerance;
                    bool withinY = hole.CenterY >= minY - tolerance &&
                                   hole.CenterY <= maxY + tolerance;
                    bool withinZ = hole.CenterZ >= minZ - tolerance &&
                                   hole.CenterZ <= maxZ + tolerance;

                    if (!withinX || !withinY || !withinZ)
                    {
                        errors.Add(new ValidationError
                        {
                            Severity = ValidationSeverity.Error,
                            Code = V_HO_OUT_OF_BOUNDS,
                            Source = SRC,
                            Message = $"孔位中心 ({hole.CenterX:F2}, {hole.CenterY:F2}, " +
                                      $"{hole.CenterZ:F2}) 超出板件「{panel.Code ?? panel.Name ?? panel.Id}」" +
                                      $"包围盒 [{minX:F1}, {minY:F1}, {minZ:F1}] → " +
                                      $"[{maxX:F1}, {maxY:F1}, {maxZ:F1}]。" +
                                      (withinX ? "" : " X 方向超界;") +
                                      (withinY ? "" : " Y 方向超界;") +
                                      (withinZ ? "" : " Z 方向超界;"),
                            PartCode = panel.Code ?? panel.Id
                        });
                    }
                }
            }
        }

        // ====================================================================
        // 后校验 — 封边偏差 (V_EB_DEVIATION)
        // ====================================================================

        /// <summary>
        /// 封边长度偏差校验。
        /// 实际封边总长度与理论周长（2×(L+W)）偏差 ≥ 5% 时告警。
        /// </summary>
        private void ValidateEdgeBandingDeviation(
            List<PanelInfo> panels,
            List<ValidationError> warnings)
        {
            if (panels == null || panels.Count == 0) return;

            foreach (var panel in panels)
            {
                if (panel.EdgeBanding == null) continue;

                double theoreticalPerimeter = 2.0 * (panel.Length + panel.Width);
                if (theoreticalPerimeter <= 0) continue;

                double actualTotal = panel.EdgeBanding.TotalLength;
                double deviation = Math.Abs(actualTotal - theoreticalPerimeter) / theoreticalPerimeter;

                if (deviation >= Constants.EDGE_BAND_DEVIATION_WARNING)
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_EB_DEVIATION,
                        Source = SRC,
                        Message = $"板件「{panel.Code ?? panel.Name ?? panel.Id}」封边长度偏差 " +
                                  $"{deviation * 100:F1}%（实际 {actualTotal:F1} mm, " +
                                  $"理论 {theoreticalPerimeter:F1} mm），" +
                                  $"超出 {Constants.EDGE_BAND_DEVIATION_WARNING * 100:F0}% 阈值。",
                        PartCode = panel.Code ?? panel.Id
                    });
                }
            }
        }

        // ====================================================================
        // 后校验 — 成本平衡 (V_CO_IMBALANCE)
        // ====================================================================

        /// <summary>
        /// 成本计算平衡校验。
        /// 各分项之和与总计的偏差 ≥ 0.01 时告警。
        /// </summary>
        private void ValidateCostBalance(BOMResult bom, List<ValidationError> warnings)
        {
            if (bom.Cost == null) return;

            var cost = bom.Cost;
            decimal sum = cost.TotalMaterialCost
                        + cost.TotalHardwareCost
                        + cost.EdgeBandingCost
                        + cost.ProcessingFee
                        + cost.WasteCost
                        + cost.TotalLaborCost;
            decimal diff = Math.Abs(sum - cost.TotalCost);

            if (diff >= 0.01m)
            {
                warnings.Add(new ValidationError
                {
                    Severity = ValidationSeverity.Warning,
                    Code = V_CO_IMBALANCE,
                    Source = SRC,
                    Message = $"成本计算不平衡：板材({cost.TotalMaterialCost:F2}) + " +
                              $"五金({cost.TotalHardwareCost:F2}) + " +
                              $"封边({cost.EdgeBandingCost:F2}) + " +
                              $"加工({cost.ProcessingFee:F2}) + " +
                              $"损耗({cost.WasteCost:F2}) + " +
                              $"人工({cost.TotalLaborCost:F2}) = {sum:F2}，" +
                              $"与总计({cost.TotalCost:F2}) 偏差 {diff:F2} " +
                              $"{cost.Currency ?? "CNY"}，超出 0.01 容差。"
                });
            }

            // 额外检查：CostBreakdown 明细之和应等于总成本
            if (cost.CostBreakdown != null && cost.CostBreakdown.Count > 0)
            {
                decimal breakdownSum = 0;
                foreach (var kvp in cost.CostBreakdown)
                {
                    breakdownSum += kvp.Value;
                }
                decimal breakdownDiff = Math.Abs(breakdownSum - cost.TotalCost);
                if (breakdownDiff >= 0.01m)
                {
                    warnings.Add(new ValidationError
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = V_CO_IMBALANCE,
                        Source = SRC,
                        Message = $"成本明细 (CostBreakdown) 合计 ({breakdownSum:F2}) " +
                                  $"与总成本 ({cost.TotalCost:F2}) 不匹配，" +
                                  $"偏差 {breakdownDiff:F2} {cost.Currency ?? "CNY"}。"
                    });
                }
            }
        }
    }
}
