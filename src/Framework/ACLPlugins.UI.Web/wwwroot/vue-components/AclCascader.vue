<template>
  <Teleport to="body">
    <section
      v-if="visible"
      ref="overlay"
      class="acl-cascader"
      :style="overlayStyle"
      :aria-label="t('级联选择')"
      @mousedown.stop
      @click.stop
      @keydown.esc.stop="close">
      <p v-if="error" role="alert">{{ error }} <button type="button" @click="initialize">{{ t('重试') }}</button></p>
      <span v-if="loading">{{ t('加载中…') }}</span>
      <div class="levels">
        <div v-for="(rows,level) in levels" :key="level" class="level" role="group" :aria-label="t('第{0}级', level+1)">
          <div v-for="row in rows" :key="row.key" class="option">
            <AclFluentCheckbox v-if="multiple" :aria-label="t('选择{0}', row.label)" :checked="selectedKeys.includes(row.key)" :disabled="!canSelect(row)" @change="checked=>choose(row,checked)" />
            <fluent-radio v-else :aria-label="t('选择{0}', row.label)" :checked="selectedKeys.includes(row.key)" :disabled.attr="!canSelect(row) ? '' : null" @click.stop="choose(row,true)" />
            <button type="button" :disabled="!ready || loading || !!error" :aria-pressed="path[level]===row.nodeKey" @click="navigate(row,level)">{{ row.label }}{{ children(row).length ? ' ›' : '' }}</button>
          </div>
        </div>
      </div>
      <span v-if="ready && !loading && !items.length">{{ t('无可选节点') }}</span>
      <AclSelectionUnavailable :keys="unavailableKeys" :locked-keys="lockedKeys" :disabled="!ready || loading || !!error" @remove="removeUnavailable" />
      <footer><span>{{ t('已选 {0} 项', selectedKeys.length) }}</span><button type="button" @click="close">{{ t('取消') }}</button><button type="button" :disabled="!ready || loading || !!error" @click="confirm">{{ t('确定') }}</button></footer>
    </section>
  </Teleport>
</template>
<script>
import AclSelectionUnavailable from './AclSelectionUnavailable.vue';
import selectionPickerSession from './helpers/selectionPickerSession.js';
import { createFloatingOverlayMixin } from './helpers/floatingOverlay.js';
import AclFluentCheckbox from './AclFluentCheckbox.vue';
import { cyclicTreeError, incompleteTreeError, needsCompleteTree } from './helpers/cascaderErrors.js';
export default {
  name:'AclCascader',
  mixins:[selectionPickerSession, createFloatingOverlayMixin({ minWidth: 0, maxWidth: 720 })],
  components:{AclSelectionUnavailable,AclFluentCheckbox},
  data:()=>({path:[]}),
  computed:{
    levels(){
      const ids=new Set(this.items.map(row=>row.nodeKey));
      const levels=[this.items.filter(row=>!ids.has(row.parentNodeKey))];
      for(const id of this.path){const rows=this.items.filter(row=>row.parentNodeKey===id);if(!rows.length)break;levels.push(rows);}
      return levels;
    }
  },
  watch:{items(){this.restorePath();}},
  methods:{
    children(row){return this.items.filter(child=>child.parentNodeKey===row.nodeKey);},
    canSelect(row){return this.ready && !this.loading && !this.error && row.selectable!==false && (!this.mustBeLeaf || row.isLeaf===true);},
    navigate(row,level){if(!this.ready || this.loading || this.error)return;this.path=[...this.path.slice(0,level),row.nodeKey];if(!this.children(row).length && this.canSelect(row))this.choose(row,true);},
    choose(row,checked){if(!this.canSelect(row))return;this.toggle(row,checked);if(!this.multiple && checked)this.confirm();},
    async loadPage(version=this._version){
      await selectionPickerSession.methods.loadPage.call(this,version);
      if(version!==this._version)return;
      if(!this.error && needsCompleteTree(this.definition, this.coversAll)){this.error=incompleteTreeError(this.t);this.ready=false;}
    },
    restorePath(){
      this.path=[];
      const nodes=new Map(this.items.map(row=>[row.nodeKey,row]));
      let row=this.items.find(row=>this.selectedKeys.includes(row.key));const visited=new Set();
      while(row){if(visited.has(row.nodeKey)){this.error=cyclicTreeError(this.t);this.ready=false;this.path=[];return;}visited.add(row.nodeKey);this.path.unshift(row.nodeKey);row=nodes.get(row.parentNodeKey);}
    },
  }
};
</script>
<style scoped>
.acl-cascader{position:fixed;z-index:calc(var(--acl-dialog-z-index, 100000) + 20);max-width:85vw;background:var(--acl-color-bg-card);color:var(--acl-color-text-primary);border:1px solid var(--acl-color-border);border-radius:var(--acl-btn-border-radius);padding:var(--acl-gap-md);box-shadow:var(--acl-context-menu-shadow)}
.levels{display:flex;overflow:auto}.level{min-width:140px;max-height:260px;overflow:auto;border-right:1px solid var(--acl-color-border-light)}.option{display:flex;align-items:center}.option button{flex:1;text-align:left;border:0;background:transparent;color:inherit;padding:var(--acl-gap-md);white-space:nowrap}.option button[aria-pressed=true]{background:var(--acl-color-bg-selected);color:var(--acl-color-primary)}footer{display:flex;gap:var(--acl-gap-md);margin-top:var(--acl-gap-md)}footer span{flex:1}
</style>

