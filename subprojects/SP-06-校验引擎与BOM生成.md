# SP-06: 校验引擎与 BOM 生成

> **子项目编号**: SP-06  
> **依赖**: SP-01 (数据模型), SP-05 (管线编排，提供调用上下文)  
> **目标文件**: `BOMValidator.cs`, `BOMGenerator.cs`  
> **实现接口**: `IBOMValidator`, `IBOMGenerator` (来自 SP-01)

---

## 1. 模块职责

- **BOMValidator**: 执行所有校验规则，生成带错误码的校验结果列表
- **BOMGenerator**: 将校验后的数据格式化为 BOM 结果，并导出为 Excel

---

## 2. BOMValidator — 校验规则

### 2.1 完整错误码表

| 错误码 | 严重度 | 含义 | 触发条件 | 优先级 |
|--------|--------|------|----------|--------|
| `V_NO_PANELS` | Error | 无板件 | panels.Count == 0 | **最高，触发后立即 return** |
| `V_NO_CODE` | Warning | 缺少工艺编码 | panel.Code 为空 | 普通 |
| `V_INVALID_DIM` | Error | 尺寸非法 | L/W/T ≤ 0 | 高 |
| `V_OVERSIZE` | Warning | 尺寸过大 | L>6000 或 W>3000 | 普通 |
| `V_NO_MATERIAL` | Warning | 未匹配材质 | panel.Material 为空 | 普通 |
| `V_NO_TYPE` | Warning | 未判定部件类型 | panel.PartType 为空 | 普通 |
| `V_HW_NO_ASSOC` | Warning | 五金未关联板件 | hw.AssociatedPanelIds 为空 | 普通 |
| `V_HW_ORPHAN` | Warning | 五金引用不存在的板件 | pid 不在 panelIds 集合中 | 普通 |
| `V_HO_OUT_OF_BOUNDS` | Error | 孔心超出板件范围 | 孔中心不在板件包围盒内 | 后校验 |
| `V_EB_DEVIATION` | Warning | 封边长度偏差 | 偏差 ≥ 5% | 后校验 |
| `V_CO_IMBALANCE` | Warning | 成本计算不平衡 | 成本总和不一致 | 后校验 |
| `V_PC_DUPLICATE` | Warning | 重复板件编码 | 两个板件 Code 相同 | 后校验 |
| `V_DIM_MIN_WIDTH` | Error | 宽度 < 45mm | 低于最小加工宽度 | 尺寸校验 |
| `V_DIM_DRILL_WIDTH` | Error | 宽度 < 50mm 且需钻孔 | 钻孔最小板宽限制 | 尺寸校验 |
| `V_DIM_SHORT_LENGTH` | Warning | 长度 < 80mm | 过短板件 | 尺寸校验 |

### 2.2 校验执行顺序

```csharp
public List<ValidationResult> Validate(BOMResult bom)
{
    var results = new List<ValidationResult>();
    
    // ── 第一优先级: V_NO_PANELS ──
    if (bom.Panels == null || bom.Panels.Count == 0)
    {
        results.Add(new ValidationResult
        {
            Code = "V_NO_PANELS",
            Severity = ValidationSeverity.Error,
            Message = "未检测到任何板件，BOM 将为空。"
        });
        return results; // 立即 return，不执行后续校验
    }
    
    // ── 板件级校验 ──
    var panelIds = new HashSet<string>(bom.Panels.Select(p => p.Id));
    var codeSet = new HashSet<string>();
    
    foreach (var panel in bom.Panels)
    {
        // V_INVALID_DIM
        if (panel.Length <= 0 || panel.Width <= 0 || panel.Thickness <= 0)
        {
            results.Add(new ValidationResult
            {
                Code = "V_INVALID_DIM",
                Severity = ValidationSeverity.Error,
                Message = $"板件 {panel.Id} 尺寸非法: L={panel.Length} W={panel.Width} T={panel.Thickness}",
                RelatedId = panel.Id
            });
        }
        
        // V_OVERSIZE
        if (panel.Length > Constants.OVERSIZE_LENGTH || panel.Width > Constants.OVERSIZE_WIDTH)
        {
            results.Add(new ValidationResult
            {
                Code = "V_OVERSIZE",
                Severity = ValidationSeverity.Warning,
                Message = $"板件 {panel.Id} 尺寸异常偏大: {panel.Length}×{panel.Width}mm",
                RelatedId = panel.Id
            });
        }
        
        // V_NO_CODE
        if (string.IsNullOrEmpty(panel.Code))
        {
            results.Add(new ValidationResult { Code = "V_NO_CODE", ... });
        }
        
        // V_NO_MATERIAL
        if (string.IsNullOrEmpty(panel.Material))
        {
            results.Add(new ValidationResult { Code = "V_NO_MATERIAL", ... });
        }
        
        // V_NO_TYPE
        if (string.IsNullOrEmpty(panel.PartType))
        {
            results.Add(new ValidationResult { Code = "V_NO_TYPE", ... });
        }
        
        // V_PC_DUPLICATE: 重复编码检测
        if (!string.IsNullOrEmpty(panel.Code) && !codeSet.Add(panel.Code))
        {
            results.Add(new ValidationResult
            {
                Code = "V_PC_DUPLICATE",
                Severity = ValidationSeverity.Warning,
                Message = $"重复的板件编码: {panel.Code}",
                RelatedId = panel.Id
            });
        }
    }
    
    // ── 五金件校验 ──
    foreach (var hw in bom.HardwareItems)
    {
        // V_HW_NO_ASSOC
        if (hw.AssociatedPanelIds == null || hw.AssociatedPanelIds.Count == 0)
        {
            results.Add(new ValidationResult
            {
                Code = "V_HW_NO_ASSOC",
                Severity = ValidationSeverity.Warning,
                Message = $"五金 {hw.Name} 未关联任何板件",
                RelatedId = hw.Id
            });
        }
        
        // V_HW_ORPHAN
        foreach (var pid in hw.AssociatedPanelIds)
        {
            if (!panelIds.Contains(pid))
            {
                results.Add(new ValidationResult
                {
                    Code = "V_HW_ORPHAN",
                    Severity = ValidationSeverity.Warning,
                    Message = $"五金 {hw.Name} 引用不存在的板件 ID: {pid}",
                    RelatedId = hw.Id
                });
            }
        }
    }
    
    // ── 尺寸校验 (阶段 14) ──
    ValidateDimensions(bom.Panels, results);
    
    return results;
}
```

