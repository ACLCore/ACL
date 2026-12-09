using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;

namespace ACL.SharedEntities;

[Table("PROBE_SOFT_LINK_BILL")]
[BusinessRules(typeof(ProbeBillRules))]
public partial class ProbeBill : BaseEntity
{
    [ManagedProperty(DefaultValue = "")]
    [Required]
    [Display(Name = "名称")]
    public partial string Name { get; set; }

    public partial string? Stamp { get; set; }

}

public static class ProbeBillRules
{
    public static Task OnSavingAsync(ProbeBill entity, DataAction action, IServiceProvider sp)
    {
        entity.Stamp = "on-saving";
        return Task.CompletedTask;
    }
}
