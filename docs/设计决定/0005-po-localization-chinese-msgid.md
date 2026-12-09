# 0005：PO 多语言以中文原文为 msgid、前后端共用单一语言 Cookie

业务代码与实体元数据（`PageView.Header`、`[Display]`、枚举选项、菜单 `Title`、异常提示）保持直接写中文原文；多语言翻译采用 GNU gettext `.po` 文件（`Localization/en-US.po`），以中文原文作为 `msgid`（支持 `{0}` 位置占位符）。全栈翻译入口收敛为后端 `UiText.T`（位于 `ACLPlugins.Abstractions`）与前端 `window.AclI18n.t`（Vue 中挂为 `t`）。

每個插件维护自己的 `Localization/{culture}.po`，构建时由 `Directory.Build.props` / `Directory.Build.targets` 自动拷贝，Shell 换代时由 `PoCatalogRegistry` 按「本插件 → 全局（Host 公共 + 所有活动插件）→ 中文原文」预合并为 `FrozenDictionary<string, string>`。前端不单独维护 JSON 词典，挂载时通过 `GET /api/i18n/catalog?plugin=` 拉取同一份预合并词典（带 ETag）。当前语言只由 ASP.NET Core `UseRequestLocalization` 决定（Cookie `.AspNetCore.Culture` → 站点设置 `GeneralSiteSettings.DefaultLanguage` → 默认 `zh-CN`），且只切换 `CurrentUICulture`，`CurrentCulture` 固定为 `zh-CN`，保证数字与日期解析行为不受界面语言影响。

- **状态**：已采纳
- **考虑过但没选**：
  - `.resx` 资源文件或稳定英文编码键（`user.account.label`）：需要改动现有上千处 `Header("...")` 与 `[Display]`，破坏代码可读性，且与动态插件热加载不契合。
  - 前端独立维护 `vue-i18n` JSON 文件：同一个词条需要在后端 `.po` 与前端 `.json` 写两遍，且 `vue-i18n` 会把中文原文里的 `.`、`@`、`{}` 当作语法解析。
  - 在 `Header()` 定义或静态缓存写入时翻译：`PageViewLocator`、`EnumHelper`、`EntityRuleFactory` 的缓存跨请求共享，必须在读出时按 `CurrentUICulture` 翻译（或按 `视图|语言` 分桶缓存）。
- **后果**：
  - 默认 `zh-CN` 请求直接短路返回原文，零查表开销，不需要维护 `zh-CN.po`。
  - 用户面向的 `AppException` 子类必须使用 `(template, params args)` 重载，不得使用 `$"..."` 字符串插值，否则无法命中 PO 模板。
  - 凡以显示文字作为匹配键的入口（Excel 导入表头、枚举单元格、布尔值），同时识别中文原文与所有支持语言的译文；模块扫描入库固定在默认语言 `zh-CN` 下执行。
