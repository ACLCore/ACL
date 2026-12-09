using ACL.SharedEntities;

namespace ACLPlugins.Core.Rbac.Tests
{
    public class PermissionGrantLabelTests
    {
        [Fact]
        public void VirtualColumns_ComeFromThePermissionCode()
        {
            var view = new SysPermGrant { PermissionCode = "CMD.Scale.Doc.View" };
            var dotted = new SysPermGrant { PermissionCode = "CMD.Core.Rbac.SysRole.Add" };

            Assert.Equal("Scale", view.ModuleTitle);
            Assert.Equal("Doc", view.ResourceTitle);
            Assert.Equal("View", view.ActionTitle);

            Assert.Equal("Core.Rbac", dotted.ModuleTitle);
            Assert.Equal("SysRole", dotted.ResourceTitle);
            Assert.Equal("Add", dotted.ActionTitle);
        }
    }
}
