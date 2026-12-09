using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Data
{
    public static class ReadOnlyTable
    {
        /// <summary>全只读：任何写入（新增、修改、删除、复制）都挡。</summary>
        public static void DenyAllWrites(string message) => throw new ForbiddenException(message);

        /// <summary>部分只读：只挡新增和修改（删除、复制照常）。</summary>
        public static void DenyCreateUpdate(DataAction action, string message)
        {
            if (action is DataAction.Insert or DataAction.Update)
                throw new ForbiddenException(message);
        }

        /// <summary>全只读，统一文字：「{what}，不能新增、修改或删除。」</summary>
        public static void GuardSystemMaintained(DataAction action, string what)
            => throw ForbiddenException.SystemMaintained(what);
    }
}
