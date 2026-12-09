namespace ACLPlugins.Security
{
    public class Permission
    {
        public string Name { get; }
        public string Description { get; }
        public string Category { get; }
        public bool IsAdminOnly { get; }

        public Permission(string name, string description, string category = "", bool isAdminOnly = false)
        {
            Name = name;
            Description = description;
            Category = category;
            IsAdminOnly = isAdminOnly;
        }
    }
}
