using System;

namespace ACLPlugins.Abstractions.Routing
{
    /// <summary>
    /// API 路由特性，用于标记插件 API 控制器类（定义 API 基础路径）
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public class ApiRouteAttribute : Attribute
    {
        /// <summary>
        /// API 基础路径（如 /api/supplier-ext）
        /// </summary>
        public string? BasePath { get; set; }

        /// <summary>
        /// 路由组名称
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 描述
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// 本组接口的默认权限码。方法未写 <see cref="ApiFunctionAttribute.Permission"/> 时沿用；
        /// 方法显式声明则覆盖。匿名或 CheckPermission=false 的接口忽略。
        /// </summary>
        public string? Permission { get; set; }
    }

    /// <summary>
    /// API 函数/端点特性，用于标记处理方法
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public class ApiFunctionAttribute : Attribute
    {
        /// <summary>
        /// 路由相对路径（如 /sync/{id} 或 /list）
        /// </summary>
        public string? Route { get; set; }

        /// <summary>
        /// HTTP 方法（GET, POST, PUT, DELETE, PATCH 或 *）
        /// </summary>
        public string? Method { get; set; }

        /// <summary>
        /// 接口描述
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// 允许匿名访问。默认需要已认证身份。
        /// </summary>
        public bool AllowAnonymous { get; set; }

        /// <summary>
        /// 调用本接口所需的权限编码（<c>CMD.{Module}.{Resource}.{Action}</c>）。
        /// 未填写时先用 <see cref="ApiRouteAttribute.Permission"/>，再按模块/端点/方法自动生成。匿名接口忽略此值。
        /// </summary>
        public string? Permission { get; set; }

        /// <summary>
        /// 为 false 时只要求已登录，不校验权限码（当前用户、菜单等会话接口）。
        /// 默认 true：未匿名则自动生成并强制校验权限。
        /// </summary>
        public bool CheckPermission { get; set; } = true;
    }

    /// <summary>
    /// 将已有 <see cref="ApiFunctionAttribute"/> 方法暴露为大模型 function calling 工具。
    /// 必须与 <see cref="ApiFunctionAttribute"/> 同方法；匿名或 CheckPermission=false 的接口不会进入工具目录。
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public class AiToolAttribute : Attribute
    {
        public AiToolAttribute(string name)
        {
            Name = name ?? string.Empty;
        }

        /// <summary>模型可见的工具名，建议带插件前缀，如 material.query_item。</summary>
        public string Name { get; }

        /// <summary>给模型看的说明；缺省时回退 ApiFunction.Description。</summary>
        public string? Description { get; set; }

        /// <summary>聊天页提示词芯片标题；空则不出现在快捷提示里。</summary>
        public string? PromptTitle { get; set; }

        /// <summary>写操作建议为 true：执行前需用户确认。</summary>
        public bool ConfirmBeforeExecute { get; set; }
    }
}
