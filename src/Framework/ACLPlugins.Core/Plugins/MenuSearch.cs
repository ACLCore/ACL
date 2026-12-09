using System;

namespace ACLPlugins.Core
{
    /// <summary>
    /// 侧栏菜单关键字匹配：标题、显示名、路径、编码，并递归子节点。
    /// </summary>
    public static class MenuNodeSearch
    {
        public static bool IsSelfMatch(MenuNode node, string? query)
        {
            if (node == null) return false;
            var q = query?.Trim();
            if (string.IsNullOrEmpty(q)) return true;

            return Contains(node.ResolvedTitle, q)
                || Contains(node.Title, q)
                || Contains(node.DisplayName, q)
                || Contains(node.Path, q)
                || Contains(node.Code, q)
                || Contains(node.Description, q);
        }

        public static bool Matches(MenuNode node, string? query)
        {
            if (node == null) return false;
            if (IsSelfMatch(node, query)) return true;

            var q = query?.Trim();
            foreach (var child in node.Children)
            {
                if (Matches(child, q)) return true;
            }

            return false;
        }

        private static bool Contains(string? text, string query)
        {
            return !string.IsNullOrEmpty(text)
                && text.Contains(query, StringComparison.OrdinalIgnoreCase);
        }
    }
}
