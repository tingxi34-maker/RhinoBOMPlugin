namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 导出配置 — 控制 BOM 导出到 Excel 的参数和路径。
    /// </summary>
    public class ExportConfig
    {
        /// <summary>
        /// 默认输出路径。为空时使用 Rhino 文档所在目录。
        /// </summary>
        public string DefaultOutputPath { get; set; } = "";

        /// <summary>
        /// Excel 模板文件路径。为空时使用内置默认模板。
        /// </summary>
        public string ExcelTemplatePath { get; set; } = "";

        /// <summary>
        /// 是否在导出中包含单位信息（原始模型单位、转换因子等）。
        /// 默认 false。
        /// </summary>
        public bool IncludeUnitInfo { get; set; } = false;
    }
}
