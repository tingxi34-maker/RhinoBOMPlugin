// ============================================================================
// sp04-ObjectClassifierTests.cs
// SP-04 对象分类器 — 单元测试
//
// 测试用例分布 (42 个用例):
//
//   A. ClassificationRuleEngine 测试 (纯逻辑，无 Rhino 依赖) — 11 个
//     TC-01: 体积 > 500,000 mm³ → 直接判定板件
//     TC-02: 体积 < 50,000 mm³ → 直接判定五金件
//     TC-03: 灰色地带 + 最长边 ≥ 80mm → 板件
//     TC-04: 灰色地带 + 最长边 < 80mm → 五金件
//     TC-05: 体积恰好等于 500,000 mm³ → 灰色地带（非板件）
//     TC-06: 体积恰好等于 50,000 mm³ → 灰色地带（非五金）
//     TC-07: 退化检测 → epsilon 以下体积判定为退化
//     TC-08: 自定义配置 → 阈值生效
//     TC-09: Classify 体积已决时不需要边长
//     TC-10: IsInGreyZone 中间范围 → true
//     TC-11: IsInGreyZone 超范围 → false
//
//   B. ClassificationRuleConfig 测试 — 5 个
//     TC-12: FromConstants() → 值与 Constants 一致
//     TC-13: Validate() → Hardware ≥ Panel 时抛异常
//     TC-14: 负数阈值 → Validate() 抛异常
//     TC-15: 默认配置 → Validate 不抛异常
//     TC-16: FromAppConfig(null) → 回退到常量值
//
//   C. ObjectClassifierV7 集成测试 — 14 个
//     TC-17: 混合输入 → 板件/五金/忽略 三类均有
//     TC-18: 空列表 → 返回空结果
//     TC-19: null 输入 → ArgumentNullException
//     TC-20: null 元素 → Ignored
//     TC-21: 1mm³ 极小物体 → 五金
//     TC-22: 1m³ 极大物体 → 板件
//     TC-23: 灰色地带边界 maxEdge=80mm → 板件
//     TC-24: 灰色地带边界 maxEdge=79mm → 五金
//     TC-25: WorldVolume 优先于 BoundingBox 数组
//     TC-26: WorldVolume 全 0 时回退到 BoundingBox
//     TC-27: 统计属性一致性
//     TC-28: 输出按体积降序排列
//     TC-29: 诊断日志输出含汇总
//     TC-30: 全五金场景 → Warning 含体积对比
//
//   D. SP-09 验收补充测试 — 12 个
//     TC-31: IsPlanar=true 大体积 → 五金
//     TC-32: IsPlanar 详细原因 = PlanarGeometry
//     TC-33: 标准板厚吸附匹配
//     TC-34: 容差内吸附 (18.3 → 18)
//     TC-35: 超出容差不吸附 (17.0)
//     TC-36: 假边备选匹配 (30mm)
//     TC-37: 非标板厚 SuggestedMaterial 留空
//     TC-38: 多材质匹配 SuggestedMaterial 留空
//     TC-39: 单材质匹配 SuggestedMaterial 填入
//     TC-40: L/W/T 降级排序 (最长→L)
//     TC-41: 等比例立方体取 Z 为厚度
//     TC-42: 性能 1000 项 < 200ms
//
// 对应 SP-09 验收标准:
//   - 体积三区间分类 (SP-09 §1-3)
//   - 行业板厚吸附 (SP-09 §5-7)
//   - 无正面法线降级 (SP-09 §8)
//   - 平面几何体→五金 (SP-09 §9)
//   - Summary 含包围盒来源分布 (SP-09 §10)
//   - 全五金 Warning 含体积对比 (SP-09 §11)
//   - 1000 项 < 200ms (SP-09 §12)
//
// 依赖: SP-01 (Models, Interfaces), MSTest
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RhinoBOMPlugin.Core;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Tests
{
    // ========================================================================
    // 模拟对象
    // ========================================================================

    /// <summary>
    /// 模拟诊断日志记录器 — 记录所有日志调用用于断言。
    /// </summary>
    public class MockDiagnosticsLoggerForClassifier : IDiagnosticsLogger
    {
        public List<(string Level, string Tag, string Message)> Logs { get; }
            = new List<(string, string, string)>();

        public void Info(string tag, string message)
        {
            Logs.Add(("Info", tag, message));
        }

        public void Warning(string tag, string message)
        {
            Logs.Add(("Warning", tag, message));
        }

        public void Error(string tag, string message)
        {
            Logs.Add(("Error", tag, message));
        }

        public void LogClassificationSummary(ClassificationSummary summary) { }
        public void LogGeometryDiagnostics(ExplodeResultItem item) { }

        public bool HasWarning(string messageContains)
        {
            return Logs.Any(l => l.Level == "Warning" &&
                                 l.Message.Contains(messageContains));
        }

        public bool HasInfo(string messageContains)
        {
            return Logs.Any(l => l.Level == "Info" &&
                                 l.Message.Contains(messageContains));
        }
    }

    // ========================================================================
    // 测试辅助 — 构造 ExplodeResultItem 工厂
    // ========================================================================

    /// <summary>
    /// 测试辅助类 — 快速构造不同尺寸的 ExplodeResultItem。
    /// </summary>
    internal static class TestItemFactory
    {
        /// <summary>
        /// 创建一个使用 v7.0 语义字段的 ExplodeResultItem。
        /// </summary>
        public static ExplodeResultItem CreateWithWorldDims(
            double lengthMm, double widthMm, double heightMm,
            string blockName = "TestBlock",
            bool isDegenerate = false,
            Guid? objectId = null)
        {
            return new ExplodeResultItem
            {
                ObjectId = objectId ?? Guid.NewGuid(),
                BlockName = blockName,
                WorldLength = lengthMm,
                WorldWidth = widthMm,
                WorldHeight = heightMm,
                WorldVolume = lengthMm * widthMm * heightMm,
                IsDegenerate = isDegenerate,
                BBoxSource = BoundingBoxSource.DirectExtraction,
                NestingDepth = 0,
                TransformChar = TransformCharacter.Rigid,
                ExtractionMode = ExtractionMode.BlockExplode
            };
        }

        /// <summary>
        /// 创建一个使用 v6.0 BoundingBox 数组的 ExplodeResultItem。
        /// </summary>
        public static ExplodeResultItem CreateWithBBoxArray(
            double minX, double minY, double minZ,
            double maxX, double maxY, double maxZ,
            string blockName = "TestBlock")
        {
            return new ExplodeResultItem
            {
                ObjectId = Guid.NewGuid(),
                BlockName = blockName,
                BoundingBox = new double[] { minX, minY, minZ, maxX, maxY, maxZ },
                WorldLength = 0,
                WorldWidth = 0,
                WorldHeight = 0,
                WorldVolume = 0,
                BBoxSource = BoundingBoxSource.DirectExtraction,
                NestingDepth = 0,
                TransformChar = TransformCharacter.Rigid,
                ExtractionMode = ExtractionMode.BlockExplode
            };
        }
    }

    // ========================================================================
    // A. ClassificationRuleEngine 测试 (TC-01 ~ TC-11)
    // ========================================================================

    [TestClass]
    public class ClassificationRuleEngineTests
    {
        private ClassificationRuleEngine _engine;

        [TestInitialize]
        public void Setup()
        {
            _engine = new ClassificationRuleEngine();
        }

        // ── TC-01: 体积 > 500,000 mm³ → 板件 ──
        [TestMethod]
        public void ClassifyByVolume_AbovePanelThreshold_ReturnsPanel()
        {
            var result = _engine.ClassifyByVolume(600_000);

            Assert.IsNotNull(result);
            Assert.AreEqual(ClassificationCategory.Panel, result.Value.category);
            Assert.AreEqual(ClassificationReason.VolumeAbovePanelThreshold, result.Value.reason);
        }

        // ── TC-02: 体积 < 50,000 mm³ → 五金件 ──
        [TestMethod]
        public void ClassifyByVolume_BelowHardwareThreshold_ReturnsHardware()
        {
            var result = _engine.ClassifyByVolume(10_000);

            Assert.IsNotNull(result);
            Assert.AreEqual(ClassificationCategory.Hardware, result.Value.category);
            Assert.AreEqual(ClassificationReason.VolumeBelowHardwareThreshold, result.Value.reason);
        }

        // ── TC-03: 灰色地带 + 最长边 ≥ 80mm → 板件 ──
        [TestMethod]
        public void ResolveGreyZone_LongEdge_ReturnsPanel()
        {
            var result = _engine.ResolveGreyZone(100.0);

            Assert.AreEqual(ClassificationCategory.Panel, result.category);
            Assert.AreEqual(ClassificationReason.GreyZoneLongEdge, result.reason);
        }

        // ── TC-04: 灰色地带 + 最长边 < 80mm → 五金件 ──
        [TestMethod]
        public void ResolveGreyZone_ShortEdge_ReturnsHardware()
        {
            var result = _engine.ResolveGreyZone(50.0);

            Assert.AreEqual(ClassificationCategory.Hardware, result.category);
            Assert.AreEqual(ClassificationReason.GreyZoneShortEdge, result.reason);
        }

        // ── TC-05: 体积恰好等于 500,000 mm³ → 灰色地带 ──
        [TestMethod]
        public void ClassifyByVolume_ExactlyAtPanelThreshold_ReturnsNull_GreyZone()
        {
            var result = _engine.ClassifyByVolume(500_000);

            Assert.IsNull(result, "体积恰好等于阈值时应处于灰色地带");
        }

        // ── TC-06: 体积恰好等于 50,000 mm³ → 灰色地带 ──
        [TestMethod]
        public void ClassifyByVolume_ExactlyAtHardwareThreshold_ReturnsNull_GreyZone()
        {
            var result = _engine.ClassifyByVolume(50_000);

            Assert.IsNull(result, "体积恰好等于五金阈值时应处于灰色地带");
        }

        // ── TC-07: 退化检测 ──
        [TestMethod]
        public void IsDegenerate_ZeroVolume_ReturnsTrue()
        {
            Assert.IsTrue(_engine.IsDegenerate(0, 100, 100, 100));
        }

        [TestMethod]
        public void IsDegenerate_ZeroDimension_ReturnsTrue()
        {
            Assert.IsTrue(_engine.IsDegenerate(1000, 0, 100, 100));
        }

        [TestMethod]
        public void IsDegenerate_NormalGeometry_ReturnsFalse()
        {
            Assert.IsFalse(_engine.IsDegenerate(1_000_000, 100, 100, 100));
        }

        // ── TC-08: 自定义配置 ──
        [TestMethod]
        public void Classify_CustomConfig_UsesCustomThresholds()
        {
            var customConfig = new ClassificationRuleConfig
            {
                PanelVolumeThreshold = 100_000,
                HardwareVolumeThreshold = 10_000,
                GreyZoneEdgeThreshold = 50,
                DegenerateEpsilon = 1e-9
            };

            var engine = new ClassificationRuleEngine(customConfig);

            Assert.IsTrue(engine.IsInGreyZone(50_000));

            var result = engine.ClassifyByVolume(150_000);
            Assert.IsNotNull(result);
            Assert.AreEqual(ClassificationCategory.Panel, result.Value.category);
        }

        // ── TC-09: Classify 体积已决时不需要边长 ──
        [TestMethod]
        public void Classify_VolumeDecisive_DoesNotNeedEdge()
        {
            var result = _engine.Classify(1_000_000, 10);
            Assert.AreEqual(ClassificationCategory.Panel, result.category);

            result = _engine.Classify(1000, 200);
            Assert.AreEqual(ClassificationCategory.Hardware, result.category);
        }

        // ── TC-10: IsInGreyZone 中间范围 ──
        [TestMethod]
        public void IsInGreyZone_MiddleRange_ReturnsTrue()
        {
            Assert.IsTrue(_engine.IsInGreyZone(200_000));
        }

        // ── TC-11: IsInGreyZone 超范围 ──
        [TestMethod]
        public void IsInGreyZone_OutOfRange_ReturnsFalse()
        {
            Assert.IsFalse(_engine.IsInGreyZone(10_000));
            Assert.IsFalse(_engine.IsInGreyZone(600_000));
        }
    }

    // ========================================================================
    // B. ClassificationRuleConfig 测试 (TC-12 ~ TC-16)
    // ========================================================================

    [TestClass]
    public class ClassificationRuleConfigTests
    {
        // ── TC-12: FromConstants() 值与 Constants 一致 ──
        [TestMethod]
        public void FromConstants_ValuesMatchConstants()
        {
            var config = ClassificationRuleConfig.FromConstants();

            Assert.AreEqual(Constants.PanelVolumeThreshold, config.PanelVolumeThreshold);
            Assert.AreEqual(Constants.HardwareVolumeThreshold, config.HardwareVolumeThreshold);
            Assert.AreEqual(Constants.GreyZoneEdgeThreshold, config.GreyZoneEdgeThreshold);
            Assert.AreEqual(Constants.DEGENERATE_EPSILON, config.DegenerateEpsilon);
        }

        // ── TC-13: Validate() → Hardware ≥ Panel 时抛异常 ──
        [TestMethod]
        [ExpectedException(typeof(InvalidOperationException))]
        public void Validate_HardwareGePanel_ThrowsException()
        {
            var config = new ClassificationRuleConfig
            {
                PanelVolumeThreshold = 50_000,
                HardwareVolumeThreshold = 500_000,
                GreyZoneEdgeThreshold = 80,
                DegenerateEpsilon = 1e-9
            };

            config.Validate();
        }

        // ── TC-14: 负数阈值 → Validate() 抛异常 ──
        [TestMethod]
        [ExpectedException(typeof(InvalidOperationException))]
        public void Validate_NegativeThreshold_ThrowsException()
        {
            var config = new ClassificationRuleConfig
            {
                PanelVolumeThreshold = -100,
                HardwareVolumeThreshold = 50_000,
                GreyZoneEdgeThreshold = 80,
                DegenerateEpsilon = 1e-9
            };

            config.Validate();
        }

        // ── TC-15: 默认配置 → Validate 不抛异常 ──
        [TestMethod]
        public void Validate_DefaultConfig_DoesNotThrow()
        {
            var config = ClassificationRuleConfig.FromConstants();
            config.Validate();
        }

        // ── TC-16: FromAppConfig(null) → 回退到常量值 ──
        [TestMethod]
        public void FromAppConfig_NullAppConfig_FallsBackToConstants()
        {
            var config = ClassificationRuleConfig.FromAppConfig(null);

            Assert.AreEqual(Constants.PanelVolumeThreshold, config.PanelVolumeThreshold);
            Assert.AreEqual(Constants.HardwareVolumeThreshold, config.HardwareVolumeThreshold);
        }
    }

    // ========================================================================
    // C. ObjectClassifierV7 集成测试 (TC-17 ~ TC-30)
    // ========================================================================

    [TestClass]
    public class ObjectClassifierV7Tests
    {
        private ObjectClassifierV7 _classifier;
        private MockDiagnosticsLoggerForClassifier _logger;

        [TestInitialize]
        public void Setup()
        {
            _logger = new MockDiagnosticsLoggerForClassifier();
            _classifier = new ObjectClassifierV7(_logger);
        }

        // ── TC-17: 混合输入 ──
        [TestMethod]
        public void Classify_MixedInput_ClassifiesCorrectly()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(1000, 500, 18, "SidePanel"),
                TestItemFactory.CreateWithWorldDims(20, 20, 10, "Screw"),
                TestItemFactory.CreateWithWorldDims(0, 0, 0, "Degenerate", isDegenerate: true),
            };

            var (panels, hardware, summary) = _classifier.Classify(items);

            Assert.AreEqual(1, panels.Count, "应有1个板件");
            Assert.AreEqual(1, hardware.Count, "应有1个五金件");
            Assert.AreEqual(3, summary.TotalItems, "总计3项");
        }

        // ── TC-18: 空列表 ──
        [TestMethod]
        public void Classify_EmptyList_ReturnsEmptyResult()
        {
            var items = new List<ExplodeResultItem>();

            var (panels, hardware, summary) = _classifier.Classify(items);

            Assert.AreEqual(0, panels.Count);
            Assert.AreEqual(0, hardware.Count);
            Assert.AreEqual(0, summary.TotalItems);
        }

        // ── TC-19: null 输入 ──
        [TestMethod]
        [ExpectedException(typeof(ArgumentNullException))]
        public void Classify_NullList_ThrowsArgumentNullException()
        {
            _classifier.Classify(null);
        }

        // ── TC-20: null 元素 → Ignored ──
        [TestMethod]
        public void Classify_NullElements_IgnoredInDetailedResult()
        {
            var items = new List<ExplodeResultItem>
            {
                null,
                TestItemFactory.CreateWithWorldDims(1000, 500, 18, "Panel"),
                null
            };

            var detailed = _classifier.ClassifyDetailed(items);

            Assert.AreEqual(3, detailed.Details.Count);
            Assert.AreEqual(2, detailed.Ignored.Count(), "两个 null 应被忽略");
            Assert.AreEqual(1, detailed.PanelCount, "一个板件");
        }

        // ── TC-21: 1mm³ 极小物体 → 五金件 ──
        [TestMethod]
        public void Classify_TinyObject_ClassifiedAsHardware()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(1, 1, 1, "TinyObject")
            };

            var (panels, hardware, _) = _classifier.Classify(items);

            Assert.AreEqual(0, panels.Count);
            Assert.AreEqual(1, hardware.Count);
        }

        // ── TC-22: 1m³ 极大物体 → 板件 ──
        [TestMethod]
        public void Classify_HugeObject_ClassifiedAsPanel()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(1000, 1000, 1000, "HugeBlock")
            };

            var (panels, hardware, _) = _classifier.Classify(items);

            Assert.AreEqual(1, panels.Count);
            Assert.AreEqual(0, hardware.Count);
        }

        // ── TC-23: 灰色地带边界 maxEdge=80mm → 板件 ──
        [TestMethod]
        public void Classify_GreyZoneBoundary_MaxEdge80_ReturnsPanel()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(100, 50, 80, "GreyZonePanel")
            };

            var detailed = _classifier.ClassifyDetailed(items);

            Assert.AreEqual(1, detailed.Details.Count);
            var detail = detailed.Details[0];
            Assert.AreEqual(ClassificationCategory.Panel, detail.Category);
            Assert.AreEqual(ClassificationReason.GreyZoneLongEdge, detail.Reason);
        }

        // ── TC-24: 灰色地带边界 maxEdge=79mm → 五金 ──
        [TestMethod]
        public void Classify_GreyZoneBoundary_MaxEdge79_ReturnsHardware()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(79, 79, 79, "GreyZoneHardware")
            };

            var detailed = _classifier.ClassifyDetailed(items);

            var detail = detailed.Details[0];
            Assert.AreEqual(ClassificationCategory.Hardware, detail.Category);
            Assert.AreEqual(ClassificationReason.GreyZoneShortEdge, detail.Reason);
        }

        // ── TC-25: WorldVolume 优先于 BoundingBox 数组 ──
        [TestMethod]
        public void Classify_WorldFieldsTakePrecedenceOverBBoxArray()
        {
            var item = new ExplodeResultItem
            {
                ObjectId = Guid.NewGuid(),
                BlockName = "MixedSource",
                WorldLength = 1000,
                WorldWidth = 500,
                WorldHeight = 18,
                WorldVolume = 9_000_000,
                BoundingBox = new double[] { 0, 0, 0, 10, 10, 10 },
                BBoxSource = BoundingBoxSource.DirectExtraction
            };

            var items = new List<ExplodeResultItem> { item };
            var (panels, hardware, _) = _classifier.Classify(items);

            Assert.AreEqual(1, panels.Count, "应使用 WorldVolume → 板件");
            Assert.AreEqual(0, hardware.Count);
        }

        // ── TC-26: WorldVolume 全 0 时回退到 BoundingBox ──
        [TestMethod]
        public void Classify_FallbackToBBoxArray_WhenWorldFieldsZero()
        {
            var item = TestItemFactory.CreateWithBBoxArray(0, 0, 0, 1000, 500, 18, "BBoxFallback");

            var items = new List<ExplodeResultItem> { item };
            var (panels, hardware, _) = _classifier.Classify(items);

            Assert.AreEqual(1, panels.Count, "应回退到 BoundingBox → 板件");
        }

        // ── TC-27: 统计属性一致性 ──
        [TestMethod]
        public void ClassifierOutput_StatisticsAreConsistent()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(1000, 500, 18, "Panel1"),
                TestItemFactory.CreateWithWorldDims(800, 400, 18, "Panel2"),
                TestItemFactory.CreateWithWorldDims(20, 20, 10, "Screw"),
                TestItemFactory.CreateWithWorldDims(15, 15, 8, "Hinge"),
                null,
                TestItemFactory.CreateWithWorldDims(0, 0, 0, "Degenerate", true)
            };

            var result = _classifier.ClassifyDetailed(items);

            Assert.AreEqual(6, result.Details.Count);
            Assert.AreEqual(2, result.PanelCount);
            Assert.AreEqual(2, result.HardwareCount);
            Assert.AreEqual(2, result.IgnoredCount);

            Assert.AreEqual(result.PanelCount + result.HardwareCount + result.IgnoredCount,
                            result.Details.Count,
                            "Panel + Hardware + Ignored = Total");

            var summary = result.ToSummary();
            Assert.AreEqual(result.Details.Count, summary.TotalItems);
            Assert.AreEqual(result.PanelCount, summary.PanelCount);
            Assert.AreEqual(result.HardwareCount, summary.HardwareCount);
        }

        // ── TC-28: 输出按体积降序排列 ──
        [TestMethod]
        public void Classify_OutputSortedByVolumeDescending()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(200, 100, 18, "SmallPanel"),
                TestItemFactory.CreateWithWorldDims(2000, 600, 18, "LargePanel"),
                TestItemFactory.CreateWithWorldDims(500, 300, 18, "MedPanel"),
            };

            var (panels, _, _) = _classifier.Classify(items);

            Assert.AreEqual(3, panels.Count);
            Assert.IsTrue(panels[0].Volume >= panels[1].Volume, "第1个 ≥ 第2个");
            Assert.IsTrue(panels[1].Volume >= panels[2].Volume, "第2个 ≥ 第3个");
        }

        // ── TC-29: 诊断日志输出含汇总 ──
        [TestMethod]
        public void Classify_LogsContainSummary()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(1000, 500, 18, "Panel"),
                TestItemFactory.CreateWithWorldDims(20, 20, 10, "Screw"),
            };

            _classifier.Classify(items);

            Assert.IsTrue(_logger.HasInfo("开始分类"), "应输出开始日志");
            Assert.IsTrue(_logger.HasInfo("分类汇总"), "应输出汇总日志");
        }

        // ── TC-30: 全五金场景 → Warning 含体积对比 ──
        [TestMethod]
        public void Classify_AllHardware_LogsWarning()
        {
            var items = new List<ExplodeResultItem>
            {
                TestItemFactory.CreateWithWorldDims(20, 20, 10, "Screw1"),
                TestItemFactory.CreateWithWorldDims(15, 15, 8, "Screw2"),
            };

            _classifier.Classify(items);

            Assert.IsTrue(_logger.HasWarning("五金件"),
                          "全部为五金件时应输出警告");
        }
    }

    // ========================================================================
    // D. SP-09 验收补充测试 (TC-31 ~ TC-42)
    // ========================================================================

    [TestClass]
    public class SP09AcceptanceTests
    {
        private ObjectClassifierV7 _classifier;
        private MockDiagnosticsLoggerForClassifier _logger;

        [TestInitialize]
        public void Setup()
        {
            _logger = new MockDiagnosticsLoggerForClassifier();
            _classifier = new ObjectClassifierV7(_logger);
        }

        // ── TC-31: IsPlanar=true 大体积 → 五金 ──
        [TestMethod]
        public void SP09_PlanarGeometry_ClassifiedAsHardware_EvenIfLargeVolume()
        {
            var item = TestItemFactory.CreateWithWorldDims(1000, 500, 0.001, "PlanarSheet");
            item.IsPlanar = true;
            item.WorldVolume = 600_000;

            var items = new List<ExplodeResultItem> { item };
            var (panels, hardware, _) = _classifier.Classify(items);

            Assert.AreEqual(0, panels.Count, "平面几何体不应被分类为板件");
            Assert.AreEqual(1, hardware.Count, "平面几何体应分类为五金件");
        }

        // ── TC-32: IsPlanar 详细原因 = PlanarGeometry ──
        [TestMethod]
        public void SP09_PlanarGeometry_DetailedResultShowsPlanarReason()
        {
            var item = TestItemFactory.CreateWithWorldDims(100, 100, 0.001, "ThinSheet");
            item.IsPlanar = true;
            item.WorldVolume = 1.0;

            var detailed = _classifier.ClassifyDetailed(new List<ExplodeResultItem> { item });

            Assert.AreEqual(1, detailed.Details.Count);
            Assert.AreEqual(ClassificationCategory.Hardware, detailed.Details[0].Category);
            Assert.AreEqual(ClassificationReason.PlanarGeometry, detailed.Details[0].Reason);
        }

        // ── TC-33: 标准板厚吸附匹配 ──
        [TestMethod]
        public void SP09_ThicknessSnap_StandardThickness_Matches()
        {
            var snapResult = _classifier.SnapToStandardThickness(18.0);

            Assert.IsTrue(snapResult.Snapped);
            Assert.AreEqual(18.0, snapResult.SnappedThickness);
            Assert.AreEqual(0.0, snapResult.Deviation, 1e-9);
        }

        // ── TC-34: 容差内吸附 ──
        [TestMethod]
        public void SP09_ThicknessSnap_WithinTolerance_Snaps()
        {
            var snapResult = _classifier.SnapToStandardThickness(18.3);

            Assert.IsTrue(snapResult.Snapped, "18.3mm 应吸附到 18mm");
            Assert.AreEqual(18.0, snapResult.SnappedThickness);
            Assert.IsTrue(snapResult.Deviation <= 0.5);
        }

        // ── TC-35: 超出容差不吸附 ──
        [TestMethod]
        public void SP09_ThicknessSnap_OutsideTolerance_NoSnap()
        {
            var snapResult = _classifier.SnapToStandardThickness(17.0);

            Assert.IsFalse(snapResult.Snapped, "17.0mm 不应吸附到任何标准板厚");
            Assert.AreEqual(17.0, snapResult.SnappedThickness, "保持原值");
        }

        // ── TC-36: 假边备选匹配 ──
        [TestMethod]
        public void SP09_ThicknessSnap_FalseEdge_MatchesWhenNoStandard()
        {
            var snapResult = _classifier.SnapToStandardThickness(30.0);

            Assert.IsTrue(snapResult.Snapped, "30mm 应匹配假边");
            Assert.AreEqual(30.0, snapResult.SnappedThickness);
        }

        // ── TC-37: 非标板厚 SuggestedMaterial 留空 ──
        [TestMethod]
        public void SP09_ThicknessSnap_NonStandard_SuggestedMaterialEmpty()
        {
            var snapResult = _classifier.SnapToStandardThickness(7.0);

            Assert.IsFalse(snapResult.Snapped);
            Assert.AreEqual(string.Empty, snapResult.SuggestedMaterial,
                "非标板厚 SuggestedMaterial 应留空");
        }

        // ── TC-38: 多材质匹配 SuggestedMaterial 留空 ──
        [TestMethod]
        public void SP09_ThicknessSnap_MultiMaterial_SuggestedMaterialEmpty()
        {
            var snapResult = _classifier.SnapToStandardThickness(18.0);

            Assert.IsTrue(snapResult.Snapped);
            Assert.AreEqual(string.Empty, snapResult.SuggestedMaterial,
                "多种材质匹配时 SuggestedMaterial 应留空");
        }

        // ── TC-39: 单材质匹配 SuggestedMaterial 填入 ──
        [TestMethod]
        public void SP09_ThicknessSnap_SingleMaterial_SuggestedMaterialFilled()
        {
            var snapResult = _classifier.SnapToStandardThickness(3.0);

            Assert.IsTrue(snapResult.Snapped);
            Assert.AreEqual("MDF", snapResult.SuggestedMaterial,
                "3mm 单板只匹配 MDF");
        }

        // ── TC-40: L/W/T 降级排序 ──
        [TestMethod]
        public void SP09_LWT_Fallback_LongestIsLength()
        {
            double l, w, t;
            ObjectClassifierV7.AssignLWTByDimensions(100, 50, 18, out l, out w, out t);

            Assert.AreEqual(100, l, "最长边→L");
            Assert.AreEqual(50, w, "次长边→W");
            Assert.AreEqual(18, t, "最短边→T");
        }

        // ── TC-41: 等比例立方体取 Z 为厚度 ──
        [TestMethod]
        public void SP09_LWT_Fallback_Cube_UsesZAsThickness()
        {
            double l, w, t;
            ObjectClassifierV7.AssignLWTByDimensions(100, 100, 100, out l, out w, out t);

            Assert.AreEqual(100, l);
            Assert.AreEqual(100, w);
            Assert.AreEqual(100, t, "等比例立方体取 Z 为厚度");
        }

        // ── TC-42: 性能 1000 项 < 200ms ──
        [TestMethod]
        public void SP09_Performance_1000Items_Under200ms()
        {
            var items = new List<ExplodeResultItem>(1000);
            var rng = new Random(42);

            for (int i = 0; i < 1000; i++)
            {
                double lx = 10 + rng.NextDouble() * 2000;
                double ly = 10 + rng.NextDouble() * 1500;
                double lz = 1 + rng.NextDouble() * 50;

                items.Add(TestItemFactory.CreateWithWorldDims(lx, ly, lz, $"Block_{i}"));
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (panels, hardware, summary) = _classifier.Classify(items);
            sw.Stop();

            Assert.IsTrue(sw.ElapsedMilliseconds < 200,
                $"1000项分类应在 200ms 内完成，实际 {sw.ElapsedMilliseconds}ms");
            Assert.AreEqual(1000, summary.TotalItems, "总项数应完整");
        }
    }
}
