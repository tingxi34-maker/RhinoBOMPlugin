// ============================================================================
// SP-06 BOM 生成器与 Excel 导出 — 核心实现
// 文件: sp06-BOMGenerator.cs
// 版本: v7.0
// 日期: 2026-07-02
//
// 依赖: SP-01 (数据模型/接口)
// 实现接口: IBOMGenerator (来自 SP-01)
//
// 功能:
//   Generate       — 将分类后的板件/五金数据组装为完整 BOMResult
//   ExportToExcel  — 四 Sheet 导出（板件/五金/校验/汇总），使用 ClosedXML
//
// Sheet 列定义 (SP-06 §3.2):
//   Sheet 1 板件清单: 序号|工艺编码|部件类型|材质|长度|宽度|厚度|数量|所属块|封边
//   Sheet 2 五金件清单: 序号|名称|规格|数量|关联板件|体积(mm³)
//   Sheet 3 校验报告: 序号|错误码|严重度|描述
//   Sheet 4 汇总信息: 项目|值
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// SP-06 BOM 生成器 — 实现 <see cref="IBOMGenerator"/>。
    /// <para>
    /// 将分类后的板件/五金数据组装为完整 <see cref="BOMResult"/>，
    /// 并通过 ClosedXML 导出为 Excel 文件（四 Sheet：板件清单/五金件清单/校验报告/汇总信息）。
    /// </para>
    ///
    /// <para><b>使用示例：</b></para>
    /// <code>
    /// var generator = new sp06_BOMGenerator();
    /// var bom = generator.Generate(panels, hardware);
    /// await generator.ExportToExcel(bom, @"C:\output\bom.xlsx");
    /// </code>
    /// </summary>
    public class sp06_BOMGenerator : IBOMGenerator
    {
        // ====================================================================
        // 常量
        // ====================================================================

        /// <summary>日志标签</summary>
        private const string SRC = "sp06-BOMGenerator";

        /// <summary>插件版本号</summary>
        private const string PluginVersion = "7.0.0";

        // ====================================================================
        // Generate — 组装 BOM 结果
        // ====================================================================

        /// <summary>
        /// 将分类后的板件/五金数据组装为完整 <see cref="BOMResult"/>。
        /// </summary>
        /// <param name="panels">板件列表。</param>
        /// <param name="hardware">五金件列表。</param>
        /// <returns>完整的 BOM 结果对象。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="panels"/> 或
        /// <paramref name="hardware"/> 为 null。</exception>
        public BOMResult Generate(List<PanelInfo> panels, List<HardwareInfo> hardware)
        {
            if (panels == null)
                throw new ArgumentNullException(nameof(panels));
            if (hardware == null)
                throw new ArgumentNullException(nameof(hardware));

            var bom = new BOMResult
            {
                Panels = panels,
                HardwareItems = hardware,
                GeneratedAt = DateTime.Now,
                PluginVersion = PluginVersion,
                PanelRows = new List<BOMRow>(),
                HardwareRows = new List<BOMRow>()
            };

            // 生成板件行项目
            GeneratePanelRows(panels, bom.PanelRows);

            // 生成五金行项目
            GenerateHardwareRows(hardware, bom.HardwareRows);

            return bom;
        }

        // ====================================================================
        // ExportToExcel — 四 Sheet 导出
        // ====================================================================

        /// <summary>
        /// 导出 BOM 结果到 Excel 文件。
        /// <para>
        /// 生成 4 个 Sheet：
        /// <list type="bullet">
        /// <item>板件清单 — 序号/工艺编码/部件类型/材质/尺寸/数量/所属块/封边</item>
        /// <item>五金件清单 — 序号/名称/规格/数量/关联板件/体积</item>
        /// <item>校验报告 — 序号/错误码/严重度/描述</item>
        /// <item>汇总信息 — 模型单位/转换因子/板件数/五金数/校验统计/耗时</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="bom">BOM 结果对象。</param>
        /// <param name="filePath">目标文件路径（.xlsx）。</param>
        /// <returns>异步任务。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="bom"/> 或
        /// <paramref name="filePath"/> 为 null。</exception>
        public Task ExportToExcel(BOMResult bom, string filePath)
        {
            if (bom == null)
                throw new ArgumentNullException(nameof(bom));
            if (string.IsNullOrEmpty(filePath))
                throw new ArgumentNullException(nameof(filePath));

            // ClosedXML 为同步 API，直接执行后返回已完成 Task
            ExportToExcelInternal(bom, filePath);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Excel 导出内部实现（同步，ClosedXML API）。
        /// </summary>
        private void ExportToExcelInternal(BOMResult bom, string filePath)
        {
            using (var workbook = new XLWorkbook())
            {
                // ── Sheet 1: 板件清单 ──
                ExportPanelSheet(workbook, bom);

                // ── Sheet 2: 五金件清单 ──
                ExportHardwareSheet(workbook, bom);

                // ── Sheet 3: 校验报告 ──
                ExportValidationSheet(workbook, bom);

                // ── Sheet 4: 汇总信息 ──
                ExportSummarySheet(workbook, bom);

                workbook.SaveAs(filePath);
            }
        }

        // ====================================================================
        // Sheet 1 — 板件清单
        // ====================================================================

        /// <summary>
        /// 导出板件清单 Sheet — 按所属块分组，同尺寸合并。
        /// <para>
        /// 列: A=序号 | B=部件名称 | C=材质 | D=长度(mm) | E=宽度(mm) |
        /// F=厚度(mm) | G=数量 | H=密度(kg/m³) | I=封边用量(m) | J=重量(kg) | K=所属块
        /// </para>
        /// </summary>
        private void ExportPanelSheet(XLWorkbook workbook, BOMResult bom)
        {
            var sheet = workbook.AddWorksheet("板件清单");
            var panels = bom.Panels ?? new List<PanelInfo>();

            // 表头
            string[] headers = {
                "序号", "部件名称", "材质",
                "长度(mm)", "宽度(mm)", "厚度(mm)",
                "数量", "密度(kg/m³)", "封边用量(m)", "重量(kg)", "所属块"
            };

            for (int i = 0; i < headers.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.LightBlue;
            }

            // 按块分组 → 同尺寸合并
            var groupedRows = BuildGroupedPanelRows(panels);

            // 数据行
            int seq = 1;
            int rowIndex = 0;
            while (rowIndex < groupedRows.Count)
            {
                var currentGroup = groupedRows[rowIndex];
                string currentBlock = currentGroup.BlockName;

                // 找出同一所属块的所有连续行
                int blockStart = rowIndex;
                int blockEnd = rowIndex;
                while (blockEnd < groupedRows.Count && groupedRows[blockEnd].BlockName == currentBlock)
                {
                    blockEnd++;
                }
                int rowCount = blockEnd - blockStart;
                int firstDataRow = rowIndex + 2;  // 数据行起始（跳过表头）
                int lastDataRow = firstDataRow + rowCount - 1;

                // 写入所有行数据
                for (int j = 0; j < rowCount; j++)
                {
                    var grp = groupedRows[rowIndex + j];
                    int row = firstDataRow + j;

                    sheet.Cell(row, 2).Value = grp.Name;                           // B: 部件名称
                    sheet.Cell(row, 3).Value = grp.Material ?? "";                 // C: 材质
                    sheet.Cell(row, 4).Value = Math.Round(grp.Length, 1);          // D: 长度
                    sheet.Cell(row, 5).Value = Math.Round(grp.Width, 1);           // E: 宽度
                    sheet.Cell(row, 6).Value = Math.Round(grp.Thickness, 1);       // F: 厚度
                    sheet.Cell(row, 7).Value = grp.Quantity;                       // G: 数量
                    sheet.Cell(row, 8).Value = grp.Density;                        // H: 密度
                    sheet.Cell(row, 9).Value = grp.EdgeBandingMeters;              // I: 封边用量(m)
                    sheet.Cell(row, 10).Value = grp.TotalWeightKg;                 // J: 重量(kg)
                }

                // 合并序号列 (A列)
                if (rowCount > 1)
                {
                    sheet.Range($"A{firstDataRow}:A{lastDataRow}").Row(1).Cell(1).Value = seq;
                    sheet.Range($"A{firstDataRow}:A{lastDataRow}").Merge();
                }
                else
                {
                    sheet.Cell(firstDataRow, 1).Value = seq;
                }

                // 合并所属块列 (K列)
                if (rowCount > 1)
                {
                    sheet.Range($"K{firstDataRow}:K{lastDataRow}").Row(1).Cell(1).Value = currentBlock;
                    sheet.Range($"K{firstDataRow}:K{lastDataRow}").Merge();
                }
                else
                {
                    sheet.Cell(firstDataRow, 11).Value = currentBlock;
                }

                seq++;
                rowIndex = blockEnd;
            }

            // 自动列宽
            sheet.Columns().AdjustToContents();
        }

        /// <summary>
        /// 按所属块分组，同尺寸板件合并，生成行数据。
        /// </summary>
        private static List<GroupedPanelRow> BuildGroupedPanelRows(List<PanelInfo> panels)
        {
            var result = new List<GroupedPanelRow>();

            // 按块名分组，保持原始顺序
            var blockGroups = panels
                .GroupBy(p => p.BlockName ?? "未命名")
                .OrderBy(g => panels.FindIndex(p => (p.BlockName ?? "未命名") == g.Key));

            foreach (var blockGroup in blockGroups)
            {
                string blockName = blockGroup.Key;
                // 未命中的块显示 "/"
                string displayBlockName = (blockName == "未命名") ? "/" : blockName;

                // 块内按尺寸 (L, W, T) 分组
                var sizeGroups = blockGroup
                    .GroupBy(p => new {
                        L = Math.Round(p.Length, 1),
                        W = Math.Round(p.Width, 1),
                        T = Math.Round(p.Thickness, 1)
                    });

                int partIndex = 0;
                foreach (var sizeGroup in sizeGroups)
                {
                    partIndex++;
                    var representative = sizeGroup.First();
                    int totalQty = sizeGroup.Sum(p => p.Quantity);

                    // 计算单件封边用量
                    double edgeBandingMeters = GetEdgeBandingMeters(representative.EdgeBanding);

                    // 计算单件重量 × 数量 = 总重量
                    double singleWeight = CalculatePanelWeight(representative);
                    double totalWeight = singleWeight * totalQty;

                    result.Add(new GroupedPanelRow
                    {
                        Name = $"{blockName}{partIndex}",
                        Material = representative.Material,
                        Length = sizeGroup.Key.L,
                        Width = sizeGroup.Key.W,
                        Thickness = sizeGroup.Key.T,
                        Quantity = totalQty,
                        Density = representative.Density > 0 ? representative.Density : DefaultWoodDensity,
                        EdgeBandingMeters = edgeBandingMeters,
                        TotalWeightKg = totalWeight,
                        BlockName = displayBlockName
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// 分组后的板件行数据。
        /// </summary>
        private class GroupedPanelRow
        {
            public string Name { get; set; }
            public string Material { get; set; }
            public double Length { get; set; }
            public double Width { get; set; }
            public double Thickness { get; set; }
            public int Quantity { get; set; }
            public double Density { get; set; }
            public double EdgeBandingMeters { get; set; }
            public double TotalWeightKg { get; set; }
            public string BlockName { get; set; }
        }

        // ====================================================================
        // Sheet 2 — 五金件清单
        // ====================================================================

        /// <summary>
        /// 导出五金件清单 Sheet（SP-06 §3.2 Sheet 2）。
        /// <para>
        /// 列: A=序号 | B=名称 | C=规格 | D=数量 | E=关联板件 | F=体积(mm³)
        /// </para>
        /// </summary>
        private void ExportHardwareSheet(XLWorkbook workbook, BOMResult bom)
        {
            var sheet = workbook.AddWorksheet("五金件清单");
            var hardwareItems = bom.HardwareItems ?? new List<HardwareInfo>();

            // 表头
            string[] headers = {
                "序号", "名称", "规格", "数量", "关联板件", "体积(mm³)"
            };

            for (int i = 0; i < headers.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.LightGreen;
            }

            // 数据行
            for (int i = 0; i < hardwareItems.Count; i++)
            {
                var hw = hardwareItems[i];
                int row = i + 2;

                sheet.Cell(row, 1).Value = i + 1;                                     // A: 序号
                sheet.Cell(row, 2).Value = hw.Name ?? "";                             // B: 名称
                sheet.Cell(row, 3).Value = hw.Specification ?? "";                    // C: 规格
                sheet.Cell(row, 4).Value = hw.Quantity;                                // D: 数量

                // E: 关联板件（逗号分隔）
                string associatedPanels = "";
                if (hw.AssociatedPanelIds != null && hw.AssociatedPanelIds.Count > 0)
                {
                    associatedPanels = string.Join(", ", hw.AssociatedPanelIds);
                }
                sheet.Cell(row, 5).Value = associatedPanels;

                sheet.Cell(row, 6).Value = Math.Round(hw.Volume, 1);                  // F: 体积
            }

            // 自动列宽
            sheet.Columns().AdjustToContents();
        }

        // ====================================================================
        // Sheet 3 — 校验报告
        // ====================================================================

        /// <summary>
        /// 导出校验报告 Sheet（SP-06 §3.2 Sheet 3）。
        /// <para>
        /// 列: A=序号 | B=错误码 | C=严重度 | D=描述
        /// </para>
        /// </summary>
        private void ExportValidationSheet(XLWorkbook workbook, BOMResult bom)
        {
            var sheet = workbook.AddWorksheet("校验报告");

            // 表头
            string[] headers = { "序号", "错误码", "严重度", "描述" };

            for (int i = 0; i < headers.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.LightYellow;
            }

            // 收集所有校验问题
            var allIssues = new List<ValidationError>();

            if (bom.ValidationResults != null)
            {
                foreach (var vr in bom.ValidationResults)
                {
                    if (vr.Errors != null) allIssues.AddRange(vr.Errors);
                    if (vr.Warnings != null) allIssues.AddRange(vr.Warnings);
                    if (vr.Infos != null) allIssues.AddRange(vr.Infos);
                }
            }
            else if (bom.Validation != null)
            {
                if (bom.Validation.Errors != null) allIssues.AddRange(bom.Validation.Errors);
                if (bom.Validation.Warnings != null) allIssues.AddRange(bom.Validation.Warnings);
                if (bom.Validation.Infos != null) allIssues.AddRange(bom.Validation.Infos);
            }

            // 数据行
            for (int i = 0; i < allIssues.Count; i++)
            {
                var issue = allIssues[i];
                int row = i + 2;

                sheet.Cell(row, 1).Value = i + 1;                                    // A: 序号
                sheet.Cell(row, 2).Value = issue.Code ?? "";                         // B: 错误码
                sheet.Cell(row, 3).Value = issue.Severity.ToString();                // C: 严重度
                sheet.Cell(row, 4).Value = issue.Message ?? "";                      // D: 描述

                // 按严重度着色
                switch (issue.Severity)
                {
                    case ValidationSeverity.Error:
                        sheet.Cell(row, 3).Style.Font.FontColor = XLColor.Red;
                        break;
                    case ValidationSeverity.Warning:
                        sheet.Cell(row, 3).Style.Font.FontColor = XLColor.DarkOrange;
                        break;
                    case ValidationSeverity.Info:
                        sheet.Cell(row, 3).Style.Font.FontColor = XLColor.Blue;
                        break;
                }
            }

            // 自动列宽
            sheet.Columns().AdjustToContents();
        }

        // ====================================================================
        // Sheet 4 — 汇总信息
        // ====================================================================

        /// <summary>
        /// 导出汇总信息 Sheet（SP-06 §3.2 Sheet 4）。
        /// <para>
        /// 列: A=项目 | B=值
        /// </para>
        /// </summary>
        private void ExportSummarySheet(XLWorkbook workbook, BOMResult bom)
        {
            var sheet = workbook.AddWorksheet("汇总信息");

            // 表头
            var headerA = sheet.Cell(1, 1);
            headerA.Value = "项目";
            headerA.Style.Font.Bold = true;
            headerA.Style.Fill.BackgroundColor = XLColor.LightGray;

            var headerB = sheet.Cell(1, 2);
            headerB.Value = "值";
            headerB.Style.Font.Bold = true;
            headerB.Style.Fill.BackgroundColor = XLColor.LightGray;

            // 汇总项
            var items = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("模型单位", bom.OriginalUnit.ToString()),
                new KeyValuePair<string, string>("转换因子", bom.UnitScaleFactor.ToString("F4")),
                new KeyValuePair<string, string>("板件数", (bom.Panels?.Count ?? 0).ToString()),
                new KeyValuePair<string, string>("五金件数",
                    (bom.HardwareItems ?? new List<HardwareInfo>()).Count.ToString()),
                new KeyValuePair<string, string>("校验警告数", CountValidationIssues(bom, ValidationSeverity.Warning).ToString()),
                new KeyValuePair<string, string>("校验错误数", CountValidationIssues(bom, ValidationSeverity.Error).ToString()),
                new KeyValuePair<string, string>("总耗时", FormatElapsedTime(bom.ElapsedTime)),
                new KeyValuePair<string, string>("生成时间", bom.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss")),
                new KeyValuePair<string, string>("插件版本", bom.PluginVersion ?? PluginVersion)
            };

            // 可选：柜体编号
            if (!string.IsNullOrEmpty(bom.CabinetNumber))
            {
                items.Insert(0, new KeyValuePair<string, string>("柜体编号", bom.CabinetNumber));
            }

            // 可选：源文件
            if (!string.IsNullOrEmpty(bom.SourceFile))
            {
                items.Insert(0, new KeyValuePair<string, string>("源文件", bom.SourceFile));
            }

            for (int i = 0; i < items.Count; i++)
            {
                int row = i + 2;
                sheet.Cell(row, 1).Value = items[i].Key;
                sheet.Cell(row, 1).Style.Font.Bold = true;
                sheet.Cell(row, 2).Value = items[i].Value;
            }

            // 自动列宽
            sheet.Columns().AdjustToContents();
        }

        // ====================================================================
        // 板件行项目生成
        // ====================================================================

        /// <summary>
        /// 生成板件行项目列表（用于 BOMResult.PanelRows）。
        /// </summary>
        private static void GeneratePanelRows(List<PanelInfo> panels, List<BOMRow> rows)
        {
            if (panels == null) return;

            // 按 PartType + DirectionPrefix 排序
            var sortedPanels = panels
                .OrderBy(p => p.PartType ?? string.Empty)
                .ThenBy(p => p.DirectionPrefix ?? string.Empty)
                .ToList();

            int sequence = 0;

            foreach (var panel in sortedPanels)
            {
                sequence++;

                // 面积: mm² → m²
                double areaM2 = (panel.Length * panel.Width) / 1_000_000.0;

                // 体积: mm³ → m³
                double volumeM3 = (panel.Length * panel.Width * panel.Thickness) / 1_000_000_000.0;

                var row = new BOMRow
                {
                    Sequence = sequence.ToString(),
                    Code = panel.Code ?? string.Empty,
                    Name = panel.Name ?? string.Empty,
                    Material = panel.Material ?? string.Empty,
                    Length = panel.Length,
                    Width = panel.Width,
                    Thickness = panel.Thickness,
                    Area = areaM2,
                    Volume = volumeM3,
                    Density = panel.Density,
                    Weight = panel.Weight,
                    Quantity = panel.Quantity,
                    EdgeBanding = BuildEdgeBandingText(panel.EdgeBanding),
                    Remark = panel.BlockName != null ? $"所属块: {panel.BlockName}" : string.Empty
                };

                rows.Add(row);
            }
        }

        // ====================================================================
        // 五金行项目生成
        // ====================================================================

        /// <summary>
        /// 生成五金行项目列表（用于 BOMResult.HardwareRows）。
        /// </summary>
        private static void GenerateHardwareRows(List<HardwareInfo> hardware, List<BOMRow> rows)
        {
            if (hardware == null) return;

            var sortedHardware = hardware
                .OrderBy(h => h.Name ?? string.Empty)
                .ToList();

            for (int i = 0; i < sortedHardware.Count; i++)
            {
                var hw = sortedHardware[i];

                string associatedPanels = "";
                if (hw.AssociatedPanelIds != null && hw.AssociatedPanelIds.Count > 0)
                {
                    associatedPanels = string.Join(", ", hw.AssociatedPanelIds);
                }

                var row = new BOMRow
                {
                    Sequence = (i + 1).ToString(),
                    Code = hw.Specification ?? string.Empty,
                    Name = hw.Name ?? string.Empty,
                    Material = hw.NameEn ?? string.Empty,
                    Quantity = hw.Quantity,
                    Remark = associatedPanels
                };

                rows.Add(row);
            }
        }

        // ====================================================================
        // 辅助方法
        // ====================================================================

        /// <summary>
        /// 获取封边用量（米），用于 Excel 数值显示。
        /// </summary>
        private static double GetEdgeBandingMeters(EdgeBandingInfo edgeBanding)
        {
            if (edgeBanding == null || edgeBanding.TotalLength <= 0)
                return 0;
            return Math.Round(edgeBanding.TotalLength / 1000.0, 2);
        }

        /// <summary>
        /// 默认板材密度 (kg/m³)。
        /// </summary>
        private const double DefaultWoodDensity = 700;

        /// <summary>
        /// 计算板件重量 (kg)。
        /// 公式: 体积(m³) × 密度(kg/m³)
        /// </summary>
        private static double CalculatePanelWeight(PanelInfo panel)
        {
            if (panel == null) return 0;
            // 尺寸单位 mm，转换为 m
            double volumeM3 = (panel.Length * panel.Width * panel.Thickness) / 1_000_000_000.0;
            return Math.Round(volumeM3 * DefaultWoodDensity, 2);
        }

        /// <summary>
        /// 根据封边信息构建人类可读的封边描述文本。
        /// 格式: "四边封0.6mm, 用量4.12米" 或 "无封边"。
        /// </summary>
        private static string BuildEdgeBandingText(EdgeBandingInfo edgeBanding)
        {
            if (edgeBanding == null || edgeBanding.Edges == null || edgeBanding.Edges.Count == 0)
                return "无封边";

            // 按边位置分组汇总
            var topEdges    = edgeBanding.Edges.Where(e => e.Position == EdgePosition.Top).ToList();
            var bottomEdges = edgeBanding.Edges.Where(e => e.Position == EdgePosition.Bottom).ToList();
            var leftEdges   = edgeBanding.Edges.Where(e => e.Position == EdgePosition.Left).ToList();
            var rightEdges  = edgeBanding.Edges.Where(e => e.Position == EdgePosition.Right).ToList();

            double topSum    = topEdges.Sum(e => e.Length);
            double bottomSum = bottomEdges.Sum(e => e.Length);
            double leftSum   = leftEdges.Sum(e => e.Length);
            double rightSum  = rightEdges.Sum(e => e.Length);

            bool hasTop    = topSum > 0;
            bool hasBottom = bottomSum > 0;
            bool hasLeft   = leftSum > 0;
            bool hasRight  = rightSum > 0;

            string thicknessStr = edgeBanding.Thickness > 0
                ? edgeBanding.Thickness.ToString("F1") + "mm"
                : "";
            string colorStr = string.IsNullOrWhiteSpace(edgeBanding.Color)
                ? ""
                : " " + edgeBanding.Color;

            // 计算封边带总用量（米）
            double totalMeters = edgeBanding.TotalLength / 1000.0;
            string lengthStr = totalMeters.ToString("F2") + "米";

            // 四边都有封边
            if (hasTop && hasBottom && hasLeft && hasRight)
            {
                return string.Format("四边封{0}, 用量{1}{2}", thicknessStr, lengthStr, colorStr).Trim();
            }

            // 部分封边
            var parts = new List<string>();
            if (hasTop && hasBottom)
                parts.Add(string.Format("上下封{0}", thicknessStr));
            else
            {
                if (hasTop) parts.Add(string.Format("上封{0}", thicknessStr));
                if (hasBottom) parts.Add(string.Format("下封{0}", thicknessStr));
            }

            if (hasLeft && hasRight)
                parts.Add(string.Format("左右封{0}", thicknessStr));
            else
            {
                if (hasLeft) parts.Add(string.Format("左封{0}", thicknessStr));
                if (hasRight) parts.Add(string.Format("右封{0}", thicknessStr));
            }

            if (parts.Count > 0)
            {
                return string.Join(", ", parts) + string.Format(", 用量{0}", lengthStr) + colorStr;
            }

            // 回退：使用总长度
            if (edgeBanding.TotalLength > 0)
            {
                return string.Format("封边用量{0}{1}", lengthStr, colorStr);
            }

            return "无封边";
        }

        /// <summary>
        /// 统计指定严重度的校验问题数量。
        /// </summary>
        private static int CountValidationIssues(BOMResult bom, ValidationSeverity severity)
        {
            int count = 0;

            if (bom.ValidationResults != null)
            {
                foreach (var vr in bom.ValidationResults)
                {
                    switch (severity)
                    {
                        case ValidationSeverity.Error:
                            count += vr.Errors?.Count ?? 0;
                            break;
                        case ValidationSeverity.Warning:
                            count += vr.Warnings?.Count ?? 0;
                            break;
                        case ValidationSeverity.Info:
                            count += vr.Infos?.Count ?? 0;
                            break;
                    }
                }
            }
            else if (bom.Validation != null)
            {
                switch (severity)
                {
                    case ValidationSeverity.Error:
                        count += bom.Validation.Errors?.Count ?? 0;
                        break;
                    case ValidationSeverity.Warning:
                        count += bom.Validation.Warnings?.Count ?? 0;
                        break;
                    case ValidationSeverity.Info:
                        count += bom.Validation.Infos?.Count ?? 0;
                        break;
                }
            }

            return count;
        }

        /// <summary>
        /// 格式化耗时为人类可读的字符串。
        /// </summary>
        private static string FormatElapsedTime(TimeSpan elapsed)
        {
            if (elapsed.TotalSeconds < 1)
                return $"{elapsed.TotalMilliseconds:F0}ms";
            if (elapsed.TotalMinutes < 1)
                return $"{elapsed.TotalSeconds:F1}s";
            return $"{elapsed.TotalMinutes:F1}min";
        }
    }
}
