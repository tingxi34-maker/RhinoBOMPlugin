# RhinoBOMPlugin — Rhino 7 BOM 自动提取插件

> **版本**: v7.0  
> **运行环境**: Rhino 7.38 / .NET Framework 4.8  
> **核心功能**: 从 Rhino 3D 模型中的块实例自动提取板件/五金件信息，生成 BOM 并导出 Excel

---

## 1. 功能概述

RhinoBOMPlugin 是一款 Rhino 7 平台上的 .NET 插件，用于从 Rhino 3D 模型中：

- **自动爆炸块实例** — 递归展开嵌套块，提取所有叶子几何体的世界坐标包围盒
- **智能分类** — 基于体积 + 边长规则将几何体分类为板件或五金件
- **单位自适应** — 自动检测模型单位（mm/cm/m/inch），统一转换到毫米基准
- **15 阶段分析管线** — 从块爆炸到 BOM 导出的完整自动化流程
- **Excel 导出** — 四 Sheet 输出（板件清单/五金件清单/校验报告/汇总信息）

---

## 2. 使用方法

### 2.1 安装

1. 将 `src\bin\Debug\net48\RhinoBOMPlugin.dll` 复制到 Rhino 插件目录
2. 或在 Rhino 命令行使用 `NetLoad` 加载 DLL

### 2.2 执行命令

```
Rhino 命令行输入: GenerateBOM
```

执行流程：

1. **框选对象** — 选择要分析的块实例/散件/混合对象
2. **正面定义** — 点击两点（顶面→底面）定义产品正面方向（可跳过，默认 Z 轴）
3. **自动分析** — 15 阶段管线自动执行
4. **导出 Excel** — BOM 结果自动导出为 `.xlsx` 文件

---

## 3. 架构设计

### 3.1 子项目依赖关系

```
SP-01 基础架构（数据模型/接口/常量）
  ├── SP-02 块爆炸引擎（递归爆炸 + 散件直通）
  ├── SP-03 单位转换层（模型单位 → mm 自适应）
  ├── SP-04 对象分类器（体积+边长规则分类）
  ├── SP-07 诊断日志系统（横切关注点）
  │
  └── SP-05 分析管线编排器（15 阶段流水线）
        │
        └── SP-06 校验引擎与 BOM 生成（14 个错误码 + Excel 导出）
```

### 3.2 数据流

```
用户选择 RhinoObject[]（块实例 / 散件 / 混合）
       │
       ▼
  SP-02 GeometryExtractor → List<ExplodeResultItem>
       │
       ▼
  SP-03 UnitConverter → 统一 mm 单位
       │
       ▼
  SP-04 ObjectClassifier → List<PanelInfo> + List<HardwareInfo>
       │
       ▼
  SP-05 AnalysisPipeline → 15 阶段编排
       │
       ▼
  SP-06 BOMValidator + BOMGenerator → BOMResult → .xlsx
```

### 3.3 目录结构

```
RhinoBOMPlugin/
├── src/
│   ├── Models/            ← SP-01 数据模型（12 个 class/enum + 扩展模型）
│   ├── Interfaces/        ← SP-01 接口契约（8 个 interface）
│   ├── Core/              ← SP-02~SP-06 核心实现
│   │   ├── GeometryExtractor.cs      (SP-02 块爆炸引擎)
│   │   ├── UnitConverter.cs          (SP-03 单位转换层)
│   │   ├── ClassificationRuleEngine.cs (SP-04 规则引擎)
│   │   ├── ObjectClassifier.cs       (SP-04 对象分类器)
│   │   ├── FaceDefinitionProvider.cs (正面定义)
│   │   ├── AnalysisPipeline.cs       (SP-05 管线编排器)
│   │   ├── BOMValidator.cs           (SP-06 校验引擎)
│   │   └── BOMGenerator.cs           (SP-06 BOM 生成 + Excel 导出)
│   ├── Diagnostics/       ← SP-07 诊断日志系统
│   ├── Infrastructure/    ← 基础设施（EventBus, AppConfig）
│   └── Commands/          ← Rhino 插件入口（BOMCommand）
├── subprojects/           ← 各子项目设计文档
├── Deliverables/          ← 各阶段交付物原始文件
└── README.md              ← 本文件
```

---

## 4. 分类规则

| 体积范围 | 判定 | 附加条件 |
|---------|------|---------|
| > 500,000 mm³ | 板件 | 无条件 |
| < 50,000 mm³ | 五金件 | 无条件 |
| 50,000 ~ 500,000 mm³ | 灰色地带 | 最长边 ≥ 80mm → 板件，否则五金 |
| IsPlanar = true | 五金件 | 平面几何体强制五金 |

---

## 5. 校验错误码

| 错误码 | 级别 | 说明 |
|--------|------|------|
| V_NO_PANELS | Error | 无板件（最高优先级，触发后立即返回） |
| V_INVALID_DIM | Error | 尺寸非法 (L/W/T ≤ 0) |
| V_DIM_MIN_WIDTH | Error | 宽度 < 45mm |
| V_DIM_DRILL_WIDTH | Error | 宽度 < 50mm 且需钻孔 |
| V_HO_OUT_OF_BOUNDS | Error | 孔心超出板件范围 |
| V_OVERSIZE | Warning | 尺寸过大 (L>6000 或 W>3000) |
| V_NO_CODE | Warning | 缺少工艺编码 |
| V_NO_MATERIAL | Warning | 未匹配材质 |
| V_NO_TYPE | Warning | 未判定部件类型 |
| V_HW_NO_ASSOC | Warning | 五金未关联板件 |
| V_HW_ORPHAN | Warning | 五金引用不存在的板件 |
| V_EB_DEVIATION | Warning | 封边长度偏差 ≥ 5% |
| V_CO_IMBALANCE | Warning | 成本计算不平衡 |
| V_PC_DUPLICATE | Warning | 重复板件编码 |
| V_DIM_SHORT_LENGTH | Warning | 长度 < 80mm |

---

## 6. 技术约束

| 约束 | 说明 |
|------|------|
| **Rhino API 版本** | 目标 Rhino 7.38，RhinoCommon 7.x |
| **.NET 版本** | .NET Framework 4.8（Rhino 7 限制） |
| **单位基准** | 所有内部计算统一使用 mm / mm³ |
| **分类阈值** | 硬编码（v7），v8 考虑可配置化 |
| **异步管线** | 管线执行 async，支持进度回调 + 取消 |

---

## 7. 编译说明

```bash
# 恢复依赖
dotnet restore src\RhinoBOMPlugin.csproj

# 编译
dotnet build src\RhinoBOMPlugin.csproj

# 输出路径
src\bin\Debug\net48\RhinoBOMPlugin.dll
```

---

*RhinoBOMPlugin v7.0 — 2026-07-03*
