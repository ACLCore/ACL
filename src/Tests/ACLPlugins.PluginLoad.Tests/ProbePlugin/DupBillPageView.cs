using ACL.SharedEntities;
using ACLPlugins.Data;

namespace ACLPlugins.PluginLoad.Probe;

public class DupBillPageView : PageView<DupBill>
{
    protected override void OnGlobal()
    {
        View.DomainName("软链接双份");
    }
}
