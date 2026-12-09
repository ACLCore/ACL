<template>
  <div class="glp-root">
    <div class="glp-toolbar">
      <span class="glp-muted">{{ summary }}</span>
      <fluent-button appearance="transparent" :disabled="!ownerId || loading" @click="!(!ownerId || loading) && (load($event))">刷新</fluent-button>
    </div>
    <div class="glp-table-wrap">
      <table class="glp-table">
        <thead>
          <tr>
            <th>组编码</th>
            <th>组名称</th>
            <th>所属组织</th>
            <th>状态</th>
            <th class="glp-num">组员数</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="g in groups" :key="g.groupId" :class="{ 'is-disabled': !g.isEnabled }">
            <td>{{ g.groupCode }}</td>
            <td>{{ g.groupName }}</td>
            <td>{{ g.orgId || '平台级' }}</td>
            <td>{{ g.isEnabled ? '启用' : '停用' }}</td>
            <td class="glp-num">{{ g.memberCount }}</td>
          </tr>
          <tr v-if="groups.length === 0">
            <td colspan="5" class="glp-empty">{{ emptyText }}</td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<script>
const SOURCES = {
  userGroups: { url: '/api/rbac/user-groups', param: 'userId', empty: '该用户不在任何用户组' },
  roleGroups: { url: '/api/rbac/role-groups', param: 'roleId', empty: '没有用户组带这个角色' }
};

export default {
  name: 'GroupListPanel',
  props: {
    entityName: { type: String, default: '' },
    selection: { type: Object, default: () => ({}) },
    panelKey: { type: String, default: '' },
    title: { type: String, default: '' }
  },
  data() {
    return { groups: [], loading: false, error: '' };
  },
  computed: {
    source() { return SOURCES[this.panelKey] || SOURCES.userGroups; },
    ownerId() {
      const sel = this.selection || {};
      const raw = sel.__master__ ?? sel.__masterRow__?.id ?? sel.__masterRow__?.Id;
      if (raw && typeof raw === 'object') return raw.id ?? raw.Id ?? null;
      return raw == null || String(raw) === '' || String(raw) === '0' ? null : String(raw);
    },
    summary() {
      if (!this.ownerId) return '';
      const enabled = this.groups.filter(g => g.isEnabled).length;
      return `共 ${this.groups.length} 个组，启用 ${enabled} 个`;
    },
    emptyText() {
      if (!this.ownerId) return '请先在上方选中一行';
      if (this.loading) return '加载中…';
      return this.error || this.source.empty;
    }
  },
  watch: {
    ownerId: { immediate: true, handler() { this.load(); } }
  },
  methods: {
    async load() {
      this.groups = [];
      this.error = '';
      if (!this.ownerId) return;
      const requested = this.ownerId;
      this.loading = true;
      try {
        const params = new URLSearchParams({ [this.source.param]: requested });
        const api = await window.AclApi.readApi(await fetch(`${this.source.url}?${params}`));
        if (requested !== this.ownerId) return;
        if (!api.ok) {
          this.error = api.message || '加载失败';
          return;
        }
        this.groups = (api.data || []).map(g => ({
          groupId: String(g.groupId ?? g.GroupId),
          groupCode: g.groupCode ?? g.GroupCode,
          groupName: g.groupName ?? g.GroupName,
          orgId: g.orgId ?? g.OrgId,
          isEnabled: g.isEnabled ?? g.IsEnabled,
          memberCount: g.memberCount ?? g.MemberCount ?? 0
        }));
      } catch (e) {
        this.error = e?.message || '加载失败';
      } finally {
        this.loading = false;
      }
    }
  }
};
</script>

<style scoped>
.glp-root {
  flex: 1 1 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
  font-size: var(--acl-font-size-base, 12px);
  color: var(--acl-color-text-primary);
}

.glp-toolbar {
  flex: 0 0 auto;
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 2px var(--acl-table-cell-padding-x, 6px);
}

.glp-muted {
  color: var(--acl-color-text-secondary);
}

.glp-table-wrap {
  flex: 1 1 0;
  min-height: 0;
  overflow: auto;
}

.glp-table {
  width: 100%;
  border-collapse: collapse;
}

.glp-table th,
.glp-table td {
  height: var(--acl-table-row-height, 26px);
  padding: 0 var(--acl-table-cell-padding-x, 6px);
  border-bottom: 1px solid var(--acl-color-border-light);
  text-align: left;
  white-space: nowrap;
}

.glp-table th {
  position: sticky;
  top: 0;
  background: var(--acl-color-bg-page);
  color: var(--acl-color-text-secondary);
  font-weight: 600;
}

.glp-table tbody tr:hover {
  background: var(--acl-color-bg-hover);
}

.glp-table tr.is-disabled td {
  color: var(--acl-color-text-muted);
}

.glp-num {
  text-align: right !important;
}

.glp-empty {
  color: var(--acl-color-text-muted);
  text-align: center !important;
}
</style>
