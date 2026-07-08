using System;

namespace RhinoBOMPlugin.Models
{
    /// <summary>
    /// 板材材质类型枚举 — 使用位标志支持多材质组合。
    /// 标准板厚定义中通过此枚举标记该厚度可用的材质类型。
    /// </summary>
    [Flags]
    public enum MaterialType
    {
        /// <summary>无材质</summary>
        None = 0,

        /// <summary>密度板（MDF — Medium Density Fiberboard）</summary>
        MDF = 1,

        /// <summary>刨花板（PB — Particle Board）</summary>
        ParticleBoard = 2,

        /// <summary>多层板（胶合板 / Plywood）</summary>
        Plywood = 4
    }
}
