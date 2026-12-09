<template>
  <div v-if="keys.length" class="acl-selection-unavailable" :aria-label="t('不可用的已选值')">
    <div v-for="key in keys" :key="key">
      {{ t('{0}（不可用）', key) }}
      <fluent-button v-if="!lockedKeys.includes(key)" appearance="subtle" :disabled="disabled" @click="$emit('remove',key)">{{ t('移除该项') }}</fluent-button>
    </div>
  </div>
</template>
<script>
export default {
  name:'AclSelectionUnavailable',emits:['remove'],
  props:{keys:{type:Array,default:()=>[]},lockedKeys:{type:Array,default:()=>[]},disabled:Boolean}
};
</script>
