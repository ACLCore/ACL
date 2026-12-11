# ACLPlugins

[![CI](https://github.com/ACLCore/ACL/actions/workflows/ci.yml/badge.svg)](https://github.com/ACLCore/ACL/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-11%2B-512BD4)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](./LICENSE)

[简体中文](./README.md) | English

A modular, hot-pluggable enterprise application platform built on **.NET 11+** — **no backend/frontend split: start a single application to run everything (no separate frontend and backend servers to launch)**. Built for multi-organization **MES, MOM, WMS, QMS, ERP, and APS** systems.

![ACLPlugins Product Demo](./docs/images/demo.gif)

## How Is It Different From Typical Admin Frameworks?

| Dimension | Traditional Split Backend/Frontend Frameworks | ACLPlugins |
| --- | --- | --- |
| **No Split Backend/Frontend** | Requires maintaining and launching separate backend API and frontend dev/prod servers, plus CORS & Nginx wiring | **Launch one process, run everything**: no separate frontend or backend to start — a single executable hosts APIs, business plugins, and UI out of the box |
| **Frontend Stack** | Locked into one SPA framework (Vue or React), with repetitive CRUD boilerplate | **Zero frontend code for standard CRUD**; mix **Blazor / Vue / React** freely per custom page (dashboards, scheduling, Gantt, etc.) |
| **CRUD & Validation** | Repeat validation across entity, DTO, frontend form, backend API, and Excel import | **Write validation once**: rules declared on the entity automatically enforce across forms, save APIs, and batch imports |
| **Menus & Permissions** | Click-configured in admin UI or maintained via fragile SQL seed scripts | **Code-first menus**: declare menus & toolbar permissions via `IMenuRegistrar` and `PageView<T>`; auto-synced when plugins load/unload |
| **Modularity** | Folder-level separation; changing one module rebuilds and redeploys everything | **True hot-pluggable plugins**: zero direct project references between business modules; independent build, dynamic load, and online toggle |
| **Entities & Schema** | Boilerplate DTOs/mappings plus manual DB setup and per-DB SQL DDL/migration scripts | **Clean `partial` entities + auto table creation on plugin load**: Roslyn Source Generator powers dirty tracking, lazy child lists, and validation rules; **once a plugin loads, its database and tables are created automatically** across 5 major RDBMS (SQLite / PostgreSQL / SQL Server / MySQL / Oracle) with zero hand-written DDL and compile-time guards for cross-DB pitfalls (e.g. Oracle 1000-item `IN` limit) |
| **Multi-Language (i18n)** | Frontend JSON files and backend messages maintained separately across repos | **Built-in PO localization**: menus, grid headers, forms, validation messages, and enums load per-plugin `.po` catalogs automatically with instant runtime switching (Chinese / English / extensible) |
| **Multi-Org & Scale** | Roll your own row-level isolation and cache abstraction | Built-in multi-org tree & row-level data isolation; single-node zero dependencies, scale to multi-node with the built-in Redis module |
| **AI-Assisted Dev** | No guardrails; AI generates inconsistent code styles | Ships with `.agents/skills/acl-*` specifications so Claude / Cursor / Antigravity generate compile-ready, permissioned plugins |

## Screenshots (Built-in Runtime i18n)

| English | 简体中文 |
| --- | --- |
| ![Plugin Ecosystem Center (EN)](./docs/images/plugins-en.png) | ![插件生态治理中心（中文）](./docs/images/plugins-zh.png) |
| **Plugin Ecosystem Center (English)** | **插件热插拔治理中心（中文）** |
| ![Users (EN)](./docs/images/users-en.png) | ![用户管理（中文）](./docs/images/users-zh.png) |
| **Users & Security Settings (English)** | **用户管理与安全设置（中文）** |
| ![Roles (EN)](./docs/images/roles-en.png) | ![角色权限管理（中文）](./docs/images/roles-zh.png) |
| **Roles & Multi-Org RBAC (English)** | **角色与多组织权限管理（中文）** |
| ![Suppliers (EN)](./docs/images/preview-en.png) | ![供应商主数据（中文）](./docs/images/preview-zh.png) |
| **Zero-Frontend CRUD Page (English)** | **零前端代码 CRUD 业务页（中文）** |

## How Simple Is a Business Module?

### 1. Define the Entity — Write Validation Once, Tables Auto-Create on Plugin Load

Inherit from `BaseEntity` and declare `partial` managed properties (a Roslyn Source Generator emits column metadata, dirty tracking, and lazy-loaded child lists automatically). Declare required, uniqueness (`[NotDuplicate]`), and business rules right on the entity. **The moment the plugin loads, the database and its tables are created automatically (and new columns are synced incrementally) — zero hand-written SQL DDL:**

```csharp
[Table("CSM_SUPPLIER")]
[BusinessRules(typeof(SupplierRules))]
public partial class Supplier : BaseEntity
{
    [Required, MaxLength(40)]
    [NotDuplicate(ErrorMessage = "Supplier code must be unique")]
    public partial string Code { get; set; }

    [Required, MaxLength(240)]
    public partial string Name { get; set; }

    public partial SupplierStatus Status { get; set; }

    // Master-detail child collection inferred automatically with lazy loading
    public partial List<SupplierAddress> AddressList { get; set; }
}
```

### 2. Declare the Page — Zero Frontend Code for Full CRUD

Write a single `PageView<T>` class to get list, query bar, create/edit dialogs, master-detail child grids, Excel import/export, and toolbar permissions — with all entity validation rules automatically enforced across forms, save APIs, and batch imports:

```csharp
public class SupplierPageView : PageView<Supplier>
{
    protected override void OnGlobal()
    {
        View.DomainName("Supplier");
        View.SetEditMode(EditMode.Dialog);
        View.ConfigureToolbar(t =>
        {
            t.AddCreateCommand();
            t.AddEditCommand();
            t.AddDeleteCommand();
            t.AddExportCommand();
            t.AddImportCommand();
        });
    }

    protected override void OnList()
    {
        View.BindProperty(p => p.Code).Header("Supplier Code");
        View.BindProperty(p => p.Name).Header("Supplier Name");
        View.BindProperty(p => p.Status).Header("Status").AsDropdown();
    }
}
```

### 3. Menus — Configured in Code, Tied to Plugin Lifecycle

No manual menu setup or SQL migration scripts — menus register automatically when the plugin is enabled and hide when disabled:

```csharp
public sealed class SupplierMenuRegistrar : IMenuRegistrar
{
    public bool AutoRegisterMenus => true;

    public IEnumerable<MenuRegistration> GetMenus()
    {
        yield return new MenuRegistration
        {
            Code = CustomMenuCatalog.SupplierModuleCode,
            Title = "Suppliers",
            ParentCode = CustomMenuCatalog.MasterDataRootCode,
            Path = "/view/Supplier",
            IconClass = "fluent:vehicle-truck-16-regular",
            SortOrder = 10,
            AutoRegisterMenus = true
        };
    }
}
```

### 4. Multi-Language (i18n) — Per-Plugin `.po` Catalogs, Zero Magic Keys

No opaque `supplier.code.label` translation keys to maintain — write natural source labels directly in entities, `PageView<T>`, menus, and validation messages, then drop a GNU gettext `Localization/{culture}.po` file inside each plugin:

```po
# src/Modules/ACLPlugins.SupplierManager/Localization/en-US.po
msgid "供应商"
msgstr "Suppliers"

msgid "供应商编码"
msgstr "Supplier Code"
```

When plugins load, the platform merges host and plugin `.po` catalogs automatically and serves them to Blazor, Vue, and React pages via `/api/i18n/catalog` (missing entries fall back gracefully to source text; switch languages live from the bottom-left switcher; add new locales with zero code changes).

### 5. Custom Pages — Use Blazor, Vue, or React Freely

When you need a shop-floor dashboard, scheduling board, or rich interactive workspace, mount a **Blazor component** directly or host a **Vue / React** page via `/ext` — automatically sharing authentication, permissions, and host UI dialogs/notifications.

## Quick Start

Prerequisite: [.NET 11 SDK](https://dotnet.microsoft.com/download) (uses SQLite by default — no external database or Redis required).

### Option 1: Single-Command CLI

```bash
# 1. Shallow clone
git clone --depth 1 https://github.com/ACLCore/ACL.git
cd ACL

# 2. Run the web host directly (automatically builds all built-in plugins in parallel)
dotnet run --project src/ACLPlugins.Host/ACLPlugins.Host.csproj --launch-profile http
```

### Option 2: Visual Studio / JetBrains Rider — Just Press F5

1. Open `src/ACLPlugins.slnx`
2. Set `ACLPlugins.Host` as the startup project and **press `F5`** (building `ACLPlugins.Host` automatically builds all built-in plugins into `plugins/`)

### First Run & Configuration

- Open `http://localhost:5252` in your browser (on first startup, the SQLite database, tables, seed data, and menus are created automatically)
- Development mode provides one-click demo login (default super admin: `acl` / `Acl@2027`)
- To switch to PostgreSQL, SQL Server, MySQL, or Oracle, follow the commented examples in [appsettings.Development.json](./src/ACLPlugins.Host/appsettings.Development.json) and restart — databases and tables are created automatically
- For multi-node Docker deployment (PostgreSQL + Redis Sentinel + RabbitMQ + Nginx), see [deploy/docker/README.md](./deploy/docker/README.md)

## Repository Structure

```text
src/
├── ACLPlugins.Host/                # Single web host (serves Blazor / Vue / React UI & APIs)
├── Framework/                      # Core platform (entity kernel, validation, data access, metadata UI, hot-load, Redis)
├── Modules/
│   ├── Core/                       # Core plugins (foundation, authentication, RBAC, menu governance)
│   ├── ACLPlugins.ModuleManager/   # Module & permission catalog management
│   ├── ACLPlugins.Material/        # Material master data plugin (items, categories, custom attributes)
│   └── ACLPlugins.SupplierManager/ # Supplier master data plugin (master-detail, dialogs, cross-module lookup, import/export)
└── Tests/                          # Unit tests & plugin isolation tests
docs/手册/                          # Developer & user manuals (VitePress)
.agents/skills/                     # AI coding agent specifications
```

## Documentation & Specifications

- Developer & user manuals: `docs/手册/`
- Architecture design decisions: `docs/设计决定/`
- AI coding specifications: `.agents/skills/acl-*`

## Community & Commercial Support

- **Questions & Contributions**: Open a [GitHub Issue](https://github.com/ACLCore/ACL/issues) or join [Discussions](https://github.com/ACLCore/ACL/discussions).
- **Commercial Plugins & Enterprise Support**: The Community Edition platform is permanently open-source under MIT. For commercial industry plugins (QMS, WMS, Plant Modeling, Visual Workflows, Print Engine, AI Copilot, etc.) or enterprise support/delivery, contact **Foshan Shengcai Technology (佛山生菜科技)** at `acl@zliu.cn`.

## License

The Community Edition is licensed under the **MIT** License — see [LICENSE](./LICENSE).
