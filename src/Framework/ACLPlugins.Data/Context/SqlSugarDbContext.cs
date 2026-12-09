using ACLPlugins.Data.Dialects;
using SqlSugar;

namespace ACLPlugins.Data;

/// <summary>
/// 数据库上下文。没有的表用 CodeFirst 建并建索引。已有表补缺的列，不改列的类型，不补普通索引。
/// <c>[NotDuplicate]</c> 声明的唯一索引（单列，或同组多列的一条联合唯一索引）无论表是否新建都补上；同名物理索引已在则不动。
/// 表名、列名、索引名的大小写按配置 Database:IdentifierCase（Upper、U 或 Lower、L，没写时用大写）。
/// 初始化失败直接交给调用方处理。
/// </summary>
public class SqlSugarDbContext(ISqlSugarClient db) : IDbContext
{
    public object NativeContext => db;

    public void InitTables(params Type[] entityTypes)
    {
        if (entityTypes == null || entityTypes.Length == 0) return;
        foreach (var type in entityTypes.Distinct())
        {
            EntityRegistry.RegisterType(type);
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            var table = db.EntityMaintenance.GetEntityInfo(type).DbTableName;
            if (SchemaBuilder.HasTable(db, table))
                SchemaBuilder.TryAddMissingColumns(db, type);
            else
                db.CodeFirst.InitTables(type);
            SchemaBuilder.EnsureDeclaredUniqueIndexes(db, type);
        }
    }
}
