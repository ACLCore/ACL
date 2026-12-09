using SqlSugar;

namespace ACLPlugins.Data
{
    public static class DbFactory
    {
        public static ISqlSugarClient? Db { get; set; }
    }
}