### 2.3 尺寸校验

```csharp
private void ValidateDimensions(List<PanelInfo> panels, List<ValidationResult> results)
{
    foreach (var panel in panels)
    {
        // V_DIM_MIN_WIDTH: 宽度 < 45mm
        if (panel.Width < Constants.MIN_MACHINING_WIDTH)
        {
            results.Add(new ValidationResult
            {
                Code = "V_DIM_MIN_WIDTH",
                Severity = ValidationSeverity.Error,
                Message = $"板件 {panel.Id} 宽度 {panel.Width}mm < 最小加工宽度 {Constants.MIN_MACHINING_WIDTH}mm",
                RelatedId = panel.Id
            });
        }
        
        // V_DIM_DRILL_WIDTH: 宽度 < 50mm 且需钻孔
        if (panel.Width < Constants.MIN_DRILL_WIDTH && RequiresDrilling(panel))
        {
            results.Add(new ValidationResult
            {
                Code = "V_DIM_DRILL_WIDTH",
                Severity = ValidationSeverity.Error,
                Message = $"板件 {panel.Id} 需钻孔但宽度 {panel.Width}mm < {Constants.MIN_DRILL_WIDTH}mm",
                RelatedId = panel.Id
            });
        }
        
        // V_DIM_SHORT_LENGTH: 长度 < 80mm
        if (panel.Length < Constants.SHORT_LENGTH_WARNING)
        {
            results.Add(new ValidationResult
            {
                Code = "V_DIM_SHORT_LENGTH",
                Severity = ValidationSeverity.Warning,
                Message = $"板件 {panel.Id} 长度 {panel.Length}mm < {Constants.SHORT_LENGTH_WARNING}mm",
                RelatedId = panel.Id
            });
        }
    }
}
```

---

## 3. BOMGenerator — BOM 生成与导出

### 3.1 BOM 生成

```csharp
public BOMResult Generate(List<PanelInfo> panels, List<HardwareInfo> hardware)
{
    var bom = new BOMResult
    {
        Panels = panels,
        HardwareItems = hardware
    };
    return bom;
}
```

### 3.2 Excel 导出

> **推荐库**: EPPlus v6+（商业许可）或 ClosedXML（MIT 许可）。默认使用 ClosedXML 以降低许可成本。

```csharp
public async Task ExportToExcel(BOMResult bom, string filePath)
{
    using var workbook = new XLWorkbook();
    
    // ── Sheet 1: 板件清单 ──
    var panelSheet = workbook.AddWorksheet("板件清单");
    // 列: 序号 | 工艺编码 | 部件类型 | 材质 | 长度(mm) | 宽度(mm) | 厚度(mm) | 数量 | 所属块 | 封边 |
    
    // ── Sheet 2: 五金件清单 ──
    var hwSheet = workbook.AddWorksheet("五金件清单");
    // 列: 序号 | 名称 | 规格 | 数量 | 关联板件编码 | 体积(mm³) |
    
    // ── Sheet 3: 校验报告 ──
    var validationSheet = workbook.AddWorksheet("校验报告");
    // 列: 序号 | 错误码 | 严重度 | 描述 | 关联对象ID |
    
    // ── Sheet 4: 汇总信息 ──
    var summarySheet = workbook.AddWorksheet("汇总信息");
    // 列: 项目 | 值（模型单位、转换因子、板件数、五金数、总耗时等）
    
    workbook.SaveAs(filePath);
}
```

