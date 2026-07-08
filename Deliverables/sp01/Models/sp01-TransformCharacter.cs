namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 变换特征枚举 — 描述块实例变换矩阵的数学特征，
    /// 用于检测非等比缩放和镜像变换等异常情况。
    /// </summary>
    public enum TransformCharacter
    {
        /// <summary>纯平移+旋转，无缩放（三轴缩放因子偏差 &lt; 1%）</summary>
        Rigid = 0,

        /// <summary>等比缩放（三轴缩放因子一致，偏差 &lt; 1%）</summary>
        UniformScale = 1,

        /// <summary>非等比缩放（三轴偏差 ≥ 1%，行列式 &gt; 0）</summary>
        NonUniform = 2,

        /// <summary>镜像变换（3×3 子矩阵行列式 &lt; 0，优先级高于 NonUniform）</summary>
        Mirrored = 3
    }
}
