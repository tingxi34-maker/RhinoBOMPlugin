// ============================================================================
// sp03-UnitConverterTests.cs
// SP-03 单位转换层 — 单元测试
//
// 测试用例分布 (5 个核心用例 + 扩展覆盖):
//   TC-01: 模型单位 = mm → scaleFactor=1.0，跳过转换，无副作用
//   TC-02: 模型单位 = m  → scaleFactor=1000.0，坐标 ×1000
//   TC-03: 模型单位 = cm → scaleFactor=10.0，坐标 ×10
//   TC-04: 空 items 列表 → 不报错，直接返回
//   TC-05: 转换后体积验证 → 2440×1220×18mm 体积 ≈ 53,678,400 mm³（容差 ±0.1%）
//
// 扩展覆盖 (对应 SP-09 验收标准):
//   TC-06: scaleFactor = 0 → ArgumentOutOfRangeException
//   TC-07: scaleFactor < 0 → ArgumentOutOfRangeException
//   TC-08: 包围盒无效值 → 跳过该项，Source 标记为 Failed
//   TC-09: 转换后 BBoxSource 重置为 DirectExtraction
//   TC-10: 转换后各方向尺寸（Length/Width/Height）同步更新
//
// 对应 SP-09 验收标准:
//   - 模型单位=mm → scaleFactor=1.0，跳过转换，无副作用
//   - 模型单位=m → scaleFactor=1000.0，所有包围盒坐标 ×1000
//   - 模型单位=cm → scaleFactor=10.0，所有包围盒坐标 ×10
//   - 空 items 列表 → 不报错，直接返回
//   - 转换后体积验证 → 2440×1220×18mm 体积 ≈ 53,678,400 mm³（容差 ±0.1%）
//   - 转换后各方向尺寸（Length/Width/Height）同步更新
//   - scaleFactor <= 0 → ArgumentOutOfRangeException
//   - 包围盒无效值 → 跳过该项，Source 标记为 Failed
//   - 转换后每个 item 的世界包围盒 Source 重置为 DirectExtraction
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
    // 模拟对象 — 用于隔离测试
    // ========================================================================

    /// <summary>
    /// 模拟诊断日志记录器 — 记录所有日志调用用于断言。
    /// </summary>
    public class MockDiagnosticsLoggerForUnitConverter : IDiagnosticsLogger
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

        /// <summary>
        /// 检查是否包含指定级别的日志。
        /// </summary>
        public bool HasLog(string level, string tagContains = null, string messageContains = null)
        {
            return Logs.Any(l =>
                l.Level == level &&
                (tagContains == null || l.Tag.Contains(tagContains)) &&
                (messageContains == null || l.Message.Contains(messageContains)));
        }

        /// <summary>
        /// 获取指定级别的日志数量。
        /// </summary>
        public int CountLogs(string level = null)
        {
            return level == null
                ? Logs.Count
                : Logs.Count(l => l.Level == level);
        }
    }

    // ========================================================================
    // 测试辅助方法 — 创建测试数据
    // ========================================================================

    /// <summary>
    /// 测试数据工厂 — 创建 <see cref="ExplodeResultItem"/> 测试实例。
    /// </summary>
    public static class UnitConverterTestFactory
    {
        /// <summary>
        /// 创建标准测试板件（包围盒为模型单位）。
        /// </summary>
        /// <param name="minX">包围盒 MinX。</param>
        /// <param name="minY">包围盒 MinY。</param>
        /// <param name="minZ">包围盒 MinZ。</param>
        /// <param name="maxX">包围盒 MaxX。</param>
        /// <param name="maxY">包围盒 MaxY。</param>
        /// <param name="maxZ">包围盒 MaxZ。</param>
        /// <param name="blockName">块名称（可选）。</param>
        /// <returns>初始化的 ExplodeResultItem。</returns>
        public static ExplodeResultItem CreateItem(
            double minX, double minY, double minZ,
            double maxX, double maxY, double maxZ,
            string blockName = "TestBlock")
        {
            var item = new ExplodeResultItem
            {
                ObjectId = Guid.NewGuid(),
                BlockName = blockName,
                NestingDepth = 0,
                BoundingBox = new double[] { minX, minY, minZ, maxX, maxY, maxZ },
                BBoxSource = BoundingBoxSource.DirectExtraction,
                WorldLength = maxX - minX,
                WorldWidth  = maxY - minY,
                WorldHeight = maxZ - minZ,
            };
            item.WorldVolume = item.WorldLength * item.WorldWidth * item.WorldHeight;
            return item;
        }

        /// <summary>
        /// 创建 2440×1220×18 标准板件（模型单位=mm）。
        /// 原始尺寸以 mm 计，包围盒原点为 (0,0,0)。
        /// </summary>
        public static ExplodeResultItem CreateStandardPanelMm()
        {
            return CreateItem(0, 0, 0, 2440, 1220, 18, "标准板件-2440x1220x18");
        }

        /// <summary>
        /// 创建 2440×1220×18 标准板件（模型单位=m，即尺寸为 2.44×1.22×0.018）。
        /// </summary>
        public static ExplodeResultItem CreateStandardPanelM()
        {
            return CreateItem(0, 0, 0, 2.44, 1.22, 0.018, "标准板件-米单位");
        }

        /// <summary>
        /// 创建无效包围盒 item（null BoundingBox）。
        /// </summary>
        public static ExplodeResultItem CreateInvalidItem()
        {
            return new ExplodeResultItem
            {
                ObjectId = Guid.NewGuid(),
                BlockName = "无效包围盒项",
                BoundingBox = null,
                BBoxSource = BoundingBoxSource.JsonParsing
            };
        }

        /// <summary>
        /// 创建包围盒长度不足的 item（只有 4 个分量）。
        /// </summary>
        public static ExplodeResultItem CreateShortBoundingBoxItem()
        {
            return new ExplodeResultItem
            {
                ObjectId = Guid.NewGuid(),
                BlockName = "短包围盒项",
                BoundingBox = new double[] { 0, 0, 0, 100 },
                BBoxSource = BoundingBoxSource.MatrixEstimation
            };
        }
    }

    // ========================================================================
    // 单元测试类
    // ========================================================================

    [TestClass]
    public class UnitConverterTests
    {
        private MockDiagnosticsLoggerForUnitConverter _logger;
        private UnitConverter _converter;

        [TestInitialize]
        public void SetUp()
        {
            _logger = new MockDiagnosticsLoggerForUnitConverter();
            _converter = new UnitConverter(_logger);
        }

        // ================================================================
        // TC-01: 模型单位 = mm → scaleFactor=1.0，跳过转换，无副作用
        // ================================================================

        [TestMethod]
        public void TC01_ScaleFactor_1_0_ShouldSkipConversion()
        {
            // Arrange: 创建标准板件（mm 单位）
            var item = UnitConverterTestFactory.CreateStandardPanelMm();
            var items = new List<ExplodeResultItem> { item };

            // 记录转换前的值
            double originalLength = item.WorldLength;
            double originalWidth  = item.WorldWidth;
            double originalHeight = item.WorldHeight;
            double originalVolume = item.WorldVolume;
            var originalBBox = (double[])item.BoundingBox.Clone();

            // Act: scaleFactor=1.0 表示已是 mm，跳过转换
            _converter.ConvertBoundingBoxesToMm(items, 1.0);

            // Assert: 所有值保持不变
            Assert.AreEqual(originalLength, item.WorldLength, 1e-9, "WorldLength 不应改变");
            Assert.AreEqual(originalWidth,  item.WorldWidth,  1e-9, "WorldWidth 不应改变");
            Assert.AreEqual(originalHeight, item.WorldHeight, 1e-9, "WorldHeight 不应改变");
            Assert.AreEqual(originalVolume, item.WorldVolume, 1e-9, "WorldVolume 不应改变");

            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(originalBBox[i], item.BoundingBox[i], 1e-9,
                    $"BoundingBox[{i}] 不应改变");
            }

            // 验证日志: 包含跳过转换信息
            Assert.IsTrue(
                _logger.HasLog("Info", "UnitConverter", "跳过转换"),
                "应输出跳过转换日志");
        }

        // ================================================================
        // TC-02: 模型单位 = m → scaleFactor=1000.0，坐标 ×1000
        // ================================================================

        [TestMethod]
        public void TC02_ScaleFactor_1000_0_ShouldConvertCoordsToMm()
        {
            // Arrange: 创建模型单位为 m 的标准板件（2.44×1.22×0.018 m）
            var item = UnitConverterTestFactory.CreateStandardPanelM();
            var items = new List<ExplodeResultItem> { item };

            // Act: scaleFactor=1000.0（m → mm）
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: 坐标应 ×1000
            Assert.AreEqual(0.0,    item.BoundingBox[0], 1e-6, "MinX 转换后应为 0");
            Assert.AreEqual(0.0,    item.BoundingBox[1], 1e-6, "MinY 转换后应为 0");
            Assert.AreEqual(0.0,    item.BoundingBox[2], 1e-6, "MinZ 转换后应为 0");
            Assert.AreEqual(2440.0, item.BoundingBox[3], 1e-3, "MaxX 转换后应为 2440 mm");
            Assert.AreEqual(1220.0, item.BoundingBox[4], 1e-3, "MaxY 转换后应为 1220 mm");
            Assert.AreEqual(18.0,   item.BoundingBox[5], 1e-3, "MaxZ 转换后应为 18 mm");

            // Assert: 尺寸同步更新
            Assert.AreEqual(2440.0, item.WorldLength, 1e-3, "WorldLength 应同步更新为 2440 mm");
            Assert.AreEqual(1220.0, item.WorldWidth,  1e-3, "WorldWidth 应同步更新为 1220 mm");
            Assert.AreEqual(18.0,   item.WorldHeight, 1e-3, "WorldHeight 应同步更新为 18 mm");
        }

        // ================================================================
        // TC-03: 模型单位 = cm → scaleFactor=10.0，坐标 ×10
        // ================================================================

        [TestMethod]
        public void TC03_ScaleFactor_10_0_ShouldConvertCoordsToMm()
        {
            // Arrange: 创建模型单位为 cm 的板件（244×122×1.8 cm）
            var item = UnitConverterTestFactory.CreateItem(
                0, 0, 0, 244, 122, 1.8, "板件-cm单位");
            var items = new List<ExplodeResultItem> { item };

            // Act: scaleFactor=10.0（cm → mm）
            _converter.ConvertBoundingBoxesToMm(items, 10.0);

            // Assert: 坐标应 ×10
            Assert.AreEqual(2440.0, item.BoundingBox[3], 1e-3, "MaxX 转换后应为 2440 mm");
            Assert.AreEqual(1220.0, item.BoundingBox[4], 1e-3, "MaxY 转换后应为 1220 mm");
            Assert.AreEqual(18.0,   item.BoundingBox[5], 1e-3, "MaxZ 转换后应为 18 mm");

            // Assert: 尺寸同步更新
            Assert.AreEqual(2440.0, item.WorldLength, 1e-3, "WorldLength 应同步更新为 2440 mm");
            Assert.AreEqual(1220.0, item.WorldWidth,  1e-3, "WorldWidth 应同步更新为 1220 mm");
            Assert.AreEqual(18.0,   item.WorldHeight, 1e-3, "WorldHeight 应同步更新为 18 mm");
        }

        // ================================================================
        // TC-04: 空 items 列表 → 不报错，直接返回
        // ================================================================

        [TestMethod]
        public void TC04_EmptyList_ShouldNotThrow()
        {
            // Arrange: 空列表
            var items = new List<ExplodeResultItem>();

            // Act & Assert: 不应抛出异常
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Arrange: null 列表
            // Act & Assert: 不应抛出异常
            _converter.ConvertBoundingBoxesToMm(null, 1000.0);
        }

        // ================================================================
        // TC-05: 转换后体积验证
        //   2440×1220×18mm = 53,678,400 mm³（容差 ±0.1%）
        // ================================================================

        [TestMethod]
        public void TC05_VolumeVerification_ShouldBeCorrect()
        {
            // Arrange: 创建模型单位为 m 的标准板件（2.44×1.22×0.018 m）
            // 转换后应为 2440×1220×18 mm
            var item = UnitConverterTestFactory.CreateStandardPanelM();
            var items = new List<ExplodeResultItem> { item };

            // 预期体积: 2440 × 1220 × 18 = 53,678,400 mm³
            const double expectedVolume = 2440.0 * 1220.0 * 18.0; // = 53,678,400
            const double tolerance = expectedVolume * 0.001; // ±0.1%

            // Act: scaleFactor=1000.0（m → mm）
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: 体积应在容差范围内
            Assert.AreEqual(expectedVolume, item.WorldVolume, tolerance,
                $"转换后体积应为 {expectedVolume:F0} mm³（容差 ±0.1%），" +
                $"实际: {item.WorldVolume:F0} mm³");

            // Assert: 体积 = Length × Width × Height
            Assert.AreEqual(
                item.WorldLength * item.WorldWidth * item.WorldHeight,
                item.WorldVolume,
                1e-6,
                "WorldVolume 应等于 WorldLength × WorldWidth × WorldHeight");
        }

        // ================================================================
        // TC-06: scaleFactor = 0 → ArgumentOutOfRangeException
        // ================================================================

        [TestMethod]
        [ExpectedException(typeof(ArgumentOutOfRangeException))]
        public void TC06_ScaleFactor_Zero_ShouldThrow()
        {
            // Arrange
            var items = new List<ExplodeResultItem>
            {
                UnitConverterTestFactory.CreateStandardPanelMm()
            };

            // Act: scaleFactor=0 为无效状态，应抛出 ArgumentOutOfRangeException
            _converter.ConvertBoundingBoxesToMm(items, 0.0);

            // Assert: ExpectedException 处理断言
        }

        // ================================================================
        // TC-07: scaleFactor < 0 → ArgumentOutOfRangeException
        // ================================================================

        [TestMethod]
        [ExpectedException(typeof(ArgumentOutOfRangeException))]
        public void TC07_ScaleFactor_Negative_ShouldThrow()
        {
            // Arrange
            var items = new List<ExplodeResultItem>
            {
                UnitConverterTestFactory.CreateStandardPanelM()
            };

            // Act: scaleFactor=-1000.0 为无效状态，应抛出 ArgumentOutOfRangeException
            // 快速失败，避免在异常状态下继续执行产生错误数据
            _converter.ConvertBoundingBoxesToMm(items, -1000.0);

            // Assert: ExpectedException 处理断言
        }

        // ================================================================
        // TC-08: 包围盒无效值 → 跳过该项，Source 标记为 Failed
        // ================================================================

        [TestMethod]
        public void TC08_InvalidBoundingBox_ShouldSkipAndMarkFailed()
        {
            // Arrange: 混合有效和无效项
            var validItem   = UnitConverterTestFactory.CreateStandardPanelM();
            var nullBBox    = UnitConverterTestFactory.CreateInvalidItem();    // BoundingBox = null
            var shortBBox   = UnitConverterTestFactory.CreateShortBoundingBoxItem(); // 长度不足

            var items = new List<ExplodeResultItem> { validItem, nullBBox, shortBBox };

            // Act: scaleFactor=1000.0（m → mm）
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: 有效项正常转换
            Assert.AreEqual(2440.0, validItem.BoundingBox[3], 1e-3,
                "有效项应正常转换");
            Assert.AreEqual(BoundingBoxSource.DirectExtraction, validItem.BBoxSource,
                "有效项 BBoxSource 应为 DirectExtraction");

            // Assert: null BoundingBox 项被标记为 Failed
            Assert.AreEqual(BoundingBoxSource.Failed, nullBBox.BBoxSource,
                "null BoundingBox 项 Source 应标记为 Failed");

            // Assert: 短 BoundingBox 项被标记为 Failed
            Assert.AreEqual(BoundingBoxSource.Failed, shortBBox.BBoxSource,
                "短 BoundingBox 项 Source 应标记为 Failed");
        }

        // ================================================================
        // TC-09: 转换后 BBoxSource 重置为 DirectExtraction
        // ================================================================

        [TestMethod]
        public void TC09_AfterConversion_BBoxSource_ShouldResetToDirectExtraction()
        {
            // Arrange: 创建一项 JsonParsing 来源的 item
            var item = UnitConverterTestFactory.CreateStandardPanelM();
            item.BBoxSource = BoundingBoxSource.JsonParsing;

            var items = new List<ExplodeResultItem> { item };

            // Act
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: BBoxSource 应重置为 DirectExtraction
            Assert.AreEqual(BoundingBoxSource.DirectExtraction, item.BBoxSource,
                "转换后 BBoxSource 应重置为 DirectExtraction，防止过期标记");
        }

        // ================================================================
        // TC-10: 转换后各方向尺寸同步更新
        // ================================================================

        [TestMethod]
        public void TC10_AfterConversion_Dimensions_ShouldBeSynced()
        {
            // Arrange: 创建偏移包围盒（Min 不为零）
            var item = UnitConverterTestFactory.CreateItem(
                1.0, 2.0, 3.0,   // Min (m)
                4.0, 5.0, 6.0,   // Max (m)
                "偏移板件");
            // 原始尺寸 (m): L=3, W=3, H=3, V=27
            var items = new List<ExplodeResultItem> { item };

            // Act: scaleFactor=1000.0（m → mm）
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: Min/Max 坐标正确转换
            Assert.AreEqual(1000.0, item.BoundingBox[0], 1e-3, "MinX 转换后应为 1000 mm");
            Assert.AreEqual(2000.0, item.BoundingBox[1], 1e-3, "MinY 转换后应为 2000 mm");
            Assert.AreEqual(3000.0, item.BoundingBox[2], 1e-3, "MinZ 转换后应为 3000 mm");
            Assert.AreEqual(4000.0, item.BoundingBox[3], 1e-3, "MaxX 转换后应为 4000 mm");
            Assert.AreEqual(5000.0, item.BoundingBox[4], 1e-3, "MaxY 转换后应为 5000 mm");
            Assert.AreEqual(6000.0, item.BoundingBox[5], 1e-3, "MaxZ 转换后应为 6000 mm");

            // Assert: 各方向尺寸同步更新（L = MaxX-MinX = 3000 mm）
            Assert.AreEqual(3000.0, item.WorldLength, 1e-3,
                "WorldLength 应为 MaxX-MinX = 3000 mm");
            Assert.AreEqual(3000.0, item.WorldWidth, 1e-3,
                "WorldWidth 应为 MaxY-MinY = 3000 mm");
            Assert.AreEqual(3000.0, item.WorldHeight, 1e-3,
                "WorldHeight 应为 MaxZ-MinZ = 3000 mm");

            // Assert: 体积 = 3000³ = 27,000,000,000 mm³
            const double expectedVolume = 3000.0 * 3000.0 * 3000.0; // = 27,000,000,000
            Assert.AreEqual(expectedVolume, item.WorldVolume, 1e-3,
                $"WorldVolume 应为 {expectedVolume:F0} mm³");
        }

        // ================================================================
        // 扩展: 多项批量转换验证
        // ================================================================

        [TestMethod]
        public void BatchConversion_MultipleItems_ShouldConvertAll()
        {
            // Arrange: 创建多个不同单位的板件（均模拟为 m 单位）
            var items = new List<ExplodeResultItem>
            {
                UnitConverterTestFactory.CreateStandardPanelM(),
                UnitConverterTestFactory.CreateItem(0, 0, 0, 1.0, 0.5, 0.025, "小板件"),
                UnitConverterTestFactory.CreateItem(0, 0, 0, 3.0, 1.5, 0.030, "大板件"),
            };

            // Act
            _converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: 所有项均被转换
            Assert.AreEqual(2440.0, items[0].WorldLength, 1e-3, "第 1 项长度应为 2440 mm");
            Assert.AreEqual(1000.0, items[1].WorldLength, 1e-3, "第 2 项长度应为 1000 mm");
            Assert.AreEqual(3000.0, items[2].WorldLength, 1e-3, "第 3 项长度应为 3000 mm");

            // Assert: 日志应包含批量转换信息
            Assert.IsTrue(
                _logger.HasLog("Info", "UnitConverter", "单位转换完成"),
                "应输出转换完成日志");
        }

        // ================================================================
        // 扩展: 无 logger 时不抛异常（安全降级）
        // ================================================================

        [TestMethod]
        public void NoLogger_ShouldNotThrow()
        {
            // Arrange: 不传入 logger
            var converter = new UnitConverter(logger: null);
            var items = new List<ExplodeResultItem>
            {
                UnitConverterTestFactory.CreateStandardPanelM()
            };

            // Act & Assert: 不应抛出异常
            converter.ConvertBoundingBoxesToMm(items, 1000.0);

            // Assert: 转换正常执行
            Assert.AreEqual(2440.0, items[0].WorldLength, 1e-3,
                "无 logger 时转换仍应正常执行");
        }
    }
}

// ============================================================================
// 文件结束 — sp03-UnitConverterTests.cs
// ============================================================================
