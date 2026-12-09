# 内容模型存储设计

状态：已实现。旧库直接删掉重建，不做数据迁移。

一个模型是一张虚拟表。建「接收质量限」或「音柱设备」只是写下有哪些列；行都在同一套固定表里。别人要一块能录入、能查询、能翻页的数据时，建一个模型即可。每个保存过的模型，系统按定义同步一张索引表（见下文 `SYS_CONTENT_IX_{模型 Id}`，设计决定 0006），业务代码不碰它。

带业务规则的正式实体继续走自己的物理表和 `PageView`。站点设置继续留在 `SYS_CONTENT_DOCUMENT`。

## 固定表

下面这些表随系统建好，不随模型增减。唯一按模型建的是索引表。

### SYS_CONTENT_TYPE

一张虚拟表的定义。

| 列 | 说明 |
| --- | --- |
| `Code` | 模型名，如 `Speaker`、`Aql`。唯一。规则沿用 `ToSafeName` |
| `Name` | 显示名 |
| `GroupCode` | 所在分组，指向 `SYS_CONTENT_GROUP.Code`。空表示未分组 |
| `Description` | 说明 |
| `Creatable` | 允许手工新建 |
| `Listable` | 出现在模型数据 |
| `IsSystemDefined` | 代码声明的模型，界面不能删 |
| `SettingsJson` | 没有单独成列的设置。不重复 `Creatable`、`Listable`、`Description`、`IsSystemDefined`，也不存分组 |

分组只写 `GroupCode`。读模型时按分组的上级还原 `Category` 和 `Group`，这两项不进 `SettingsJson`。字典和普通模型靠分组分开，类型上不另存角色标记。

### SYS_CONTENT_CATALOG

一行。`ETag` 是整份定义快照的并发戳。保存定义时模型、字段、组件整份重写，靠这一行发现别人已经保存过。

### SYS_CONTENT_FIELD

虚拟表的一列。

| 列 | 说明 |
| --- | --- |
| `TypeCode` | 所属模型。空表示这列挂在可复用组件上。和 `PartCode`、`Code` 一起唯一 |
| `PartCode` | 所属组件。空表示模型自己的列 |
| `Code` | 列名，如 `Site`、`Value`。不能和固定列重名 |
| `Name` | 显示名，如车间、参数值 |
| `FieldType` | `TextField`、`NumericField`、`BooleanField`、`DateTimeField`、`EnumField`、`ContentPickerField`、`DictPickerField`、`EntityPickerField` |
| `Required` | 必填 |
| `Position` | 列顺序 |
| `Filterable` | 这一列要能按值筛选、排序。单值字段写入模型索引表的一列，选择器写入 `SYS_CONTENT_VALUE`。一个模型最多 48 个可筛选的单值字段 |
| `MaxLength`、`Scale`、`Minimum`、`Maximum` | 文本长度、小数位、数值范围 |
| `SettingsJson` | 枚举选项、选择器、提示、默认值。不重复显示名、必填、顺序、可筛选、系统定义 |
| `IsSystemDefined` | 代码声明的列，界面不能删 |

不自动造同名组件。虚拟表的列直接挂在模型上。

### SYS_CONTENT_ITEM

所有虚拟表的行，靠 `ContentType` 区分属于哪一张。

| 列 | 说明 |
| --- | --- |
| `ContentType` | 模型 `Code` |
| `Code` | 编码 |
| `Name` | 名称 |
| `OrgId`、`EnterpriseId` | `"*"` 表示全局、全部企业（`SharedOrgEntity`） |
| `DataJson` | 这一行各动态列的值，扁平 JSON |
| `ETag` 与审计列 | 与其他表相同 |

唯一索引：`(ContentType, Code, OrgId, EnterpriseId)`。列表不靠内容表上的次级索引：页和总数只查模型索引表，内容行按主键取。物理删除，软删行会占住编码。

`DataJson` 顶层键就是列名，单值直接存，选择器存数组：

```json
{"Site":"车间01","Ip":"10.0.0.8","Online":true,"Port":8080}
```

```json
{"Sort":1,"Description":"A标","Value":0.1,"Ext1":null,"Ext2":null}
```

固定列不重复进 `DataJson`。编码在 `Code`，名称在 `Name`。

### SYS_CONTENT_IX_{模型 Id}

列表的页和总数只查这张表。一个内容项一行，模型的每个内容行都有一行。内容行的编码、名称、组织各一列；模型自己的单值可筛选字段各一列。

| 列 | 说明 |
| --- | --- |
| `ItemId` | `SYS_CONTENT_ITEM.Id`，主键 |
| `Code` / `Name` | 同内容表；`(Code, ItemId)`、`(Name, Code, ItemId)` 索引 |
| `OrgId` / `EnterpriseId` | 同内容表；会话组织过滤落在这里，不另建索引 |
| `T{字段 Id}` | 文本、枚举：小写，截断到 1200 个 UTF-8 字节，按字节序比较 |
| `N{字段 Id}` | 数值，`decimal(28,8)` |
| `B{字段 Id}` | 布尔 |
| `D{字段 Id}` | UTC 时间，毫秒精度 |

