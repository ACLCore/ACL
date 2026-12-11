using ACLPlugins.Abstractions.PageConfig;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data.Validation;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 页面视图门面基类：UI 配置（PageViewConfig）与查询期钩子。
    /// 保存校验写在实体上（字段特性 + <c>[BusinessRules]</c>），这里不再有保存钩子。
    /// </summary>
    public abstract class PageView<TModel> : PageViewConfig<TModel>, IPageViewServiceAware where TModel : ManagedEntity
    {
        public ValidationRuleSet RuleSet { get; } = new ValidationRuleSet();

        private EntityViewMeta? _cachedViewMeta;
        private IServiceProvider? _cachedServices;
        private IServiceProvider? _cachedAmbientServices;
        private string? _cachedCultureName;

        /// <summary>
        /// 当前页的 UI 元数据。在同一个服务容器和语言下直接复用，切换容器或语言时重新生成。
        /// </summary>
        public EntityViewMeta ViewMeta
        {
            get
            {
                var ambient = ACLPlugins.Abstractions.AppServices.Current;
                if (ambient != null)
                    AttachServices(ambient);

                var cultureName = System.Globalization.CultureInfo.CurrentUICulture.Name;
                if (_cachedViewMeta != null
                    && ReferenceEquals(_cachedServices, ServiceProvider)
                    && ReferenceEquals(_cachedAmbientServices, ambient)
                    && string.Equals(_cachedCultureName, cultureName, StringComparison.OrdinalIgnoreCase))
                {
                    return _cachedViewMeta;
                }

                var meta = Build();
                ACLPlugins.Core.Localization.MetaTextLocalizer.Apply(meta, GetType().Assembly);

                _cachedViewMeta = meta;
                _cachedServices = ServiceProvider;
                _cachedAmbientServices = ambient;
                _cachedCultureName = cultureName;
                return meta;
            }
        }

        public override EntityViewMeta Build()
        {
            _cachedViewMeta = null;
            return base.Build();
        }

        protected PageView()
        {
            foreach (var rule in EntityRuleFactory.BuildAttributeRules(typeof(TModel)))
                RuleSet.AddRule(rule);
        }

        public ValidationResult Validate(TModel entity)
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return RuleSet.Validate(entity);
        }

        /// <summary>
        /// 校验前填充。新增弹窗通常已发号；此处仅在单号仍空时按页面 RegisterNumberRule 补字段。
        /// </summary>
        protected virtual async Task OnFillingAsync(TModel entity, DataAction action, IServiceProvider sp)
        {
            if (action is not (DataAction.Insert or DataAction.Copy))
                return;

            var pageConfig = sp.GetService(typeof(IPageConfigService)) as IPageConfigService;
            if (pageConfig == null)
                return;

            await ACLPlugins.Core.PageConfig.PageConfigCoreFill.TryFillBillNoAsync(
                pageConfig,
                entity,
                replaceExisting: action == DataAction.Copy);
        }

        /// <summary>
        /// 完全接管数据查询：直接调用第三方 Service（如 ERP 接口）获取数据。
        /// 返回 null（默认行为）则底层 DataEngine 继续执行本地数据库查询。
        /// </summary>
        protected virtual Task<List<TModel>?> FetchDataAsync(string? filter, IServiceProvider sp)
        {
            return Task.FromResult<List<TModel>?>(null);
        }

        /// <summary>
        /// 查询完成后拦截：给返回行挂计算字段（如算法参数规格）。默认不处理。
        /// </summary>
        protected virtual Task OnFetchedAsync(IReadOnlyList<TModel> items, IServiceProvider sp)
            => Task.CompletedTask;

        /// <summary>
        /// 查询条件解析前改写 filter 字符串。典型用途：字段在库里存 UTC，
        /// 用户按本地时间填的查询范围要先换成 UTC。默认原样返回。
        /// </summary>
        protected virtual Task<string?> OnFilterParsingAsync(string? filter, IServiceProvider sp)
            => Task.FromResult(filter);

        /// <summary>
        /// 查询前拦截：追加通用查询条件（如组织隔离、权限过滤）。
        /// 默认原样返回传入的 IQueryable。
        /// </summary>
        protected virtual System.Linq.IQueryable<TModel> OnQuerying(System.Linq.IQueryable<TModel> query, string? filter, IServiceProvider sp)
        {
            return query;
        }

        protected IServiceProvider ServiceProvider { get; private set; }

        internal void Initialize(IServiceProvider sp)
        {
            ServiceProvider = sp;
        }

        /// <summary>由框架在调用字段数据源方法前注入服务容器。</summary>
        public void AttachServices(IServiceProvider sp) => ServiceProvider = sp;

        /// <summary>
        /// 快捷获取任意模型的仓储接口，消除 sp.GetService 的冗长代码。
        /// </summary>
        protected IRepository<TOther> DB<TOther>() where TOther : class
        {
            if (ServiceProvider == null)
                throw new InvalidOperationException("PageView has not been initialized with IServiceProvider.");
            return ServiceProvider.GetRequiredService<IRepository<TOther>>();
        }

        /// <summary>
        /// 在事务作用域内执行一组写操作。仓储写立刻执行，Commit 只提交事务。
        /// </summary>
        protected Task TransactAsync(Func<Task> action, params Type[] entityTypes)
        {
            if (ServiceProvider == null)
                throw new InvalidOperationException("PageView has not been initialized with IServiceProvider.");
            var uowManager = ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            return uowManager.ExecuteTransactionAsync(action, entityTypes);
        }

        internal void EnsureServices(IServiceProvider sp)
        {
            if (sp != null)
                AttachServices(sp);
        }

        internal async Task ExecuteOnFillingAsync(TModel entity, DataAction action, IServiceProvider sp)
        {
            EnsureServices(sp);
            await OnFillingAsync(entity, action, sp);
        }

        internal Task<List<TModel>?> ExecuteFetchDataAsync(string? filter, IServiceProvider sp)
        {
            EnsureServices(sp);
            return FetchDataAsync(filter, sp);
        }

        internal Task<string?> ExecuteOnFilterParsingAsync(string? filter, IServiceProvider sp)
        {
            EnsureServices(sp);
            return OnFilterParsingAsync(filter, sp);
        }

        internal System.Linq.IQueryable<TModel> ExecuteOnQuerying(System.Linq.IQueryable<TModel> query, string? filter, IServiceProvider sp)
        {
            EnsureServices(sp);
            return OnQuerying(query, filter, sp);
        }

        internal Task ExecuteOnFetchedAsync(IReadOnlyList<TModel> items, IServiceProvider sp)
        {
            EnsureServices(sp);
            return OnFetchedAsync(items, sp);
        }
    }
}
