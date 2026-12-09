import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

export function canExecute() {
    return true;
}

export async function execute(context) {
    const row = context.currentRow || context.selectedRow || {};
    await openComponentDialog(
        '/_content/ACLPlugins.Core.Foundation/dialogs/UploadAttachmentDialog.vue',
        {
            ownerType: row.ownerType || row.OwnerType || '',
            ownerId: String(row.ownerId ?? row.OwnerId ?? ''),
            onUploaded: () => context.refresh?.()
        },
        context
    );
}