每个字段列一个 `(列, ItemId)` 索引。字段缺失或为空串都是 `NULL`。表名、列名用 `Id`，改名不动结构。保存定义后、启动时同步：缺表建表，缺列补列，多余的删掉，新建的表、补上的列按 `DataJson` 回填。一个模型最多 48 个可筛选单值字段：MySQL 一行定义长度上限 65535 字节，InnoDB 一张表最多 64 个二级索引。

### SYS_CONTENT_VALUE

只给勾了「可筛选」的选择器（内容、字典、实体、分类）用：一个内容项可以有多个值，一个值一行。

| 列 | 说明 |
| --- | --- |
| `ItemId` | `SYS_CONTENT_ITEM.Id` |
| `ContentType` | 冗余 |
| `FieldId` | `SYS_CONTENT_FIELD.Id` |
| `Ordinal` | 第几个值 |
| `TextValue` | 编码或 Id，小写，截断到 1200 个 UTF-8 字节 |

唯一约束 `(ItemId, FieldId, Ordinal)`，筛选索引 `(FieldId, TextValue, ItemId, Ordinal)`。删一行内容时，它在这张表里的值一起删。

## 查询

`DataJson` 不参与筛选，也不参与排序。YesSQL 同样不扫文档里的 JSON：文档表只存整篇内容，查询打在 Map Index 上。保存时把要查的属性投影成索引行，SQL 只碰索引列，`OFFSET/FETCH` 之后才按 Id 取出这一页文档。

文档库按多列查询时，需要为该内容类型建立一张单行映射索引表（一个内容项一行）。这里的模型索引表就是这张表，由定义生成。

页和总数只查模型索引表，交出一页 `ItemId`，再按主键取内容行（YesSQL 同一套路）。条件和排序都写在索引表的列上。例如参数值等于 0.1、按参数值排序：

```sql
SELECT ItemId FROM SYS_CONTENT_IX_{模型 Id}
WHERE N{参数值字段 Id} IN (@v0)
  AND N{参数值字段 Id} IS NOT NULL
  AND (OrgId = @org OR OrgId = '*') AND (EnterpriseId = @ent OR EnterpriseId = '*')
ORDER BY N{参数值字段 Id}, ItemId
OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
```

组织条件、编码、名称查找写进同一个 `WHERE`。多个可筛选列是多个条件（与），同一列多个值是 `IN`（或）。选择器字段是 `ItemId IN (SELECT ItemId FROM SYS_CONTENT_VALUE WHERE FieldId = @f AND TextValue IN (...))`。SQL 里不写提示。

排序只用 `Code`、`Name`，或字段列；同值按 `ItemId`，没有值的行排在最后、彼此按 `Code`。没进索引表的列不能拿来排序，退回 `Code`。默认 `take` 为 25，最大 200。总数是取完这一页后单独的一条 `COUNT`，最多数到 10000 再多一条就停；超过时返回 10000 并标 `totalCapped`，界面显示「10000+」（设计决定 0006）。

这一页只有 25 份很小的 JSON，用来填表格上的动态列。不跑逐行的 `LoadAsync`。

`GET /api/content/items?contentType={contentType}` 返回和实体列表同一个类型 `PagedResult`：

```json
{"total": 10000, "totalCapped": true, "pageIndex": 1, "pageSize": 25, "items": []}
```

查询参数：`skip`、`take`、`code`、`sort`、`desc`、`filterField`、`filterValue`、`filters`。`sort` 只允许 `Code`、`Name` 和该模型已定义的列。`items` 里每一项是固定列加上 `form`（由 `DataJson` 按列定义摊平）。雪花 `Id` 用字符串。

写入仍是一行：`INSERT` 或按 `ETag` 更新 `SYS_CONTENT_ITEM`。同一事务里按 `ItemId` 更新索引表这一行（没有才插入），选择器按差异写 `SYS_CONTENT_VALUE`。必填、长度、数值范围在写入前校验。

`IContentManager` 的 `GetAsync(contentType, code, ...)`、`CreateAsync`、`UpdateAsync`、`RemoveAsync` 保留，都作用在这张共享行表上。`ListAsync` 保留返回列表；新增 `ListPageAsync(contentType, ContentListQuery, ct)` 支持分页与字段过滤。

其他模块要「建一张简单表」时，只写定义，不建物理表：

```csharp
await manager.AlterTypeDefinitionAsync("Aql", type => type
    .DisplayedAs("接收质量限")
    .WithGroup("品质控制组")
    .Creatable()
    .Listable());

await manager.AlterPartDefinitionAsync("Aql", part => part
    .WithField("Value", field => field
        .OfType("NumericField")
        .WithDisplayName("参数值")
        .Filterable()));
```

