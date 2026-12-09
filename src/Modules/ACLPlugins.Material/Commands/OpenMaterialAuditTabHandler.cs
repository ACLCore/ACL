using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using ACLPlugins.Material.Pages;

namespace ACLPlugins.Material.Commands
{
    /// <summary>
    /// 打开物料审核单据 Tab 页签命令处理器
    /// </summary>
    [Command(
        Label = "审核单据(Tab)",
        Icon = "fluent:open-16-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Material.MItem.OpenAuditTab"
    )]
    public class OpenMaterialAuditTabHandler : ICommandHandler
    {
        private readonly IRepository<MItem> _itemRepo;

        public OpenMaterialAuditTabHandler(IRepository<MItem> itemRepo)
        {
            _itemRepo = itemRepo;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var ids = JsonSerializer.Deserialize<List<long>>(payloadJson, ACLPlugins.Abstractions.Json.AclJsonDefaults.Options)
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择物料");

            if (ids.Count == 0)
            {
                return CommandResult.Fail("请先在列表中选中物料行！");
            }

            var id = ids[0];
            var item = await _itemRepo.FindAsync(id);
            if (item == null)
            {
                return CommandResult.Fail("物料不存在或已被删除");
            }

            // 🌟 核心：后端使用强类型 CommandResult.Open<TView> 在多页签中定位打开视图！
            return CommandResult.Open<MaterialAuditRecordView>(id, new
            {
                title = $"审核单据[{item.Code}]"
            });
        }
    }
}
