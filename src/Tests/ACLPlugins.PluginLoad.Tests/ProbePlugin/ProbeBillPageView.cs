using ACL.SharedEntities;
using ACLPlugins.Data;

namespace ACLPlugins.PluginLoad.Probe;

public class ProbeBillPageView : PageView<ProbeBill>
{
    protected override void OnGlobal()
    {
        View.DomainName("软链接探针");
    }
}
