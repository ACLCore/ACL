using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Data.Services;
using Xunit;

namespace ACLPlugins.Content.Tests;

/// <summary>MySQL InnoDB 索引键上限 3072 字节：值索引 (ContentType, OrgId, EnterpriseId, FieldId, TextValue, ItemId) 要放得下。</summary>
public class MySqlIndexKeyTests
{
    [Fact]
    public void Text_Value_Index_Key_Fits_In_3072_Bytes_On_MySql()
    {
        Assert.Equal("varbinary(1200)", SqlSugarEntityMapping.IndexTextType(SqlSugar.DbType.MySql));
        const int utf8mb4 = 4;
        var key = 100 * utf8mb4                     // ContentType varchar(100)
                  + IHasOrg.MaxLength * utf8mb4 * 2 // OrgId, EnterpriseId
                  + 8                               // FieldId bigint
                  + ContentValueRecord.TextMaxBytes // TextValue varbinary(1200)
                  + 8;                              // ItemId bigint
        Assert.True(key < 3072, $"key = {key} bytes");
    }
}
