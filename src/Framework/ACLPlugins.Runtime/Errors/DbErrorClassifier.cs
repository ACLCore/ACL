using System;
using System.Data.Common;
using System.Text.RegularExpressions;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Runtime.Errors
{
    internal static class DbErrorClassifier
    {
        internal enum Kind { Unique, Constraint, Other }

        internal sealed record Classification(Kind Kind, string ErrorCode, string Message, string? Constraint);

        private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(100);

        // 唯一约束
        private static readonly Regex[] UniqueName =
        {
            // MySQL: Duplicate entry '…' for key 'table.IX_X'
            new(@"Duplicate entry .* for key '(?<n>[^']+)'\s*$", RegexOptions.Singleline, Timeout),
            // SQL Server: … with unique index 'IX_X' / violation of UNIQUE KEY constraint 'UQ_X'
            new(@"with unique index '(?<n>[^']+)'", RegexOptions.None, Timeout),
            new(@"(?:UNIQUE KEY|PRIMARY KEY) constraint '(?<n>[^']+)'", RegexOptions.IgnoreCase, Timeout),
            // PostgreSQL: duplicate key value violates unique constraint "IX_X"
            new(@"violates unique constraint ""(?<n>[^""]+)""", RegexOptions.None, Timeout),
            // Oracle: ORA-00001: unique constraint (SCHEMA.IX_X) violated
            new(@"ORA-00001:\s*unique constraint \((?<n>[^)]+)\)", RegexOptions.IgnoreCase, Timeout),
            // SQLite: UNIQUE constraint failed: TABLE.COL, TABLE.COL2
            // 真实消息带引号和句点：SQLite Error 19: 'UNIQUE constraint failed: T.C'.
            new(@"UNIQUE constraint failed: (?<n>[\w.]+(?:,\s*[\w.]+)*)", RegexOptions.Singleline, Timeout),
        };

        private static readonly Regex UniqueAny = new(
            @"Duplicate entry|duplicate key|UNIQUE KEY constraint|PRIMARY KEY constraint|unique constraint|UNIQUE constraint failed|ORA-00001",
            RegexOptions.IgnoreCase, Timeout);

        // 其他约束（外键、检查、非空）
        private static readonly Regex[] ConstraintName =
        {
            // MySQL: … CONSTRAINT `FK_X` FOREIGN KEY … / Check constraint 'CK_X' is violated
            new(@"CONSTRAINT `(?<n>[^`]+)`", RegexOptions.None, Timeout),
            new(@"Check constraint '(?<n>[^']+)' is violated", RegexOptions.IgnoreCase, Timeout),
            // SQL Server: conflicted with the FOREIGN KEY/CHECK/REFERENCE constraint "FK_X"
            new(@"conflicted with the \w+(?: KEY)? constraint ""(?<n>[^""]+)""", RegexOptions.IgnoreCase, Timeout),
            // PostgreSQL: violates foreign key / check / not-null constraint "FK_X"
            new(@"violates [\w-]+(?: key)? constraint ""(?<n>[^""]+)""", RegexOptions.IgnoreCase, Timeout),
            // Oracle: ORA-02291/02292: integrity constraint (SCHEMA.FK_X) violated；ORA-02290: check constraint (…)
            new(@"ORA-0229[012]:\s*\w+ constraint \((?<n>[^)]+)\)", RegexOptions.IgnoreCase, Timeout),
            // SQLite: CHECK constraint failed: CK_X / NOT NULL constraint failed: TABLE.COL
            new(@"(?:CHECK|NOT NULL) constraint failed: (?<n>[\w.]+)", RegexOptions.IgnoreCase, Timeout),
        };

        private static readonly Regex ConstraintAny = new(
            @"FOREIGN KEY|foreign key constraint|CHECK constraint|check constraint|NOT NULL constraint|not-null constraint|REFERENCE constraint|ORA-0229[012]|ORA-01400|cannot be null|Cannot insert the value NULL",
            RegexOptions.IgnoreCase, Timeout);

        internal static Classification Classify(DbException db)
        {
            var message = db.Message ?? string.Empty;
            var kind = ClassifyByCode(db);
            if (kind == Kind.Unique || (kind == null && Matches(UniqueAny, message)))
                return new(Kind.Unique, KnownErrorCodes.DuplicateData, "数据重复", Extract(UniqueName, message));
            if (kind == Kind.Constraint || (kind == null && Matches(ConstraintAny, message)))
                return new(Kind.Constraint, KnownErrorCodes.ConstraintViolation, "违反约束", Extract(ConstraintName, message));
            return new(Kind.Other, KnownErrorCodes.InternalServerError, "数据库操作失败", null);
        }

        internal static string? TryGetErrorCode(DbException db)
        {
            if (!string.IsNullOrWhiteSpace(db.SqlState))
                return db.SqlState;
            var number = Property(db, "Number") ?? Property(db, "SqliteExtendedErrorCode") ?? Property(db, "SqliteErrorCode");
            if (number != null)
                return number.ToString();
            return Property(db, "ErrorCode")?.ToString();
        }

        private static Kind? ClassifyByCode(DbException db)
        {
            switch (db.SqlState)
            {
                case "23505":
                    return Kind.Unique;
                case "23502":
                case "23503":
                case "23514":
                    return Kind.Constraint;
            }

            switch (db.GetType().FullName)
            {
                case "Microsoft.Data.SqlClient.SqlException":
                case "System.Data.SqlClient.SqlException":
                    if (Property(db, "Number") is int sqlNum)
                    {
                        if (sqlNum is 2601 or 2627) return Kind.Unique;
                        if (sqlNum is 515 or 547) return Kind.Constraint;
                    }
                    break;
                case "MySqlConnector.MySqlException":
                case "MySql.Data.MySqlClient.MySqlException":
                    if (Property(db, "Number") is int myNum)
                    {
                        if (myNum == 1062) return Kind.Unique;
                        if (myNum is 1048 or 1216 or 1217 or 1451 or 1452 or 3819) return Kind.Constraint;
                    }
                    break;
                case "Oracle.ManagedDataAccess.Client.OracleException":
                    if (Property(db, "Number") is int oraNum)
                    {
                        if (oraNum == 1) return Kind.Unique;
                        if (oraNum is 1400 or 1407 or 2290 or 2291 or 2292) return Kind.Constraint;
                    }
                    break;
                case "Microsoft.Data.Sqlite.SqliteException":
                    if (Property(db, "SqliteExtendedErrorCode") is int extCode)
                    {
                        if (extCode is 1555 or 2067) return Kind.Unique;
                        if (extCode is 275 or 787 or 1299 or 1811) return Kind.Constraint;
                    }
                    break;
            }

            return null;
        }

        private static object? Property(object target, string name)
        {
            var type = target.GetType();
            while (type != null)
            {
                var p = type.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);
                if (p != null) return p.GetValue(target);
                type = type.BaseType;
            }
            return null;
        }

        private static bool Matches(Regex regex, string message)
        {
            try { return regex.IsMatch(message); }
            catch (RegexMatchTimeoutException) { return false; }
        }

        private static string? Extract(Regex[] patterns, string message)
        {
            foreach (var p in patterns)
            {
                try
                {
                    var m = p.Match(message);
                    if (m.Success) return Sanitize(m.Groups["n"].Value);
                }
                catch (RegexMatchTimeoutException) { }
            }
            return null;
        }

        /// <summary>约束名只允许标识符字符（防止模式意外截到值）；超长截断。</summary>
        private static string? Sanitize(string name)
        {
            var cleaned = Regex.Replace(name.Trim(), @"[^\w.,$#\s]", "", RegexOptions.None, Timeout).Trim();
            if (cleaned.Length == 0) return null;
            return cleaned.Length > 128 ? cleaned[..128] : cleaned;
        }
    }
}
