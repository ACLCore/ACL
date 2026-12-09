using System.Globalization;
using ACL.SharedEntities;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Material.Services
{
    public static class MItemPropertyValueRules
    {
        public static async Task OnSavingAsync(MItemPropertyValue entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete)
                return;

            if (entity.Value != null)
                entity.Value = entity.Value.Trim();

            await ValidateAsync(entity, sp.GetRequiredService<IRepository<MItemPropertyDefinition>>());
        }

        public static async Task ValidateAsync(MItemPropertyValue entity, IRepository<MItemPropertyDefinition> definitions)
        {
            if (entity.DefinitionId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("属性不能为空。");

            var def = await definitions.FindAsync(entity.DefinitionId)
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("属性定义不存在。");

            if (!def.IsEnabled)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"属性「{def.Name}」已停用。");

            if (def.PropertyType == MItemPropertyType.Number
                && !string.IsNullOrWhiteSpace(entity.Value)
                && !decimal.TryParse(entity.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"属性「{def.Name}」的值必须是数字。");
            }
        }
    }
}
