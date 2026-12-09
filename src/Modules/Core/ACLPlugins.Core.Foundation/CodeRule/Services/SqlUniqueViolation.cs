using System;
using System.Reflection;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    /// <summary>
    /// 按驱动错误码识别唯一约束冲突。
    /// 用类型名精确相等 + Number/SqlState，不用 Message，也不用 Contains("SqlException")。
    /// </summary>
    public static class SqlUniqueViolation
    {
        public static bool Matches(Exception? ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                switch (e.GetType().Name)
                {
                    case "SqlException" when GetInt(e, "Number") is 2627 or 2601:
                        return true;
                    case "PostgresException" when GetString(e, "SqlState") == "23505":
                        return true;
                    case "MySqlException" when GetInt(e, "Number") == 1062:
                        return true;
                    // ODP.NET / Oracle.ManagedDataAccess：ORA-00001 unique constraint violated
                    case "OracleException" when GetInt(e, "Number") == 1:
                        return true;
                    case "SqliteException":
                        if (IsSqliteUnique(e))
                            return true;
                        break;
                }
            }

            return false;
        }

        /// <summary>
        /// 19 = SQLITE_CONSTRAINT（含 NOT NULL/CHECK/FK）。只在没有扩展码时才退回 19。
        /// 2067 = UNIQUE，1555 = PRIMARY KEY。
        /// </summary>
        private static bool IsSqliteUnique(Exception e)
        {
            var ext = GetInt(e, "SqliteExtendedErrorCode");
            if (ext is 2067 or 1555)
                return true;
            if (ext is > 0)
                return false;

            var code = GetInt(e, "SqliteErrorCode") ?? GetInt(e, "ErrorCode");
            return code == 19;
        }

        private static int? GetInt(object target, string property)
        {
            var value = target.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target);
            return value is null ? null : Convert.ToInt32(value);
        }

        private static string? GetString(object target, string property)
            => target.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target) as string;
    }
}
