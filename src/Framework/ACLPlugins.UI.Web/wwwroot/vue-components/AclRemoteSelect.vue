<template>
  <Teleport to="body">
    <section
      v-if="visible"
      ref="overlay"
      class="acl-remote-select"
      :style="overlayStyle"
      :aria-label="t('下拉选择')"
      @mousedown.stop
      @click.stop
      @keydown.esc.stop="close">
      <form @submit.prevent="search">
        <fluent-text-input
          ref="search"
          class="acl-remote-select__search"
          :value="keyword"
          :aria-label="t('关键词')"
          :placeholder="t('输入关键词')"
          @input="onKeyword"
          @keydown.enter.prevent="search"
        ></fluent-text-input>
        <fluent-button appearance="primary" type="button" @click="search">{{ t('查询') }}</fluent-button>
      </form>
      <p v-if="error" class="acl-remote-select__error" role="alert">
        <span>{{ error }}</span>
        <fluent-button appearance="secondary" type="button" @click="initialize">{{ t('重试') }}</fluent-button>
      </p>
      <fluent-listbox class="acl-remote-select__list" :aria-label="t('候选项')">
        <fluent-option
          v-for="row in items"
          :key="row.key"
          :value="String(row.key)"
          :selected="selectedKeys.includes(row.key)"
          :disabled.attr="optionDisabled(row) ? '' : null"
          @click.stop="choose(row, !selectedKeys.includes(row.key))"
        >{{ row.label }}</fluent-option>
      </fluent-listbox>
      <span v-if="ready && !loading && !items.length" class="acl-remote-select__empty">{{ t('无匹配项') }}</span>
      <AclTablePager v-if="!coversAll" :page-index="page" :page-size="pageSize" :total="total" @page-change="handlePageChange" />
      <AclSelectionUnavailable :keys="unavailableKeys" :locked-keys="lockedKeys" :disabled="!ready || loading || !!error" @remove="removeUnavailable" />
      <footer>
        <span>{{ t('已选 {0} 项', selectedKeys.length) }}</span>
        <fluent-button appearance="secondary" type="button" @click="close">{{ t('取消') }}</fluent-button>
        <fluent-button appearance="primary" type="button" :disabled="!ready || loading || !!error" @click="confirm">{{ t('确定') }}</fluent-button>
      </footer>
    </section>
  </Teleport>
</template>
<script>
import AclSelectionUnavailable from './AclSelectionUnavailable.vue';
import selectionPickerSession from './helpers/selectionPickerSession.js';
import { createFloatingOverlayMixin } from './helpers/floatingOverlay.js';
import AclTablePager from './AclTablePager.vue';
// Lookup, dropdown and cascader share request, restore and selection lifecycle.
export default {
  name:'AclRemoteSelect',
  mixins:[selectionPickerSession, createFloatingOverlayMixin({ minWidth: 380, maxWidth: 520 })],
  components:{AclSelectionUnavailable,AclTablePager},
  beforeUnmount(){clearTimeout(this._searchTimer);},
  methods:{
    optionDisabled(row){return !this.ready || this.loading || !!this.error || row.selectable===false || (this.mustBeLeaf && row.isLeaf!==true);},
    onKeyword(event){this.keyword=event.target.value;this.scheduleSearch();},
    scheduleSearch(){clearTimeout(this._searchTimer);this._searchTimer=setTimeout(()=>{if(this.visible)this.search();},250);},
    choose(row,checked){this.toggle(row,checked);if(!this.multiple && checked && row.selectable!==false && (!this.mustBeLeaf || row.isLeaf===true))this.confirm();}
  }
};
</script>
<style scoped>
.acl-remote-select {
  position: fixed;
  z-index: calc(var(--acl-dialog-z-index, 100000) + 20);
  max-width: min(520px, 92vw);
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: var(--acl-gap-md);
  padding: var(--acl-gap-md);
  background: var(--acl-color-bg-card);
  color: var(--acl-color-text-primary);
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-control-border-radius);
  box-shadow: var(--acl-context-menu-shadow);
  overflow: hidden;
}
form, footer {
  display: flex;
  align-items: center;
  gap: var(--acl-gap-md);
  flex-shrink: 0;
}
.acl-remote-select__search { flex: 1; min-width: 0; }
footer span {
  flex: 1;
  min-width: 0;
  font-size: var(--acl-font-size-base);
  color: var(--acl-color-text-secondary);
}
.acl-remote-select__list {
  width: 100%;
  min-height: 0;
  max-height: 220px;
  overflow: auto;
}
.acl-remote-select__empty,
.acl-remote-select__error {
  font-size: var(--acl-font-size-base);
  color: var(--acl-color-text-secondary);
}
.acl-remote-select__error {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--acl-gap-md);
  margin: 0;
}
</style>

