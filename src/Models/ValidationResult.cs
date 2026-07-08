// ============================================================================
// ValidationResult.cs
// 校验结果与校验错误 — 完整模型
//
// 整合自 SP-01 设计文档 + SP-05/SP-06 实际使用字段
// 版本: v7.0
// ============================================================================

using System.Collections.Generic;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 校验结果 — 聚合所有校验错误/警告/信息。
    /// </summary>
    public class ValidationResult
    {
        /// <summary>是否通过校验（无 Error 级别问题即为通过）</summary>
        public bool IsValid { get; set; } = true;

        /// <summary>是否通过（IsValid 的别名，兼容旧代码）</summary>
        public bool Passed => IsValid;

        /// <summary>错误级别校验问题列表</summary>
        public List<ValidationError> Errors { get; set; } = new List<ValidationError>();

        /// <summary>警告级别校验问题列表</summary>
        public List<ValidationError> Warnings { get; set; } = new List<ValidationError>();

        /// <summary>信息级别校验问题列表</summary>
        public List<ValidationError> Infos { get; set; } = new List<ValidationError>();
    }

    /// <summary>
    /// 校验错误条目 — 描述单个校验问题。
    /// </summary>
    public class ValidationError
    {
        /// <summary>严重度</summary>
        public ValidationSeverity Severity { get; set; }

        /// <summary>错误码 (如 V_NO_PANELS, V_INVALID_DIM)</summary>
        public string Code { get; set; }

        /// <summary>人类可读描述</summary>
        public string Message { get; set; }

        /// <summary>关联对象 ID / 板件 ID（可选）</summary>
        public string RelatedId { get; set; }

        /// <summary>关联板件编码（可选）</summary>
        public string PartCode { get; set; }

        /// <summary>校验来源模块（可选）</summary>
        public string Source { get; set; }
    }

    /// <summary>
    /// 校验严重度枚举
    /// </summary>
    public enum ValidationSeverity
    {
        /// <summary>信息</summary>
        Info = 0,

        /// <summary>警告</summary>
        Warning = 1,

        /// <summary>错误</summary>
        Error = 2
    }
}
