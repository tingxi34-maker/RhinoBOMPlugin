namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 管线阶段枚举 — 定义分析管线的 15 个执行阶段及其进度范围。
    /// 每个阶段对应管线的特定处理步骤，进度百分比用于前端进度条显示。
    /// </summary>
    public enum PipelineStage
    {
        /// <summary>阶段 1：块爆炸 — 递归爆炸块实例，提取几何体与世界包围盒（0% → 5%）</summary>
        BlockExploding = 1,

        /// <summary>阶段 2：分类 — 体积+边长规则分类板件/五金（5% → 10%）</summary>
        Classifying = 2,

        /// <summary>阶段 3：正面定义 — 全局两点+逐块覆盖定义板件正面方向（10% → 12%）</summary>
        FaceDefinition = 3,

        /// <summary>阶段 4：命名 — 自动生成板件名称与工艺编码（12% → 17%）</summary>
        Naming = 4,

        /// <summary>阶段 5：五金配置 — 五金件规则匹配与关联（17% → 22%）</summary>
        HardwareConfig = 5,

        /// <summary>阶段 6：材质应用 — 板厚吸附与材质分配（22% → 27%）</summary>
        MaterialApplying = 6,

        /// <summary>阶段 7：假边检测 — 假边板件识别与组成分析（27% → 32%）</summary>
        FalseEdgeDetect = 7,

        /// <summary>阶段 8：缓存检查 — 复用已有计算结果（32% → 34%）</summary>
        CacheChecking = 8,

        /// <summary>阶段 9：孔位/封边平行分析 — 孔位检测与封边计算（34% → 54%）</summary>
        HoleEdgeParallel = 9,

        /// <summary>阶段 10：排孔检测 — System 32 排孔规则分析（54% → 62%）</summary>
        ShelfPinDetect = 10,

        /// <summary>阶段 11：槽位分析 — 背板槽、层板插槽等槽位计算（62% → 70%）</summary>
        GrooveAnalyze = 11,

        /// <summary>阶段 12：BOM 校验 — 完整性与合规性校验（70% → 74%）</summary>
        BOMValidate = 12,

        /// <summary>阶段 13：BOM 生成 — 生成行项目与汇总表（74% → 82%）</summary>
        BOMGenerate = 13,

        /// <summary>阶段 14：成本计算 — 物料/加工/封边/损耗成本汇总（82% → 90%）</summary>
        CostCalculate = 14,

        /// <summary>阶段 15：尺寸校验 — 板件尺寸合规性最终校验（90% → 100%）</summary>
        DimValidate = 15
    }
}
