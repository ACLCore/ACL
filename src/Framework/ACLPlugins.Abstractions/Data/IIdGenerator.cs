using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 主键 ID 生成器接口：ID 由客户端/服务端算法统一分配，而非依赖数据库自增序列。
    /// </summary>
    public interface IIdGenerator
    {
        /// <summary>
        /// 为指定的主键类型生成一个新 ID。
        /// </summary>
        /// <param name="idType">主键类型（如 Guid / string / long）</param>
        object NewId(Type idType);

        /// <summary>
        /// 生成强类型新 ID 的便捷方法。
        /// </summary>
        T NewId<T>() => (T)NewId(typeof(T));
    }
}
