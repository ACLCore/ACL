using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Data;

namespace ACLPlugins.Material.Commands
{
    /// <summary>
    /// 物料审核命令处理器
    /// </summary>
    [Command(
        Label = "审核",
        Icon = "fluent:checkmark-circle-16-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Material.MItem.Approve"
    )]
    public class ApproveItemHandler : ICommandHandler
    {
        private readonly IRepository<MItem> _itemRepo;

        public ApproveItemHandler(IRepository<MItem> itemRepo)
        {
            _itemRepo = itemRepo;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var ids = JsonSerializer.Deserialize<List<long>>(payloadJson, ACLPlugins.Abstractions.Json.AclJsonDefaults.Options)
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选中要审核的物料行。");

            if (ids.Count == 0)
            {
                return CommandResult.Fail("请先在列表中选中要审核的物料行！");
            }

            int count = 0;
            foreach (var id in ids)
            {
                var item = await _itemRepo.FindAsync(id);
                if (item != null)
                {
                    // 将物料标记为启用/审核状态
                    item.IsEnabled = true;
                    await _itemRepo.UpdateAsync(item);
                    count++;
                }
            }

            return CommandResult.Refresh($"成功审核 {count} 条物料记录！");
        }
    }
}
