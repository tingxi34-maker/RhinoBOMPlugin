// ============================================================================
// BOMCommand.cs
// Rhino 插件命令入口 — UI版本（稳定版）
//
// 修复历史:
// v7.1.1 - 修复ProgressForm未显示导致Rhino崩溃
//         - 修复bomTask.Wait()阻塞UI线程导致死锁
//         - 添加完整异常保护
//
// 运行环境: Rhino 7.38 / .NET Framework 4.8
// 版本: v7.1.1
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input;
using Rhino.Input.Custom;
using RhinoBOMPlugin.Core;
using RhinoBOMPlugin.Diagnostics;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Commands
{
    /// <summary>
    /// GenerateBOM 命令 — 带UI界面的BOM命令。
    /// </summary>
    public class BOMCommand : Rhino.Commands.Command
    {
        public override string EnglishName => "BOM";
        public override string LocalName => "BOM";

        private DiagnosticsLogger _logger;

        /// <summary>
        /// 保持主窗口引用，防止被垃圾回收。
        /// </summary>
        private static RhinoBOMPlugin.UI.MainForm _mainForm;

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            try
            {
                _logger = new DiagnosticsLogger(verbose: true);
                _logger.Info("BOMCommand", "═══ BOM 插件 v7.2 (UI版) 启动 ═══");

                // 关闭已存在的窗口（如果有）
                if (_mainForm != null)
                {
                    try { _mainForm.Close(); } catch { }
                    _mainForm = null;
                }

                // 创建并显示主窗口（非模态）
                _mainForm = new RhinoBOMPlugin.UI.MainForm(doc);
                _mainForm.Show();

                return Result.Success;
            }
            catch (Exception ex)
            {
                _logger?.Error("BOMCommand", $"命令执行异常: {ex.Message}\n{ex.StackTrace}");
                try
                {
                    MessageBox.Show($"错误: {ex.Message}", "BOM插件",
                        MessageBoxButtons.OK, MessageBoxType.Error);
                }
                catch
                {
                    RhinoApp.WriteLine($"[BOM] 严重错误: {ex.Message}");
                }
                return Result.Failure;
            }
        }

        private IAnalysisPipeline BuildPipeline()
        {
            return Infrastructure.PipelineFactory.Create(_logger);
        }
    }
}
