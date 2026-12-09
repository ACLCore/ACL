using System;
using System.Collections.Generic;
using System.Threading;

namespace ACLPlugins.Data
{
    public sealed class SaveBatch : IDisposable
    {
        private static readonly AsyncLocal<SaveBatch?> Ambient = new();
        private readonly SaveBatch? _previous;
        private readonly Dictionary<Type, object> _rows = new();
        private List<Func<Task>>? _postCommit;

        private SaveBatch(SaveBatch? previous) => _previous = previous;

        /// <summary>当前保存操作；单条保存不在批量作用域里时为 null。</summary>
        public static SaveBatch? Current => Ambient.Value;

        public static SaveBatch Begin() => Ambient.Value = new SaveBatch(Ambient.Value);

        /// <summary>本次操作里某类实体已过校验的行（按类型各一份）。</summary>
        public List<T> Rows<T>()
        {
            if (!_rows.TryGetValue(typeof(T), out var list))
                _rows[typeof(T)] = list = new List<T>();
            return (List<T>)list;
        }

        /// <summary>注册事务提交后执行的操作；事务回滚时不执行。</summary>
        public void OnCommitted(Func<Task> action)
        {
            ArgumentNullException.ThrowIfNull(action);
            (_postCommit ??= new List<Func<Task>>()).Add(action);
        }

        internal async Task FlushCommittedAsync()
        {
            if (_postCommit == null) return;
            var actions = _postCommit;
            _postCommit = null;
            foreach (var action in actions)
                await action();
        }

        public void Dispose() => Ambient.Value = _previous;
    }
}
