---
title: 平台内置能力
description: 发号、页面配置、附件、动态模型与分类树。
outline: [2, 3]
---

# 平台内置能力

发号、页面开关、附件、动态模型和分类树都在 `ACLPlugins.Core.Foundation`。在 `PageView<T>` 里声明一次就能接入。

## 1. 页面业务配置与编码规则自动发号

### 在 `PageView` 中声明 `UsePageConfig`

在 `PageView<T>.OnGlobal()` 里调用 `View.UsePageConfig`。框架会在工具栏右侧注入配置齿轮按钮：

```csharp
public class BookBorrowPageView : PageView<BookBorrow>
{
    protected override void OnGlobal()
    {
        View.DomainName("借阅单");

        View.UsePageConfig(cfg =>
        {
            // 1. 绑定单号字段的自动编码规则选择器
            cfg.RegisterNumberRule(p => p.BorrowNo, name: "借阅单号编码规则");

            // 2. 注册页面级布尔开关
            cfg.RegisterEnableConfig("AllowOverdueBorrow", "允许超期读者借阅", defaultValue: false);

            // 3. 按强类型 POCO 注册自定义参数表单
            cfg.RegisterCustomConfig("BorrowPolicy", "借阅策略参数", new BorrowPolicyConfig());
        });
    }
}
```

### 编码规则（CodeRule）组成与发号时机

管理员在「**系统 → 系统设置 → 编码规则**」（`/view/CodeRule`）里定义规则。一条规则由多个编码段（Segment）拼接：

| 算法段类型 | 说明 |
|---|---|
| `FixedTextAlgorithm` | 固定前缀或常量字符（如 `BK-`） |
| `TimeAlgorithm` | 日期时间格式段（如 `yyyyMMdd`） |
| `EntityFieldAlgorithm` | 提取当前实体的落库列值参与编码 |
| `SequenceAlgorithm` | 数据库原子递增流水号（支持按日/月/年或前缀重置，由 `DbSequenceProvider` 保证并发唯一） |
| 校验位算法 | 内置 `LuhnCheckAlgorithm`、`Gs1CheckAlgorithm`、`Iso7064Mod37_36CheckAlgorithm` |

段上还可以做截取（`Take`）、补齐（`Pad`）、替换（`Replace`）和大小写转换（`Case`）。

发号闭环：视图声明了 `RegisterNumberRule(p => p.BorrowNo, ...)`，且管理员在配置齿轮里选了具体规则之后：

1. 前端打开新增弹窗或插入新行时，`prepareListRow` 自动调发号接口预填单号；
2. 客户端没预填时，后端 `PageView.OnFillingAsync` 在保存校验前调用 `PageConfigCoreFill.TryFillBillNoAsync` 兜底生成（复制记录时会替换旧单号）。

### 在业务服务中读取页面配置与手动发号（`IPageConfigService`）

命令或领域服务要在后端读开关、读泛型参数，或主动生成流水号时，注入 `IPageConfigService`（`ACLPlugins.Abstractions.PageConfig`）：

```csharp
public sealed class BookBorrowDomainService
{
    private readonly IPageConfigService _pageConfig;

    public BookBorrowDomainService(IPageConfigService pageConfig)
    {
        _pageConfig = pageConfig;
    }

    public async Task PrepareBorrowAsync(BookBorrow borrow)
    {
        // 1. 读取布尔功能开关（热路径命中 IMemoryCache，未命中当前组织时回退全局 "*"）
        bool allowOverdue = await _pageConfig.IsEnabledAsync(
            pageCode: nameof(BookBorrow),
            configKey: "AllowOverdueBorrow",
            defaultValue: false);

        // 2. 读取强类型自定义配置 POCO
        var policy = await _pageConfig.GetConfigAsync<BorrowPolicyConfig>(
            pageCode: nameof(BookBorrow),
            configKey: "BorrowPolicy");

        // 3. 按当前实体落库列上下文生成单号
        if (string.IsNullOrWhiteSpace(borrow.BorrowNo))
        {
            borrow.BorrowNo = await _pageConfig.GenerateNoForEntityAsync(
                borrow,
                pageCode: nameof(BookBorrow));
        }
    }
}
```

## 2. 通用实体附件与文件存储

任意业务实体要在主从页签里挂上传、下载、预览、删除时，不必自建附件表。在 `PageView<T>.OnGlobal()` 里调用：

```csharp
protected override void OnGlobal()
{
    View.DomainName("图书");
    View.UseAttachments();
}
```

### 运行机制与权限门控

- **前端渲染**：调用 `View.UseAttachments()` 后，`AclPageRenderer` 在子表页签栏末尾追加「**附件**」页签（`AclAttachments.vue`），支持上传、下载、删除及常见图片/文档在线预览。
- **统一元数据表**：附件记在 `SysAttachment`（`OwnerType` 为实体限定名，`OwnerId` 为主记录雪花主键）。管理员可在「**系统 → 系统设置 → 全部附件**」（`/view/SysAttachment`）集中查阅。
- **宿主行级权限守卫**：`/api/attachments/{ownerType}/{ownerId}` 的所有操作都经 `AttachmentAccess` 校验。系统会检查当前用户对宿主实体的查看/修改权限，并校验目标主记录是否在当前用户的组织数据范围内；越权或不存在的宿主记录一律拒绝，避免通过附件接口探测其他组织单据。
- **可扩展删除守卫**：业务模块可注册 `IAttachmentDeleteGuard`，在单据已审核或已归档时禁止删除关联附件。
- **多后端文件存储**：底层读写走 `IFileStore` / `IFileStorageProvider`。核心底座内置本地磁盘（`Local`），S3 兼容（`S3`）、MinIO、Azure Blob 与 FTP 由独立存储插件（`Modules/FileStorage/*`）按需注册。

## 3. 动态数据模型（Content）与层级分类（Taxonomy）

除了编译期在 `ACL.SharedEntities` 里写的强类型实体，平台还提供运行期可配置的动态内容引擎和通用分类树：

- **模型定义（Content）**：在「**系统 → 数据模型 → 模型定义**」。界面上可定义内容类型（`ContentType`）、分组与字段（文本、数值、布尔、日期、枚举、引用等）。底层由 `IContentDefinitionManager` 与 `IContentManager` 持久化并建键值索引（`ContentValueIndex`），列表与草稿保存用与实体页相同的 `PageListView`。
- **层级分类（Taxonomy）**：在「**系统 → 数据模型 → 层级分类**」（`/view/Taxonomy`）。用来维护多级分类术语树（组织类型、物料分类、图书分类等）。业务页可用 `TaxonomyIdDataSource` / `TaxonomyCodeDataSource` 直接绑成级联选择器（`AsCascader`）。
