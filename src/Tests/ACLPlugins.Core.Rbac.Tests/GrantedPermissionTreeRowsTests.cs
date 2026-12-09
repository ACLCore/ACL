using System.Linq;
using ACL.SharedEntities;
using ACLPlugins.Core.Rbac;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Tests
{
    public class GrantedPermissionTreeRowsTests
    {
        [Fact]
        public void Build_GroupsByModule_AndUsesCatalogNames()
        {
            const long roleId = 9;
            var view = Grant(101, roleId, "CMD.AiAssistant.Chat.View");
            var save = Grant(102, roleId, "CMD.AiAssistant.Chat.Save");
            var ping = Grant(103, roleId, "CMD.Missing.Page.Ping");
            var junk = Grant(104, roleId, "Nope");
            var catalog = new[]
            {
                Module("AI助手", "AiAssistant",
                    Page("聊天", "Chat",
                        Action("进入页面", "CMD.AiAssistant.Chat.View"),
                        Action("发送", "CMD.AiAssistant.Chat.Save"),
                        Action("选择厂商", "CMD.AiAssistant.Chat.SelectProvider"))),
                Module("产品管理模块", "ProductManager",
                    Page("产品管理", "Product",
                        Action("查看", "CMD.ProductManager.Product.View")))
            };

            var rows = GrantedPermissionTreeRows.Build(roleId, new[] { view, save, ping, junk }, catalog);

            Assert.DoesNotContain(rows, r => r.NodeTitle == "产品管理" || r.NodeTitle == "产品管理模块");

            var assistant = rows[0];
            Assert.Equal("AI助手", assistant.NodeTitle);
            Assert.Equal("AiAssistant", assistant.PermissionCode);
            Assert.Equal("模块", assistant.NodeKind);
            Assert.Equal(0, assistant.TreeParentId);
            Assert.True(assistant.Id < 0);

            var chat = rows[1];
            Assert.Equal("聊天", chat.NodeTitle);
            Assert.Equal("Chat", chat.PermissionCode);
            Assert.Equal("菜单", chat.NodeKind);
            Assert.Equal(assistant.Id, chat.TreeParentId);

            Assert.Equal("进入页面", view.NodeTitle);
            Assert.Equal("操作", view.NodeKind);
            Assert.Equal(chat.Id, view.TreeParentId);
            Assert.Equal(101, view.Id);
            Assert.Equal("CMD.AiAssistant.Chat.View", view.PermissionCode);

            Assert.Equal("发送", save.NodeTitle);
            Assert.Equal(chat.Id, save.TreeParentId);
            Assert.Equal(1, rows.Count(r => r.NodeTitle == "聊天"));

            var missing = rows.Single(r => r.NodeTitle == "Missing" && r.NodeKind == "模块");
            var page = rows.Single(r => r.NodeTitle == "Page" && r.TreeParentId == missing.Id);
            Assert.Equal(page.Id, ping.TreeParentId);
            Assert.Equal("Ping", ping.NodeTitle);

            var unknown = rows.Single(r => r.NodeTitle == GrantedPermissionTreeRows.UnknownModuleTitle);
            Assert.Equal(unknown.Id, junk.TreeParentId);
            Assert.Equal("Nope", junk.NodeTitle);
        }

        [Fact]
        public void Build_KeepsApiKind_AndDropsEmptyInput()
        {
            var query = Grant(7, 1, "API.AiAssistant.Weather.Query");
            var catalog = new[]
            {
                Module("AI助手", "AiAssistant",
                    new PermissionCatalogNode
                    {
                        Key = "api:AiAssistant:Weather",
                        Code = "Weather",
                        Title = "天气",
                        Type = "Api",
                        Children =
                        {
                            Action("查询", "API.AiAssistant.Weather.Query")
                        }
                    })
            };

            var rows = GrantedPermissionTreeRows.Build(1, new[] { query }, catalog);

            Assert.Equal("天气", rows[1].NodeTitle);
            Assert.Equal("Weather", rows[1].PermissionCode);
            Assert.Equal("API", rows[1].NodeKind);
            Assert.Equal("查询", query.NodeTitle);
            Assert.Empty(GrantedPermissionTreeRows.Build(1, Array.Empty<SysPermGrant>(), catalog));
        }

        [Fact]
        public void GrantList_UsesTheSameTreeGridAsOrgAndTaxonomy()
        {
            var meta = new SysPermGrantPageView().Build();

            Assert.NotNull(meta.TreeGrid);
            Assert.True(meta.TreeGrid!.Enabled);
            Assert.True(meta.TreeGrid.ExpandAll);
            Assert.Equal("treeParentId", meta.TreeGrid.ParentField);
            Assert.Equal(
                new[] { nameof(SysPermGrant.NodeTitle), nameof(SysPermGrant.PermissionCode), nameof(SysPermGrant.NodeKind) },
                meta.ListProperties.Select(p => p.PropertyName).ToArray());
        }

        private static SysPermGrant Grant(long id, long roleId, string code)
            => new() { Id = id, RoleId = roleId, PermissionCode = code };

        private static PermissionCatalogNode Module(string title, string code, params PermissionCatalogNode[] children)
            => new()
            {
                Key = "module:" + code,
                Code = code,
                Title = title,
                Type = "Module",
                Children = children.ToList()
            };

        private static PermissionCatalogNode Page(string title, string code, params PermissionCatalogNode[] actions)
            => new()
            {
                Key = "page:" + code,
                Code = code,
                Title = title,
                Type = "Page",
                Children = actions.ToList()
            };

        private static PermissionCatalogNode Action(string title, string code)
            => new() { Key = "action:" + code, Code = code, Title = title, Type = "Action" };
    }
}
