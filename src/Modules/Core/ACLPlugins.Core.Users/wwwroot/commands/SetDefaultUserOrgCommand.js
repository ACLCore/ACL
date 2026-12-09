function isSnowflake(value) {
  return /^\d{15,}$/.test(String(value ?? ''));
}

function selectedMembership(context) {
  const rows = context?.selectedRows || [];
  if (rows.length === 1) return rows[0];
  if (rows.length > 1) return null;
  return context?.currentRow || null;
}

function membershipId(row) {
  const id = row?.id ?? row?.Id;
  return isSnowflake(id) ? String(id) : '';
}

export function canExecute(context) {
  return membershipId(selectedMembership(context)) !== '';
}

export async function execute(context) {
  const row = selectedMembership(context);
  const userOrgId = membershipId(row);
  if (userOrgId === '') {
    context.$toast?.warning('请只选择一个已保存的组织。');
    return;
  }

  await context.executeHandler({ userOrgId });
}
