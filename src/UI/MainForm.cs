// ============================================================================
// MainForm.cs
// BOM 插件主窗口（简化版）
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.DocObjects;
using Rhino.Input;
using Rhino.Input.Custom;
using RhinoBOMPlugin.Core;
using RhinoBOMPlugin.Diagnostics;
using RhinoBOMPlugin.Infrastructure;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;
using RhinoBOMPlugin.UI.Controls;

namespace RhinoBOMPlugin.UI
{
    /// <summary>
    /// BOM 插件主窗口。
    /// </summary>
    public class MainForm : Form
    {
        private readonly RhinoDoc _document;
        private readonly BomPreviewPanel _previewPanel;
        private readonly ConfigPanel _configPanel;
        private readonly Label _statusLabel;
        private readonly TabControl _mainTabControl;

        private BOMResult _bomResult;
        private List<RhinoObject> _selectedObjects;

        public MainForm(RhinoDoc document)
        {
            _document = document;

            Title = "RhinoBOM - BOM 生成工具";
            MinimumSize = new Size(600, 400);  // 更小的最小尺寸，允许灵活调整
            Size = new Size(900, 600);
            Resizable = true;
            ShowInTaskbar = true;
            Topmost = true;  // 窗口始终在最前

            _previewPanel = new BomPreviewPanel();
            _configPanel = new ConfigPanel();

            // 订阅双击定位事件
            _previewPanel.PanelDoubleClick += OnPanelLocate;

            _mainTabControl = new TabControl
            {
                Pages =
                {
                    new TabPage { Text = "BOM 预览", Content = _previewPanel },
                    new TabPage { Text = "配置", Content = _configPanel }
                }
            };

            _statusLabel = new Label { Text = "就绪", Height = 30, VerticalAlignment = VerticalAlignment.Center };

            var selectBtn = new Button { Text = "选择对象" };
            selectBtn.Click += (s, e) => OnSelectObjects();

            var analyzeBtn = new Button { Text = "分析" };
            analyzeBtn.Click += (s, e) => OnAnalyze();

            var refreshBtn = new Button { Text = "刷新数据" };
            refreshBtn.Click += (s, e) => OnRefreshData();

            var confirmBtn = new Button { Text = "确认异常板" };
            confirmBtn.Click += (s, e) => OnConfirmUnknownPanels();

            var exportBtn = new Button { Text = "导出Excel" };
            exportBtn.Click += (s, e) => OnExport();

            var saveConfigBtn = new Button { Text = "保存配置" };
            saveConfigBtn.Click += (s, e) => OnSaveConfig();

            var toolBar = new StackLayout
            {
                Orientation = Orientation.Horizontal,
                Padding = 10,
                Spacing = 10,
                Items = { selectBtn, analyzeBtn, refreshBtn, confirmBtn, new StackLayoutItem(null, true), exportBtn, saveConfigBtn }
            };

            Content = new StackLayout
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Items =
                {
                    toolBar,
                    new StackLayoutItem(_mainTabControl, true),
                    _statusLabel
                }
            };
        }

        private void OnSelectObjects()
        {
            Visible = false;
            RhinoApp.WriteLine("请在Rhino中选择要分析的对象...");

            var go = new GetObject();
            go.SetCommandPrompt("选择要生成BOM的对象（Enter确认，Esc取消）");
            go.GroupSelect = true;
            go.SubObjectSelect = false;
            go.GeometryFilter = ObjectType.InstanceReference | ObjectType.Brep | ObjectType.Mesh | ObjectType.Extrusion | ObjectType.SubD;
            go.AcceptNothing(true);

            var result = go.GetMultiple(1, 0);

            if (result == GetResult.Cancel || go.ObjectCount == 0)
            {
                RhinoApp.WriteLine("未选择对象，操作取消。");
                Visible = true;
                return;
            }

            _selectedObjects = new List<RhinoObject>();
            for (int i = 0; i < go.ObjectCount; i++)
            {
                _selectedObjects.Add(go.Object(i).Object());
            }

            RhinoApp.WriteLine($"已选择 {go.ObjectCount} 个对象。");
            _statusLabel.Text = $"已选择 {go.ObjectCount} 个对象";
            Visible = true;
        }

