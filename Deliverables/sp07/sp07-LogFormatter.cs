// ============================================================================
// sp07-LogFormatter.cs
// SP-07 诊断日志系统 — 日志格式化器
//
// 核心职责:
//   1. 分类汇总格式化 (表格线 + 统计项 + 包围盒来源分布)
//   2. 几何体诊断格式化 (退化/平面/正常 + 变换特征警告)
//   3. 纯函数设计 — 不依赖 Rhino API，便于单元测试
//
// 设计说明:
//   - 所有方法均为静态纯函数，返回格式化字符串/结构化日志条目
//   - DiagnosticsLogger 调用 LogFormatter 获取格式化结果后输出到命令行
//   - 分离格式化逻辑与输出通道，便于测试和未来扩展（文件日志等）
//
// 依赖: SP-01 (Models, Constants)
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Diagnostics
{
    /// <summary>
    /// 日志格式化器 — 提供结构化日志的格式化逻辑。
    /// <para>
    /// 纯静态类，不依赖 Rhino API（RhinoApp.WriteLine），
    /// 所有方法为纯函数，便于单元测试和未来扩展。
    /// </para>
    /// </summary>
    public static class LogFormatter
    {
        // ================================================================
        // 日志级别枚举
        // ================================================================

        /// <summary>
        /// 格式化日志条目中的日志级别。
        /// 与 DiagnosticsLogger 的三级输出对应。
        /// </summary>
        public enum LogLevel
        {
            /// <summary>信息级别（Rhino 命令行默认颜色）</summary>
            Info = 0,

            /// <summary>警告级别（Rhino 命令行橙色）</summary>
            Warning = 1,

            /// <summary>错误级别（Rhino 命令行红色）</summary>
            Error = 2
        }

        // ================================================================
        // 格式化日志条目
        // ================================================================

        /// <summary>
        /// 格式化日志条目 — 包含级别、标签和消息。
        /// 由 <see cref="FormatGeometryDiagnostics"/> 等方法返回，
        /// 再由 <see cref="DiagnosticsLogger"/> 根据级别输出到命令行。
        /// </summary>
        public struct LogEntry
        {
            /// <summary>日志级别（Info/Warning/Error）。</summary>
            public LogLevel Level;

            /// <summary>模块标签（如 "BlockExploder", "ObjectClassifier"）。</summary>
            public string Tag;

            /// <summary>日志消息（不含标签前缀，由输出层添加）。</summary>
            public string Message;

            /// <summary>
            /// 创建日志条目。
            /// </summary>
            /// <param name="level">日志级别。</param>
            /// <param name="tag">模块标签。</param>
            /// <param name="message">日志消息。</param>
            public LogEntry(LogLevel level, string tag, string message)
            {
                Level = level;
                Tag = tag ?? string.Empty;
                Message = message ?? string.Empty;
            }
        }

        // ================================================================
        // 分类汇总格式化
        // ================================================================

        /// <summary>
        /// 格式化分类汇总为多行字符串列表。
        /// <para>
        /// 输出格式与 SP-07 §5 正常流程日志示例一致:
        /// <code>
        /// ━━━ 分类汇总 ━━━
        ///   总项数: 12
        ///    → 板件: 8 块 (总体积 45,000,000 mm³)
        ///    → 五金: 4 件 (总体积 12,000 mm³)
        ///   灰色地带: 0 项
        ///   体积范围: 1,200 ~ 25,920,000 mm³
        ///   包围盒来源: DirectExtraction=12, JsonParsing=0, ...
        /// ━━━━━━━━━━━━━━
        /// </code>
        /// </para>
        /// </summary>
        /// <param name="summary">分类统计摘要。</param>
        /// <returns>格式化后的字符串列表，每行一个条目。</returns>
        /// <exception cref="ArgumentNullException">summary 为 null 时抛出。</exception>
        public static List<string> FormatClassificationSummary(ClassificationSummary summary)
        {
            if (summary == null)
                throw new ArgumentNullException(nameof(summary));

            var lines = new List<string>();

            // ── 表头 ──
            lines.Add("━━━ 分类汇总 ━━━");

            // ── 统计项 ──
            lines.Add($"  总项数: {summary.TotalItems}");
            lines.Add($"   → 板件: {summary.PanelCount} 块 (总体积 {summary.TotalPanelVolume:F0} mm³)");
            lines.Add($"   → 五金: {summary.HardwareCount} 件 (总体积 {summary.TotalHardwareVolume:F0} mm³)");
            lines.Add($"  灰色地带: {summary.GreyZoneCount} 项");
            lines.Add($"  体积范围: {summary.MinVolume:F0} ~ {summary.MaxVolume:F0} mm³");

            // ── 包围盒来源分布 ──
            if (summary.BoundingBoxSourceDistribution != null &&
                summary.BoundingBoxSourceDistribution.Count > 0)
            {
                var sourceStr = string.Join(", ",
                    summary.BoundingBoxSourceDistribution
                        .Select(kv => $"{kv.Key}={kv.Value}"));
                lines.Add($"  包围盒来源: {sourceStr}");
            }
            else
            {
                lines.Add("  包围盒来源: (无数据)");
            }

            // ── 表尾 ──
            lines.Add("━━━━━━━━━━━━━━");

            return lines;
        }

        // ================================================================
        // 几何体诊断格式化
        // ================================================================

        /// <summary>
        /// 格式化几何体诊断信息为日志条目列表。
        /// <para>
        /// 根据几何体状态和变换特征生成不同级别的日志:
        /// <list type="bullet">
        /// <item>退化几何体（IsDegenerate=true）→ Warning "点/零维几何体"</item>
        /// <item>平面几何体（IsPlanar=true）→ Warning "平面几何体 + 退化轴"</item>
        /// <item>正常几何体 → Info "几何体类型 + 尺寸 + 体积"</item>
        /// <item>非等比缩放（TransformChar=NonUniform）→ Warning</item>
        /// <item>镜像变换（TransformChar=Mirrored）→ Warning</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="item">待诊断的几何体项。</param>
        /// <returns>日志条目列表。null 输入返回空列表。</returns>
        public static List<LogEntry> FormatGeometryDiagnostics(ExplodeResultItem item)
        {
            var entries = new List<LogEntry>();

            if (item == null)
                return entries;

            // ── 退化几何体（点/零维）──
            // SP-07 §3.1: "点/零维几何体，无法计算有效包围盒"
            if (item.IsDegenerate)
            {
                entries.Add(new LogEntry(
                    LogLevel.Warning,
                    "BlockExploder",
                    "点/零维几何体，无法计算有效包围盒"));
                return entries;
            }

            // ── 平面几何体（零厚度）──
            // SP-07 §3.1: "平面几何体 ... 退化轴将导致体积=0"
            if (item.IsPlanar)
            {
                var dims = GetDimensionsString(item);
                entries.Add(new LogEntry(
                    LogLevel.Warning,
                    "BlockExploder",
                    $"平面几何体 ({item.GeometryType}) " +
                    $"尺寸: {dims}，" +
                    "退化轴将导致体积=0，所有此类几何体将被分类为五金"));
                return entries;
            }

            // ── 正常几何体 ──
            // SP-07 §3.1: "几何体: Brep, 本地尺寸: ..., 世界尺寸: ..., 体积: ..."
            var dimsStr = GetDimensionsString(item);
            entries.Add(new LogEntry(
                LogLevel.Info,
                "BlockExploder",
                $"几何体: {item.GeometryType}, " +
                $"尺寸: {dimsStr}, " +
                $"世界尺寸: {item.WorldLength:F2}×{item.WorldWidth:F2}×{item.WorldHeight:F2}, " +
                $"体积: {item.WorldVolume:F0}"));

            // ── 变换特征警告 ──
            // SP-07 §3.1: 非等比缩放 / 镜像检测
            if (item.TransformChar == TransformCharacter.NonUniform)
            {
                entries.Add(new LogEntry(
                    LogLevel.Warning,
                    "BlockExploder",
                    $"非等比缩放检测: 块 '{item.BlockName}'"));
            }
            else if (item.TransformChar == TransformCharacter.Mirrored)
            {
                entries.Add(new LogEntry(
                    LogLevel.Warning,
                    "BlockExploder",
                    $"镜像变换检测: 块 '{item.BlockName}'"));
            }

            return entries;
        }

        // ================================================================
        // 辅助方法
        // ================================================================

        /// <summary>
        /// 获取几何体尺寸字符串（L×W×H 格式）。
        /// <para>
        /// 优先使用 BoundingBox 数组计算（[MinX, MinY, MinZ, MaxX, MaxY, MaxZ]），
        /// 回退到 WorldLength/Width/Height 属性。
        /// </para>
        /// <para>
        /// 注: 当前 v7 版本中 ExplodeResultItem.BoundingBox 为世界坐标包围盒，
        /// 未来版本计划添加 LocalBoundingBox 属性以区分本地/世界尺寸。
        /// </para>
        /// </summary>
        /// <param name="item">几何体项。</param>
        /// <returns>"L×W×H" 格式字符串，如 "2400.00×600.00×18.00"。</returns>
        private static string GetDimensionsString(ExplodeResultItem item)
        {
            // 优先: 从 BoundingBox double[] 计算
            // BoundingBox = [MinX, MinY, MinZ, MaxX, MaxY, MaxZ]
            if (item.BoundingBox != null && item.BoundingBox.Length >= 6)
            {
                var dx = item.BoundingBox[3] - item.BoundingBox[0];
                var dy = item.BoundingBox[4] - item.BoundingBox[1];
                var dz = item.BoundingBox[5] - item.BoundingBox[2];
                return $"{dx:F2}×{dy:F2}×{dz:F2}";
            }

            // 回退: 使用世界尺寸属性
            return $"{item.WorldLength:F2}×{item.WorldWidth:F2}×{item.WorldHeight:F2}";
        }
    }
}

// ============================================================================
// 文件结束 — sp07-LogFormatter.cs
// ============================================================================
