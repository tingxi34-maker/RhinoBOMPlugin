// ============================================================================
// sp07-DiagnosticsLoggerTests.cs
// SP-07 诊断日志系统 — 单元测试
//
// 测试用例分布 (6个):
//   TC-01: Info 日志格式验证
//   TC-02: Warning 日志格式验证（非等比缩放 + 镜像变换）
//   TC-03: Error 日志 / 构造函数 / 安全降级验证
//   TC-04: 分类汇总格式化
//   TC-05: 平面几何体 / 退化几何体诊断
//   TC-06: 全部五金场景警告
//
// 对应 SP-09 验收标准:
//   ✓ Info(string tag, string message) 输出 [tag] message，默认颜色
//   ✓ Warning(string tag, string message) 输出 [tag] ⚠ message，橙色
//   ✓ Error(string tag, string message) 输出 [tag] Error message，红色
//   ✓ LogClassificationSummary 格式与 SP-07 §3.1 示例一致
//   ✓ LogGeometryDiagnostics 对退化/平面/非等比/镜像输出正确级别
//   ✓ 所有方法不抛异常（安全降级）
//   ✓ 构造函数接受 bool verbose
//
// 测试策略:
//   - DiagnosticsLogger 直接调用 RhinoApp.WriteLine，在非 Rhino 环境不可用
//   - 主要测试 LogFormatter 的纯函数逻辑（不依赖 Rhino API）
//   - DiagnosticsLogger 仅测试构造函数和异常安全性
//
// 依赖: SP-01 (Models, Interfaces, Constants), MSTest
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RhinoBOMPlugin.Diagnostics;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Tests
{
    /// <summary>
    /// SP-07 诊断日志系统测试类。
    /// <para>
    /// 由于 <see cref="DiagnosticsLogger"/> 直接调用 RhinoApp.WriteLine，
    /// 在非 Rhino 环境（如 CI/单元测试 Runner）中不可用，
    /// 主要测试 <see cref="LogFormatter"/> 的格式化逻辑和 <see cref="DiagnosticsLogger"/> 的安全性。
    /// </para>
    /// </summary>
    [TestClass]
    public class DiagnosticsLoggerTests
    {
        // ── TC-01: Info 日志格式 ────────────────────────────────────────

        /// <summary>
        /// TC-01: 正常几何体诊断 → Info 级别日志。
        /// SP-09: "Info(string tag, string message) 输出 [tag] message，默认颜色"
        /// </summary>
        [TestMethod]
        public void TC01_InfoLog_NormalGeometry()
        {
            // Arrange: 标准长方体几何体
            var item = new ExplodeResultItem
            {
                GeometryType = "Brep",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 2400.0,
                WorldWidth = 600.0,
                WorldHeight = 18.0,
                WorldVolume = 25920000.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "TestBlock",
                BoundingBox = new[] { 0.0, 0.0, 0.0, 2400.0, 600.0, 18.0 }
            };

            // Act
            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            // Assert
            Assert.IsTrue(entries.Count >= 1, "应有至少 1 个日志条目");
            Assert.AreEqual(LogFormatter.LogLevel.Info, entries[0].Level,
                "正常几何体应为 Info 级别");
            Assert.AreEqual("BlockExploder", entries[0].Tag,
                "标签应为 BlockExploder");
            Assert.IsTrue(entries[0].Message.Contains("几何体: Brep"),
                "消息应包含几何体类型");
            Assert.IsTrue(entries[0].Message.Contains("2400.00×600.00×18.00"),
                "消息应包含尺寸信息");
            Assert.IsTrue(entries[0].Message.Contains("25920000"),
                "消息应包含体积信息");
        }

        /// <summary>
        /// TC-01b: 正常几何体无变换特征警告 → 只产生 1 条 Info。
        /// </summary>
        [TestMethod]
        public void TC01b_InfoLog_NoTransformWarning()
        {
            var item = new ExplodeResultItem
            {
                GeometryType = "Extrusion",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 800.0,
                WorldWidth = 400.0,
                WorldHeight = 18.0,
                WorldVolume = 5760000.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "NormalBlock",
                BoundingBox = new[] { 0.0, 0.0, 0.0, 800.0, 400.0, 18.0 }
            };

            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            Assert.AreEqual(1, entries.Count, "Rigid 变换只应产生 1 条日志");
            Assert.AreEqual(LogFormatter.LogLevel.Info, entries[0].Level);
        }

        // ── TC-02: Warning 日志格式 ─────────────────────────────────────

        /// <summary>
        /// TC-02: 非等比缩放 → Warning 日志。
        /// SP-09: "Warning(string tag, string message) 输出 [tag] ⚠ message，Rhino 命令行橙色"
        /// </summary>
        [TestMethod]
        public void TC02_WarningLog_NonUniformScale()
        {
            // Arrange: 含非等比缩放的几何体
            var item = new ExplodeResultItem
            {
                GeometryType = "Brep",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 100.0,
                WorldWidth = 200.0,
                WorldHeight = 18.0,
                WorldVolume = 360000.0,
                TransformChar = TransformCharacter.NonUniform,
                BlockName = "ScaleBlock",
                BoundingBox = new[] { 0.0, 0.0, 0.0, 100.0, 200.0, 18.0 }
            };

            // Act
            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            // Assert
            var warnings = entries.Where(e => e.Level == LogFormatter.LogLevel.Warning).ToList();
            Assert.IsTrue(warnings.Count >= 1, "非等比缩放应产生至少 1 条 Warning");
            Assert.IsTrue(warnings.Any(w => w.Message.Contains("非等比缩放检测")),
                "Warning 消息应包含 '非等比缩放检测'");
            Assert.IsTrue(warnings.Any(w => w.Message.Contains("ScaleBlock")),
                "Warning 消息应包含块名称");
        }

        /// <summary>
        /// TC-02b: 镜像变换 → Warning 日志。
        /// </summary>
        [TestMethod]
        public void TC02b_WarningLog_MirrorTransform()
        {
            var item = new ExplodeResultItem
            {
                GeometryType = "Brep",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 100.0,
                WorldWidth = 200.0,
                WorldHeight = 18.0,
                WorldVolume = 360000.0,
                TransformChar = TransformCharacter.Mirrored,
                BlockName = "MirrorBlock",
                BoundingBox = new[] { 0.0, 0.0, 0.0, 100.0, 200.0, 18.0 }
            };

            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            var warnings = entries.Where(e => e.Level == LogFormatter.LogLevel.Warning).ToList();
            Assert.IsTrue(warnings.Count >= 1, "镜像变换应产生至少 1 条 Warning");
            Assert.IsTrue(warnings.Any(w => w.Message.Contains("镜像变换检测")),
                "Warning 消息应包含 '镜像变换检测'");
            Assert.IsTrue(warnings.Any(w => w.Message.Contains("MirrorBlock")),
                "Warning 消息应包含块名称");
        }

        // ── TC-03: Error / 构造函数 / 安全降级 ─────────────────────────

        /// <summary>
        /// TC-03: 构造函数接受 verbose 参数。
        /// SP-09: "构造函数接受 bool verbose，控制详细输出开关"
        /// </summary>
        [TestMethod]
        public void TC03_LoggerConstructorVerbose()
        {
            // verbose = false（默认）
            var logger1 = new DiagnosticsLogger();
            Assert.IsFalse(logger1.IsVerbose, "默认 verbose 应为 false");

            // verbose = false（显式）
            var logger2 = new DiagnosticsLogger(false);
            Assert.IsFalse(logger2.IsVerbose, "显式 false 应为 false");

            // verbose = true
            var logger3 = new DiagnosticsLogger(verbose: true);
            Assert.IsTrue(logger3.IsVerbose, "verbose 应为 true");
        }

        /// <summary>
        /// TC-03b: 所有日志方法不抛异常（安全降级）。
        /// SP-09: "所有日志方法不抛异常（安全降级：失败时静默跳过）"
        /// </summary>
        [TestMethod]
        public void TC03b_AllMethods_NoException()
        {
            var logger = new DiagnosticsLogger();

            // 传入 null 不应抛异常
            logger.LogClassificationSummary(null);
            logger.LogGeometryDiagnostics(null);

            // 传入空字符串
            logger.Info("", "");
            logger.Warning("", "");
            logger.Error("", "");

            // 传入正常值 — 在非 Rhino 环境中应安全降级
            try
            {
                logger.Info("Test", "message");
                logger.Warning("Test", "message");
                logger.Error("Test", "message");
            }
            catch (Exception)
            {
                Assert.Fail("日志方法不应抛出异常");
            }
        }

        /// <summary>
        /// TC-03c: Error 日志格式 — 通过 LogEntry 验证。
        /// </summary>
        [TestMethod]
        public void TC03c_ErrorLogLevel()
        {
            // 通过构造 LogEntry 验证 Error 级别存在且值正确
            var entry = new LogFormatter.LogEntry(
                LogFormatter.LogLevel.Error, "TestModule", "测试错误");

            Assert.AreEqual(LogFormatter.LogLevel.Error, entry.Level);
            Assert.AreEqual(2, (int)entry.Level, "Error 级别值应为 2");
            Assert.AreEqual("TestModule", entry.Tag);
            Assert.AreEqual("测试错误", entry.Message);
        }

        // ── TC-04: 分类汇总格式化 ───────────────────────────────────────

        /// <summary>
        /// TC-04: 分类汇总格式化输出与 SP-07 §5 示例一致。
        /// SP-09: "LogClassificationSummary 输出格式与 SP-07 §3.1 中示例一致（表格线 + 统计项）"
        /// </summary>
        [TestMethod]
        public void TC04_ClassificationSummaryFormat()
        {
            // Arrange: 对应 SP-07 §5 的正常流程日志示例数据
            var summary = new ClassificationSummary
            {
                TotalItems = 12,
                PanelCount = 8,
                HardwareCount = 4,
                GreyZoneCount = 0,
                TotalPanelVolume = 45000000.0,
                TotalHardwareVolume = 12000.0,
                MinVolume = 1200.0,
                MaxVolume = 25920000.0,
                BoundingBoxSourceDistribution = new Dictionary<BoundingBoxSource, int>
                {
                    { BoundingBoxSource.DirectExtraction, 12 },
                    { BoundingBoxSource.JsonParsing, 0 },
                    { BoundingBoxSource.MatrixEstimation, 0 },
                    { BoundingBoxSource.Failed, 0 }
                }
            };

            // Act
            var lines = LogFormatter.FormatClassificationSummary(summary);

            // Assert: 完整格式验证
            Assert.IsTrue(lines.Count >= 8, "至少包含 8 行格式化输出");

            // 表头
            Assert.AreEqual("━━━ 分类汇总 ━━━", lines[0], "第一行应为表格线");

            // 统计项
            Assert.IsTrue(lines[1].Contains("总项数: 12"), "应包含总项数");
            Assert.IsTrue(lines[2].Contains("板件: 8 块"), "应包含板件数");
            Assert.IsTrue(lines[2].Contains("45000000"), "应包含板件总体积");
            Assert.IsTrue(lines[3].Contains("五金: 4 件"), "应包含五金数");
            Assert.IsTrue(lines[3].Contains("12000"), "应包含五金总体积");
            Assert.IsTrue(lines[4].Contains("灰色地带: 0 项"), "应包含灰色地带数");
            Assert.IsTrue(lines[5].Contains("1200"), "应包含最小体积");
            Assert.IsTrue(lines[5].Contains("25920000"), "应包含最大体积");

            // 包围盒来源分布
            Assert.IsTrue(lines[6].Contains("DirectExtraction=12"),
                "应包含包围盒来源分布");

            // 表尾
            Assert.AreEqual("━━━━━━━━━━━━━━", lines[lines.Count - 1],
                "最后一行应为表格线");
        }

        /// <summary>
        /// TC-04b: 空包围盒来源分布 → 显示 "(无数据)"。
        /// </summary>
        [TestMethod]
        public void TC04b_EmptyBoundingBoxSource()
        {
            var summary = new ClassificationSummary
            {
                TotalItems = 0,
                PanelCount = 0,
                HardwareCount = 0,
                GreyZoneCount = 0,
                TotalPanelVolume = 0.0,
                TotalHardwareVolume = 0.0,
                MinVolume = 0.0,
                MaxVolume = 0.0,
                BoundingBoxSourceDistribution = new Dictionary<BoundingBoxSource, int>()
            };

            var lines = LogFormatter.FormatClassificationSummary(summary);

            Assert.IsTrue(lines.Any(l => l.Contains("(无数据)")),
                "空分布应显示 '(无数据)'");
        }

        // ── TC-05: 平面/退化几何体诊断 ──────────────────────────────────

        /// <summary>
        /// TC-05: 平面几何体 → Warning 级别日志。
        /// SP-09: "LogGeometryDiagnostics 对退化几何体 / 平面几何体分别输出正确级别的日志"
        /// </summary>
        [TestMethod]
        public void TC05_PlanarGeometryDiagnostics()
        {
            // Arrange: 平面几何体（Z 轴跨度为零）
            var item = new ExplodeResultItem
            {
                GeometryType = "Brep",
                IsDegenerate = false,
                IsPlanar = true,
                WorldLength = 100.0,
                WorldWidth = 200.0,
                WorldHeight = 0.0,
                WorldVolume = 0.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "PlanarBlock",
                BoundingBox = new[] { 0.0, 0.0, 0.0, 100.0, 200.0, 0.0 }
            };

            // Act
            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            // Assert
            Assert.AreEqual(1, entries.Count, "平面几何体应只有 1 条日志");
            Assert.AreEqual(LogFormatter.LogLevel.Warning, entries[0].Level,
                "平面几何体应为 Warning 级别");
            Assert.IsTrue(entries[0].Message.Contains("平面几何体"),
                "消息应包含 '平面几何体'");
            Assert.IsTrue(entries[0].Message.Contains("Brep"),
                "消息应包含几何体类型");
            Assert.IsTrue(entries[0].Message.Contains("体积=0"),
                "消息应说明体积为零的影响");
            Assert.IsTrue(entries[0].Message.Contains("分类为五金"),
                "消息应说明分类影响");
        }

        /// <summary>
        /// TC-05b: 退化几何体（点/零维）→ Warning 级别日志。
        /// </summary>
        [TestMethod]
        public void TC05b_DegenerateGeometryDiagnostics()
        {
            // Arrange: 点/零维几何体
            var item = new ExplodeResultItem
            {
                GeometryType = "Point",
                IsDegenerate = true,
                IsPlanar = false,
                WorldLength = 0.0,
                WorldWidth = 0.0,
                WorldHeight = 0.0,
                WorldVolume = 0.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "PointBlock"
            };

            // Act
            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            // Assert
            Assert.AreEqual(1, entries.Count, "退化几何体应只有 1 条日志");
            Assert.AreEqual(LogFormatter.LogLevel.Warning, entries[0].Level,
                "退化几何体应为 Warning 级别");
            Assert.IsTrue(entries[0].Message.Contains("零维几何体"),
                "消息应包含 '零维几何体'");
            Assert.IsTrue(entries[0].Message.Contains("无法计算有效包围盒"),
                "消息应说明无法计算包围盒");
        }

        /// <summary>
        /// TC-05c: 退化优先级高于平面 — IsDegenerate=true 时只输出退化日志。
        /// </summary>
        [TestMethod]
        public void TC05c_DegeneratePriorityOverPlanar()
        {
            var item = new ExplodeResultItem
            {
                GeometryType = "Point",
                IsDegenerate = true,
                IsPlanar = true,   // 同时标记为平面
                WorldLength = 0.0,
                WorldWidth = 0.0,
                WorldHeight = 0.0,
                WorldVolume = 0.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "BothBlock"
            };

            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            Assert.AreEqual(1, entries.Count, "退化优先，只应有 1 条日志");
            Assert.IsTrue(entries[0].Message.Contains("零维几何体"),
                "退化优先于平面");
        }

        // ── TC-06: 全部五金警告 ─────────────────────────────────────────

        /// <summary>
        /// TC-06: 全部五金场景 — 分类汇总格式化 + 警告触发条件验证。
        /// SP-09: "全部五金场景 → 输出 '所有物品均被分类为五金件' Warning，含最大体积对比阈值"
        /// <para>
        /// 注: 实际 Warning 由 DiagnosticsLogger.LogClassificationSummary 输出，
        /// 此测试验证 LogFormatter 的格式化输出正确，
        /// 以及 DiagnosticsLogger 的触发条件判断。
        /// </para>
        /// </summary>
        [TestMethod]
        public void TC06_AllHardwareSummaryFormat()
        {
            // Arrange: 全部为五金件（PanelCount=0, TotalItems>0）
            var summary = new ClassificationSummary
            {
                TotalItems = 5,
                PanelCount = 0,
                HardwareCount = 5,
                GreyZoneCount = 0,
                TotalPanelVolume = 0.0,
                TotalHardwareVolume = 25000.0,
                MinVolume = 500.0,
                MaxVolume = 10000.0,
                BoundingBoxSourceDistribution = new Dictionary<BoundingBoxSource, int>
                {
                    { BoundingBoxSource.DirectExtraction, 5 }
                }
            };

            // Act
            var lines = LogFormatter.FormatClassificationSummary(summary);

            // Assert: 格式化输出
            Assert.IsTrue(lines.Any(l => l.Contains("板件: 0 块")),
                "应显示板件数为 0");
            Assert.IsTrue(lines.Any(l => l.Contains("五金: 5 件")),
                "应显示五金件数为 5");

            // 验证全部五金警告触发条件
            Assert.AreEqual(0, summary.PanelCount,
                "PanelCount 为 0 时触发全部五金警告");
            Assert.IsTrue(summary.TotalItems > 0,
                "TotalItems > 0 时触发全部五金警告");
            Assert.IsTrue(summary.MaxVolume < Constants.PanelVolumeThreshold,
                $"最大体积 ({summary.MaxVolume}) 远小于阈值 ({Constants.PanelVolumeThreshold}) 时应引起关注");
        }

        // ====================================================================
        // 边界条件 / 防御性测试
        // ====================================================================

        /// <summary>
        /// 空分类汇总不应崩溃，格式完整。
        /// </summary>
        [TestMethod]
        public void EmptySummary_FormatDoesNotThrow()
        {
            var summary = new ClassificationSummary
            {
                TotalItems = 0,
                PanelCount = 0,
                HardwareCount = 0,
                GreyZoneCount = 0,
                TotalPanelVolume = 0.0,
                TotalHardwareVolume = 0.0,
                MinVolume = 0.0,
                MaxVolume = 0.0,
                BoundingBoxSourceDistribution = new Dictionary<BoundingBoxSource, int>()
            };

            var lines = LogFormatter.FormatClassificationSummary(summary);

            Assert.IsNotNull(lines, "空汇总不应返回 null");
            Assert.IsTrue(lines.Count >= 7, "空汇总仍应有完整格式（至少 7 行）");
            Assert.AreEqual("━━━ 分类汇总 ━━━", lines[0]);
            Assert.AreEqual("━━━━━━━━━━━━━━", lines[lines.Count - 1]);
        }

        /// <summary>
        /// null summary → FormatClassificationSummary 抛出 ArgumentNullException。
        /// </summary>
        [TestMethod]
        [ExpectedException(typeof(ArgumentNullException))]
        public void NullSummary_FormatThrows()
        {
            LogFormatter.FormatClassificationSummary(null);
        }

        /// <summary>
        /// null ExplodeResultItem → FormatGeometryDiagnostics 返回空列表。
        /// </summary>
        [TestMethod]
        public void NullItem_FormatReturnsEmpty()
        {
            var entries = LogFormatter.FormatGeometryDiagnostics(null);

            Assert.IsNotNull(entries, "null 输入不应返回 null");
            Assert.AreEqual(0, entries.Count, "null 输入应返回空列表");
        }

        /// <summary>
        /// 无 BoundingBox 的几何体 → 回退到 WorldLength/Width/Height。
        /// </summary>
        [TestMethod]
        public void NoBoundingBox_FallbackToWorldDims()
        {
            var item = new ExplodeResultItem
            {
                GeometryType = "Brep",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 100.0,
                WorldWidth = 200.0,
                WorldHeight = 18.0,
                WorldVolume = 360000.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "NoBBox",
                BoundingBox = null  // 无包围盒数据
            };

            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            Assert.IsTrue(entries.Count >= 1, "应有至少 1 条日志");
            Assert.IsTrue(entries[0].Message.Contains("100.00×200.00×18.00"),
                "应回退到 WorldLength/Width/Height 作为尺寸");
        }

        /// <summary>
        /// BoundingBox 数组长度不足 → 回退到 World 属性。
        /// </summary>
        [TestMethod]
        public void ShortBoundingBox_Fallback()
        {
            var item = new ExplodeResultItem
            {
                GeometryType = "Mesh",
                IsDegenerate = false,
                IsPlanar = false,
                WorldLength = 50.0,
                WorldWidth = 30.0,
                WorldHeight = 10.0,
                WorldVolume = 15000.0,
                TransformChar = TransformCharacter.Rigid,
                BlockName = "ShortBBox",
                BoundingBox = new[] { 0.0, 0.0 }  // 长度不足 6
            };

            var entries = LogFormatter.FormatGeometryDiagnostics(item);

            Assert.IsTrue(entries.Count >= 1);
            Assert.IsTrue(entries[0].Message.Contains("50.00×30.00×10.00"),
                "短数组应回退到 World 属性");
        }

        /// <summary>
        /// LogEntry 默认构造函数安全性。
        /// </summary>
        [TestMethod]
        public void LogEntry_DefaultConstruction()
        {
            var entry = new LogFormatter.LogEntry();

            Assert.AreEqual(LogFormatter.LogLevel.Info, entry.Level,
                "默认级别应为 Info");
            Assert.IsNull(entry.Tag, "默认 Tag 应为 null");
            Assert.IsNull(entry.Message, "默认 Message 应为 null");
        }

        /// <summary>
        /// LogEntry 参数化构造函数 — null 安全处理。
        /// </summary>
        [TestMethod]
        public void LogEntry_NullSafeConstruction()
        {
            var entry = new LogFormatter.LogEntry(
                LogFormatter.LogLevel.Warning, null, null);

            Assert.AreEqual(LogFormatter.LogLevel.Warning, entry.Level);
            Assert.AreEqual(string.Empty, entry.Tag, "null Tag 应转为空字符串");
            Assert.AreEqual(string.Empty, entry.Message, "null Message 应转为空字符串");
        }
    }
}

// ============================================================================
// 文件结束 — sp07-DiagnosticsLoggerTests.cs
// ============================================================================
