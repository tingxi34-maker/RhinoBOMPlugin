using System.Collections.Generic;
using System.Threading.Tasks;
using RhinoBOMPlugin.Models;

namespace RhinoBOMPlugin.Interfaces
{
    /// <summary>
    /// BOM 生成器接口 — 将分类后的板件/五金数据组装为完整 BOM 结果，
    /// 并支持导出为 Excel 文件（四 Sheet：板件/五金/校验/汇总）。
    /// </summary>
    public interface IBOMGenerator
    {
        /// <summary>
        /// 生成 BOM 结果。
        /// </summary>
        /// <param name="panels">板件列表。</param>
        /// <param name="hardware">五金件列表。</param>
        /// <returns>完整的 BOM 结果对象。</returns>
        BOMResult Generate(List<PanelInfo> panels, List<HardwareInfo> hardware);

        /// <summary>
        /// 导出 BOM 结果到 Excel 文件。
        /// </summary>
        /// <param name="bom">BOM 结果对象。</param>
        /// <param name="filePath">目标文件路径（.xlsx）。</param>
        Task ExportToExcel(BOMResult bom, string filePath);
    }
}
