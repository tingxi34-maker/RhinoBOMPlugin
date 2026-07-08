// ============================================================================
// sp07-DiagnosticsLogger.cs
// SP-07 诊断日志系统 — 实现 IDiagnosticsLogger 接口
//
// 核心职责:
//   1. 分级日志输出 (Info/Warning/Error)
//   2. 写入 Rhino 命令行 (RhinoApp.WriteLine)
//   3. 彩色分级 (Info=默认, Warning=橙色, Error=红色)
//   4. 带标签前缀 — 每条日志以 [模块名] 开头
//   5. 安全降级 — 所有日志方法不抛异常，失败时静默跳过
//   6. 分类汇总 / 几何体诊断 — 委托给 LogFormatter 格式化
//
// v7.0 特性:
//   - bool verbose 构造参数，控制详细输出开关
//   - 全部五金场景特殊警告（PanelCount=0 时触发）
//   - 退化/平面几何体分级诊断
//   - 变换特征警告（非等比缩放 / 镜像）
//
// 依赖: SP-01 (Models, Interfaces, Constants)
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using Rhino;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Diagnostics
{
    /// <summary>
    /// 诊断日志记录器 — SP-07 核心实现。
    /// <para>
    /// 将结构化日志输出到 Rhino 命令行，支持分级彩色显示。
    /// 所有日志方法安全降级，不抛异常，失败时静默跳过。
    /// </para>
    /// <para>
    /// 这是一个横切关注点模块，被 SP-02~SP-06 的所有模块引用。
    /// </para>
    /// </summary>
    public class DiagnosticsLogger : IDiagnosticsLogger
    {
        /// <summary>是否启用详细输出模式。</summary>
        private readonly bool _verbose;

        // ================================================================
        // 构造
        // ================================================================

        /// <summary>
        /// 创建诊断日志记录器实例。
        /// </summary>
        /// <param name="verbose">
        /// 是否启用详细输出（v7: 预留开关，v8 计划用于控制额外诊断细节）。
        /// Info/Warning/Error 三级日志始终输出；verbose 控制未来扩展的详细信息。
        /// </param>
        public DiagnosticsLogger(bool verbose = false)
        {
            _verbose = verbose;
        }

        /// <summary>是否处于详细输出模式。</summary>
        public bool IsVerbose => _verbose;

        // ================================================================
        // 三级日志输出
        // ================================================================

        /// <inheritdoc/>
        public void Info(string tag, string message)
        {
            try
            {
                RhinoApp.WriteLine($"[{tag}] {message}");
            }
            catch (Exception)
            {
                // 安全降级: 日志输出失败时静默跳过
                // RhinoApp.WriteLine 在非 Rhino 环境（如单元测试）中可能不可用
            }
        }

        /// <inheritdoc/>
        public void Warning(string tag, string message)
        {
            try
            {
                RhinoApp.WriteLine(
                    $"[{tag}] ⚠ {message}",
                    System.Drawing.Color.Orange);
            }
            catch (Exception)
            {
                // 安全降级
            }
        }

        /// <inheritdoc/>
        public void Error(string tag, string message)
        {
            try
            {
                RhinoApp.WriteLine(
                    $"[{tag}] Error {message}",
                    System.Drawing.Color.Red);
            }
            catch (Exception)
            {
                // 安全降级
            }
        }

        // ================================================================
        // 分类汇总日志
        // ================================================================

        /// <inheritdoc/>
        public void LogClassificationSummary(ClassificationSummary summary)
        {
            try
            {
                if (summary == null) return;

                // 委托给 LogFormatter 格式化，逐行 Info 输出
                var lines = LogFormatter.FormatClassificationSummary(summary);
                foreach (var line in lines)
                {
                    Info("ObjectClassifier", line);
                }

                // 全部五金场景特殊警告
                // SP-07 §3.1: "如果 PanelCount == 0 && TotalItems > 0" → 输出诊断警告
                if (summary.PanelCount == 0 && summary.TotalItems > 0)
                {
                    Warning("ObjectClassifier", "所有物品均被分类为五金件");
                    Warning("ObjectClassifier",
                        $"最大物品体积: {summary.MaxVolume:F0} mm³" +
                        $"（阈值: {Constants.PanelVolumeThreshold:N0} mm³）");
                    Warning("ObjectClassifier",
                        "可能原因: 模型单位非毫米，或板件为平面曲面");
                }
            }
            catch (Exception)
            {
                // 安全降级
            }
        }

        // ================================================================
        // 几何体诊断日志
        // ================================================================

        /// <inheritdoc/>
        public void LogGeometryDiagnostics(ExplodeResultItem item)
        {
            try
            {
                if (item == null) return;

                // 委托给 LogFormatter 生成结构化日志条目
                var entries = LogFormatter.FormatGeometryDiagnostics(item);
                foreach (var entry in entries)
                {
                    switch (entry.Level)
                    {
                        case LogFormatter.LogLevel.Warning:
                            Warning(entry.Tag, entry.Message);
                            break;
                        case LogFormatter.LogLevel.Error:
                            Error(entry.Tag, entry.Message);
                            break;
                        default:
                            Info(entry.Tag, entry.Message);
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // 安全降级
            }
        }
    }
}

// ============================================================================
// 文件结束 — sp07-DiagnosticsLogger.cs
// ============================================================================
