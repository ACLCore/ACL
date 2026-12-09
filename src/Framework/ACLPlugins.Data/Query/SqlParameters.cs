using SqlSugar;

namespace ACLPlugins.Core.Framework
{
    /// <summary>手写 SQL 的参数创建。各处用同一套类型标注，同一列的参数在各库按同一类型绑定。</summary>
    public static class SqlParameters
    {
        /// <summary>不超过这个长度的字符串参数统一声明为这个长度（SQL Server nvarchar(4000) 的上限）。</summary>
        public static readonly int StringSize = 4000;

        /// <summary>
        /// 只标注常用作键和筛选值的类型（long、int、string、Guid），其余交给驱动推断。
        /// 字符串固定声明长度：不设时 SqlClient 按实际长度推断，同一条 SQL 会因长度不同在 SQL Server 生成多份执行计划。
        /// </summary>
        public static SugarParameter Create(string name, object? value)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            if (value is Enum e)
            {
                value = Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType()), System.Globalization.CultureInfo.InvariantCulture);
            }
            var p = new SugarParameter(name, value ?? DBNull.Value);
            switch (value)
            {
                case long:
                    p.DbType = System.Data.DbType.Int64;
                    break;
                case int:
                    p.DbType = System.Data.DbType.Int32;
                    break;
                case short:
                    p.DbType = System.Data.DbType.Int16;
                    break;
                case byte:
                    p.DbType = System.Data.DbType.Byte;
                    break;
                case bool:
                    p.DbType = System.Data.DbType.Boolean;
                    break;
                case string s:
                    p.DbType = System.Data.DbType.String;
                    if (s.Length <= StringSize) p.Size = StringSize;
                    break;
                case Guid:
                    p.DbType = System.Data.DbType.Guid;
                    break;
            }
            return p;
        }
    }
}
