# 0010 文件存储拆分为独立插件与按档案路由

## 背景

此前本地、Azure、Amazon S3、MinIO 全部耦合在 `ACLPlugins.Core.Foundation` 中，导致：
- 核心基础包强制携带 `AWSSDK.S3` 和 `Azure.Storage.Blobs` 依赖，无法按商业插件单独售卖与交付；
- `SYS_ATTACHMENT` 未记录存储位置，切换默认存储后历史附件全部 404；
- 配置变更时直接释放旧客户端会中断在途传输，且敏感密钥明文落库；
- 通用列表删除绕过 `IAttachmentDeleteGuard`，且在事务提交前删除物理文件。

## 决定

1. **核心底座与商业插件解耦**：
   - `ACLPlugins.Abstractions` 定义 `IFileStore` v2（流式读取+元信息）、`IFileStoreRegistry`（引用计数租约）、`IBrowsableFileStore`（分页目录浏览）、`IDirectDownloadFileStore`（预签名直链）与 `StorageKeyPath`（统一路径规范化）。
   - `ACLPlugins.Core.Foundation` 仅内置 `LocalFileStorageProvider`，彻底卸载第三方云存储 SDK 依赖。
   - 各存储协议拆为独立插件放在 `src/Modules/FileStorage/`：`ACLPlugins.FileStorage.S3`（MinIO / S3）、`ACLPlugins.FileStorage.Ftp`（FTP / FTPS）、`ACLPlugins.FileStorage.Azure`（Azure Blob）。各插件仅依赖 `ACLPlugins.Abstractions`，通过 `IModuleStartup` 自动注册 `IFileStorageProvider`。
2. **集中到页面设置并支持多档案路由**：
   - 存储配置继续集中在“全部附件”页面的 `PageConfig`，按 `Storage`（默认提供者与上限）及 `Storage.{ProviderKey}` 保留各提供方参数，密码字段自动走 `IDataProtector` 加密与前端掩码回显。
   - `SysAttachment.StorageProfile` 记录附件写入时的存储档案；读取与删除按档案路由，未安装对应插件时返回明确提示，不影响本地附件正常读写。
3. **安全与一致性底线**：
   - 通用 `DataOperations` 删除 `SysAttachment` 时同样执行 `IAttachmentDeleteGuard`，物理文件清理延迟到 `SaveBatch.OnCommitted`（事务提交后）执行。
   - `LocalFileStore` 强制根目录前缀越界校验并采用 `.tmp` 原子写入；`FtpFileStore` 每次操作使用独立连接并默认开启 Explicit FTPS。
