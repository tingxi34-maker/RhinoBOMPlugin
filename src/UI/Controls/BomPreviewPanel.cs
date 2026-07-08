// ============================================================================
// BomPreviewPanel.cs
// BOM 预览面板（简化版）
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Eto.Drawing;
using Eto.Forms;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.UI.Controls
{
    /// <summary>
    /// BOM 预览面板。
    /// </summary>
    public class BomPreviewPanel : Panel
    {
        private readonly TabControl _tabControl;
        private readonly GridView _panelGrid;
        private readonly GridView _hardwareGrid;
        private readonly Label _summaryLabel;

        private List<PanelInfo> _panels;
        private List<HardwareInfo> _hardwareItems;

        public BomPreviewPanel()
        {
            _panelGrid = CreatePanelGrid();
            _hardwareGrid = CreateHardwareGrid();

            // 双击板件行时触发定位事件
            _panelGrid.MouseDoubleClick += (s, e) => OnPanelDoubleClick();

            _tabControl = new TabControl
            {
                Pages =
                {
                    new TabPage { Text = "板件清单", Content = _panelGrid },
                    new TabPage { Text = "五金件清单", Content = _hardwareGrid }
                }
            };

            _summaryLabel = new Label
            {
                Text = "板件: 0  五金件: 0",
                Height = 30,
                VerticalAlignment = VerticalAlignment.Center
            };

            Content = new StackLayout
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Items =
                {
                    new StackLayoutItem(_tabControl, true),
                    _summaryLabel
                }
            };
        }

        public void SetData(List<PanelInfo> panels, List<HardwareInfo> hardwareItems)
        {
            _panels = panels ?? new List<PanelInfo>();
            _hardwareItems = hardwareItems ?? new List<HardwareInfo>();
            RefreshPanelGrid();
            RefreshHardwareGrid();
            UpdateSummary();
        }

        public List<PanelInfo> GetPanels() => _panels;
        public List<HardwareInfo> GetHardwareItems() => _hardwareItems;

        /// <summary>
        /// 获取板件类型的显示文本。
        /// </summary>
        private static string GetPanelTypeText(PanelInfo panel)
        {
            if (panel == null) return "";
            switch (panel.Type)
            {
                case PanelType.Arc: return "折弯";
                case PanelType.FalseEdge: return "假边";
                case PanelType.Unknown: return "异常";
                default: return "平板";
            }
        }

        /// <summary>
        /// 双击板件行时触发，用于定位到 Rhino 中的对象。
        /// </summary>
        public event Action<PanelInfo> PanelDoubleClick;

        private void OnPanelDoubleClick()
        {
            if (_panelGrid.SelectedRow < 0 || _panelGrid.SelectedRow >= _panels.Count) return;
            var panel = _panels[_panelGrid.SelectedRow];
            PanelDoubleClick?.Invoke(panel);
        }

        private GridView CreatePanelGrid()
        {
            var grid = new GridView
            {
                GridLines = GridLines.Both,
                ShowHeader = true
            };

            grid.Columns.Add(new GridColumn { HeaderText = "序号", Width = 50, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => (_panels.IndexOf(r) + 1).ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "部件名称", Width = 120, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.Name ?? "") } });
            grid.Columns.Add(new GridColumn { HeaderText = "类型", Width = 60, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => GetPanelTypeText(r)) } });
            grid.Columns.Add(new GridColumn { HeaderText = "材质", Width = 80, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.Material ?? "") } });
            grid.Columns.Add(new GridColumn { HeaderText = "长度", Width = 70, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => Math.Round(r.Length, 1).ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "宽度", Width = 70, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => Math.Round(r.Width, 1).ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "厚度", Width = 70, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => Math.Round(r.Thickness, 1).ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "数量", Width = 60, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.Quantity.ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "密度", Width = 70, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.Density > 0 ? r.Density.ToString("F0") : "700") } });
            grid.Columns.Add(new GridColumn { HeaderText = "封边用量", Width = 80, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.EdgeBanding != null ? (r.EdgeBanding.TotalLength / 1000.0).ToString("F2") + "m" : "0") } });
            grid.Columns.Add(new GridColumn { HeaderText = "重量", Width = 70, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => (r.Length * r.Width * r.Thickness / 1000000000.0 * 700 * r.Quantity).ToString("F2") + "kg") } });
            grid.Columns.Add(new GridColumn { HeaderText = "所属块", Width = 100, DataCell = new TextBoxCell { Binding = Binding.Property<PanelInfo, string>(r => r.BlockName ?? "/") } });

            return grid;
        }

        private void RefreshPanelGrid()
        {
            _panelGrid.DataStore = _panels;
        }

        private GridView CreateHardwareGrid()
        {
            var grid = new GridView
            {
                GridLines = GridLines.Both,
                ShowHeader = true
            };

            grid.Columns.Add(new GridColumn { HeaderText = "序号", Width = 50, DataCell = new TextBoxCell { Binding = Binding.Property<HardwareInfo, string>(r => (_hardwareItems.IndexOf(r) + 1).ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "名称", Width = 120, DataCell = new TextBoxCell { Binding = Binding.Property<HardwareInfo, string>(r => r.Name ?? "") } });
            grid.Columns.Add(new GridColumn { HeaderText = "规格", Width = 120, DataCell = new TextBoxCell { Binding = Binding.Property<HardwareInfo, string>(r => r.Specification ?? "") } });
            grid.Columns.Add(new GridColumn { HeaderText = "数量", Width = 60, DataCell = new TextBoxCell { Binding = Binding.Property<HardwareInfo, string>(r => r.Quantity.ToString()) } });
            grid.Columns.Add(new GridColumn { HeaderText = "体积(mm³)", Width = 100, DataCell = new TextBoxCell { Binding = Binding.Property<HardwareInfo, string>(r => Math.Round(r.Volume, 1).ToString()) } });

            return grid;
        }

        private void RefreshHardwareGrid()
        {
            _hardwareGrid.DataStore = _hardwareItems;
        }

        private void UpdateSummary()
        {
            int panelCount = _panels?.Count ?? 0;
            int hardwareCount = _hardwareItems?.Count ?? 0;
            int totalPanels = _panels?.Sum(p => p.Quantity) ?? 0;
            int totalHardware = _hardwareItems?.Sum(h => h.Quantity) ?? 0;
            _summaryLabel.Text = $"板件: {panelCount} 种 ({totalPanels} 块)  五金件: {hardwareCount} 种 ({totalHardware} 件)";
        }
    }
}
