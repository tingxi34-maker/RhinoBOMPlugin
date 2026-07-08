// ============================================================================
// ConfigPanel.cs
// 参数配置面板 — 包含分类阈值、标准厚度表、导出设置
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eto.Drawing;
using Eto.Forms;
using Newtonsoft.Json;
using RhinoBOMPlugin.Infrastructure;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.UI.Controls
{
    /// <summary>
    /// 参数配置面板。
    /// </summary>
    public class ConfigPanel : Panel
    {
        private const string ConfigFileName = "config.json";

        private readonly NumericStepper _panelVolumeThreshold;
        private readonly NumericStepper _hardwareVolumeThreshold;
        private readonly NumericStepper _greyZoneEdgeThreshold;
        private readonly NumericStepper _snapTolerance;
        private readonly CheckBox _includeUnitInfo;

        // 标准厚度表
        private readonly GridView _thicknessGrid;
        private readonly List<StandardThickness> _thicknessList;

        public AppConfig Configuration { get; private set; }

        public ConfigPanel()
        {
            _panelVolumeThreshold = new NumericStepper { MinValue = 0, MaxValue = 10000000, Increment = 10000, Value = 500000 };
            _hardwareVolumeThreshold = new NumericStepper { MinValue = 0, MaxValue = 1000000, Increment = 10000, Value = 50000 };
            _greyZoneEdgeThreshold = new NumericStepper { MinValue = 10, MaxValue = 200, Increment = 5, Value = 80 };
            _snapTolerance = new NumericStepper { MinValue = 0.1, MaxValue = 5.0, Increment = 0.1, DecimalPlaces = 1, Value = 0.5 };
            _includeUnitInfo = new CheckBox { Text = "在 Excel 中包含单位信息" };

            // 初始化厚度表
            _thicknessList = new ThicknessConfig().StandardThicknesses;
            _thicknessGrid = CreateThicknessGrid();

            // 分类阈值组
            var classificationGroup = new GroupBox
            {
                Text = "分类阈值",
                Content = new TableLayout
                {
                    Padding = 10,
                    Spacing = new Size(10, 5),
                    Rows =
                    {
                        new TableRow(new TableCell(new Label { Text = "板件最小体积 (mm³):", Width = 180 }, false), new TableCell(_panelVolumeThreshold, false)),
                        new TableRow(new TableCell(new Label { Text = "五金件最大体积 (mm³):", Width = 180 }, false), new TableCell(_hardwareVolumeThreshold, false)),
                        new TableRow(new TableCell(new Label { Text = "灰色地带边长阈值 (mm):", Width = 180 }, false), new TableCell(_greyZoneEdgeThreshold, false))
                    }
                }
            };

            // 板厚设置组
            var addThicknessBtn = new Button { Text = "添加厚度", Width = 100 };
            addThicknessBtn.Click += (s, e) => OnAddThickness();

            var removeThicknessBtn = new Button { Text = "删除选中", Width = 100 };
            removeThicknessBtn.Click += (s, e) => OnRemoveThickness();

            var thicknessGroup = new GroupBox
            {
                Text = "板厚设置",
                Content = new TableLayout
                {
                    Padding = 10,
                    Spacing = new Size(10, 5),
                    Rows =
                    {
                        new TableRow(new TableCell(new Label { Text = "吸附容差 (mm):", Width = 180 }, false), new TableCell(_snapTolerance, false)),
                        new TableRow(new TableCell(new Label { Text = "标准厚度表:", Width = 180 }, false), null),
                        new TableRow(new TableCell(_thicknessGrid, true)),
                        new TableRow(null, new TableCell(new StackLayout
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 10,
                            Items = { addThicknessBtn, removeThicknessBtn }
                        }, false))
                    }
                }
            };

            // 导出设置组
            var exportGroup = new GroupBox
            {
                Text = "导出设置",
                Content = new TableLayout
                {
                    Padding = 10,
                    Rows = { _includeUnitInfo }
                }
            };

            Content = new StackLayout
            {
                Padding = 10,
                Spacing = 15,
                Items = { classificationGroup, thicknessGroup, exportGroup, new StackLayoutItem(null, true) }
            };

            LoadConfiguration();
        }

        /// <summary>
        /// 创建标准厚度表 GridView。
        /// </summary>
        private GridView CreateThicknessGrid()
        {
            var grid = new GridView
            {
                DataStore = _thicknessList,
                GridLines = GridLines.Both,
                ShowHeader = true,
                Height = 200
            };

            grid.Columns.Add(new GridColumn
            {
                HeaderText = "厚度 (mm)",
                Width = 80,
                DataCell = new TextBoxCell
                {
                    Binding = Binding.Property<StandardThickness, string>(t => t.Thickness.ToString("F1"))
                }
            });

            grid.Columns.Add(new GridColumn
            {
                HeaderText = "适用材质",
                Width = 150,
                DataCell = new TextBoxCell
                {
                    Binding = Binding.Property<StandardThickness, string>(t => GetMaterialsText(t.Materials))
                }
            });

            grid.Columns.Add(new GridColumn
            {
                HeaderText = "分类",
                Width = 60,
                DataCell = new TextBoxCell
                {
                    Binding = Binding.Property<StandardThickness, string>(t => t.IsFalseEdge ? "假边" : "单板")
                }
            });

            grid.Columns.Add(new GridColumn
            {
                HeaderText = "假边组成",
                Width = 100,
                DataCell = new TextBoxCell
                {
                    Binding = Binding.Property<StandardThickness, string>(t =>
                        t.IsFalseEdge && t.FalseEdgeComposition.HasValue
                        ? $"{t.FalseEdgeComposition.Value.first}+{t.FalseEdgeComposition.Value.second}mm"
                        : "-")
                }
            });

            grid.Columns.Add(new GridColumn
            {
                HeaderText = "描述",
                Width = 200,
                DataCell = new TextBoxCell
                {
                    Binding = Binding.Property<StandardThickness, string>(t => t.Description ?? "")
                }
            });

            return grid;
        }

        /// <summary>
        /// 获取材质显示文本。
        /// </summary>
        private static string GetMaterialsText(MaterialType materials)
        {
            var list = new List<string>();
            if ((materials & MaterialType.MDF) != 0) list.Add("密度板");
            if ((materials & MaterialType.ParticleBoard) != 0) list.Add("刨花板");
            if ((materials & MaterialType.Plywood) != 0) list.Add("多层板");
            return string.Join("/", list);
        }

        /// <summary>
        /// 添加新厚度。
        /// </summary>
        private void OnAddThickness()
        {
            var dialog = new Dialog<bool>
            {
                Title = "添加标准厚度",
                Width = 400,
                Height = 300,
                Resizable = false
            };

            var thicknessInput = new NumericStepper { MinValue = 0.1, MaxValue = 100, Increment = 0.1, DecimalPlaces = 1, Value = 18 };
            var mdfCheck = new CheckBox { Text = "密度板 (MDF)", Checked = true };
            var pbCheck = new CheckBox { Text = "刨花板 (PB)", Checked = false };
            var plyCheck = new CheckBox { Text = "多层板", Checked = false };
            var falseEdgeCheck = new CheckBox { Text = "假边工艺" };
            var firstThickness = new NumericStepper { MinValue = 0.1, MaxValue = 50, Increment = 0.1, DecimalPlaces = 1, Value = 12, Enabled = false };
            var secondThickness = new NumericStepper { MinValue = 0.1, MaxValue = 50, Increment = 0.1, DecimalPlaces = 1, Value = 18, Enabled = false };

            falseEdgeCheck.CheckedChanged += (s, e) =>
            {
                firstThickness.Enabled = falseEdgeCheck.Checked ?? false;
                secondThickness.Enabled = falseEdgeCheck.Checked ?? false;
            };

            var okBtn = new Button { Text = "确定", Width = 80 };
            okBtn.Click += (s, e) => { dialog.Close(true); };

            var cancelBtn = new Button { Text = "取消", Width = 80 };
            cancelBtn.Click += (s, e) => { dialog.Close(false); };

            dialog.DefaultButton = okBtn;
            dialog.AbortButton = cancelBtn;

            dialog.Content = new TableLayout
            {
                Padding = 15,
                Spacing = new Size(5, 10),
                Rows =
                {
                    new TableRow(new Label { Text = "厚度 (mm):", Width = 100 }, thicknessInput),
                    new TableRow(new Label { Text = "适用材质:" }, new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Items = { mdfCheck, pbCheck, plyCheck }
                    }),
                    new TableRow(null, falseEdgeCheck),
                    new TableRow(new Label { Text = "假边组成:" }, new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 5,
                        Items = { firstThickness, new Label { Text = "+" }, secondThickness, new Label { Text = "mm" } }
                    }),
                    null,
                    new TableRow(null, new StackLayout
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Items = { new StackLayoutItem(null, true), okBtn, cancelBtn }
                    })
                }
            };

            if (dialog.ShowModal(this))
            {
                double totalThickness = thicknessInput.Value;
                var materials = MaterialType.None;
                if (mdfCheck.Checked ?? false) materials |= MaterialType.MDF;
                if (pbCheck.Checked ?? false) materials |= MaterialType.ParticleBoard;
                if (plyCheck.Checked ?? false) materials |= MaterialType.Plywood;

                bool isFalseEdge = falseEdgeCheck.Checked ?? false;
                (double first, double second)? composition = isFalseEdge
                    ? ((double first, double second)?)(firstThickness.Value, secondThickness.Value)
                    : null;

                string description = isFalseEdge
                    ? $"{firstThickness.Value}+{secondThickness.Value}={totalThickness}mm 假边工艺"
                    : $"{totalThickness}mm {GetMaterialsText(materials)}";

                _thicknessList.Add(new StandardThickness
                {
                    Thickness = totalThickness,
                    Materials = materials,
                    IsFalseEdge = isFalseEdge,
                    FalseEdgeComposition = composition,
                    Description = description
                });

                _thicknessGrid.DataStore = null;
                _thicknessGrid.DataStore = _thicknessList;
            }
        }

        /// <summary>
        /// 删除选中的厚度行。
        /// </summary>
        private void OnRemoveThickness()
        {
            if (_thicknessGrid.SelectedItem is StandardThickness selected)
            {
                _thicknessList.Remove(selected);
                _thicknessGrid.DataStore = null;
                _thicknessGrid.DataStore = _thicknessList;
            }
            else
            {
                MessageBox.Show(this, "请先选择要删除的厚度行。", "提示", MessageBoxButtons.OK, MessageBoxType.Information);
            }
        }

        public void SaveConfiguration()
        {
            try
            {
                var config = BuildConfiguration();
                var json = JsonConvert.SerializeObject(config, Formatting.Indented);
                var configDir = GetConfigDirectory();
                if (!Directory.Exists(configDir)) Directory.CreateDirectory(configDir);
                var configPath = Path.Combine(configDir, ConfigFileName);
                File.WriteAllText(configPath, json);
                Configuration = config;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"保存配置失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxType.Error);
            }
        }

        public void LoadConfiguration()
        {
            try
            {
                var configPath = Path.Combine(GetConfigDirectory(), ConfigFileName);
                if (!File.Exists(configPath)) { LoadDefaultConfiguration(); return; }
                var json = File.ReadAllText(configPath);
                var config = JsonConvert.DeserializeObject<AppConfig>(json);
                if (config != null) ApplyConfiguration(config);
                else LoadDefaultConfiguration();
            }
            catch (Exception ex)
            {
                Rhino.RhinoApp.WriteLine($"[ConfigPanel] 加载配置失败，使用默认值：{ex.Message}");
                LoadDefaultConfiguration();
            }
        }

        public void ApplyConfiguration(AppConfig config)
        {
            if (config?.Classification != null)
            {
                _panelVolumeThreshold.Value = config.Classification.PanelVolumeThreshold;
                _hardwareVolumeThreshold.Value = config.Classification.HardwareVolumeThreshold;
                _greyZoneEdgeThreshold.Value = config.Classification.GreyZoneEdgeThreshold;
            }
            if (config?.Thickness != null)
            {
                _snapTolerance.Value = config.Thickness.SnapTolerance;
            }
            if (config?.Export != null)
            {
                _includeUnitInfo.Checked = config.Export.IncludeUnitInfo;
            }
            Configuration = config;
        }

        public AppConfig BuildConfiguration()
        {
            var config = Configuration ?? new AppConfig();
            config.Classification = new ClassificationConfig
            {
                PanelVolumeThreshold = _panelVolumeThreshold.Value,
                HardwareVolumeThreshold = _hardwareVolumeThreshold.Value,
                GreyZoneEdgeThreshold = _greyZoneEdgeThreshold.Value
            };
            config.Thickness = new ThicknessConfig
            {
                SnapTolerance = _snapTolerance.Value,
                StandardThicknesses = _thicknessList
            };
            config.Export = new ExportConfig
            {
                IncludeUnitInfo = _includeUnitInfo.Checked ?? false
            };
            return config;
        }

        private static string GetConfigDirectory()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RhinoBOMPlugin");
        }

        private void LoadDefaultConfiguration()
        {
            _panelVolumeThreshold.Value = 500000;
            _hardwareVolumeThreshold.Value = 50000;
            _greyZoneEdgeThreshold.Value = 80;
            _snapTolerance.Value = 0.5;
            _includeUnitInfo.Checked = false;
        }
    }
}
