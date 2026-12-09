using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Services;
using ACLPlugins.Data.Validation;
using ACLPlugins.Security;
using SqlSugar;
using System;
using System.Linq;
using System.Reflection;

namespace ACLPlugins.Data
{
    /// <summary>
    /// SqlSugar 实体到表、属性到列的映射规则。生产连接配置和测试建库共用这一份，
    /// 避免测试里各写一套简化规则、和生产行为不一致。
    /// </summary>
    public static class SqlSugarEntityMapping
    {
        /// <summary>属性到列的映射（主键、导航、忽略、可空、长度、唯一索引、物理列名）。</summary>
        public static void ConfigureColumn(PropertyInfo property, EntityColumnInfo column, SqlSugar.DbType dbType)
        {
            // Attribute.GetCustomAttributes 顺着 override 链取基类属性上的特性（PropertyInfo.GetCustomAttributes 忽略 inherit）：
            // 子类 override OrgId 时仍拿到基类的 [MaxLength(32)]，否则 SQL Server 上成了 nvarchar(max)，不能当索引键。
            var attributes = Attribute.GetCustomAttributes(property, true);

            // 识别自定义 [EntityKey] 特性、标准 [Key] 特性及约定俗成的 "Id" 属性
            var entityKeyAttr = attributes.OfType<EntityKeyAttribute>().FirstOrDefault();
            var keyAttr = attributes.OfType<System.ComponentModel.DataAnnotations.KeyAttribute>().FirstOrDefault();
            var dbGenAttr = attributes.OfType<System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedAttribute>().FirstOrDefault();

            if (entityKeyAttr != null || keyAttr != null || property.Name.Equals("Id", StringComparison.OrdinalIgnoreCase))
            {
                column.IsPrimarykey = true;
                column.IsNullable = false;

                bool isIdentity = entityKeyAttr != null
                    ? entityKeyAttr.IsIdentity
                    : (dbGenAttr != null
                        ? dbGenAttr.DatabaseGeneratedOption == System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.Identity
                        : (property.PropertyType == typeof(int))); // long 主键改为客户端 Snowflake 生成，不再默认自增

                if (isIdentity)
                {
                    column.IsIdentity = true;
                    column.DefaultValue = null; // 清空默认值子句，彻底规避 PostgreSQL (SERIAL) 多重 DEFAULT 语法错误
                }
            }


            // 自动拦截 ManagedEntity 框架中的 1:N 关联导航列表 (如 PageViews, Buttons) 充填 SqlSugar.Navigate
            if (property.PropertyType.IsGenericType &&
                typeof(System.Collections.IEnumerable).IsAssignableFrom(property.PropertyType) &&
                property.PropertyType != typeof(string) &&
                property.PropertyType != typeof(byte[]))
            {
                var childType = property.PropertyType.GetGenericArguments().FirstOrDefault();
                if (childType != null && typeof(ACLPlugins.Core.Framework.ManagedEntity).IsAssignableFrom(childType))
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(childType.TypeHandle);
                    var childProps = ACLPlugins.Core.Framework.ManagedPropertyRepository.Instance.GetProperties(childType);
                    var parentRefProp = childProps.OfType<ACLPlugins.Core.Framework.IRefIdProperty>().FirstOrDefault(p => p.ReferenceType == ACLPlugins.Core.Framework.ReferenceType.Parent);
                    // 非聚合列表（如 SysModule.PageViews）由自己的接口维护，不建 OneToMany，避免随父实体级联。
                    if (parentRefProp != null && IsAggregateList(property))
                    {
                        column.Navigat = new SqlSugar.Navigate(SqlSugar.NavigateType.OneToMany, parentRefProp.Name);
                    }
                }
                column.IsIgnore = true; // 导航集合属性不作为普通数据库列
                return;
            }

            // 自动忽略 ManagedEntity 框架中的单体实体导航属性 (N:1 / 1:1，如 Order, Supplier) 与非库属性
            if (typeof(ACLPlugins.Core.Framework.ManagedEntity).IsAssignableFrom(property.PropertyType) ||
                typeof(ACLPlugins.Core.Framework.INonDatabaseProperty).IsAssignableFrom(property.PropertyType))
            {
                column.IsIgnore = true; // 导航实体与虚拟属性不作为普通数据库列，免写 [NotMapped]
                return;
            }

