namespace ACLPlugins.Abstractions.PageConfig
{
    public static class PageConfigNaming
    {
        public static string ToCamelCase(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            if (name.Length == 1) return char.ToLowerInvariant(name[0]).ToString();
            return char.ToLowerInvariant(name[0]) + name[1..];
        }
    }
}
