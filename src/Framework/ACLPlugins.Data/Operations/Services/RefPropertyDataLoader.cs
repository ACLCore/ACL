using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data.Dialects;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Data.Operations.Services
{
    /// <summary>
    /// 设计决定 0003：每个跨表引用属性（<see cref="IRefProperty"/>）对应一段标量子查询，筛选、排序、关键字和查出后批量装载都用这一段。
    /// 软删除与组织隔离进子查询条件；目标表有组织隔离而会话求不出组织时直接拒绝（同 <see cref="OrgScope.For"/>）。
    /// </summary>
    internal static class RefPropertyDataLoader
    {
        /// <summary>列名 → 子查询 SQL。实体没有跨表引用属性时为空。</summary>
        public static IReadOnlyDictionary<string, string> Columns(ISqlSugarClient db, Type rootType, IServiceProvider sp)
        {
            var paths = ManagedPropertyRepository.Instance.GetProperties(rootType).OfType<IRefProperty>().ToList();
            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (paths.Count == 0) return columns;

            var scope = new Lazy<OrgScope>(() => OrgScope.For(sp.GetService(typeof(ICurrentUserService)) as ICurrentUserService));
            var builder = CreateBuilder(db, rootType);
            foreach (var path in paths)
                columns[((IManagedProperty)path).Name] = ScalarSql(db, builder, rootType, path, scope);
            return columns;
        }

        /// <summary>
        /// 排序每段只认“属性 [ASC|DESC]”，按给定列序输出；路径列换成子查询。
        /// 排序串来自前端，原文进 ORDER BY 就能塞子查询按结果顺序逐位读出别的表。
        /// </summary>
        public static string OrderBy(ISqlSugarClient db, Type rootType, string orderBy, IReadOnlyDictionary<string, string> columns)
        {
            var builder = CreateBuilder(db, rootType);
            var dialect = SqlDialectFactory.Of(db);
            var parts = orderBy.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) throw new InvalidRequestException($"无法识别的排序“{orderBy}”。");
            return string.Join(", ", parts.Select(part =>
            {
                var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var desc = tokens.Length == 2 && tokens[1].Equals("DESC", StringComparison.OrdinalIgnoreCase);
                var prop = tokens.Length <= 2 && (tokens.Length == 1 || desc || tokens[1].Equals("ASC", StringComparison.OrdinalIgnoreCase))
                    ? rootType.GetProperty(tokens[0], BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance)
                    : null;
                if (prop == null) throw new InvalidRequestException($"无法识别的排序“{part}”：应为“属性 ASC/DESC”。");
                var column = columns.TryGetValue(prop.Name, out var sql)
                    ? sql
                    : builder.GetTranslationColumnName(db.EntityMaintenance.GetDbColumnName(prop.Name, rootType));
                return $"{column} {dialect.OrderByDirection(desc)}";
            }));
        }

        /// <summary>查出本表行之后，一条 SQL（按路径前缀合并 LEFT JOIN）把跨表引用属性装上；关联不上的给默认值。</summary>
        public static async Task LoadAsync(ISqlSugarClient db, IReadOnlyList<ManagedEntity> rows, IServiceProvider sp,
            IReadOnlyDictionary<string, string>? columns = null)
        {
            if (rows.Count == 0) return;
            var rootType = rows[0].GetType();
            var paths = ManagedPropertyRepository.Instance.GetProperties(rootType).OfType<IRefProperty>().ToList();
            if (paths.Count == 0) return;

            var idProp = ManagedPropertyRepository.Instance.GetProperties(rootType)
                .OfType<IManagedProperty>().First(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase));
            var ids = rows.Select(r => r.GetPropertyValue(idProp)).Where(id => id != null).Distinct().ToList();
            if (ids.Count == 0) return;

            var scope = new Lazy<OrgScope>(() => OrgScope.For(sp.GetService(typeof(ICurrentUserService)) as ICurrentUserService));
            var builder = CreateBuilder(db, rootType);
            var dialect = SqlDialectFactory.Of(db);
            // 表列用映射后的物理名。GetTranslationColumnName 只给传入的字加引号，不改大小写；
            // 库里的列是 IdentifierCase 之后的名字，PostgreSQL 对带引号的标识符区分大小写。
            string Col(Type entity, string property) => SqlDialectFactory.Column(db, entity, property);
            string Alias(string name) => dialect.Quote(name);
            string Table(Type t) => builder.GetTranslationTableName(db.EntityMaintenance.GetTableName(t));

            var table = Table(rootType);
            var id = $"{table}.{Col(rootType, "Id")}";

            // 构建引用路径前缀树（Trie）：相同导航路径共享同一个 LEFT JOIN 别名，避免同表多列重复标量子查询
            var joinClause = new StringBuilder();
            var aliasByPath = new Dictionary<string, string>(StringComparer.Ordinal);
            var joinCounter = 0;

            string EnsureJoinPath(IReadOnlyList<IRefEntityProperty> navChain)
            {
                string parentAlias = table;
                string currentKey = "";
                for (int i = 0; i < navChain.Count; i++)
                {
                    var nav = navChain[i];
                    var fk = nav.RefIdProperty;
                    currentKey = i == 0 ? fk.Name : $"{currentKey}.{fk.Name}";
                    if (!aliasByPath.TryGetValue(currentKey, out var alias))
                    {
                        alias = $"j{joinCounter++}";
                        aliasByPath[currentKey] = alias;
                        joinClause.Append($" LEFT JOIN {Table(nav.RefEntityType)} {alias} ON {alias}.{Col(nav.RefEntityType, "Id")} = {parentAlias}.{Col(fk.OwnerType, fk.Name)}");
                        joinClause.Append(Conditions(db, dialect, alias, nav.RefEntityType, scope));
                    }
                    parentAlias = alias;
                }
                return parentAlias;
            }

            var selectCols = new List<string>(paths.Count);
            foreach (var path in paths)
            {
                var leafOwnerAlias = EnsureJoinPath(path.Path);
                var propName = ((IManagedProperty)path).Name;
                // 别名保持属性名：读回时按 property.Name / "__rid" 取列，不按物理列名。
                selectCols.Add($"{leafOwnerAlias}.{Col(path.Leaf.OwnerType, path.Leaf.Name)} AS {Alias(propName)}");
            }
            var select = string.Join(", ", selectCols);

            var byId = new Dictionary<string, ManagedEntity>(StringComparer.Ordinal);
            foreach (var r in rows) byId[Literal(r.GetPropertyValue(idProp)!)] = r;
            foreach (var batch in SqlInList.Split(db, ids, "rid"))
            {
                // 显式转数组：Ado 有接收 object 的重载，只读列表会被当成匿名参数对象
                var data = await db.Ado.GetDataTableAsync(
                    $"SELECT {id} AS {Alias("__rid")}, {select} FROM {table}{joinClause} WHERE {id} IN ({batch.Placeholders})",
                    batch.Parameters.ToArray());
                foreach (System.Data.DataRow row in data.Rows)
                {
                    if (!byId.TryGetValue(Literal(row["__rid"]), out var entity)) continue;
                    foreach (var path in paths)
                    {
                        var property = (IManagedProperty)path;
                        var raw = row[property.Name];
                        entity.LoadPropertyValue(path, raw is DBNull ? property.DefaultValue : ConvertTo(raw, property.PropertyType));
                    }
                }
            }
            foreach (var entity in rows)
                foreach (var path in paths)
                    if (!entity.HasLoadedProperty(path))
                        entity.LoadPropertyValue(path, ((IManagedProperty)path).DefaultValue);
        }

        private static string ScalarSql(ISqlSugarClient db, ISqlBuilder builder, Type rootType, IRefProperty path, Lazy<OrgScope> scope)
        {
            string Col(Type entity, string property) => SqlDialectFactory.Column(db, entity, property);
            string Table(Type t) => builder.GetTranslationTableName(db.EntityMaintenance.GetTableName(t));

            var dialect = SqlDialectFactory.Of(db);
            var first = path.Path[0];
            var firstFk = first.RefIdProperty;
            var sb = new StringBuilder($"(SELECT j{path.Path.Count - 1}.{Col(path.Leaf.OwnerType, path.Leaf.Name)} FROM {Table(first.RefEntityType)} j0");
            for (var i = 1; i < path.Path.Count; i++)
            {
                var nav = path.Path[i];
                var fk = nav.RefIdProperty;
                sb.Append($" LEFT JOIN {Table(nav.RefEntityType)} j{i} ON j{i}.{Col(nav.RefEntityType, "Id")} = j{i - 1}.{Col(fk.OwnerType, fk.Name)}");
                sb.Append(Conditions(db, dialect, "j" + i, nav.RefEntityType, scope));
            }
            sb.Append($" WHERE j0.{Col(first.RefEntityType, "Id")} = {Table(rootType)}.{Col(firstFk.OwnerType, firstFk.Name)}");
            sb.Append(Conditions(db, dialect, "j0", first.RefEntityType, scope));
            return sb.Append(')').ToString();
        }

        private static string Conditions(ISqlSugarClient db, ISqlDialect dialect, string alias, Type targetType, Lazy<OrgScope> scope)
        {
            string Col(string name) => $"{alias}.{SqlDialectFactory.Column(db, targetType, name)}";
            var parts = new List<string>();
            if (EntityDeleteBehavior.UsesSoftDelete(targetType))
                parts.Add($"{Col("IsDeleted")} = {dialect.Boolean(false)}");

            var hasOrg = typeof(IHasOrg).IsAssignableFrom(targetType);
            var sharedOrg = !hasOrg && typeof(IHasSharedOrg).IsAssignableFrom(targetType);
            if ((hasOrg || sharedOrg) && !scope.Value.IsSystem)
            {
                var org = Literal(scope.Value.Org);
                var ent = Literal(scope.Value.OwnEnterprise);
                var global = Literal(IHasOrg.Global);
                if (hasOrg)
                {
                    parts.Add($"{Col("OrgId")} = {org}");
                    parts.Add($"{Col("EnterpriseId")} = {ent}");
                }
                else
                {
                    parts.Add($"({Col("OrgId")} = {org} OR {Col("OrgId")} = {global})");
                    parts.Add(scope.Value.OwnEnterprise == IHasOrg.Global
                        ? $"{Col("EnterpriseId")} = {global}"
                        : $"({Col("EnterpriseId")} = {ent} OR {Col("EnterpriseId")} = {global})");
                }
            }
            return parts.Count == 0 ? "" : " AND " + string.Join(" AND ", parts);
        }

        private static ISqlBuilder CreateBuilder(ISqlSugarClient db, Type _)
            => db.Queryable<object>().QueryBuilder.Builder;

        /// <summary>只用于主键和会话里的组织编码，不接用户输入。</summary>
        private static string Literal(object value) => value switch
        {
            string s => "'" + s.Replace("'", "''") + "'",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "0"
        };

        private static object? ConvertTo(object raw, Type target)
        {
            var t = Nullable.GetUnderlyingType(target) ?? target;
            if (t.IsInstanceOfType(raw)) return raw;
            if (t.IsEnum)
                return raw is string name
                    ? Enum.Parse(t, name, ignoreCase: true)
                    : Enum.ToObject(t, raw);
            if (t == typeof(Guid))
                return Guid.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!);
            if (t == typeof(string)) return Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
            return Convert.ChangeType(raw, t, CultureInfo.InvariantCulture);
        }
    }
}
