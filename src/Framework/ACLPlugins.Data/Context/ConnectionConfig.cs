namespace ACLPlugins.Data
{
    /// <summary>
    /// Represents a database connection configuration (similar to SqlSugar's ConnectionConfig).
    /// </summary>
    public class ConnectionConfig
    {
        /// <summary>
        /// The unique identifier for this configuration (e.g. "DefaultConnection").
        /// </summary>
        public string ConfigId { get; set; } = "DefaultConnection";

        /// <summary>
        /// The type of the database provider (e.g. "SqlServer", "PostgreSQL", "SQLite").
        /// </summary>
        public string DbType { get; set; } = "SqlServer";

        /// <summary>
        /// The actual connection string used to connect to the database.
        /// </summary>
        public string ConnectionString { get; set; } = "";
        
        /// <summary>
        /// Example additional configuration: whether to auto-close the connection.
        /// </summary>
        public bool IsAutoCloseConnection { get; set; } = true;
    }
}