之后对 `Aql` 的增删改查，就是 `ContentType = Aql` 的那些行。

## 界面

模型页是一页，左边选模型，右边用两个页签看它的列和它的行。系统参数不是另一套页面，它是这棵树上的一个分组。

左边：

- 顶部搜索框，占位「搜索编码或名称...」。按分组或模型的名称、编码过滤。分组下没有匹配项时分组不显示；正在新建的空分组始终留下。
- 树的底部固定两个入口：「+ 新建分组」和「+ 新建模型」。新建分组只填编码和名称，保存后左边立刻出现这一组，数量为 0，不必先建模型。新建模型时如果当前选中了分组，分组已经填好。
- 分组节点。标题是分组名，后面用浅色标出分组编码，右侧是里面的模型数量。选中分组后可以改名，也可以在这一组里新建模型。组内没有模型、也没有子分组时才能删除。`系统参数` 是内置分组，不能删除，不能改编码。在它上面可以「新建子分组」，子分组就是品质控制组这一层，同样只填编码和名称。
- 还没归到任何分组的模型收在「未分组」。未分组不是建出来的，不能改名，也不能删。
- 模型节点。主文字是显示名（IOT 音柱设备、显示1），次文字是 `Code`（Type、类型1）。右侧徽章「列表」表示 `Listable`。选中一行出现编辑和删除。删除前若该模型还有行，先要求删掉模型数据。

分组单独存，不从模型上的分组名临时折出来。否则空分组一刷新就没了。

### SYS_CONTENT_GROUP

| 列 | 说明 |
| --- | --- |
| `Code` | 分组编码，唯一 |
| `Name` | 分组名称 |
| `ParentCode` | 上级分组。顶层为空。品质控制组的上级是 `系统参数` |
| `Sort` | 同级顺序 |

模型用 `GroupCode` 指向它所在的那一组。顶层分组和系统参数下的子分组都是这个外键，不再另用 `Category` 加 `Group` 两套字段。`系统参数` 这一行由系统保证存在。

右边，选中模型后：

- 页签「字段定义」，括号里是字段数量。
- 页签「模型数据」。

字段定义是一张表，列如下：

| 列 | 内容 |
| --- | --- |
| 序号 | 行号 |
| 字段编码 | `Ip`、`Wifi` |
| 显示名称 | IP地址、Wifi列 |
| 字段类型 | 中文名：文本、数值、布尔开关、日期时间、枚举、内容引用、字典引用、实体引用 |
| 必填 | 是或空 |
| 默认值 | 如 `127.0.0.1`、`5B` |
| 所属组件 | 模型自己的列显示「基础模型」。挂了别的组件时显示该组件的显示名 |
| 说明 | 字段说明 |

「基础模型」只是界面上的名字，库里 `PartCode` 仍是空字符串，不另建组件行。加字段默认进基础模型。

模型数据页签就是这张虚拟表的网格：固定列编码、名称，加上字段定义里的列，表头用显示名称。刷新、新建、删除、按编码查找、分页和可筛选列的过滤都在这个页签里。点系统参数分组下的「供应商类型」，切到模型数据，看到的就是它的行。

业务页只嵌模型数据这块网格，不带左边的树和字段定义页签。系统参数在模型管理的「系统参数」分组内维护，不再单设参数菜单和页面。全局配置统一在「基础设置」页面维护，已加载模块登记的登录安全、AD 域登录等设置节自动显示在该页面。

## 实现顺序

1. 定义改为 `SYS_CONTENT_TYPE`、`SYS_CONTENT_FIELD` 两张行表。删掉「全部定义一格 JSON」。不加同名组件。`DataJson` 改为扁平列值。
2. 列表改为按 `ContentType` 分页，只读这一页的 `DataJson`。一百万行的试验断言响应里只有 25 行。基准在 `src/Tests/ACLPlugins.Content.Benchmarks`，用 `--engine Sqlite|SqlServer|PostgreSQL|MySql` 指定库。
3. `Filterable` 单值字段写入模型索引表，选择器写入 `SYS_CONTENT_VALUE`（设计决定 0006）。
4. 模型页改成左边分组树、右边「字段定义 / 模型数据」两个页签。树底部有「新建分组」和「新建模型」，空分组能留下来。字段表的列与上一节一致，所属组件对模型自己的字段显示「基础模型」。模型数据页签接分页、编码查找和列过滤。

## 明确不做

- 不按模型建存数据的物理表（没有 `CT_Speaker`）。内容只在 `SYS_CONTENT_ITEM`；索引表可以随时按 `DataJson` 重建。
- 不把每一行再拆成一篇独立文档，也不做草稿、发布、回滚。虚拟表改的是当前行。
- 不迁移旧的定义 JSON。删掉 `src/ACLPlugins.Host/App_Data/acl.db` 后重建。
- 不把站点设置并进内容行。
- 列表接口不再一次返回一个模型的全部行。