        /// <summary>
        /// 保持进度对话框引用，防止被垃圾回收。
        /// </summary>
        private ProgressDialog _progressDialog;

        private void OnAnalyze()
        {
            if (_selectedObjects == null || _selectedObjects.Count == 0)
            {
                MessageBox.Show(this, "请先选择要分析的对象。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
                return;
            }

            _configPanel.SaveConfiguration();
            var config = _configPanel.Configuration;

            // 显示进度对话框（非模态）
            _progressDialog = new ProgressDialog();
            _progressDialog.SetStage("准备分析...");
            _progressDialog.AddLogWithTimestamp("开始BOM分析");
            _progressDialog.Show();

            IAnalysisPipeline pipeline = null;
            try
            {
                pipeline = BuildPipeline(config);

                // 创建进度回调
                var progress = new Progress<double>(value => _progressDialog.Report(value));

                // 在主线程同步执行分析（Rhino API 必须在主线程调用）
                _bomResult = pipeline.Run(_selectedObjects.ToArray(), progress, CancellationToken.None);

                _progressDialog.SetCompleted(true);
                _progressDialog.AddLogWithTimestamp("分析完成");
            }
            catch (OperationCanceledException)
            {
                _progressDialog.AddLogWithTimestamp("分析已取消");
                _progressDialog.SetCompleted(false);
            }
            catch (Exception ex)
            {
                _progressDialog.AddLogWithTimestamp($"分析失败: {ex.Message}");
                _progressDialog.SetCompleted(false);
                MessageBox.Show(this, $"分析失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxType.Error);
            }
            finally
            {
                (pipeline as IDisposable)?.Dispose();
                // 延迟关闭进度对话框，让用户看到结果
                Rhino.RhinoApp.WriteLine("[BOM] 分析完成，请查看结果");
            }

            if (_bomResult != null)
            {
                _previewPanel.SetData(_bomResult.Panels, _bomResult.HardwareItems);
                _statusLabel.Text = $"分析完成: {_bomResult.Panels?.Count ?? 0} 块板件, {_bomResult.HardwareItems?.Count ?? 0} 件五金件";
                _mainTabControl.SelectedPage = _mainTabControl.Pages[0];

                // 方案B: 重命名 Rhino 模型中的板件对象，与表格名称一致
                RenameRhinoObjects(_bomResult.Panels);
            }
        }

        /// <summary>
        /// 重命名 Rhino 模型中的板件对象，与表格名称一致。
        /// </summary>
        private void RenameRhinoObjects(List<PanelInfo> panels)
        {
            if (_document == null || panels == null || panels.Count == 0) return;

            try
            {
                int renamedCount = 0;
                foreach (var panel in panels)
                {
                    if (string.IsNullOrEmpty(panel.Id)) continue;

                    // 通过 ObjectId 查找 Rhino 对象
                    var objRef = _document.Objects.Find(new System.Guid(panel.Id));
                    if (objRef != null)
                    {
                        objRef.Attributes.Name = panel.Name;
                        objRef.CommitChanges();
                        renamedCount++;
                    }
                }

                if (renamedCount > 0)
                {
                    Rhino.RhinoApp.WriteLine($"[BOM] 已自动重命名 {renamedCount} 个板件对象");
                }
            }
            catch (Exception ex)
            {
                Rhino.RhinoApp.WriteLine($"[BOM] 重命名失败: {ex.Message}");
            }
        }

        private void OnExport()
        {
            var panels = _previewPanel.GetPanels();
            var hardwareItems = _previewPanel.GetHardwareItems();

            if ((panels == null || panels.Count == 0) && (hardwareItems == null || hardwareItems.Count == 0))
            {
                MessageBox.Show(this, "没有可导出的数据，请先执行分析。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
                return;
            }

            // 导出前重新读取 Rhino 模型中的最新名称
            RefreshPanelNamesFromModel(panels);

            var dialog = new SaveFileDialog
            {
                Title = "选择BOM导出路径",
                Filters = { new FileFilter("Excel文件 (*.xlsx)", ".xlsx") }
            };

            string defaultName = "BOM";
            if (!string.IsNullOrEmpty(_document?.Path))
            {
                defaultName = System.IO.Path.GetFileNameWithoutExtension(_document.Path);
            }
            defaultName += $"_BOM_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            dialog.FileName = defaultName;

            if (!string.IsNullOrEmpty(_document?.Path))
            {
                var dir = System.IO.Path.GetDirectoryName(_document.Path);
                if (!string.IsNullOrEmpty(dir)) dialog.Directory = new Uri(dir);
            }

            if (dialog.ShowDialog(this) != DialogResult.Ok) return;

            var outputPath = dialog.FileName;

            try
            {
                var bomResult = new BOMResult { Panels = panels, HardwareItems = hardwareItems };
                var generator = new sp06_BOMGenerator();
                generator.ExportToExcel(bomResult, outputPath).Wait();
                _statusLabel.Text = $"导出成功: {outputPath}";
                MessageBox.Show(this, $"BOM导出成功！\n\n文件: {outputPath}", "导出完成", MessageBoxButtons.OK, MessageBoxType.Information);
            }
            catch (Exception ex)
            {
                _statusLabel.Text = $"导出失败: {ex.Message}";
                MessageBox.Show(this, $"导出失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxType.Error);
            }
        }

        /// <summary>
        /// 从 Rhino 模型重新读取最新的板件名称（用户可能手动修改过）。
        /// </summary>
        private void RefreshPanelNamesFromModel(List<PanelInfo> panels)
        {
            if (_document == null || panels == null || panels.Count == 0) return;

            try
            {
                int updatedCount = 0;
                foreach (var panel in panels)
                {
                    if (string.IsNullOrEmpty(panel.Id)) continue;

                    // 通过 ObjectId 查找 Rhino 对象
                    var objRef = _document.Objects.Find(new System.Guid(panel.Id));
                    if (objRef != null)
                    {
                        string modelName = objRef.Attributes?.Name;
                        // 如果模型中有名称，且与当前面板名称不同，则更新
                        if (!string.IsNullOrEmpty(modelName) && modelName != panel.Name)
                        {
                            panel.Name = modelName;
                            updatedCount++;
                        }
                    }
                }

                if (updatedCount > 0)
                {
                    Rhino.RhinoApp.WriteLine($"[BOM] 已更新 {updatedCount} 个板件名称（从模型）");
                }
            }
            catch (Exception ex)
            {
                Rhino.RhinoApp.WriteLine($"[BOM] 更新名称失败: {ex.Message}");
            }
        }

        private void OnSaveConfig()
        {
            try
            {
                _configPanel.SaveConfiguration();
                _statusLabel.Text = "配置已保存";
                MessageBox.Show(this, "配置已保存。", "保存成功", MessageBoxButtons.OK, MessageBoxType.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"保存配置失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxType.Error);
            }
        }

        private void OnRefreshData()
        {
            if (_selectedObjects == null || _selectedObjects.Count == 0)
            {
                MessageBox.Show(this, "没有可刷新的数据，请先选择对象并执行分析。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
                return;
            }

            // 保存用户已确认的板件类型
            var confirmedTypes = new Dictionary<string, Models.PanelType>();
            var panels = _previewPanel.GetPanels();
            if (panels != null)
            {
                foreach (var panel in panels)
                {
                    // 保存非异常板的类型（用户已确认的）
                    if (panel.Type != Models.PanelType.Unknown && !string.IsNullOrEmpty(panel.Id))
                    {
                        confirmedTypes[panel.Id] = panel.Type;
                    }
                }
            }

            // 重新执行分析
            OnAnalyze();

            // 恢复用户已确认的类型
            if (confirmedTypes.Count > 0)
            {
                var newPanels = _previewPanel.GetPanels();
                if (newPanels != null)
                {
                    foreach (var panel in newPanels)
                    {
                        if (!string.IsNullOrEmpty(panel.Id) && confirmedTypes.ContainsKey(panel.Id))
                        {
                            panel.Type = confirmedTypes[panel.Id];
                        }
                    }
                    // 刷新显示
                    _previewPanel.SetData(newPanels, _previewPanel.GetHardwareItems());
                }
            }
        }

        private void OnConfirmUnknownPanels()
        {
            var panels = _previewPanel.GetPanels();
            if (panels == null || panels.Count == 0)
            {
                MessageBox.Show(this, "没有可确认的数据，请先执行分析。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
                return;
            }

            // 筛选异常板
            var unknownPanels = panels.Where(p => p.Type == Models.PanelType.Unknown).ToList();
            if (unknownPanels.Count == 0)
            {
                MessageBox.Show(this, "没有异常板需要确认。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
                return;
            }

            // 显示确认对话框
            var dialog = new Dialog<bool>
            {
                Title = "确认异常板类型",
                Width = 500,
                Height = 400,
                Resizable = true,
                Owner = this,
                Topmost = true
            };

            var typeCombo = new ComboBox { Width = 200 };
            typeCombo.Items.Add("平板");
            typeCombo.Items.Add("折弯板");
            typeCombo.Items.Add("假边板");
            typeCombo.SelectedIndex = 0;

            var panelList = new ListBox();
            foreach (var panel in unknownPanels)
            {
                panelList.Items.Add($"{panel.Name} ({panel.Length:F0}x{panel.Width:F0}x{panel.Thickness:F1})");
            }
            if (panelList.Items.Count > 0) panelList.SelectedIndex = 0;

            var okBtn = new Button { Text = "确定", Width = 80 };
            okBtn.Click += (s, e) =>
            {
                if (panelList.SelectedIndex >= 0 && panelList.SelectedIndex < unknownPanels.Count)
                {
                    var selectedPanel = unknownPanels[panelList.SelectedIndex];
                    var selectedType = typeCombo.SelectedIndex;

                    switch (selectedType)
                    {
                        case 0: // 平板
                            selectedPanel.Type = Models.PanelType.Flat;
                            selectedPanel.IsStandardThickness = true;
                            break;
                        case 1: // 折弯板
                            selectedPanel.Type = Models.PanelType.Arc;
                            break;
                        case 2: // 假边板
                            selectedPanel.Type = Models.PanelType.FalseEdge;
                            selectedPanel.IsFalseEdge = true;
                            break;
                    }

                    // 刷新显示
                    _previewPanel.SetData(panels, _previewPanel.GetHardwareItems());
                    _statusLabel.Text = $"已确认：{selectedPanel.Name}";
                }
            };

            var closeBtn = new Button { Text = "关闭", Width = 80 };
            closeBtn.Click += (s, e) => dialog.Close(false);

            dialog.DefaultButton = okBtn;
            dialog.AbortButton = closeBtn;

            dialog.Content = new StackLayout
            {
                Padding = 15,
                Spacing = 10,
                Items =
                {
                    new Label { Text = "异常板列表:" },
                    new StackLayoutItem(panelList, true),
                    new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Items = { new Label { Text = "设置为:" }, typeCombo }
                    },
                    new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Items = { new StackLayoutItem(null, true), okBtn, closeBtn }
                    }
                }
            };

            dialog.ShowModal(this);
        }

        /// <summary>
        /// 双击表格行时，在 Rhino 中高亮定位对应的板件。
        /// </summary>
        private void OnPanelLocate(PanelInfo panel)
        {
            if (_document == null || panel == null || string.IsNullOrEmpty(panel.Id)) return;

            try
            {
                var objRef = _document.Objects.Find(new System.Guid(panel.Id));
                if (objRef != null)
                {
                    // 选中对象
                    objRef.Select(true);
                    // 刷新视图
                    _document.Views.Redraw();

                    _statusLabel.Text = $"已定位：{panel.Name}（已在Rhino中高亮）";
                    Rhino.RhinoApp.WriteLine($"[BOM] 已定位板件：{panel.Name}");
                }
                else
                {
                    MessageBox.Show(this, $"找不到对应的模型对象：{panel.Name}", "定位失败", MessageBoxButtons.OK, MessageBoxType.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"定位失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxType.Error);
            }
        }

        private IAnalysisPipeline BuildPipeline(AppConfig config)
        {
            return Infrastructure.PipelineFactory.Create(appConfig: config);
        }
    }
}