            // 自动忽略：只读计算属性(无setter)、静态属性、[NotMapped] 特性属性
            if (!property.CanWrite ||
                property.GetSetMethod(true) == null ||
                property.GetGetMethod(true)?.IsStatic == true ||
                attributes.Any(it => it is System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute))
            {
                column.IsIgnore = true;
                return;
            }

            if (column.IsPrimarykey)
            {
                column.IsNullable = false;
            }
            // Attribute.IsDefined(inherit: true) 会顺着 override 找到基类属性上的 [Required]
            // （PropertyInfo.GetCustomAttributes 忽略 inherit）：子类 override OrgId 时组织列仍 NOT NULL。
            else if (Attribute.IsDefined(property, typeof(System.ComponentModel.DataAnnotations.RequiredAttribute), true))
            {
                column.IsNullable = false;
            }
            else
            {
                column.IsNullable = true;
            }

            // 自动将 [Display(Name="xxx")] 映射为数据库字段描述
            var displayAttr = attributes.FirstOrDefault(it => it is System.ComponentModel.DataAnnotations.DisplayAttribute) as System.ComponentModel.DataAnnotations.DisplayAttribute;
            if (displayAttr != null)
            {
                column.ColumnDescription = displayAttr.Name;
            }

            // 识别 [Column(TypeName="xxx")]
            var columnAttr = attributes.OfType<System.ComponentModel.DataAnnotations.Schema.ColumnAttribute>().FirstOrDefault();
            if (columnAttr != null && !string.IsNullOrWhiteSpace(columnAttr.TypeName))
            {
                column.DataType = DialectType(columnAttr.TypeName.ToLower(), dbType);
            }

            // 识别 [StringLength] 和 [MaxLength]
            var stringLengthAttr = attributes.OfType<System.ComponentModel.DataAnnotations.StringLengthAttribute>().FirstOrDefault();
            if (stringLengthAttr != null)
            {
                column.Length = stringLengthAttr.MaximumLength;
            }
            else
            {
                var maxLengthAttr = attributes.OfType<System.ComponentModel.DataAnnotations.MaxLengthAttribute>().FirstOrDefault();
                if (maxLengthAttr != null)
                {
                    column.Length = maxLengthAttr.Length;
                }
            }

            // [NotDuplicate] 的唯一索引由 SchemaBuilder.EnsureIndex 按物理名创建，见 DeclaredUniqueIndexes。

            var dialect = Dialects.SqlDialectFactory.For(dbType);
            if (string.IsNullOrEmpty(column.DataType))
            {
                column.DataType = dialect.DefaultColumnType(property.PropertyType);
            }

            if (IsIndexText(property))
            {
                // 值索引的文本：已在 C# 里转小写、按 UTF-8 截到 1200 字节，库里按字节（二进制）比较。
                // SQL Server 用 UTF-8 排序规则的 varchar，1200 字节放得进 1700 字节的非聚集索引键。
                column.DataType = IndexTextType(dbType);
                column.Length = 0;
                if (dbType is SqlSugar.DbType.MySql or SqlSugar.DbType.MySqlConnector)
                    column.SqlParameterDbType = typeof(MySqlUtf8BytesConverter);
            }

            if (IsIndexAt(property))
            {
                // 日期索引列：毫秒精度，等值筛选在五个库上一致（SQL Server 的 datetime 按 1/300 秒取整、
                // MySQL datetime / Oracle DATE 丢毫秒，都会让同一时刻对不上）
                column.DataType = IndexAtType(dbType);
                column.Length = 0;
                // SQLite 没有日期类型，按文本存：写入一律 'yyyy-MM-dd HH:mm:ss.fff'（定长，字典序 = 时间序），
                // 否则参数写入（去尾零）和批量内联写入（带 .fff）格式不同，等值和排序都会错
                if (dbType == SqlSugar.DbType.Sqlite)
                    column.SqlParameterDbType = typeof(SqliteAtConverter);
            }

