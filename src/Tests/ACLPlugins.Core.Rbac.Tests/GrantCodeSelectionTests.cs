using System.Collections.Generic;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Tests
{
    public class GrantCodeSelectionTests
    {
        [Fact]
        public void CheckingAiTool_DoesNotAddParentView()
        {
            var selected = new HashSet<string>(StringComparer.Ordinal);
            PermissionCodes.Toggle(selected, PermissionCodes.AiWorkflowSaveDraft, true);

            Assert.Equal(new[] { PermissionCodes.AiWorkflowSaveDraft }, selected);
        }

        [Fact]
        public void CheckingAiChatSave_StoresDirectGrantAndExpandsChatView()
        {
            var selected = new HashSet<string>(StringComparer.Ordinal);
            PermissionCodes.Toggle(selected, "AI.AiAssistant.Chat.Save", true);

            Assert.Contains("AI.AiAssistant.Chat.Save", selected);
            Assert.DoesNotContain("AI.AiAssistant.Chat.View", selected);
            var expanded = new PermissionImplications().Expand(selected);
            Assert.Contains("AI.AiAssistant.Chat.View", expanded.EffectiveCodes);
        }

        [Fact]
        public void CheckingCmdAdd_StoresDirectGrantAndExpandsCmdView()
        {
            var selected = new HashSet<string>(StringComparer.Ordinal);
            PermissionCodes.Toggle(selected, "CMD.SupplierManager.Supplier.Add", true);

            Assert.Contains("CMD.SupplierManager.Supplier.Add", selected);
            Assert.DoesNotContain("CMD.SupplierManager.Supplier.View", selected);
            var expanded = new PermissionImplications().Expand(selected);
            Assert.Contains("CMD.SupplierManager.Supplier.View", expanded.EffectiveCodes);
        }

        [Fact]
        public void UncheckingCmdView_DoesNotClearSameResourceAiCode()
        {
            var selected = new HashSet<string>(StringComparer.Ordinal)
            {
                "CMD.Workflows.WorkflowDefinition.View",
                "CMD.Workflows.WorkflowDefinition.Save",
                PermissionCodes.AiWorkflowSaveDraft
            };

            PermissionCodes.Toggle(selected, "CMD.Workflows.WorkflowDefinition.View", false);

            Assert.DoesNotContain("CMD.Workflows.WorkflowDefinition.View", selected);
            Assert.DoesNotContain("CMD.Workflows.WorkflowDefinition.Save", selected);
            Assert.Contains(PermissionCodes.AiWorkflowSaveDraft, selected);
        }
    }
}
