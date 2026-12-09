using System;
using System.Collections.Generic;
using System.Threading;

namespace ACLPlugins.Data
{
    /// <summary>
    /// 同一事务内业务规则侧写抬高 ETag 后，BatchSave 后续 Updates 仍带读时版本会误报并发冲突。
    /// <see cref="Operations.DataOperations"/> 批量子项保存时开启；Repository 乐观更新成功后登记；下一条提交前取回。
    /// 真实跨请求并发不会进入本板，仍按客户端 ETag 校验。
    /// </summary>
    public static class ETagTouchScope
    {
        private static readonly AsyncLocal<Dictionary<string, string>?> Board = new();

        public static IDisposable Begin()
        {
            Board.Value = new Dictionary<string, string>(StringComparer.Ordinal);
            return new Popper();
        }

        public static void Note(Type entityType, object? id, string newETag)
        {
            var board = Board.Value;
            if (board == null || entityType == null || id == null || string.IsNullOrEmpty(newETag))
                return;
            board[Key(entityType, id)] = newETag;
        }

        public static bool TryTake(Type entityType, object? id, out string etag)
        {
            etag = "";
            var board = Board.Value;
            if (board == null || entityType == null || id == null)
                return false;
            var key = Key(entityType, id);
            if (!board.TryGetValue(key, out var found) || string.IsNullOrEmpty(found))
                return false;
            board.Remove(key);
            etag = found;
            return true;
        }

        private static string Key(Type entityType, object id)
            => (entityType.FullName ?? entityType.Name) + ":" + id;

        private sealed class Popper : IDisposable
        {
            public void Dispose() => Board.Value = null;
        }
    }
}
