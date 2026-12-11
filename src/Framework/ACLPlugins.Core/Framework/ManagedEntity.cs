using ACLPlugins.Data;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ACLPlugins.Core.Framework
{
    /// <summary>
    /// 充血实体基类。
    /// 提供托管字典存储、属性变更通知 (UI 绑定)、N级快照回滚 (IEditableObject) 以及业务规则拦截能力。
    /// </summary>
    public abstract class ManagedEntity : INotifyPropertyChanged, IEditableObject
    {
        private static readonly AsyncLocal<bool> _isTrackingSuspended = new();
        private IEntityLazyLoader? _lazyLoader;

        /// <summary>Attach the originating data scope after materialization; no ORM dependency.</summary>
        public void AttachLazyLoader(IEntityLazyLoader loader) => _lazyLoader = loader;

        protected IEntityLazyLoader? ResolvedLazyLoader => _lazyLoader ?? EntityRuntime.CurrentLazyLoader;

        /// <summary>数据层规则（排重等）取与本实体同一库。</summary>
        public IEntityLazyLoader? GetLazyLoader() => ResolvedLazyLoader;


        /// <summary>
        /// 是否处于静默装配状态（挂起脏值追踪和规则校验）
        /// </summary>
        [NotMapped]
        public static bool IsTrackingSuspended => _isTrackingSuspended.Value;

        /// <summary>
        /// 开启静默装配上下文。在返回的 IDisposable 作用域内，
        /// 所有对实体的属性赋值将绕过业务规则校验、脏标记和 UI 通知。
        /// 适用于 ORM 从数据库加载数据时的自动映射。
        /// </summary>
        public static IDisposable SuspendTracking()
        {
            return new TrackingSuspensionScope();
        }

        private class TrackingSuspensionScope : IDisposable
        {
            private readonly bool _previousState;

            public TrackingSuspensionScope()
            {
                _previousState = _isTrackingSuspended.Value;
                _isTrackingSuspended.Value = true;
            }

            public void Dispose()
            {
                _isTrackingSuspended.Value = _previousState;
            }
        }

        private static readonly AsyncLocal<bool> _isValidationSuspended = new();

        /// <summary>
        /// 是否处于跳过校验状态（脏字段追踪仍然生效）
        /// </summary>
        [NotMapped]
        public static bool IsValidationSuspended => _isValidationSuspended.Value;

        /// <summary>
        /// 开启跳过校验的上下文：不做属性校验，但仍然记录脏字段。用于反序列化赋值。
        /// 与 <see cref="SuspendTracking"/> 的区别是保留脏字段，
        /// 因为 UPDATE 要靠 <see cref="GetDirtyProperties"/> 决定写哪些列。
        /// </summary>
        public static IDisposable SuspendValidation()
        {
            return new ValidationSuspensionScope();
        }

        private class ValidationSuspensionScope : IDisposable
        {
            private readonly bool _previousState;

            public ValidationSuspensionScope()
            {
                _previousState = _isValidationSuspended.Value;
                _isValidationSuspended.Value = true;
            }

            public void Dispose()
            {
                _isValidationSuspended.Value = _previousState;
            }
        }

        private Dictionary<IManagedProperty, object?> _fieldManager = new();
        private HashSet<IManagedProperty>? _dirtyProperties;
        private List<string>? _brokenRules;

        private Dictionary<IManagedProperty, object?>? _backupManager;
        private HashSet<IManagedProperty>? _backupDirtyProperties;

        private Dictionary<IManagedProperty, object?> EnsureFieldManager()
            => _fieldManager;

        private HashSet<IManagedProperty> EnsureDirtyProperties()
            => _dirtyProperties ??= new HashSet<IManagedProperty>();

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>
        /// 实体是否有未保存的变更
        /// </summary>
        [NotMapped]
        public bool IsDirty => _dirtyProperties != null && _dirtyProperties.Count > 0;

        /// <summary>
        /// 已注册的主键值。没有名为 Id 的托管属性时返回 null。
        /// </summary>
        public object? GetId()
        {
            var identity = ManagedPropertyRepository.Instance.GetIdentityProperty(GetType());
            return identity == null ? null : GetPropertyValue(identity);
        }

        /// <summary>
        /// 主键是否尚未分配：null、空串，或该运行时类型的值类型默认值（含 short/float 等）。
        /// </summary>
        public static bool IsEmptyKey(object? value)
        {
            if (value == null)
                return true;
            if (value is long l)
                return l == 0L;
            if (value is int i)
                return i == 0;
            if (value is string s)
                return string.IsNullOrEmpty(s);
            if (value is Guid g)
                return g == Guid.Empty;
            if (value is double d)
                return d == 0d;

            var type = value.GetType();
            if (!type.IsValueType)
                return false;

            var empty = Activator.CreateInstance(type);
            return value.Equals(empty);
        }

        /// <summary>
        /// 实体的保存与持久化状态（New / Unchanged / Modified / Deleted）
        /// </summary>
        [NotMapped]
        public virtual PersistenceStatus PersistenceStatus
        {
            get
            {
                if (!IsEmptyKey(GetId()))
                    return IsDirty ? PersistenceStatus.Modified : PersistenceStatus.Unchanged;
                return PersistenceStatus.New;
            }
        }

        /// <summary>
        /// 业务规则校验错误集合
        /// </summary>
        [NotMapped]
        public List<string> BrokenRules => _brokenRules ??= new List<string>();

        /// <summary>
        /// 实体是否处于有效状态
        /// </summary>
        [NotMapped]
        public bool IsValid => _brokenRules == null || _brokenRules.Count == 0;

        protected T GetProperty<T>(Property<T> property)
        {
            var value = GetPropertyValue(property);
            if (value is T typed)
                return typed;
            if (value == null)
                return default!;
            return (T)value;
        }

        /// <summary>
        /// 按托管属性取值。未写入字典时返回元数据默认值。
        /// </summary>
        public object? GetPropertyValue(IManagedProperty property)
        {
            if (property.IsExtension)
                return property.GetExtensionValue(this);

            if (_fieldManager != null && _fieldManager.TryGetValue(property, out var value))
                return value;

            if (property is IRefProperty path)
                return ReadAlongPath(path);

            return property.DefaultValue;
        }

        /// <summary>读管道没装载时沿导航取，与导航同一规则：作用域外读旧实体抛错，新实体给默认值。</summary>
        private object? ReadAlongPath(IRefProperty path)
        {
            ManagedEntity? current = this;
            foreach (var nav in path.Path)
            {
                current = NavigationGetter(current.GetType(), ((IManagedProperty)nav).Name)(current);
                if (current == null) return ((IManagedProperty)path).DefaultValue;
            }
            return current.GetPropertyValue(path.Leaf) ?? ((IManagedProperty)path).DefaultValue;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Type, System.Collections.Concurrent.ConcurrentDictionary<string, Func<ManagedEntity, ManagedEntity?>>> _navigationGetters = new();

        private static Func<ManagedEntity, ManagedEntity?> NavigationGetter(Type type, string name)
            => _navigationGetters.GetValue(type, static _ => new(StringComparer.Ordinal)).GetOrAdd(name, propName =>
            {
                var clr = type.GetProperty(propName)
                    ?? throw new InvalidOperationException($"{type.Name} 没有导航属性 {propName}。");
                var entity = System.Linq.Expressions.Expression.Parameter(typeof(ManagedEntity), "e");
                var read = System.Linq.Expressions.Expression.Property(System.Linq.Expressions.Expression.Convert(entity, type), clr);
                return System.Linq.Expressions.Expression.Lambda<Func<ManagedEntity, ManagedEntity?>>(
                    System.Linq.Expressions.Expression.Convert(read, typeof(ManagedEntity)), entity).Compile();
            });

        /// <summary>
        /// 属性是否已写入字典（含懒列表已装载）。未装载时不要为了保存去触发查询。
        /// </summary>
        public bool HasLoadedProperty(IManagedProperty property)
            => _fieldManager != null && _fieldManager.ContainsKey(property);

        /// <summary>
        /// 业务赋值：校验、脏标记、回调、UI 通知。泛型 setter 与外键同步都走这里。
        /// </summary>
        public void SetPropertyValue(IManagedProperty property, object? value)
        {
            if (property.IsExtension)
                throw new InvalidOperationException($"扩展属性 {property.Name} 不能赋值。");

            var coerced = property.Coerce(value);

            if (IsTrackingSuspended)
            {
                InvalidateReferences(property, coerced);
                EnsureFieldManager()[property] = coerced;
                return;
            }

            if (property.IsReadOnly)
                throw new InvalidOperationException($"属性 {property.Name} 是只读的，不允许被业务修改。");

            var currentValue = GetPropertyValue(property);

            if (IsValidationSuspended || !Equals(currentValue, coerced))
            {
                InvalidateReferences(property, coerced);
                EnsureFieldManager()[property] = coerced;
                EnsureDirtyProperties().Add(property);

                NotifyPropertyChange(property, currentValue, coerced);
            }
        }

        private void NotifyPropertyChange(IManagedProperty property, object? oldValue, object? newValue)
        {
            _brokenRules?.RemoveAll(r => r.StartsWith(property.Name + ":"));
            property.NotifyChanged(this, oldValue, newValue);
            if (!IsValidationSuspended)
            {
                CheckUIRules(property, newValue);
                CheckDataAnnotationRules(property, newValue);
            }
            CheckRules(property);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property.Name));
        }

        protected void SetProperty<T>(Property<T> property, T value)
            => SetPropertyValue(property, value);

        /// <summary>
        /// 数据层装载：只写字典，不标脏、不校验、不通知。
        /// </summary>
        public void LoadPropertyValue(IManagedProperty property, object? value)
        {
            var coerced = property.Coerce(value);
            InvalidateReferences(property, coerced);
            EnsureFieldManager()[property] = coerced;
        }

        private void InvalidateReferences(IManagedProperty property, object? value)
        {
            if (_fieldManager == null || property is not IRefIdProperty || Equals(GetPropertyValue(property), value))
                return;

            var dependents = ManagedPropertyRepository.Instance.GetSnapshot(GetType()).GetDependents(property);
            for (int i = 0; i < dependents.Count; i++)
            {
                _fieldManager.Remove(dependents[i]);
            }
        }

        public void LoadProperty<T>(Property<T> property, T value)
            => LoadPropertyValue(property, value);

        /// <summary>
        /// 懒加载子列表。集合写入走 Load，不把父实体标脏。
        /// </summary>
        protected TCollection GetLazyList<TCollection, TChildEntity>(ListProperty<TCollection> listProperty)
            where TCollection : class, ICollection<TChildEntity>, new()
            where TChildEntity : ManagedEntity, new()
        {
            var list = GetProperty(listProperty);
            if (list != null)
                return list;

            var id = GetId();
            var loader = ResolvedLazyLoader;
            if (IsEmptyKey(id))
            {
                TCollection emptyCollection = new TCollection();
                LoadPropertyValue(listProperty, emptyCollection);
                return emptyCollection;
            }

            if (loader == null)
            {
                
                if (IsNew)
                {
                    TCollection fresh = new TCollection();
                    LoadPropertyValue(listProperty, fresh);
                    return fresh;
                }
                throw LazyLoadOutsideScope(listProperty.Name);
            }

            var childSnapshot = ManagedPropertyRepository.Instance.GetSnapshot(typeof(TChildEntity));
            var refIdProp = childSnapshot.ParentRefId;

            if (refIdProp == null)
            {
                var childProperties = childSnapshot.Properties;
                var types = string.Join(", ", childProperties.Select(p => p.GetType().Name));
                throw new InvalidOperationException($"在实体 {typeof(TChildEntity).Name} 中找不到 ReferenceType.Parent 的 IRefIdProperty 外键声明。当前注册的属性有 {childProperties.Count} 个：{types}");
            }

            var resultList = loader.QueryByForeignKey<TChildEntity>(refIdProp.Name, id);

            TCollection collection = new TCollection();
            foreach (var item in resultList)
                collection.Add(item);

            LoadPropertyValue(listProperty, collection);
            return collection;
        }

        [NotMapped]
        public bool IsNew { get; private set; } = true;

        private InvalidOperationException LazyLoadOutsideScope(string navigation) =>
            new($"Lazy navigation '{GetType().Name}.{navigation}' was accessed outside any unit of work / scope and the entity has no owning-scope lazy loader. Load it with includes, or access it inside the operation that read the entity.");

        protected TRefEntity? GetRefEntity<TRefEntity>(RefEntityProperty<TRefEntity> property)
            where TRefEntity : ManagedEntity, new()
        {
            if (HasLoadedProperty(property))
                return GetProperty(property);

            var fkValue = GetPropertyValue(property.RefIdProperty);
            if (IsEmptyKey(fkValue))
                return null;

            var loader = ResolvedLazyLoader;
            if (loader == null)
            {
                if (IsNew) return null; 
                throw LazyLoadOutsideScope(property.Name);
            }

            var result = loader.QueryById<TRefEntity>(fkValue);
            LoadPropertyValue(property, result);

            return result;
        }

        protected void SetRefEntity<TRefEntity>(RefEntityProperty<TRefEntity> property, TRefEntity? value)
            where TRefEntity : ManagedEntity, new()
        {
            var foreignKey = property.RefIdProperty;
            if (property.IsExtension || foreignKey.IsExtension)
                throw new InvalidOperationException("扩展属性不能赋值。");
            if (!IsTrackingSuspended && (property.IsReadOnly || foreignKey.IsReadOnly))
                throw new InvalidOperationException($"引用 {property.Name} 或外键 {foreignKey.Name} 是只读的。");

            var oldReference = GetPropertyValue(property);
            var oldKey = GetPropertyValue(foreignKey);
            var newKey = foreignKey.Coerce(value?.GetId());
            var keyChanged = IsValidationSuspended || !Equals(oldKey, newKey);
            var referenceChanged = IsValidationSuspended || !Equals(oldReference, value);

            // 先形成完整状态，再执行任何回调、校验和通知。
            LoadPropertyValue(foreignKey, newKey);
            LoadPropertyValue(property, value);
            if (IsTrackingSuspended) return;

            if (keyChanged) EnsureDirtyProperties().Add(foreignKey);
            if (referenceChanged) EnsureDirtyProperties().Add(property);
            if (keyChanged) NotifyPropertyChange(foreignKey, oldKey, newKey);
            if (referenceChanged) NotifyPropertyChange(property, oldReference, value);
        }

        protected virtual void CheckRules(IManagedProperty property) { }

        private void CheckDataAnnotationRules(IManagedProperty property, object? value)
        {
            var cached = ManagedPropertyRepository.Instance.GetSnapshot(GetType()).GetValidation(property.Name);
            if (cached == null) return;

            var owner = GetType().Assembly;
            var context = new ValidationContext(this) { MemberName = property.Name, DisplayName = cached.DisplayName };

            for (int i = 0; i < cached.Attributes.Count; i++)
            {
                var attr = cached.Attributes[i];
                var result = attr.GetValidationResult(value, context);
                if (result != ValidationResult.Success)
                    BrokenRules.Add($"{property.Name}:{Validation.ValidationMessages.For(owner, attr, cached.DisplayName, result?.ErrorMessage)}");
            }
        }

        private void CheckUIRules(IManagedProperty property, object? value)
        {
            var rule = EntityRuntime.RuleMetadata?.GetFieldRule(GetType(), property.Name);
            if (rule == null || !rule.IsRequired) return;

            bool isEmpty = false;
            if (value == null) isEmpty = true;
            else if (value is string s && string.IsNullOrWhiteSpace(s)) isEmpty = true;
            else if (value is int i && i == 0) isEmpty = true;
            else if (value is long l && l == 0) isEmpty = true;
            else if (value is decimal d && d == 0) isEmpty = true;

            if (isEmpty)
                BrokenRules.Add($"{property.Name}:{Validation.ValidationMessages.Text(GetType().Assembly, Validation.ValidationMessages.Required, rule.Label)}");
        }

        public void MarkOld()
        {
            IsNew = false;
            _dirtyProperties?.Clear();
            _brokenRules?.Clear();
        }

        public IEnumerable<IManagedProperty> GetDirtyProperties()
            => _dirtyProperties == null || _dirtyProperties.Count == 0
                ? Array.Empty<IManagedProperty>()
                : _dirtyProperties.ToList();

        public void BeginEdit()
        {
            if (_backupManager != null) return;

            _backupManager = _fieldManager != null
                ? new Dictionary<IManagedProperty, object?>(_fieldManager)
                : new Dictionary<IManagedProperty, object?>();
            _backupDirtyProperties = _dirtyProperties != null
                ? new HashSet<IManagedProperty>(_dirtyProperties)
                : new HashSet<IManagedProperty>();
        }

        public void CancelEdit()
        {
            if (_backupManager == null) return;

            _fieldManager = _backupManager;
            _dirtyProperties = _backupDirtyProperties!;

            _backupManager = null;
            _backupDirtyProperties = null;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        public void EndEdit()
        {
            _backupManager = null;
            _backupDirtyProperties = null;
        }
    }
}
