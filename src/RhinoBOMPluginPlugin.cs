// ============================================================================
// RhinoBOMPlugin.cs
// Rhino 插件入口类 — 插件初始化和生命周期管理
//
// 此类继承自 Rhino.PlugIns.PlugIn，是 Rhino 加载插件时的入口点。
// Rhino 会在启动时自动发现并实例化此类。
//
// 运行环境: Rhino 7.38 / .NET Framework 4.8
// 版本: v7.0
// ============================================================================

using System;
using System.IO;
using Rhino;
using Rhino.PlugIns;

namespace RhinoBOMPlugin
{
    /// <summary>
    /// RhinoBOMPlugin 插件入口类。
    /// <para>
    /// 继承自 <see cref="PlugIn"/>，负责插件初始化、资源管理和生命周期控制。
    /// Rhino 在加载插件时会自动调用 <see cref="OnLoad"/> 方法。
    /// </para>
    /// </summary>
    public class RhinoBOMPluginPlugin : PlugIn
    {
        /// <summary>
        /// 插件单例实例。
        /// </summary>
        public static RhinoBOMPluginPlugin Instance { get; private set; }

        /// <summary>
        /// 构造函数 — Rhino 自动调用。
        /// </summary>
        public RhinoBOMPluginPlugin()
        {
            Instance = this;
        }

        /// <summary>
        /// 插件加载时调用 — 初始化资源。
        /// </summary>
        /// <param name="errorMessage">如果加载失败，设置错误信息。</param>
        /// <returns>LoadReturnCode 表示加载结果。</returns>
        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            try
            {
                RhinoApp.WriteLine("[RhinoBOM] 插件已加载（命令: BOM）");

                // 尝试加载工具栏
                LoadToolbar();

                return LoadReturnCode.Success;
            }
            catch (Exception ex)
            {
                errorMessage = $"插件初始化失败: {ex.Message}";
                RhinoApp.WriteLine($"[RhinoBOM] 加载失败: {ex.Message}");
                return LoadReturnCode.ErrorNoDialog;
            }
        }

        /// <summary>
        /// 加载工具栏文件。
        /// </summary>
        private void LoadToolbar()
        {
            try
            {
                // 获取插件所在目录
                var assemblyPath = typeof(RhinoBOMPluginPlugin).Assembly.Location;
                var pluginDir = Path.GetDirectoryName(assemblyPath);
                var ruiPath = Path.Combine(pluginDir, "RhinoBOM.rui");

                if (File.Exists(ruiPath))
                {
                    // 使用Rhino命令加载工具栏
                    RhinoApp.RunScript($"_-ToolbarOptions \"{ruiPath}\" _Load", true);
                    RhinoApp.WriteLine($"[RhinoBOM] 工具栏已加载: {ruiPath}");
                }
                else
                {
                    // 尝试在插件源代码目录查找
                    var sourceDir = Path.GetDirectoryName(pluginDir);
                    var sourceRuiPath = Path.Combine(sourceDir, "RhinoBOM.rui");
                    if (File.Exists(sourceRuiPath))
                    {
                        RhinoApp.RunScript($"_-ToolbarOptions \"{sourceRuiPath}\" _Load", true);
                        RhinoApp.WriteLine($"[RhinoBOM] 工具栏已加载: {sourceRuiPath}");
                    }
                    else
                    {
                        RhinoApp.WriteLine("[RhinoBOM] 提示: 未找到工具栏文件，请输入 BOM 命令使用插件。");
                    }
                }
            }
            catch (Exception ex)
            {
                RhinoApp.WriteLine($"[RhinoBOM] 加载工具栏失败: {ex.Message}");
            }
        }
    }
}
