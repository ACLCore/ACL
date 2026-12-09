using System;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 声明式多库路由特性。
    /// 标注在实体类上，指定该实体应该存储在哪个底层数据库中（例如 ERP库、IoT库）。
    /// 数据引擎和仓储会自动识别此特性并将操作路由到对应的数据库实例。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public class DatabaseAttribute : Attribute
    {
        /// <summary>
        /// 数据库配置 ID（对应 appsettings.json 中 ConnectionConfigs 的 ConfigId）
        /// </summary>
        public string ConfigId { get; }

        public DatabaseAttribute(string configId)
        {
            ConfigId = configId;
        }
    }
}
