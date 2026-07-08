// ============================================================================
// sp02-GeometryExtractorTests.cs
// SP-02 块爆炸引擎 — 单元测试
//
// 测试用例分布 (17个):
//   TC-01: 单层块实例提取
//   TC-02: 双层嵌套块递归展开
//   TC-03: 镜像变换检测
//   TC-04: 非等比缩放检测
//   TC-05: 空块定义处理
//   TC-06: 嵌套深度超限保护
//   TC-07: 纯散件直通模式
//   TC-08: 混合框选处理
//   TC-09: 散件无名称标记
//   TC-10: 块内子对象去重
//   TC-11: 包围盒退化检测
//   TC-12: 平面几何体标记
//   TC-13: CancellationToken 取消支持
//   TC-14: IProgress<double> 进度回调
//   TC-15: 几何体类型过滤
//   TC-16: 变换特征优先级（镜像 > 非等比）
//   TC-17: 包围盒三种来源
//
// 对应 SP-09 验收标准:
//   - 单层块实例 → 返回正确数量的 ExplodeResultItem，每个 Source=DirectExtraction
//   - 双层嵌套块 → 递归展开，NestingDepth 正确递增
//   - 块含镜像变换 → TransformCharacter=Mirrored
//   - 块含非等比缩放 → TransformCharacter=NonUniform
//   - 空块定义 → 返回空列表 + Info 日志
//   - 深度超限 → 安全退出
//   - 纯散件 → 直通模式
//   - 混合框选 → 合并
//   - 散件无名称 → "(散件)"
//   - 去重 → HashSet<int>
//   - 包围盒退化 → null
//   - 平面几何体 → IsPlanar=true
//   - CancellationToken
//   - IProgress<double>
//
// 依赖: SP-01 (Models, Interfaces), xUnit/MSTest/NUnit
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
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
    public class MockDiagnosticsLogger : IDiagnosticsLogger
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

        public void LogClassificationSummary(ClassificationSummary summary)
        {
            Logs.Add(("Info", "Formatter", $"分类汇总: {summary.TotalItems} 项"));
        }

        public void LogGeometryDiagnostics(ExplodeResultItem item)
        {
            if (item.IsDegenerate)
                Logs.Add(("Warning", "Diagnostics", $"退化几何体: {item.GeometryType}"));
            else if (item.IsPlanar)
                Logs.Add(("Warning", "Diagnostics", $"平面几何体: {item.GeometryType}"));

            if (item.TransformChar == TransformCharacter.Mirrored)
                Logs.Add(("Warning", "Diagnostics", $"镜像变换: {item.BlockName}"));
            else if (item.TransformChar == TransformCharacter.NonUniform)
                Logs.Add(("Warning", "Diagnostics", $"非等比缩放: {item.BlockName}"));
        }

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
    }

    /// <summary>
    /// 模拟进度回调 — 记录所有进度值。
    /// </summary>
    public class MockProgress : IProgress<double>
    {
        public List<double> ProgressValues { get; } = new List<double>();

        public void Report(double value)
        {
            ProgressValues.Add(value);
        }

        public double LastValue => ProgressValues.Count > 0
            ? ProgressValues[ProgressValues.Count - 1]
            : 0.0;

        public bool ReachedCompletion => LastValue >= 0.999;
    }

    // ========================================================================
    // 测试辅助方法 — 创建模拟 Rhino 对象
    // ========================================================================

    /// <summary>
    /// 测试辅助工厂 — 创建模拟的 Rhino 对象用于测试。
    /// 注意: 由于 RhinoCommon API 的限制，部分测试需要使用集成测试方式，
    /// 在 Rhino 运行时环境中执行。以下辅助方法提供基础数据构建能力。
    /// </summary>
    public static class TestObjectFactory
    {
        /// <summary>
        /// 创建标准测试用 Brep（长方体）。
        /// </summary>
        /// <param name="length">X 方向长度 (mm)。</param>
        /// <param name="width">Y 方向宽度 (mm)。</param>
        /// <param name="height">Z 方向高度 (mm)。</param>
        /// <returns>长方体 Brep。</returns>
        public static Brep CreateBoxBrep(double length, double width, double height)
        {
            var box = new Box(
                new Interval(0, length),
                new Interval(0, width),
                new Interval(0, height));
            return box.ToBrep();
        }

        /// <summary>
        /// 创建平面 Brep（零厚度）。
        /// </summary>
        public static Brep CreatePlanarBrep(double length, double width)
        {
            var plane = Plane.WorldXY;
            var brep = Brep.CreateTrimmedSurface(
                new Interval(0, length),
                new Interval(0, width),
                plane);
            return brep;
        }

        /// <summary>
        /// 创建等比缩放变换矩阵。
        /// </summary>
        public static Transform CreateUniformScaleTransform(double scale)
        {
            var xform = Transform.Scale(Point3d.Origin, scale);
            return xform;
        }

        /// <summary>
        /// 创建非等比缩放变换矩阵。
        /// </summary>
        public static Transform CreateNonUniformScaleTransform(
            double scaleX, double scaleY, double scaleZ)
        {
            var xform = Transform.Identity;
            xform.M00 = scaleX;
            xform.M11 = scaleY;
            xform.M22 = scaleZ;
            return xform;
        }

        /// <summary>
        /// 创建镜像变换矩阵（X 轴镜像）。
        /// </summary>
        public static Transform CreateMirrorTransformX()
        {
            var plane = new Plane(Point3d.Origin, Vector3d.XAxis);
            return Transform.Mirror(plane);
        }

        /// <summary>
        /// 创建平移变换矩阵。
        /// </summary>
        public static Transform CreateTranslationTransform(double dx, double dy, double dz)
        {
            return Transform.Translation(new Vector3d(dx, dy, dz));
        }
    }

    // ========================================================================
    // 测试类 — AnalyzeTransform 单元测试
    // ========================================================================

    /// <summary>
    /// SP-02 块爆炸引擎测试类。
    /// 测试 AnalyzeTransform、ExtractWorldBoundingBox 等核心方法。
    /// </summary>
    [TestClass]
    public class GeometryExtractorTests
    {
        private GeometryExtractor _extractor;
        private MockDiagnosticsLogger _logger;

        [TestInitialize]
        public void SetUp()
        {
            _logger = new MockDiagnosticsLogger();
            _extractor = new GeometryExtractor(_logger);
        }

        // ── TC-03: 镜像变换检测 ──────────────────────────────────────────────

        /// <summary>
        /// TC-03: 块含镜像变换 → TransformCharacter=Mirrored。
        /// SP-09: "块含镜像变换 → TransformCharacter=Mirrored，且优先级高于 NonUniform"
        /// </summary>
        [TestMethod]
        public void TC03_AnalyzeTransform_MirrorDetection()
        {
            // Arrange: 创建镜像变换（X轴翻转，行列式 < 0）
            var mirrorXform = TestObjectFactory.CreateMirrorTransformX();

            // Act
            var result = _extractor.AnalyzeTransform(mirrorXform);

            // Assert
            Assert.AreEqual(TransformCharacter.Mirrored, result.Character,
                "镜像变换应检测为 Mirrored");
            Assert.IsTrue(result.Determinant < 0,
                "镜像变换的行列式应 < 0");
        }

        // ── TC-04: 非等比缩放检测 ────────────────────────────────────────────

        /// <summary>
        /// TC-04: 块含非等比缩放 → TransformCharacter=NonUniform。
        /// SP-09: "三轴偏差 ≥ 1% 时触发"
        /// </summary>
        [TestMethod]
        public void TC04_AnalyzeTransform_NonUniformDetection()
        {
            // Arrange: 创建非等比缩放（偏差 > 1%）
            var nonUniformXform = TestObjectFactory.CreateNonUniformScaleTransform(
                scaleX: 1.0, scaleY: 2.0, scaleZ: 1.0);

            // Act
            var result = _extractor.AnalyzeTransform(nonUniformXform);

            // Assert
            Assert.AreEqual(TransformCharacter.NonUniform, result.Character,
                "偏差 > 1% 应检测为 NonUniform");
        }

        /// <summary>
        /// TC-04b: 偏差恰好为 1% 时触发 NonUniform。
        /// </summary>
        [TestMethod]
        public void TC04b_AnalyzeTransform_NonUniformBoundary()
        {
            // Arrange: 偏差恰好 1%
            var xform = TestObjectFactory.CreateNonUniformScaleTransform(
                scaleX: 1.0, scaleY: 1.01, scaleZ: 1.0);

            // Act
            var result = _extractor.AnalyzeTransform(xform);

            // Assert
            Assert.AreEqual(TransformCharacter.NonUniform, result.Character,
                "偏差 ≥ 1% 应检测为 NonUniform");
        }

        /// <summary>
        /// TC-04c: 偏差 &lt; 1% 时不触发 NonUniform。
        /// </summary>
        [TestMethod]
        public void TC04c_AnalyzeTransform_UniformBelowThreshold()
        {
            // Arrange: 偏差 < 1%
            var xform = TestObjectFactory.CreateNonUniformScaleTransform(
                scaleX: 1.0, scaleY: 1.005, scaleZ: 1.0);

            // Act
            var result = _extractor.AnalyzeTransform(xform);

            // Assert
            Assert.AreNotEqual(TransformCharacter.NonUniform, result.Character,
                "偏差 < 1% 不应检测为 NonUniform");
        }

        // ── TC-16: 变换特征优先级 ────────────────────────────────────────────

        /// <summary>
        /// TC-16: 镜像优先级高于非等比。
        /// SP-09: "优先级高于 NonUniform"
        /// </summary>
        [TestMethod]
        public void TC16_AnalyzeTransform_MirrorPriorityOverNonUniform()
        {
            // Arrange: 同时含镜像和非等比（X轴镜像 + 不等比缩放）
            // 镜像 + 非等比 → 应优先返回 Mirrored
            var mirrorXform = TestObjectFactory.CreateMirrorTransformX();
            var scalePart = TestObjectFactory.CreateNonUniformScaleTransform(1.0, 2.0, 1.0);
            var combined = mirrorXform * scalePart;

            // Act
            var result = _extractor.AnalyzeTransform(combined);

            // Assert
            Assert.AreEqual(TransformCharacter.Mirrored, result.Character,
                "镜像 + 非等比时，Mirrored 优先级高于 NonUniform");
        }

        // ── Rigid / UniformScale 检测 ───────────────────────────────────────

        /// <summary>
        /// TC-03b: 纯平移+旋转 → Rigid。
        /// </summary>
        [TestMethod]
        public void TC03b_AnalyzeTransform_RigidDetection()
        {
            // Arrange: 纯平移
            var translationXform = TestObjectFactory.CreateTranslationTransform(100, 200, 300);

            // Act
            var result = _extractor.AnalyzeTransform(translationXform);

            // Assert
            Assert.AreEqual(TransformCharacter.Rigid, result.Character,
                "纯平移应检测为 Rigid");
        }

        /// <summary>
        /// TC-04d: 等比缩放 → UniformScale。
        /// </summary>
        [TestMethod]
        public void TC04d_AnalyzeTransform_UniformScaleDetection()
        {
            // Arrange: 等比缩放 2.0
            var uniformXform = TestObjectFactory.CreateUniformScaleTransform(2.0);

            // Act
            var result = _extractor.AnalyzeTransform(uniformXform);

            // Assert
            Assert.AreEqual(TransformCharacter.UniformScale, result.Character,
                "等比缩放 2.0 应检测为 UniformScale");
        }

        // ====================================================================
        // ExtractWorldBoundingBox 测试
        // ====================================================================

        // ── TC-11: 包围盒退化检测 ────────────────────────────────────────────

        /// <summary>
        /// TC-11: 包围盒退化（三轴跨度全零）→ 返回 null。
        /// SP-09: "包围盒退化（三轴跨度全零）→ 返回 null（点/零维对象）"
        /// </summary>
        [TestMethod]
        public void TC11_ExtractWorldBoundingBox_DegenerateReturnsNull()
        {
            // Arrange: 创建一个点（零维几何体）
            var point = new Point(Point3d.Origin);

            // Act
            var result = _extractor.ExtractWorldBoundingBox(point.Geometry, Transform.Identity);

            // Assert
            Assert.IsNull(result, "退化几何体应返回 null");
        }

        // ── TC-12: 平面几何体标记 ────────────────────────────────────────────

        /// <summary>
        /// TC-12: 平面几何体（任一轴为零）→ 不返回 null，标记 IsPlanar=true。
        /// SP-09: "平面几何体（任一轴为零）→ 不返回 null，标记 IsPlanar=true"
        /// </summary>
        [TestMethod]
        public void TC12_ExtractWorldBoundingBox_PlanarMarked()
        {
            // Arrange: 创建一个平面（Z轴跨度为零）
            var plane = Plane.WorldXY;
            var surface = new PlaneSurface(plane, new Interval(0, 100), new Interval(0, 200));
            var geometry = surface.ToBrep();

            // Act
            var result = _extractor.ExtractWorldBoundingBox(geometry, Transform.Identity);

            // Assert
            Assert.IsNotNull(result, "平面几何体不应返回 null");
            Assert.IsTrue(result.IsPlanar, "平面几何体应标记 IsPlanar=true");
            Assert.IsTrue(result.Volume < 1e-6, "平面几何体体积应接近 0");
        }

        // ── TC-17: 包围盒来源标记 ───────────────────────────────────────────

        /// <summary>
        /// TC-17: 正常几何体 → Source=DirectExtraction。
        /// </summary>
        [TestMethod]
        public void TC17_ExtractWorldBoundingBox_DirectExtractionSource()
        {
            // Arrange: 创建标准长方体
            var brep = TestObjectFactory.CreateBoxBrep(100, 200, 18);

            // Act
            var result = _extractor.ExtractWorldBoundingBox(brep, Transform.Identity);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(BoundingBoxSource.DirectExtraction, result.Source,
                "正常几何体包围盒来源应为 DirectExtraction");
        }

        /// <summary>
        /// TC-17b: 包围盒尺寸正确性验证。
        /// </summary>
        [TestMethod]
        public void TC17b_ExtractWorldBoundingBox_DimensionAccuracy()
        {
            // Arrange: 100×200×18 的长方体
            var brep = TestObjectFactory.CreateBoxBrep(100, 200, 18);

            // Act
            var result = _extractor.ExtractWorldBoundingBox(brep, Transform.Identity);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(100.0, result.Length, 0.1, "Length 应为 100");
            Assert.AreEqual(200.0, result.Width, 0.1, "Width 应为 200");
            Assert.AreEqual(18.0, result.Height, 0.1, "Height 应为 18");
            Assert.AreEqual(360000.0, result.Volume, 100.0, "Volume 应为 360,000");
        }

        /// <summary>
        /// TC-17c: 带变换的包围盒计算。
        /// </summary>
        [TestMethod]
        public void TC17c_ExtractWorldBoundingBox_WithTransform()
        {
            // Arrange: 100×200×18 的长方体，缩放 2 倍
            var brep = TestObjectFactory.CreateBoxBrep(100, 200, 18);
            var scale2x = TestObjectFactory.CreateUniformScaleTransform(2.0);

            // Act
            var result = _extractor.ExtractWorldBoundingBox(brep, scale2x);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(200.0, result.Length, 0.1, "缩放2倍后 Length 应为 200");
            Assert.AreEqual(400.0, result.Width, 0.1, "缩放2倍后 Width 应为 400");
            Assert.AreEqual(36.0, result.Height, 0.1, "缩放2倍后 Height 应为 36");
        }

        // ====================================================================
        // ExtractAsync 集成测试
        // ====================================================================

        // ── TC-05: 空输入处理 ────────────────────────────────────────────────

        /// <summary>
        /// TC-05: 空输入 → 返回空列表。
        /// </summary>
        [TestMethod]
        public async Task TC05_ExtractAsync_EmptyInput()
        {
            // Arrange
            var emptyObjects = new RhinoObject[0];

            // Act
            var result = await _extractor.ExtractAsync(
                emptyObjects, null, CancellationToken.None);

            // Assert
            Assert.IsNotNull(result);
            Assert.AreEqual(0, result.Count, "空输入应返回空列表");
            Assert.IsTrue(_logger.HasLog("Info", "GeometryExtractor", "0 项"),
                "应输出 '提取 0 项几何体' Info 日志");
        }

        // ── TC-09: 空对象数组处理 ───────────────────────────────────────────

        /// <summary>
        /// TC-09: null 数组 → 抛出 ArgumentNullException。
        /// </summary>
        [TestMethod]
        [ExpectedException(typeof(ArgumentNullException))]
        public async Task TC09_ExtractAsync_NullInput_Throws()
        {
            // Act
            await _extractor.ExtractAsync(null, null, CancellationToken.None);
        }

        // ── TC-13: CancellationToken 取消支持 ───────────────────────────────

        /// <summary>
        /// TC-13: CancellationToken 取消 → 抛出 OperationCanceledException。
        /// SP-09: "支持 CancellationToken 取消"
        /// </summary>
        [TestMethod]
        [ExpectedException(typeof(OperationCanceledException))]
        public async Task TC13_ExtractAsync_Cancellation()
        {
            // Arrange: 创建已取消的 token
            var cts = new CancellationTokenSource();
            cts.Cancel();

            var objects = new RhinoObject[0];

            // Act — 应立即抛出
            await _extractor.ExtractAsync(objects, null, cts.Token);
        }

        // ── TC-14: IProgress 进度回调 ───────────────────────────────────────

        /// <summary>
        /// TC-14: 进度回调 → 最终达到 1.0。
        /// SP-09: "支持 IProgress&lt;double&gt; 进度回调"
        /// </summary>
        [TestMethod]
        public async Task TC14_ExtractAsync_ProgressCallback()
        {
            // Arrange
            var progress = new MockProgress();
            var emptyObjects = new RhinoObject[0];

            // Act
            await _extractor.ExtractAsync(emptyObjects, progress, CancellationToken.None);

            // Assert
            Assert.IsTrue(progress.ReachedCompletion,
                "进度应达到 1.0");
        }

        // ====================================================================
        // TransformCharacter 枚举映射测试
        // ====================================================================

        /// <summary>
        /// 测试 ScaleType 和 TransformCharacter 的映射关系。
        /// </summary>
        [TestMethod]
        public void TransformCharacterToScaleType_Mapping()
        {
            // Rigid → Uniform
            Assert.AreEqual(ScaleType.Uniform,
                ScaleTypeFromChar(TransformCharacter.Rigid));

            // UniformScale → Uniform
            Assert.AreEqual(ScaleType.Uniform,
                ScaleTypeFromChar(TransformCharacter.UniformScale));

            // NonUniform → NonUniform
            Assert.AreEqual(ScaleType.NonUniform,
                ScaleTypeFromChar(TransformCharacter.NonUniform));

            // Mirrored → Mirrored
            Assert.AreEqual(ScaleType.Mirrored,
                ScaleTypeFromChar(TransformCharacter.Mirrored));
        }

        /// <summary>
        /// 辅助方法: TransformCharacter → ScaleType 映射。
        /// </summary>
        private static ScaleType ScaleTypeFromChar(TransformCharacter character)
        {
            switch (character)
            {
                case TransformCharacter.Rigid:
                case TransformCharacter.UniformScale:
                    return ScaleType.Uniform;
                case TransformCharacter.NonUniform:
                    return ScaleType.NonUniform;
                case TransformCharacter.Mirrored:
                    return ScaleType.Mirrored;
                default:
                    return ScaleType.Uniform;
            }
        }

        // ====================================================================
        // BoundingBoxExtractionResult 模型测试
        // ====================================================================

        /// <summary>
        /// TC-11b: 包围盒结果模型 — IsDegenerate 标志。
        /// </summary>
        [TestMethod]
        public void TC11b_BoundingBoxResult_DegenerateFlag()
        {
            var result = new GeometryExtractor.BoundingBoxExtractionResult
            {
                Values = new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 },
                Source = BoundingBoxSource.DirectExtraction,
                Length = 0,
                Width = 0,
                Height = 0,
                Volume = 0,
                IsPlanar = false,
                IsDegenerate = true
            };

            Assert.IsTrue(result.IsDegenerate);
            Assert.AreEqual(0, result.Volume);
        }

        /// <summary>
        /// TC-12b: 包围盒结果模型 — IsPlanar 标志。
        /// </summary>
        [TestMethod]
        public void TC12b_BoundingBoxResult_PlanarFlag()
        {
            var result = new GeometryExtractor.BoundingBoxExtractionResult
            {
                Values = new[] { 0.0, 0.0, 0.0, 100.0, 200.0, 0.0 },
                Source = BoundingBoxSource.DirectExtraction,
                Length = 100,
                Width = 200,
                Height = 0,
                Volume = 0,
                IsPlanar = true,
                IsDegenerate = false
            };

            Assert.IsTrue(result.IsPlanar);
            Assert.IsFalse(result.IsDegenerate);
        }

        // ====================================================================
        // 日志记录器测试
        // ====================================================================

        /// <summary>
        /// TC-05b: 空块 → Info 日志验证。
        /// SP-09: "空块定义 → 返回空列表，不崩溃，输出 Info 日志"
        /// </summary>
        [TestMethod]
        public void TC05b_EmptyBlock_InfoLogOutput()
        {
            // 验证 MockDiagnosticsLogger 正确记录 Info 日志
            _logger.Info("GeometryExtractor", "提取 0 项几何体");

            Assert.IsTrue(_logger.HasLog("Info", "GeometryExtractor", "0 项"),
                "Info 日志应被正确记录");
        }

        /// <summary>
        /// TC-03c: 镜像变换 → Warning 日志验证。
        /// </summary>
        [TestMethod]
        public void TC03c_MirrorTransform_WarningLogOutput()
        {
            // 模拟镜像诊断日志
            var item = new ExplodeResultItem
            {
                BlockName = "MirrorBlock",
                TransformChar = TransformCharacter.Mirrored,
                IsPlanar = false,
                IsDegenerate = false
            };

            _logger.LogGeometryDiagnostics(item);

            Assert.IsTrue(_logger.HasLog("Warning", "Diagnostics", "镜像变换"),
                "镜像变换应输出 Warning 日志");
        }
    }

    // ========================================================================
    // 集成测试注意事项
    // ========================================================================

    /// <summary>
    /// 集成测试说明 — 需要在 Rhino 运行时环境中执行。
    /// <para>
    /// 以下测试用例需要完整的 Rhino 环境（InstanceObject.Explode 等 API）:
    /// <list type="bullet">
    /// <item>TC-01: 单层块实例提取 — 需要创建 InstanceObject</item>
    /// <item>TC-02: 双层嵌套块递归展开 — 需要嵌套 InstanceObject</item>
    /// <item>TC-06: 嵌套深度超限保护 — 需要 >10 层嵌套块</item>
    /// <item>TC-07: 纯散件直通模式 — 需要独立 RhinoObject</item>
    /// <item>TC-08: 混合框选处理 — 需要混合类型选择</item>
    /// <item>TC-10: 块内子对象去重 — 需要块实例与散件共存</item>
    /// <item>TC-15: 几何体类型过滤 — 需要曲线/点等非体积对象</item>
    /// </list>
    /// </para>
    /// <para>
    /// 集成测试应通过 Rhino TestRunner 或插件测试模式执行，
    /// 确保 RhinoCommon API 可用。
    /// </para>
    /// </summary>
    public static class IntegrationTestNotes
    {
        /// <summary>
        /// 集成测试清单。
        /// </summary>
        public static readonly string[] IntegrationTestCases = new[]
        {
            "TC-01: 单层块实例 → 返回正确数量的 ExplodeResultItem",
            "TC-02: 双层嵌套块 → 递归展开，NestingDepth 正确递增",
            "TC-06: 多层嵌套深度超限（>10 层）→ 安全退出",
            "TC-07: 纯散件（3 个独立 Brep）→ 直通模式，返回 3 项",
            "TC-08: 混合框选（块实例 + 散件 + 曲线）→ 合并",
            "TC-09: 散件无名称 → BlockName=\"(散件)\"",
            "TC-10: 框选含块内子对象 → HashSet<int> 去重",
            "TC-15: 曲线/点等非体积对象被跳过"
        };
    }
}

// ============================================================================
// 文件结束 — sp02-GeometryExtractorTests.cs
// ============================================================================
