using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;

namespace ACL.SharedEntities;

[Table("PROBE_DUP_BILL")]
[BusinessRules(typeof(DupBillRules))]
public partial class DupBill : BaseEntity
{
    [ManagedProperty(DefaultValue = "")]
    [Required]
    [Display(Name = "名称")]
    public partial string Name { get; set; }

    public partial string? Stamp { get; set; }

}

public static class DupBillRules
{
    public static Task OnSavingAsync(DupBill entity, DataAction action, IServiceProvider sp)
    {
        if (action == DataAction.Delete) return Task.CompletedTask;
        if (entity.Name.StartsWith('!'))
            throw new InvalidOperationException("名称不能以 ! 开头。");
        entity.Stamp = "rules";
        return Task.CompletedTask;
    }
}
