// ============================================================================
// SP-06 校验引擎与 BOM 生成 — 单元测试
// 文件: sp06-ValidatorAndGeneratorTests.cs
// 版本: v7.0
// 日期: 2026-07-02
//
// 覆盖 SP-09 验收标准 §SP-06 全部 8 个用例:
//   TC-01: panels 为空 → V_NO_PANELS，立即 return
//   TC-02: 正常板件，尺寸合法 → 无错误
//   TC-03: 板件 L=7000 → V_OVERSIZE 告警
//   TC-04: 板件 Width=30mm → V_DIM_MIN_WIDTH 错误
//   TC-05: 板件 Width=48mm + 需钻孔 → V_DIM_DRILL_WIDTH 错误
//   TC-06: 两个板件 Code 相同 → V_PC_DUPLICATE 告警
//   TC-07: 五金引用不存在的板件 ID → V_HW_ORPHAN 告警
//   TC-08: 封边偏差 6% → V_EB_DEVIATION 告警
//
// 运行环境: .NET Framework 4.8 / 控制台测试框架
// 注意: 不依赖 Rhino API，可无头运行
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Rhino;
using RhinoBOMPlugin.Core;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Tests
{
    /// <summary>
    /// SP-06 校验引擎与 BOM 生成器单元测试。
    /// 覆盖 SP-09 验收标准中定义的全部 8 个用例。
    /// <para>
    /// 测试不依赖 Rhino API，可无头运行。
    /// 每个测试方法均为静态方法，通过 <see cref="RunAllTests"/> 统一执行。
    /// </para>
    /// </summary>
    public static class sp06_ValidatorAndGeneratorTests
    {
        // ====================================================================
        // 辅助工厂方法
        // ====================================================================

        /// <summary>
        /// 创建标准测试板件。
        /// </summary>
        /// <param name="id">板件 ID。</param>
        /// <param name="length">长度 (mm)。</param>
        /// <param name="width">宽度 (mm)。</param>
        /// <param name="thickness">厚度 (mm)。</param>
        /// <param name="code">工艺编码（可为 null）。</param>
        /// <param name="material">材质（可为 null）。</param>
        /// <param name="partType">部件类型（可为 null）。</param>
        /// <returns>构造好的 <see cref="PanelInfo"/>。</returns>
        private static PanelInfo CreatePanel(
            string id,
            double length = 800,
            double width = 400,
            double thickness = 18,
            string code = null,
            string material = "MDF-18",
            string partType = "侧板")
        {
            return new PanelInfo
            {
                Id = id,
                Name = $"板件_{id}",
                Code = code,
                Length = length,
                Width = width,
                Thickness = thickness,
                Material = material,
                PartType = partType,
                BlockName = "TestBlock",
                Quantity = 1,
                Holes = new List<HoleInfo>(),
                Grooves = new List<GrooveInfo>(),
                SubPanels = new List<PanelInfo>()
            };
        }

        /// <summary>
        /// 创建标准测试五金件。
        /// </summary>
        private static HardwareInfo CreateHardware(
            string id,
            string name = "三合一连接件",
            List<string> associatedPanelIds = null)
        {
            return new HardwareInfo
            {
                Id = id,
                Name = name,
                Specification = "35mm×12mm",
                Quantity = 4,
                AssociatedPanelIds = associatedPanelIds ?? new List<string>(),
                Volume = 5000
            };
        }

        /// <summary>
        /// 创建标准 BOMResult（可配置板件/五金列表）。
        /// </summary>
        private static BOMResult CreateBOM(
            List<PanelInfo> panels = null,
            List<HardwareInfo> hardware = null)
        {
            return new BOMResult
            {
                Panels = panels ?? new List<PanelInfo>(),
                Hardwares = hardware ?? new List<HardwareInfo>(),
                OriginalUnit = UnitSystem.Millimeters,
                UnitScaleFactor = 1.0,
                ValidationResults = new List<ValidationResult>()
            };
        }

        /// <summary>
        /// 从聚合 ValidationResult 中提取所有指定错误码的数量。
        /// </summary>
        private static int CountErrorsWithCode(ValidationResult vr, string code)
        {
            if (vr?.Errors == null) return 0;
            return vr.Errors.Count(e => e.Code == code);
        }

        /// <summary>
        /// 从聚合 ValidationResult 中提取所有指定警告码的数量。
        /// </summary>
        private static int CountWarningsWithCode(ValidationResult vr, string code)
        {
            if (vr?.Warnings == null) return 0;
            return vr.Warnings.Count(w => w.Code == code);
        }

        // ====================================================================
        // TC-01: panels 为空 → V_NO_PANELS，立即 return
        // ====================================================================

        /// <summary>
        /// TC-01: 空板件列表测试。
        /// <para><b>SP-09 验收标准：</b>panels 为空 → V_NO_PANELS，立即 return</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>返回结果包含 V_NO_PANELS 错误</item>
        /// <item>不执行后续校验（无 V_OVERSIZE 等其他错误码）</item>
        /// <item>ValidationResult.Passed == false</item>
        /// </list>
        /// </summary>
        public static void TC01_EmptyPanels_VNoPanels()
        {
            Console.WriteLine("=== TC-01: panels 为空 → V_NO_PANELS ===");

            var validator = new sp06_BOMValidator();
            var bom = CreateBOM(panels: new List<PanelInfo>());

            var results = validator.Validate(bom);

            // 验证返回结构
            Console.WriteLine($"  返回结果数: {results.Count}");
            var vr = results.FirstOrDefault();
            Console.WriteLine($"  Passed: {vr?.Passed}");
            Console.WriteLine($"  Error 数: {vr?.Errors?.Count ?? 0}");

            // 验证 V_NO_PANELS 存在
            bool hasNoPanels = CountErrorsWithCode(vr, sp06_BOMValidator.V_NO_PANELS) > 0;
            Console.WriteLine($"  V_NO_PANELS 存在: {hasNoPanels}");

            // 验证没有其他错误码（立即 return）
            int otherErrorCodes = (vr?.Errors?.Count ?? 0) - (hasNoPanels ? 1 : 0);
            Console.WriteLine($"  其他错误码数: {otherErrorCodes}");

            // 断言
            Assert(results.Count == 1, "返回结果应为 1 个聚合 ValidationResult");
            Assert(vr != null, "ValidationResult 不应为 null");
            Assert(!vr.Passed, "Passed 应为 false");
            Assert(hasNoPanels, "应包含 V_NO_PANELS 错误");
            Assert(otherErrorCodes == 0, "不应有其他错误码（立即 return）");

            Console.WriteLine("TC-01 通过 ✓");
        }

        // ====================================================================
        // TC-02: 正常板件，尺寸合法 → 无错误
        // ====================================================================

        /// <summary>
        /// TC-02: 正常板件测试。
        /// <para><b>SP-09 验收标准：</b>正常板件，尺寸合法 → 无错误</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>ValidationResult.Passed == true</item>
        /// <item>Errors 列表为空</item>
        /// </list>
        /// </summary>
        public static void TC02_NormalPanel_NoErrors()
        {
            Console.WriteLine("=== TC-02: 正常板件 → 无错误 ===");

            var validator = new sp06_BOMValidator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", length: 800, width: 400, thickness: 18,
                    code: "C01-L-S-001", material: "MDF-18", partType: "侧板"),
                CreatePanel("P2", length: 600, width: 350, thickness: 18,
                    code: "C01-R-S-001", material: "MDF-18", partType: "侧板")
            };
            var bom = CreateBOM(panels: panels);

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            Console.WriteLine($"  Passed: {vr?.Passed}");
            Console.WriteLine($"  Error 数: {vr?.Errors?.Count ?? 0}");
            Console.WriteLine($"  Warning 数: {vr?.Warnings?.Count ?? 0}");

            Assert(vr != null, "ValidationResult 不应为 null");
            Assert(vr.Passed, "Passed 应为 true");
            Assert((vr.Errors?.Count ?? 0) == 0, "Errors 应为空");

            Console.WriteLine("TC-02 通过 ✓");
        }

        // ====================================================================
        // TC-03: 板件 L=7000 → V_OVERSIZE 告警
        // ====================================================================

        /// <summary>
        /// TC-03: 超长板件测试。
        /// <para><b>SP-09 验收标准：</b>板件 L=7000 → V_OVERSIZE 告警</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_OVERSIZE 警告</item>
        /// <item>Severity == Warning</item>
        /// </list>
        /// </summary>
        public static void TC03_OversizePanel_VOversize()
        {
            Console.WriteLine("=== TC-03: L=7000 → V_OVERSIZE ===");

            var validator = new sp06_BOMValidator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", length: 7000, width: 400, thickness: 18,
                    code: "C01-T-001", material: "PB-18", partType: "顶板")
            };
            var bom = CreateBOM(panels: panels);

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasOversize = CountWarningsWithCode(vr, sp06_BOMValidator.V_OVERSIZE) > 0;
            Console.WriteLine($"  V_OVERSIZE 存在: {hasOversize}");
            Console.WriteLine($"  Warning 数: {vr?.Warnings?.Count ?? 0}");
            Console.WriteLine($"  Passed: {vr?.Passed} (超长不阻止导出)");

            Assert(hasOversize, "应包含 V_OVERSIZE 警告");
            Assert(vr.Passed, "V_OVERSIZE 为 Warning，不应阻止 Passed");

            Console.WriteLine("TC-03 通过 ✓");
        }

        // ====================================================================
        // TC-04: 板件 Width=30mm → V_DIM_MIN_WIDTH 错误
        // ====================================================================

        /// <summary>
        /// TC-04: 宽度过窄测试。
        /// <para><b>SP-09 验收标准：</b>Width=30mm → V_DIM_MIN_WIDTH 错误</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_DIM_MIN_WIDTH 错误</item>
        /// <item>Severity == Error</item>
        /// <item>Passed == false</item>
        /// </list>
        /// </summary>
        public static void TC04_NarrowWidth_VDimMinWidth()
        {
            Console.WriteLine("=== TC-04: Width=30mm → V_DIM_MIN_WIDTH ===");

            var validator = new sp06_BOMValidator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", length: 500, width: 30, thickness: 18,
                    code: "C01-BK-001", material: "PB-9", partType: "背板")
            };
            var bom = CreateBOM(panels: panels);

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasDimMinWidth = CountErrorsWithCode(vr, sp06_BOMValidator.V_DIM_MIN_WIDTH) > 0;
            Console.WriteLine($"  V_DIM_MIN_WIDTH 存在: {hasDimMinWidth}");
            Console.WriteLine($"  Error 数: {vr?.Errors?.Count ?? 0}");
            Console.WriteLine($"  Passed: {vr?.Passed}");

            Assert(hasDimMinWidth, "应包含 V_DIM_MIN_WIDTH 错误");
            Assert(!vr.Passed, "Passed 应为 false (存在 Error)");

            Console.WriteLine("TC-04 通过 ✓");
        }

        // ====================================================================
        // TC-05: 板件 Width=48mm + 需钻孔 → V_DIM_DRILL_WIDTH 错误
        // ====================================================================

        /// <summary>
        /// TC-05: 钻孔板件宽度不足测试。
        /// <para><b>SP-09 验收标准：</b>Width=48mm + 需钻孔 → V_DIM_DRILL_WIDTH 错误</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_DIM_DRILL_WIDTH 错误</item>
        /// <item>板件有孔位（Holes 非空）</item>
        /// <item>Width &lt; MIN_DRILL_WIDTH (50mm)</item>
        /// </list>
        /// </summary>
        public static void TC05_DrillWidth_VDimDrillWidth()
        {
            Console.WriteLine("=== TC-05: Width=48mm + 钻孔 → V_DIM_DRILL_WIDTH ===");

            var validator = new sp06_BOMValidator();

            // 板件宽度 48mm < 50mm (MIN_DRILL_WIDTH)，且有孔位
            var panel = CreatePanel("P1", length: 500, width: 48, thickness: 18,
                code: "C01-S-001", material: "MDF-18", partType: "侧板");
            panel.Holes = new List<HoleInfo>
            {
                new HoleInfo
                {
                    Type = HoleType.Blind,
                    Category = HoleCategory.Functional,
                    Diameter = 5.0,
                    Depth = 12.0,
                    CenterX = 100,
                    CenterY = 24,  // 孔心在板件范围内
                    CenterZ = 0
                }
            };

            var bom = CreateBOM(panels: new List<PanelInfo> { panel });

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasDrillWidth = CountErrorsWithCode(vr, sp06_BOMValidator.V_DIM_DRILL_WIDTH) > 0;
            Console.WriteLine($"  V_DIM_DRILL_WIDTH 存在: {hasDrillWidth}");
            Console.WriteLine($"  Error 数: {vr?.Errors?.Count ?? 0}");
            Console.WriteLine($"  Passed: {vr?.Passed}");

            // 注意：48mm >= 45mm (MIN_MACHINING_WIDTH)，所以不应触发 V_DIM_MIN_WIDTH
            bool hasMinWidth = CountErrorsWithCode(vr, sp06_BOMValidator.V_DIM_MIN_WIDTH) > 0;
            Console.WriteLine($"  V_DIM_MIN_WIDTH 存在: {hasMinWidth} (应为 false)");

            Assert(hasDrillWidth, "应包含 V_DIM_DRILL_WIDTH 错误");
            Assert(!hasMinWidth, "不应包含 V_DIM_MIN_WIDTH (48 >= 45)");
            Assert(!vr.Passed, "Passed 应为 false");

            Console.WriteLine("TC-05 通过 ✓");
        }

        // ====================================================================
        // TC-06: 两个板件 Code 相同 → V_PC_DUPLICATE 告警
        // ====================================================================

        /// <summary>
        /// TC-06: 重复编码测试。
        /// <para><b>SP-09 验收标准：</b>两个板件 Code 相同 → V_PC_DUPLICATE 告警</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_PC_DUPLICATE 警告</item>
        /// <item>Severity == Warning</item>
        /// </list>
        /// </summary>
        public static void TC06_DuplicateCode_VPcDuplicate()
        {
            Console.WriteLine("=== TC-06: 重复编码 → V_PC_DUPLICATE ===");

            var validator = new sp06_BOMValidator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", code: "C01-L-S-001", material: "MDF-18", partType: "侧板"),
                CreatePanel("P2", code: "C01-L-S-001", material: "MDF-18", partType: "侧板")  // 重复编码
            };
            var bom = CreateBOM(panels: panels);

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasDuplicate = CountWarningsWithCode(vr, sp06_BOMValidator.V_PC_DUPLICATE) > 0;
            Console.WriteLine($"  V_PC_DUPLICATE 存在: {hasDuplicate}");
            Console.WriteLine($"  Warning 数: {vr?.Warnings?.Count ?? 0}");

            Assert(hasDuplicate, "应包含 V_PC_DUPLICATE 警告");
            Assert(vr.Passed, "V_PC_DUPLICATE 为 Warning，Passed 应为 true");

            Console.WriteLine("TC-06 通过 ✓");
        }

        // ====================================================================
        // TC-07: 五金引用不存在的板件 ID → V_HW_ORPHAN 告警
        // ====================================================================

        /// <summary>
        /// TC-07: 五金引用孤儿板件测试。
        /// <para><b>SP-09 验收标准：</b>五金引用不存在的板件 ID → V_HW_ORPHAN 告警</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_HW_ORPHAN 警告</item>
        /// <item>引用的板件 ID 不在 panels 列表中</item>
        /// </list>
        /// </summary>
        public static void TC07_HardwareOrphan_VHwOrphan()
        {
            Console.WriteLine("=== TC-07: 五金引用不存在板件 → V_HW_ORPHAN ===");

            var validator = new sp06_BOMValidator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", code: "C01-L-001", material: "MDF-18", partType: "侧板")
            };
            var hardware = new List<HardwareInfo>
            {
                CreateHardware("HW1", "三合一连接件",
                    associatedPanelIds: new List<string> { "P1", "P_NONEXISTENT" })
            };
            var bom = CreateBOM(panels: panels, hardware: hardware);

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasOrphan = CountWarningsWithCode(vr, sp06_BOMValidator.V_HW_ORPHAN) > 0;
            Console.WriteLine($"  V_HW_ORPHAN 存在: {hasOrphan}");
            Console.WriteLine($"  Warning 数: {vr?.Warnings?.Count ?? 0}");

            // 验证 P1 不触发 V_HW_ORPHAN（有效引用）
            var orphanWarnings = vr?.Warnings?.Where(w => w.Code == sp06_BOMValidator.V_HW_ORPHAN).ToList();
            Console.WriteLine($"  V_HW_ORPHAN 告警数: {orphanWarnings?.Count ?? 0} (应为 1，仅 P_NONEXISTENT)");

            Assert(hasOrphan, "应包含 V_HW_ORPHAN 警告");
            Assert(orphanWarnings?.Count == 1, "应只有 1 条 V_HW_ORPHAN (P_NONEXISTENT)");

            Console.WriteLine("TC-07 通过 ✓");
        }

        // ====================================================================
        // TC-08: 封边偏差 6% → V_EB_DEVIATION 告警
        // ====================================================================

        /// <summary>
        /// TC-08: 封边偏差测试。
        /// <para><b>SP-09 验收标准：</b>封边偏差 6% → V_EB_DEVIATION 告警</para>
        /// <para><b>预期：</b></para>
        /// <list type="bullet">
        /// <item>包含 V_EB_DEVIATION 警告</item>
        /// <item>偏差 ≥ 5% 阈值</item>
        /// </list>
        /// </summary>
        public static void TC08_EdgeBandingDeviation_VEbDeviation()
        {
            Console.WriteLine("=== TC-08: 封边偏差 6% → V_EB_DEVIATION ===");

            var validator = new sp06_BOMValidator();

            // 板件 800×400mm，理论周长 = 2×(800+400) = 2400mm
            // 设置封边总长度 = 2400 × 1.06 = 2544mm (偏差 6%)
            var panel = CreatePanel("P1", length: 800, width: 400, thickness: 18,
                code: "C01-L-001", material: "MDF-18", partType: "侧板");

            double theoreticalPerimeter = 2.0 * (800 + 400); // 2400mm
            double targetDeviation = 0.06; // 6%
            double actualLength = theoreticalPerimeter * (1 + targetDeviation); // 2544mm

            panel.EdgeBanding = new EdgeBandingInfo
            {
                PanelId = "P1",
                Thickness = 0.5,
                Color = "WH001",
                TotalLength = actualLength,
                Edges = new List<EdgeSegment>
                {
                    new EdgeSegment { Position = EdgePosition.Top, Length = 800, StartPoint = 0, EndPoint = 800 },
                    new EdgeSegment { Position = EdgePosition.Bottom, Length = 800, StartPoint = 0, EndPoint = 800 },
                    new EdgeSegment { Position = EdgePosition.Left, Length = 472, StartPoint = 0, EndPoint = 472 },
                    new EdgeSegment { Position = EdgePosition.Right, Length = 472, StartPoint = 0, EndPoint = 472 }
                }
            };

            var bom = CreateBOM(panels: new List<PanelInfo> { panel });

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            bool hasEbDeviation = CountWarningsWithCode(vr, sp06_BOMValidator.V_EB_DEVIATION) > 0;
            Console.WriteLine($"  V_EB_DEVIATION 存在: {hasEbDeviation}");
            Console.WriteLine($"  理论周长: {theoreticalPerimeter:F0}mm");
            Console.WriteLine($"  实际封边长: {actualLength:F0}mm");
            Console.WriteLine($"  偏差: {targetDeviation * 100:F1}%");

            Assert(hasEbDeviation, "应包含 V_EB_DEVIATION 警告");

            Console.WriteLine("TC-08 通过 ✓");
        }

        // ====================================================================
        // 辅助测试 — BOMGenerator.Generate
        // ====================================================================

        /// <summary>
        /// 辅助测试：BOMGenerator.Generate 方法基本功能。
        /// </summary>
        public static void TC_Aux_GeneratorGenerate()
        {
            Console.WriteLine("=== 辅助测试: BOMGenerator.Generate ===");

            var generator = new sp06_BOMGenerator();
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", code: "C01-L-001", partType: "侧板"),
                CreatePanel("P2", code: "C01-R-001", partType: "侧板")
            };
            var hardware = new List<HardwareInfo>
            {
                CreateHardware("HW1", "三合一", new List<string> { "P1", "P2" })
            };

            var bom = generator.Generate(panels, hardware);

            Console.WriteLine($"  PanelRows 数: {bom.PanelRows?.Count ?? 0}");
            Console.WriteLine($"  HardwareRows 数: {bom.HardwareRows?.Count ?? 0}");
            Console.WriteLine($"  Panels 数: {bom.Panels?.Count ?? 0}");
            Console.WriteLine($"  Hardwares 数: {bom.Hardwares?.Count ?? 0}");
            Console.WriteLine($"  PluginVersion: {bom.PluginVersion}");

            Assert(bom != null, "BOMResult 不应为 null");
            Assert(bom.PanelRows?.Count == 2, "PanelRows 应为 2");
            Assert(bom.HardwareRows?.Count == 1, "HardwareRows 应为 1");

            Console.WriteLine("辅助测试通过 ✓");
        }

        // ====================================================================
        // 辅助测试 — BOMGenerator.ExportToExcel
        // ====================================================================

        /// <summary>
        /// 辅助测试：BOMGenerator.ExportToExcel 方法（输出到临时文件）。
        /// </summary>
        public static async Task TC_Aux_GeneratorExport()
        {
            Console.WriteLine("=== 辅助测试: BOMGenerator.ExportToExcel ===");

            var generator = new sp06_BOMGenerator();
            var validator = new sp06_BOMValidator();

            // 构造测试数据
            var panels = new List<PanelInfo>
            {
                CreatePanel("P1", length: 800, width: 400, thickness: 18,
                    code: "C01-L-S-001", material: "MDF-18", partType: "侧板"),
                CreatePanel("P2", length: 600, width: 350, thickness: 18,
                    code: "C01-R-S-001", material: "MDF-18", partType: "侧板")
            };
            var hardware = new List<HardwareInfo>
            {
                CreateHardware("HW1", "三合一连接件", new List<string> { "P1", "P2" }),
                CreateHardware("HW2", "木榫", new List<string> { "P1" })
            };

            var bom = generator.Generate(panels, hardware);
            bom.OriginalUnit = UnitSystem.Millimeters;
            bom.UnitScaleFactor = 1.0;
            bom.ElapsedTime = TimeSpan.FromSeconds(1.23);

            // 执行校验
            validator.Validate(bom);

            // 导出到临时文件
            string tempPath = Path.Combine(Path.GetTempPath(), $"sp06_test_{DateTime.Now:yyyyMMddHHmmss}.xlsx");

            try
            {
                await generator.ExportToExcel(bom, tempPath);

                bool fileExists = File.Exists(tempPath);
                long fileSize = fileExists ? new FileInfo(tempPath).Length : 0;

                Console.WriteLine($"  导出路径: {tempPath}");
                Console.WriteLine($"  文件存在: {fileExists}");
                Console.WriteLine($"  文件大小: {fileSize} bytes");

                Assert(fileExists, "Excel 文件应已生成");
                Assert(fileSize > 0, "Excel 文件大小应 > 0");
            }
            finally
            {
                // 清理临时文件
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch { /* 忽略清理失败 */ }
                }
            }

            Console.WriteLine("辅助测试通过 ✓");
        }

        // ====================================================================
        // 辅助测试 — null BOM 参数
        // ====================================================================

        /// <summary>
        /// 辅助测试：Validate(null) 应抛出 ArgumentNullException。
        /// </summary>
        public static void TC_Aux_NullBomValidation()
        {
            Console.WriteLine("=== 辅助测试: Validate(null) 参数校验 ===");

            var validator = new sp06_BOMValidator();

            try
            {
                validator.Validate(null);
                Console.WriteLine("  ERROR: null 参数应抛出 ArgumentNullException");
                Assert(false, "应抛出 ArgumentNullException");
            }
            catch (ArgumentNullException)
            {
                Console.WriteLine("  ArgumentNullException 已抛出 ✓");
            }

            Console.WriteLine("辅助测试通过 ✓");
        }

        // ====================================================================
        // 辅助测试 — V_NO_PANELS 触发后不执行后续校验
        // ====================================================================

        /// <summary>
        /// 辅助测试：V_NO_PANELS 触发后立即 return，不执行后续校验。
        /// </summary>
        public static void TC_Aux_NoPanelsEarlyReturn()
        {
            Console.WriteLine("=== 辅助测试: V_NO_PANELS 立即 return ===");

            var validator = new sp06_BOMValidator();
            var bom = CreateBOM(panels: new List<PanelInfo>());

            var results = validator.Validate(bom);
            var vr = results.FirstOrDefault();

            // 统计所有错误码种类
            var errorCodes = new HashSet<string>();
            if (vr?.Errors != null)
            {
                foreach (var e in vr.Errors)
                    errorCodes.Add(e.Code);
            }

            Console.WriteLine($"  错误码种类: {string.Join(", ", errorCodes)}");
            Console.WriteLine($"  错误码数量: {errorCodes.Count}");

            // 仅应有 V_NO_PANELS 一个错误码
            Assert(errorCodes.Count == 1, "应只有 1 种错误码");
            Assert(errorCodes.Contains(sp06_BOMValidator.V_NO_PANELS), "应为 V_NO_PANELS");

            Console.WriteLine("辅助测试通过 ✓");
        }

        // ====================================================================
        // 辅助断言方法
        // ====================================================================

        /// <summary>
        /// 简单断言，条件为 false 时抛出异常。
        /// </summary>
        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception($"断言失败: {message}");
            }
        }

        // ====================================================================
        // 测试入口 — 运行全部测试
        // ====================================================================

        /// <summary>
        /// 运行 SP-06 全部测试用例（8 个标准用例 + 4 个辅助测试）。
        /// </summary>
        public static async Task RunAllTests()
        {
            Console.WriteLine("╔══════════════════════════════════════════════════╗");
            Console.WriteLine("║  SP-06 校验引擎与 BOM 生成 — 单元测试套件       ║");
            Console.WriteLine("║  版本: v7.0  日期: 2026-07-02                   ║");
            Console.WriteLine("╚══════════════════════════════════════════════════╝");
            Console.WriteLine();

            int passed = 0;
            int failed = 0;

            // ── 标准用例 TC-01 ~ TC-08 ──

            try { TC01_EmptyPanels_VNoPanels(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-01 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC02_NormalPanel_NoErrors(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-02 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC03_OversizePanel_VOversize(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-03 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC04_NarrowWidth_VDimMinWidth(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-04 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC05_DrillWidth_VDimDrillWidth(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-05 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC06_DuplicateCode_VPcDuplicate(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-06 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC07_HardwareOrphan_VHwOrphan(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-07 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC08_EdgeBandingDeviation_VEbDeviation(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"TC-08 失败: {ex.Message}"); }
            Console.WriteLine();

            // ── 辅助测试 ──

            try { TC_Aux_GeneratorGenerate(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"辅助(Generate) 失败: {ex.Message}"); }
            Console.WriteLine();

            try { await TC_Aux_GeneratorExport(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"辅助(Export) 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC_Aux_NullBomValidation(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"辅助(null) 失败: {ex.Message}"); }
            Console.WriteLine();

            try { TC_Aux_NoPanelsEarlyReturn(); passed++; } catch (Exception ex) { failed++; Console.WriteLine($"辅助(early return) 失败: {ex.Message}"); }
            Console.WriteLine();

            // ── 汇总 ──

            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine($"全部测试执行完毕。通过: {passed}  失败: {failed}  总计: {passed + failed}");

            if (failed > 0)
            {
                Console.WriteLine("⚠ 存在失败用例，请检查！");
            }
            else
            {
                Console.WriteLine("全部通过 ✓");
            }
        }
    }
}