            // 表列折成物理名。派生表的列名是 Select 写出的属性名；选择框 DTO 再折一次，外层排序就对不上这个别名。
            var owner = property.ReflectedType ?? property.DeclaringType;
            column.DbColumnName = IsPersistedType(owner)
                ? dialect.PhysicalName(column.DbColumnName ?? property.Name)
                : property.Name;
        }

        /// <summary>这个类型对应一张表。选择框 DTO 没有表，列名保持属性名。</summary>
        private static bool IsPersistedType(Type? type)
        {
            if (type == null) return false;
            if (typeof(ManagedEntity).IsAssignableFrom(type)) return true;
            return Attribute.IsDefined(type, typeof(System.ComponentModel.DataAnnotations.Schema.TableAttribute), true)
                || Attribute.IsDefined(type, typeof(SugarTable), true);
        }

        /// <summary>
        /// [Column(TypeName = "text")] 是 SQLite/PostgreSQL 的写法：SQL Server 的 text 不存 Unicode 且已废弃，
        /// MySQL 的 text 只有 64KB，Oracle 没有 text。按库换成等价的大文本类型。
        /// </summary>
        public static string DialectType(string typeName, SqlSugar.DbType dbType)
        {
            if (typeName != "text") return typeName;
            return dbType switch
            {
                SqlSugar.DbType.SqlServer => "nvarchar(max)",
                SqlSugar.DbType.MySql or SqlSugar.DbType.MySqlConnector => "longtext",
                SqlSugar.DbType.Oracle => "nclob",
                _ => "text"
            };
        }

        /// <summary>实体到表名的映射（[Table] 优先，物理名按 Database:IdentifierCase）。</summary>
        public static void ConfigureTable(Type type, EntityInfo entity, SqlSugar.DbType dbType)
        {
            var attributes = type.GetCustomAttributes(true);
            var tableAttr = attributes.FirstOrDefault(it => it is System.ComponentModel.DataAnnotations.Schema.TableAttribute) as System.ComponentModel.DataAnnotations.Schema.TableAttribute;
            var dialect = Dialects.SqlDialectFactory.For(dbType);
            if (tableAttr != null)
                entity.DbTableName = dialect.PhysicalName(tableAttr.Name);
            else
                entity.DbTableName = dialect.PhysicalName(entity.DbTableName ?? type.Name);
        }

        /// <summary>索引名上限：取五个库里最严的（Oracle 12.1 及以前 30）。</summary>
        public const int MaxIndexName = 30;

        /// <summary>
        /// [NotDuplicate] 同组的列合成一个唯一索引，名字 UX_{表}_{组}；超长时截断并加整名的哈希后缀。
        /// 列名是物理列名。内容行的唯一键由 ContentSchema 建。
        /// </summary>
        public static IReadOnlyList<(string Name, string[] Columns)> DeclaredUniqueIndexes(Type type, EntityInfo entity)
        {
            if (type == typeof(ACL.SharedEntities.ContentItemRecord))
                return Array.Empty<(string, string[])>();
            var groups = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .SelectMany(p => NotDuplicateIndexMapper.GroupsFor(p).Select(g => (Group: GroupSuffix(g), Property: p.Name)))
                .GroupBy(x => x.Group, StringComparer.Ordinal);
            var indexes = new List<(string Name, string[] Columns)>();
            foreach (var group in groups)
            {
                var columns = group
                    .Select(item => entity.Columns.First(c => c.PropertyName == item.Property && !c.IsIgnore).DbColumnName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                indexes.Add((UniqueIndexName(entity.DbTableName ?? type.Name, group.Key), columns));
            }
            return indexes;
        }

        // GroupsFor 返回 UX_{声明类}_{组}；索引名只取组，表名另拼
        private static string GroupSuffix(string group)
        {
            var parts = group.Split('_', 3);
            return parts.Length == 3 && parts[0] == "UX" ? parts[2] : group;
        }

        public static string UniqueIndexName(string table, string group)
        {
            var name = Dialects.SqlDialectFactory.ApplyIdentifierCase($"UX_{table}_{group}");
            if (name.Length <= MaxIndexName) return name;
            var hash = Dialects.SqlDialectFactory.ApplyIdentifierCase(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..8]);
            return name[..(MaxIndexName - 9)] + "_" + hash;
        }

