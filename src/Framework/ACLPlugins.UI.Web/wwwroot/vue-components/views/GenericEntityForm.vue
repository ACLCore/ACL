<template>
  <EntityFormModal 
    :visible="visible"
    :entity-name="entityName"
    :ui-config="uiConfig"
    :initial-data="initialData"
    @update:visible="$emit('update:visible', $event)"
    @saved="$emit('saved')"
  />
</template>

<script>
import EntityFormModal from './EntityFormModal.vue';

export default {
  name: 'GenericEntityForm',
  components: { EntityFormModal },
  props: ['visible', 'entityName', 'uiConfig', 'initialData'],
  emits: ['update:visible', 'saved']
}
</script>
