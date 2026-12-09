<template>
  <div class="acl-page-toolbar">
    <!-- Domain Title & Business Commands -->
    <div class="acl-page-toolbar__main">
      <h3 v-if="!parentField" class="acl-page-toolbar__title">
        {{ domainName || entityName }}
      </h3>
      <div class="acl-page-toolbar__commands">
        <template v-for="entry in toolbarEntries" :key="entry.key">
          <fluent-button
            v-if="entry.kind === 'group' && exporting && isExportGroup(entry)"
            :appearance="buttonAppearance(entry.appearance)"
            class="acl-action-btn"
            @click="$emit('cancel-export')">
            <iconify-icon slot="start" icon="fluent:dismiss-16-regular"></iconify-icon> {{ t('取消导出') }}
          </fluent-button>
          <fluent-menu v-else-if="entry.kind === 'group'" class="acl-toolbar-menu">
            <fluent-menu-button
              slot="trigger"
              size="small"
              :appearance="buttonAppearance(entry.appearance)"
              :disabled="isGroupDisabled(entry)"
              class="acl-action-btn">
              <iconify-icon v-if="entry.icon" slot="start" :icon="entry.icon"></iconify-icon>
              {{ entry.label }}
            </fluent-menu-button>
            <fluent-menu-list>
              <fluent-menu-item
                v-for="cmd in entry.commands"
                :key="cmd.code"
                :disabled="isCommandDisabled(cmd)"
                @click="runToolbarCommand(cmd)">
                <iconify-icon slot="start" :icon="getIconClass(cmd)"></iconify-icon>
                {{ formatCommandLabel(cmd) }}
              </fluent-menu-item>
            </fluent-menu-list>
          </fluent-menu>

          <!-- 标准工具栏命令按钮 -->
          <fluent-button
              v-else
              :appearance="buttonAppearance(entry.command.appearance)"
              :disabled="isCommandDisabled(entry.command)"
              class="acl-action-btn"
              :class="{ 'btn-delete': entry.command.builtInAction === 'DeleteRow' || entry.command.code === 'Delete' || entry.command.code === 'DeleteRow' || (entry.command.code && entry.command.code.endsWith('_Delete')) }"
              @click="runToolbarCommand(entry.command)">
              <iconify-icon slot="start" :icon="getIconClass(entry.command)"></iconify-icon> {{ formatCommandLabel(entry.command) }}
          </fluent-button>
        </template>
      </div>
    </div>

    <!-- Right: Utility / Settings Commands (页面配置齿轮等，靠最右侧对齐) -->
    <div v-if="settingsCommands.length > 0" class="acl-page-toolbar__settings">
      <fluent-button
          v-for="cmd in settingsCommands"
          :key="cmd.code"
          :appearance="buttonAppearance(cmd.appearance)"
          :disabled="isCommandDisabled(cmd)"
          class="acl-action-btn"
          :title="cmd.label"
          @click="!(isCommandDisabled(cmd)) && ($emit('execute-command', cmd))">
          <iconify-icon slot="start" :icon="getIconClass(cmd)"></iconify-icon> {{ cmd.label }}
      </fluent-button>
    </div>
  </div>
</template>

<script>
import { exportModeOf, groupToolbarCommands } from '../helpers/commandRunner.js';

export default {
  name: 'PageToolbar',
  props: {
    domainName: String,
    entityName: String,
    parentField: String,
    commands: {
      type: Array,
      default: () => []
    },
    isCommandDisabled: {
      type: Function,
      default: () => false
    },
    getIconClass: {
      type: Function,
      default: () => 'fluent:settings-24-regular'
    },
    selectedRowId: {
      type: [String, Number],
      default: null
    },
    selectedRows: {
      type: Array,
      default: () => []
    },
    exporting: {
      type: Boolean,
      default: false
    },
    commandGroups: {
      type: Array,
      default: () => []
    },
    pendingChangeCount: {
      type: Number,
      default: 0
    }
  },
  emits: ['execute-command', 'export-data', 'cancel-export'],
  computed: {
    businessCommands() {
      return (this.commands || []).filter(c => !this.isSettingCommand(c));
    },
    settingsCommands() {
      return (this.commands || []).filter(c => this.isSettingCommand(c));
    },
    toolbarEntries() {
      return groupToolbarCommands(this.businessCommands, this.commandGroups);
    }
  },
  methods: {
    buttonAppearance(value) {
      return ({ accent: 'primary', neutral: 'secondary', stealth: 'transparent', lightweight: 'subtle' })[value] || value || 'transparent';
    },
    formatCommandLabel(cmd) {
      if (!cmd) return '';
      if (cmd.builtInAction === 'SaveData' && this.pendingChangeCount > 0) {
        return `${cmd.label} (${this.pendingChangeCount})`;
      }
      return cmd.label || '';
    },
    isSettingCommand(cmd) {
      if (!cmd || !cmd.code) return false;
      return cmd.code === 'PageConfigDrawer' || cmd.code === 'Sys_PageConfig_Drawer';
    },
    isExportGroup(entry) {
      return (entry.commands || []).some(cmd => exportModeOf(cmd));
    },
    isGroupDisabled(entry) {
      return (entry.commands || []).every(cmd => this.isCommandDisabled(cmd));
    },
    runToolbarCommand(cmd) {
      if (!cmd || this.isCommandDisabled(cmd)) return;
      const mode = exportModeOf(cmd);
      if (mode) {
        this.$emit('export-data', mode);
        return;
      }
      this.$emit('execute-command', cmd);
    }
  }
}
</script>

<style scoped>
.acl-page-toolbar { display: flex; align-items: center; width: 100%; gap: var(--acl-gap-lg); flex-wrap: wrap; }
.acl-page-toolbar__main { display: flex; flex: 1; min-width: 0; align-items: center; gap: var(--acl-gap-lg, 12px); flex-wrap: wrap; }
.acl-page-toolbar__title { margin: 0; font-family: var(--acl-font-family); font-size: var(--acl-font-size-h3, 13px); font-weight: var(--acl-font-weight-semibold); color: var(--acl-color-text-primary); white-space: nowrap; }
.acl-page-toolbar__commands, .acl-page-toolbar__settings { display: flex; align-items: center; gap: var(--acl-gap-xs); flex-wrap: wrap; }
.acl-page-toolbar__settings { margin-left: auto; }
.acl-toolbar-menu { display: inline-flex; align-items: center; }
</style>