        private static bool IsIndexText(PropertyInfo property)
            => (property.ReflectedType ?? property.DeclaringType) == typeof(ACL.SharedEntities.ContentValueRecord)
               && property.Name == nameof(ACL.SharedEntities.ContentValueRecord.TextValue);

        /// <summary>SYS_CONTENT_VALUE.TextValue 的列类型：1200 个 UTF-8 字节，按字节比较。</summary>
        public static string IndexTextType(SqlSugar.DbType dbType)
            => Dialects.SqlDialectFactory.For(dbType).ByteOrderedText(ACL.SharedEntities.ContentValueRecord.TextMaxBytes);

        /// <summary>SQLite 的 At 列读写：固定毫秒文本。</summary>
        public sealed class SqliteAtConverter : SqlSugar.ISugarDataConverter
        {
            public const string Format = Dialects.SqlDialectFactory.SqliteTimeFormat;

            public SqlSugar.SugarParameter ParameterConverter<T>(object columnValue, int columnIndex)
            {
                var name = "@AtConv" + columnIndex;
                return columnValue is DateTime at
                    ? new SqlSugar.SugarParameter(name, at.ToString(Format, System.Globalization.CultureInfo.InvariantCulture))
                    : new SqlSugar.SugarParameter(name, DBNull.Value);
            }

            public T QueryConverter<T>(System.Data.IDataRecord dataRecord, int dataRecordIndex)
            {
                if (dataRecord.IsDBNull(dataRecordIndex)) return default!;
                var raw = dataRecord.GetValue(dataRecordIndex);
                var at = raw is DateTime d ? d : DateTime.Parse(raw.ToString()!, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
                return (T)(object)DateTime.SpecifyKind(at, DateTimeKind.Utc);
            }
        }

        /// <summary>MySQL 的 TextValue（varbinary）读写：写 UTF-8 字节，读回字符串。</summary>
        public sealed class MySqlUtf8BytesConverter : SqlSugar.ISugarDataConverter
        {
            public SqlSugar.SugarParameter ParameterConverter<T>(object columnValue, int columnIndex)
            {
                var name = "@TextConv" + columnIndex;
                return columnValue is string text
                    ? new SqlSugar.SugarParameter(name, System.Text.Encoding.UTF8.GetBytes(text), System.Data.DbType.Binary)
                    : new SqlSugar.SugarParameter(name, DBNull.Value);
            }

            public T QueryConverter<T>(System.Data.IDataRecord dataRecord, int dataRecordIndex)
            {
                if (dataRecord.IsDBNull(dataRecordIndex)) return default!;
                var raw = dataRecord.GetValue(dataRecordIndex);
                var text = raw is byte[] bytes ? System.Text.Encoding.UTF8.GetString(bytes) : raw.ToString();
                return (T)(object)text!;
            }
        }

        private static bool IsIndexAt(PropertyInfo property)
            => (property.ReflectedType ?? property.DeclaringType) == typeof(ACL.SharedEntities.ContentValueRecord)
               && property.Name == nameof(ACL.SharedEntities.ContentValueRecord.At);

        /// <summary>SYS_CONTENT_VALUE.At 的列类型：UTC，毫秒精度。</summary>
        public static string IndexAtType(SqlSugar.DbType dbType) => Dialects.SqlDialectFactory.For(dbType).MillisecondTime;

        private static bool IsContentItem(PropertyInfo property)
        {
            var owner = property.ReflectedType ?? property.DeclaringType;
            return owner == typeof(ACL.SharedEntities.ContentItemRecord)
                || property.DeclaringType == typeof(ACL.SharedEntities.ContentItemRecord);
        }

        private static bool IsAggregateList(PropertyInfo property)
        {
            var owner = property.ReflectedType ?? property.DeclaringType;
            if (owner == null) return true;
            return ManagedPropertyRepository.Instance.FindListProperty(owner, property.Name)?.IsAggregate ?? true;
        }
    }
}
