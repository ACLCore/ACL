<template>
  <transition name="fade-slide">
    <div v-if="children && children.length > 0 && (hasParent || showWhenUnselected)" class="acl-card acl-tabs-card" style="flex: 1 1 0; min-height: 0; display: flex; flex-direction: column; overflow: hidden;">
      <!-- Tab 页签头 -->
      <div class="acl-tab-header-bar">
        <button 
          v-for="(child, idx) in children" 
          :key="tabKey(child, idx)" 
          :class="['acl-tab-btn', { 'is-active': activeTabIndex === idx }]"
          @click="selectTab(idx)">
          {{ child.label }}
        </button>
      </div>

      <!-- Tab 面板内容区 -->
      <div class="acl-tab-body">
        <div 
          v-for="(child, idx) in children" 
          :key="tabKey(child, idx)" 
          v-show="activeTabIndex === idx" 
          class="acl-tab-panel-fill">
          <AclAttachments
            v-if="isAttachments(child)"
            :owner-type="parentEntityName"
            :owner-id="parentId" />
          <AclPageRenderer
            v-else-if="isPart(child) && partId(child)"
            :entity-name="child.viewCode"
            :record-id="partId(child)"
            :context="partContext(child)"
            :suppress-child-panel="suppressChildPanel"
            @saved="$emit('saved')" />
          <div v-else-if="isPart(child)" class="acl-layout-empty">暂无关联内容</div>
          <PageLayoutPanel
            v-else-if="isPanel(child)"
            :script-url="child.scriptUrl"
            :panel-key="child.panelKey || ''"
            :entity-name="parentEntityName"
            :selection="panelSelection" />
          <AclPageRenderer
            v-else
            :entity-name="childViewKey(child)"
            :parent-id="parentId"
            :parent-field="child.parentField || (parentEntityName + 'Id')"
            :parent-entity-name="parentEntityName"
            :row-filter="child.rowFilter || null"
            :suppress-child-panel="true"
            @row-selected="id => $emit('row-selected', { childProperty: child.propertyName, id })" />
        </div>
      </div>
    </div>
  </transition>
</template>

<script>
import { defineAsyncComponent } from 'vue';
import { partRecordId, pickField } from '../helpers/viewPageMode.js';
import AclAttachments from './AclAttachments.vue';
import PageLayoutPanel from './PageLayoutPanel.vue';

export default {
  name: 'PageChildTabs',
  components: {
    AclPageRenderer: defineAsyncComponent(() => import('../AclPageRenderer.vue')),
    AclAttachments,
    PageLayoutPanel
  },
  props: {
    children: {
      type: Array,
      default: () => []
    },
    parentId: {
      type: [Number, String],
      default: null
    },
    parentEntityName: {
      type: String,
      required: true
    },
    masterRow: {
      type: Object,
      default: null
    },
    suppressChildPanel: {
      type: Boolean,
      default: false
    },
    showWhenUnselected: {
      type: Boolean,
      default: false
    }
  },
  emits: ['row-selected', 'saved', 'active-tab'],
  data() {
    return {
      activeTabIndex: 0
    }
  },
  computed: {
    hasParent() {
      const id = this.parentId;
      return id !== null && id !== undefined && id !== '' && id !== 0 && id !== '0';
    },
    panelSelection() {
      return { __master__: this.parentId, __masterRow__: this.masterRow };
    }
  },
  mounted() {
    this.emitActive();
  },
  methods: {
    selectTab(idx) {
      this.activeTabIndex = idx;
      this.emitActive();
    },
    emitActive() {
      const child = this.children[this.activeTabIndex];
      this.$emit('active-tab', child?.propertyName || child?.PropertyName || '');
    },
    tabKey(child, idx) {
      return child.key || child.propertyName || child.viewCode || idx;
    },
    childViewKey(child) {
      return child?.viewCode || child?.ViewCode || child?.childEntityName || child?.ChildEntityName || '';
    },
    isAttachments(child) {
      return String(child?.kind || child?.Kind || '').toLowerCase() === 'attachments';
    },
    isPart(child) {
      return String(child?.kind || '').toLowerCase() === 'part';
    },
    isPanel(child) {
      return String(child?.kind || '').toLowerCase() === 'panel';
    },
    partId(child) {
      const bind = child.bindField || child.BindField || 'Id';
      const fromRow = partRecordId(this.masterRow, bind);
      if (fromRow) return fromRow;
      if (String(bind).toLowerCase() === 'id') return this.parentId;
      return null;
    },
    partContext(child) {
      const fields = child.passFields || [];
      const ctx = {};
      fields.forEach(f => {
        const val = pickField(this.masterRow, f);
        if (val !== undefined) ctx[f] = val;
      });
      return ctx;
    }
  }
}
</script>

<style scoped>
.fade-slide-enter-active,
.fade-slide-leave-active {
  transition: opacity 0.16s ease, transform 0.16s ease;
}

.fade-slide-enter-from,
.fade-slide-leave-to {
  opacity: 0;
  transform: translateY(4px);
}

@media (prefers-reduced-motion: reduce) {
  .fade-slide-enter-active,
  .fade-slide-leave-active {
    transition: none;
  }
}

.acl-tabs-card {
  margin-top: 4px;
  background: #ffffff;
  border-radius: var(--acl-card-border-radius, 4px);
  border: 1px solid var(--acl-color-border-light, #e8e8e8);
}

.acl-tab-header-bar {
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 0 8px;
  height: 32px;
  background: #fafafa;
  border-bottom: 1px solid var(--acl-color-border-light, #e8e8e8);
  flex-shrink: 0;
}

.acl-tab-btn {
  border: none;
  background: transparent;
  padding: 6px 14px;
  font-size: 12px;
  font-weight: 500;
  color: #666666;
  cursor: pointer;
  border-bottom: 1px solid transparent;
  transition: all 0.2s ease;
  outline: none;
}

.acl-tab-btn:hover {
  color: var(--acl-color-primary, #0078d4);
}

.acl-tab-btn.is-active {
  color: var(--acl-color-primary, #0078d4);
  font-weight: 600;
  border-bottom-color: var(--acl-color-primary, #0078d4);
  background: #ffffff;
}

.acl-tab-body {
  flex: 1 1 0;
  min-height: 0;
  height: 0;
  display: flex;
  flex-direction: column;
  position: relative;
  overflow: hidden;
}

.acl-tab-panel-fill {
  flex: 1 1 0;
  height: 100%;
  min-height: 0;
  display: flex;
  flex-direction: column;
  box-sizing: border-box;
  overflow: hidden;
}

.acl-layout-empty {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--acl-color-text-secondary, #909399);
  font-size: 12px;
}
</style>
