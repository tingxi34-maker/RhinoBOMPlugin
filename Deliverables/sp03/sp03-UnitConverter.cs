// ============================================================================
// sp03-UnitConverter.cs
// SP-03 单位转换层 — 实现 IUnitConverter 接口
//
// 核心职责:
//   1. 检测 Rhino 文档的模型单位，计算到 mm 的转换因子
//   2. 将块爆炸输出结果（包围盒为模型单位）统一转换到 mm
//   3. 同步更新各方向尺寸（WorldLength/Width/Height）和体积（WorldVolume）
//
// v7.0 新增:
//   - 解决原始版本中最常见的错误: 模型单位非 mm 导致所有板件被分类为五金
//   - 在块爆炸（阶段 1）和对象分类（阶段 2）之间插入单位自适应转换
//   - scaleFactor <= 0 快速失败（抛出 ArgumentOutOfRangeException）
//   - 支持无效包围盒跳过（Source 标记为 Failed）
//   - 结构化日志（IDiagnosticsLogger）
//
// 依赖: SP-01 (Models, Interfaces, Constants), SP-07 (IDiagnosticsLogger)
//
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using System.Collections.Generic;
using Rhino;
using RhinoBOMPlugin.Interfaces;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// 单位转换层 — SP-03 核心实现。
    /// <para>
    /// 在块爆炸（阶段 1）和对象分类（阶段 2）之间插入单位自适应转换，
    /// 确保所有包围盒坐标统一为毫米（mm），使下游分类阈值（硬编码为 mm³）能正确工作。
    /// </para>
    /// <para>
    /// 问题背景:
    /// 分类器 <c>ObjectClassifier</c> 的阈值硬编码为 mm³，如果 Rhino 模型单位为米，
    /// 一块 2440×1220×18mm 板件的包围盒体积仅为 0.0537（m³），
    /// 远小于五金阈值 50,000 mm³，导致所有板件被错误分类为五金。
    /// </para>
    /// <para>
    /// 设计要点:
    /// <list type="bullet">
    /// <item>原地修改传入的 items 列表，不创建新列表</item>
    /// <item>scaleFactor = 1.0 时跳过转换，无性能开销</item>
    /// <item>scaleFactor &lt;= 0 时抛出 ArgumentOutOfRangeException（不应出现的无效状态，快速失败）</item>
    /// <item>包围盒无效（null 或长度不足 6）的项被跳过，Source 标记为 Failed</item>
    /// </list>
    /// </para>
    /// </summary>
    public class UnitConverter : IUnitConverter
    {
        // ====================================================================
        // 常量定义
        // ====================================================================

        /// <summary>日志模块标签。</summary>
        private const string Tag = "UnitConverter";

        /// <summary>
        /// 跳过转换判定容差。当 |scaleFactor - 1.0| 小于此值时视为已是 mm，跳过转换。
        /// 使用 1e-9 容差避免浮点精度问题。
        /// </summary>
        private const double SkipConversionTolerance = 1e-9;

        // ====================================================================
        // 依赖注入
        // ====================================================================

        /// <summary>诊断日志记录器（可选，为 null 时静默跳过日志输出）。</summary>
        private readonly IDiagnosticsLogger _logger;

        // ====================================================================
        // 构造
        // ====================================================================

        /// <summary>
        /// 创建单位转换层实例。
        /// </summary>
        /// <param name="logger">
        /// 诊断日志记录器。为 null 时日志输出静默跳过（便于单元测试）。
        /// </param>
        public UnitConverter(IDiagnosticsLogger logger = null)
        {
            _logger = logger;
        }

        // ====================================================================
        // IUnitConverter 实现
        // ====================================================================

        /// <inheritdoc/>
        /// <summary>
        /// 检测当前文档的模型单位并计算到 mm 的转换因子。
        /// <para>
        /// 常见转换因子:
        /// <list type="table">
        /// <item>Millimeters → 1.0（无需转换）</item>
        /// <item>Centimeters → 10.0</item>
        /// <item>Meters → 1000.0（最容易出错的场景）</item>
        /// <item>Inches → 25.4</item>
        /// <item>Feet → 304.8</item>
        /// </list>
        /// </para>
        /// </summary>
        public double GetScaleToMillimeters(RhinoDoc doc)
        {
            if (doc == null)
                throw new ArgumentNullException(nameof(doc));

            var modelUnit = doc.ModelUnitSystem;
            double toMm = RhinoMath.UnitScale(modelUnit, UnitSystem.Millimeters);

            // 日志输出: 模型单位与转换因子
            LogInfo($"模型单位: {modelUnit}，到毫米转换因子: {toMm:F6}");

            return toMm;
        }

        /// <inheritdoc/>
        /// <summary>
        /// 将包围盒列表从模型单位转换到 mm。
        /// <para>
        /// 原地修改传入的 items，更新以下字段:
        /// <list type="bullet">
        /// <item><c>BoundingBox</c> (double[]) — 6 个分量均乘以 scaleFactor</item>
        /// <item><c>WorldLength</c> — MaxX - MinX（mm）</item>
        /// <item><c>WorldWidth</c> — MaxY - MinY（mm）</item>
        /// <item><c>WorldHeight</c> — MaxZ - MinZ（mm）</item>
        /// <item><c>WorldVolume</c> — Length × Width × Height（mm³）</item>
        /// <item><c>BBoxSource</c> — 重置为 <see cref="BoundingBoxSource.DirectExtraction"/></item>
        /// </list>
        /// </para>
        /// </summary>
        public void ConvertBoundingBoxesToMm(
            List<ExplodeResultItem> items,
            double scaleFactor)
        {
            // ── 空列表保护 ──
            if (items == null || items.Count == 0)
                return;

            // ── scaleFactor 合法性校验 ──
            scaleFactor = ValidateScaleFactor(scaleFactor);

            // ── 已是 mm，跳过转换 ──
            if (Math.Abs(scaleFactor - 1.0) < SkipConversionTolerance)
            {
                LogInfo($"scaleFactor = {scaleFactor:F6}，模型单位已为 mm，跳过转换");
                return;
            }

            LogInfo($"开始单位转换: scaleFactor = {scaleFactor:F6}，共 {items.Count} 项");

            int convertedCount = 0;
            int skippedCount = 0;

            // ── 保存首项转换前尺寸（用于转换前后对比日志）──
            bool firstItemRecorded = false;
            double firstOldMinX = 0, firstOldMinY = 0, firstOldMinZ = 0;
            double firstOldMaxX = 0, firstOldMaxY = 0, firstOldMaxZ = 0;

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];

                if (item == null)
                {
                    skippedCount++;
                    continue;
                }

                // ── 包围盒有效性检查 ──
                if (!IsValidBoundingBox(item))
                {
                    // 无效包围盒: 跳过该项，Source 标记为 Failed
                    item.BBoxSource = BoundingBoxSource.Failed;
                    LogWarning(
                        $"项 [{i}] (块 '{item.BlockName}') 包围盒无效，跳过转换，Source 标记为 Failed");
                    skippedCount++;
                    continue;
                }

                // ── 读取转换前坐标 ──
                double curMinX = item.BoundingBox[0];
                double curMinY = item.BoundingBox[1];
                double curMinZ = item.BoundingBox[2];
                double curMaxX = item.BoundingBox[3];
                double curMaxY = item.BoundingBox[4];
                double curMaxZ = item.BoundingBox[5];

                // ── 记录首项转换前尺寸（用于对比日志，仅记录一次）──
                if (!firstItemRecorded)
                {
                    firstOldMinX = curMinX; firstOldMinY = curMinY; firstOldMinZ = curMinZ;
                    firstOldMaxX = curMaxX; firstOldMaxY = curMaxY; firstOldMaxZ = curMaxZ;
                    firstItemRecorded = true;
                }

                // ── 执行坐标转换: 各分量乘以 scaleFactor ──
                item.BoundingBox[0] = curMinX * scaleFactor;
                item.BoundingBox[1] = curMinY * scaleFactor;
                item.BoundingBox[2] = curMinZ * scaleFactor;
                item.BoundingBox[3] = curMaxX * scaleFactor;
                item.BoundingBox[4] = curMaxY * scaleFactor;
                item.BoundingBox[5] = curMaxZ * scaleFactor;

                // ── 重新计算各方向尺寸 (mm) ──
                item.WorldLength = item.BoundingBox[3] - item.BoundingBox[0]; // MaxX - MinX
                item.WorldWidth  = item.BoundingBox[4] - item.BoundingBox[1]; // MaxY - MinY
                item.WorldHeight = item.BoundingBox[5] - item.BoundingBox[2]; // MaxZ - MinZ

                // ── 重新计算体积 (mm³) ──
                item.WorldVolume = item.WorldLength * item.WorldWidth * item.WorldHeight;

                // ── 重置包围盒来源标记 ──
                // 转换后包围盒数据已更新，防止过期标记影响下游诊断
                item.BBoxSource = BoundingBoxSource.DirectExtraction;

                convertedCount++;
            }

            // ── 转换完成日志 ──
            LogInfo(
                $"单位转换完成: {convertedCount} 项已转换，{skippedCount} 项跳过" +
                $"（scaleFactor = {scaleFactor:F6}）");

            // ── 输出首项转换前后对比（便于用户验证）──
            if (firstItemRecorded && convertedCount > 0)
            {
                var firstValid = items.Find(it => it != null && IsValidBoundingBox(it));
                if (firstValid != null)
                {
                    LogInfo(
                        $"转换示例 (首项): " +
                        $"转换前 [{firstOldMinX:F3}, {firstOldMinY:F3}, {firstOldMinZ:F3}, " +
                        $"{firstOldMaxX:F3}, {firstOldMaxY:F3}, {firstOldMaxZ:F3}] → " +
                        $"转换后 [{firstValid.BoundingBox[0]:F3}, {firstValid.BoundingBox[1]:F3}, " +
                        $"{firstValid.BoundingBox[2]:F3}, {firstValid.BoundingBox[3]:F3}, " +
                        $"{firstValid.BoundingBox[4]:F3}, {firstValid.BoundingBox[5]:F3}]");
                }
            }
        }

        // ====================================================================
        // 内部辅助方法
        // ====================================================================

        /// <summary>
        /// 校验 scaleFactor 合法性。
        /// </summary>
        /// <param name="scaleFactor">原始转换因子。</param>
        /// <returns>合法的转换因子（&gt; 0）。</returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// scaleFactor &lt;= 0 时抛出（不应出现的无效状态）。
        /// </exception>
        private double ValidateScaleFactor(double scaleFactor)
        {
            // ── 零值或负值: 无效状态，抛出异常 ──
            // scaleFactor <= 0 意味着模型单位到 mm 的转换因子为非正数，
            // 这在物理上不可能出现，属于程序错误（Rhino 内部 bug / 模型文件损坏 / 坐标系异常）。
            // 快速失败，避免在异常状态下继续执行产生错误数据。
            if (scaleFactor <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(scaleFactor),
                    scaleFactor,
                    $"转换因子无效: {scaleFactor}。模型单位到 mm 的转换因子应为正数。" +
                    "此情况异常，请检查模型单位设置或 Rhino 版本。");
            }

            return scaleFactor;
        }

        /// <summary>
        /// 检查 item 的包围盒是否有效。
        /// <para>
        /// 有效条件:
        /// <list type="bullet">
        /// <item><c>BoundingBox</c> 不为 null</item>
        /// <item>长度 ≥ 6（包含 MinX/Y/Z 和 MaxX/Y/Z）</item>
        /// <item>MinX ≤ MaxX，MinY ≤ MaxY，MinZ ≤ MaxZ（包围盒方向正确）</item>
        /// </list>
        /// </para>
        /// </summary>
        /// <param name="item">待检查的几何体项。</param>
        /// <returns>包围盒有效返回 true，否则返回 false。</returns>
        private static bool IsValidBoundingBox(ExplodeResultItem item)
        {
            if (item.BoundingBox == null || item.BoundingBox.Length < 6)
                return false;

            // 包围盒方向校验: Min 各分量应 ≤ Max 对应分量
            // 允许相等（平面几何体），但不允许 Min > Max
            if (item.BoundingBox[0] > item.BoundingBox[3]) // MinX > MaxX
                return false;
            if (item.BoundingBox[1] > item.BoundingBox[4]) // MinY > MaxY
                return false;
            if (item.BoundingBox[2] > item.BoundingBox[5]) // MinZ > MaxZ
                return false;

            return true;
        }

        // ====================================================================
        // 日志辅助方法（安全降级，不抛异常）
        // ====================================================================

        /// <summary>
        /// 安全输出 Info 级别日志。logger 为 null 或输出失败时静默跳过。
        /// </summary>
        private void LogInfo(string message)
        {
            try
            {
                _logger?.Info(Tag, message);
            }
            catch (Exception)
            {
                // 安全降级: 日志输出失败不抛异常
            }
        }

        /// <summary>
        /// 安全输出 Warning 级别日志。logger 为 null 或输出失败时静默跳过。
        /// </summary>
        private void LogWarning(string message)
        {
            try
            {
                _logger?.Warning(Tag, message);
            }
            catch (Exception)
            {
                // 安全降级
            }
        }
    }
}

// ============================================================================
// 文件结束 — sp03-UnitConverter.cs
// ============================================================================