#### 各 Sheet 列定义详表

**Sheet 1 — 板件清单**:

| 列 | 标题 | 数据来源 | 格式 |
|----|------|---------|------|
| A | 序号 | 自增 | 整数 |
| B | 工艺编码 | `panel.Code` | 文本 |
| C | 部件类型 | `panel.PartType` | 文本 |
| D | 材质 | `panel.Material` | 文本 |
| E | 长度(mm) | `panel.Length` | 数值，1 位小数 |
| F | 宽度(mm) | `panel.Width` | 数值，1 位小数 |
| G | 厚度(mm) | `panel.Thickness` | 数值，1 位小数 |
| H | 数量 | `panel.Quantity` | 整数 |
| I | 所属块 | `panel.BlockName` | 文本 |
| J | 封边 | `panel.EdgeBanding` | 文本（如 "长边:1mm, 短边:0.5mm"） |

**Sheet 2 — 五金件清单**:

| 列 | 标题 | 数据来源 | 格式 |
|----|------|---------|------|
| A | 序号 | 自增 | 整数 |
| B | 名称 | `hw.Name` | 文本 |
| C | 规格 | `hw.Specification` | 文本 |
| D | 数量 | `hw.Quantity` | 整数 |
| E | 关联板件 | `hw.AssociatedPanelIds` | 文本（逗号分隔） |
| F | 体积(mm³) | `hw.Volume` | 数值 |

**Sheet 3 — 校验报告**:

| 列 | 标题 | 数据来源 | 格式 |
|----|------|---------|------|
| A | 序号 | 自增 | 整数 |
| B | 错误码 | `vr.Code` | 文本 |
| C | 严重度 | `vr.Severity` | 文本（Error/Warning/Info） |
| D | 描述 | `vr.Message` | 文本 |

**Sheet 4 — 汇总信息**:

| 列 | 标题 | 数据来源 |
|----|------|---------|
| A | 项目 | 固定文本 |
| B | 值 | 对应数据 |
| -- | 模型单位 | `bom.OriginalUnit` |
| -- | 转换因子 | `bom.UnitScaleFactor` |
| -- | 板件数 | `bom.Panels.Count` |
| -- | 五金件数 | `bom.HardwareItems.Count` |
| -- | 校验警告数 | `bom.ValidationResults.Count(v => v.Severity == Warning)` |
| -- | 校验错误数 | `bom.ValidationResults.Count(v => v.Severity == Error)` |
| -- | 总耗时 | `bom.ElapsedTime` |

---

## 4. 校验常量汇总（来自 SP-01）

```csharp
// 校验阈值
OVERSIZE_LENGTH = 6000  // mm
OVERSIZE_WIDTH  = 3000  // mm
DEGENERATE_EPSILON = 1e-9
MIN_MACHINING_WIDTH = 45  // mm
MIN_DRILL_WIDTH = 50      // mm
SHORT_LENGTH_WARNING = 80 // mm
EDGE_BAND_DEVIATION_WARNING = 0.05  // 5%
```

---

## 5. 输入/输出

### BOMValidator
- **输入**: `BOMResult`（含 panels + hardware）
- **输出**: `List<ValidationResult>`

### BOMGenerator
- **输入**: `List<PanelInfo>` + `List<HardwareInfo>`
- **输出**: `BOMResult` → Excel 文件

---

## 6. 测试用例

| 用例 | 描述 | 预期 |
|------|------|------|
| TC-01 | panels 为空 | V_NO_PANELS，立即 return |
| TC-02 | 正常板件，尺寸合法 | 无错误 |
| TC-03 | 板件 L=7000 | V_OVERSIZE 告警 |
| TC-04 | 板件 Width=30mm | V_DIM_MIN_WIDTH 错误 |
| TC-05 | 板件 Width=48mm + 需钻孔 | V_DIM_DRILL_WIDTH 错误 |
| TC-06 | 两个板件 Code 相同 | V_PC_DUPLICATE 告警 |
| TC-07 | 五金引用不存在的板件 ID | V_HW_ORPHAN 告警 |
| TC-08 | 封边偏差 6% | V_EB_DEVIATION 告警 |

---

*SP-06 结束 — 校验引擎与 BOM 生成*
