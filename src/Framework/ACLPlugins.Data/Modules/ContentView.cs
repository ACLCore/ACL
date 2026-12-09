using ACLPlugins.Core.Framework;
using ACLPlugins.UI.Definition.ClientMetaModel;
using System;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 内容视图基类：专注于单据、表单、审核页或嵌入卡片的内容呈现。
    /// 彻底取代历史上的 AsRecordView()，心智模型聚焦于内容（Content）本身。
    /// </summary>
    public abstract class ContentView<TModel> : PageView<TModel>, IContentView<TModel> where TModel : ManagedEntity
    {
        protected override void InitializeDefaults()
        {
            base.InitializeDefaults();

            // 1. 声明为内容视图（单据/卡片模式），前端渲染引擎不渲染查询栏与表格
            View.Meta.IsContentView = true;

            // 2. 约定优于配置：自动根据派生类名推导默认 ViewCode（若后续 OnGlobal 未显式覆盖）
            var derivedName = GetType().Name;
            var inferredCode = StripSuffix(derivedName);
            if (!string.IsNullOrWhiteSpace(inferredCode))
            {
                View.Meta.ViewCode = inferredCode;
            }
        }

        /// <summary>
        /// 核心内容布局与字段绑定（取代语义割裂的 OnDetails）
        /// </summary>
        protected virtual void OnContent() { }

        // 默认且密封将 OnDetails 转发给 OnContent，杜绝双入口和意外覆盖绕过 OnContent
        protected sealed override void OnDetails() => OnContent();

        // 遵循 OCP：重写工具栏策略，ContentView 默认不自动添加列表标准增删改命令
        protected override bool ShouldAddDefaultToolbar() => false;

        private static string StripSuffix(string name)
        {
            foreach (var suffix in new[] { "ContentView", "RecordView", "DetailView", "PageView", "View" })
            {
                if (name.EndsWith(suffix, StringComparison.Ordinal) && name.Length > suffix.Length)
                    return name[..^suffix.Length];
            }
            return name;
        }
    }
}
