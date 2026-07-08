// ============================================================================
// SP-05 分析管线编排器 — 进度事件参数
// 文件: sp05-PipelineProgressEventArgs.cs
// 版本: v7.0
// 日期: 2026-07-02
// ============================================================================

using System;
using RhinoBOMPlugin.Models;

// 消除与旧版 AnalysisPipeline.cs 中 Core.PipelineStage (17值) 的命名冲突
using PipelineStage = RhinoBOMPlugin.Models.PipelineStage;

namespace RhinoBOMPlugin.Core
{
    /// <summary>
    /// SP-05 管线进度变更事件参数。
    /// 携带当前进度百分比 (0.0 ~ 1.0)、所处阶段枚举与可读描述，
    /// 由 <c>sp05_AnalysisPipeline</c> 在各阶段开始和完成时触发。
    /// </summary>
    public class sp05_PipelineProgressEventArgs : EventArgs
    {
        /// <summary>
        /// 当前进度值 (0.0 ~ 1.0)，对应 SP-05 §2 进度分配表。
        /// </summary>
        public double Progress { get; set; }

        /// <summary>
        /// 当前所处的管线阶段。
        /// </summary>
        public PipelineStage CurrentStage { get; set; }

        /// <summary>
        /// 当前步骤的可读描述（如 "块爆炸完成，共提取 12 项几何体"）。
        /// </summary>
        public string StepDescription { get; set; }

        /// <summary>
        /// 事件时间戳 (UTC)。
        /// </summary>
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        /// <inheritdoc/>
        public override string ToString()
        {
            return $"[{Progress:P0}] [{CurrentStage}] {StepDescription}";
        }
    }
}
