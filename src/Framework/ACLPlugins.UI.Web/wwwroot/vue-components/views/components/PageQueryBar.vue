<template>
  <div
    v-if="queryProperties && queryProperties.length > 0"
    class="acl-card acl-query-bar"
  >
    <!-- Query Fields Area -->
    <div
      :class="['acl-query-fields', { 'acl-query-fields--grid': isGridLayout }]"
      :style="fieldsAreaStyle"
    >
      <div
        v-for="qProp in queryProperties"
        :key="qProp.propertyName"
        :class="['acl-query-item', { 'acl-query-item--grid': isGridLayout }]"
        :style="getItemStyle(qProp)"
      >
        <span class="acl-query-label">
          {{ qProp.label }}:
          <span
            v-if="qProp.info || qProp.Info || qProp.tooltip || qProp.Tooltip"
            class="acl-info-trigger acl-info-trigger--query"
            tabindex="0"
            role="button"
            :aria-label="resolveInfoText(qProp)"
            @click.stop="onInfoClick($event, qProp)"
            @mouseenter="onInfoMouseEnter($event, qProp)"
            @mouseleave="onInfoMouseLeave()"
          >
            <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
          </span>
        </span>
        <template v-if="qProp.editorType === 'Dropdown' || qProp.editorType === 'Enum' || qProp.EditorType === 'Dropdown' || qProp.EditorType === 'Enum'">
          <fluent-dropdown
            :class="['acl-query-control', { 'acl-query-control--grid': isGridLayout }]"
            :style="isGridLayout ? 'flex: 1; min-width: 0; height: 26px;' : 'width: 140px; height: 26px;'"
            @change="(e) => { queryParams[qProp.propertyName] = e.target.value; if (qProp.searchOnEnter || qProp.SearchOnEnter) $emit('search'); }"
          >
            <fluent-listbox>
              <fluent-option value="" :selected="(queryParams[qProp.propertyName] ?? '') === ''">{{ t('-- 全部 --') }}</fluent-option>
              <fluent-option v-for="opt in (qProp.enumOptions || qProp.EnumOptions || dictCache[qProp.propertyName] || dictCache[qProp.propertyName?.charAt(0).toLowerCase() + qProp.propertyName?.slice(1)] || [])" :key="opt.value" :value="String(opt.value)" :selected="String(opt.value) === String(queryParams[qProp.propertyName] ?? '')">{{ opt.label || opt.Label }}</fluent-option>
            </fluent-listbox>
          </fluent-dropdown>
        </template>
        <template v-else-if="isBoolEditor(qProp)">
          <fluent-dropdown
            :class="['acl-query-control', { 'acl-query-control--grid': isGridLayout }]"
            :style="isGridLayout ? 'flex: 1; min-width: 0; height: 26px;' : 'width: 120px; height: 26px;'"
            @change="(e) => { queryParams[qProp.propertyName] = parseBoolQuery(e.target.value); if (qProp.searchOnEnter || qProp.SearchOnEnter) $emit('search'); }"
          >
            <fluent-listbox>
              <fluent-option value="" :selected="boolQueryValue(qProp) === ''">{{ t('-- 全部 --') }}</fluent-option>
              <fluent-option value="true" :selected="boolQueryValue(qProp) === 'true'">{{ t('是') }}</fluent-option>
              <fluent-option value="false" :selected="boolQueryValue(qProp) === 'false'">{{ t('否') }}</fluent-option>
            </fluent-listbox>
          </fluent-dropdown>
        </template>
        <template v-else-if="isDateEditor(qProp)">
          <fluent-text-input
            :type="dateInputType(qProp)"
            :class="['acl-query-control', { 'acl-query-control--grid': isGridLayout }]"
            :style="isGridLayout ? 'flex: 1; min-width: 0;' : 'width: 160px;'"
            :value="queryParams[qProp.propertyName] || ''"
            @input="(e) => queryParams[qProp.propertyName] = e.target.value"
            @keydown.enter.prevent="(qProp.searchOnEnter || qProp.SearchOnEnter) ? $emit('search') : null"
          ></fluent-text-input>
        </template>
        <template v-else-if="qProp.editorType === 'DateRange' || qProp.EditorType === 'DateRange' || qProp.editorType === 'DateTimeRange' || qProp.EditorType === 'DateTimeRange'">
          <div style="display: flex; gap: 4px; align-items: center; flex: 1; min-width: 0;">
            <fluent-text-input
              :type="(qProp.editorType === 'DateTimeRange' || qProp.EditorType === 'DateTimeRange') ? 'datetime-local' : 'date'"
              :style="isGridLayout ? 'flex: 1; min-width: 0;' : ((qProp.editorType === 'DateTimeRange' || qProp.EditorType === 'DateTimeRange') ? 'width: 175px;' : 'width: 130px;')"
              :value="queryParams[qProp.propertyName + '_start'] || ''"
              @input="(e) => queryParams[qProp.propertyName + '_start'] = e.target.value"
              @keydown.enter.prevent="(qProp.searchOnEnter || qProp.SearchOnEnter) ? $emit('search') : null"
            />
            <span class="acl-query-separator">{{ t('至') }}</span>
            <fluent-text-input
              :type="(qProp.editorType === 'DateTimeRange' || qProp.EditorType === 'DateTimeRange') ? 'datetime-local' : 'date'"
              :style="isGridLayout ? 'flex: 1; min-width: 0;' : ((qProp.editorType === 'DateTimeRange' || qProp.EditorType === 'DateTimeRange') ? 'width: 175px;' : 'width: 130px;')"
              :value="queryParams[qProp.propertyName + '_end'] || ''"
              @input="(e) => queryParams[qProp.propertyName + '_end'] = e.target.value"
              @keydown.enter.prevent="(qProp.searchOnEnter || qProp.SearchOnEnter) ? $emit('search') : null"
            />
          </div>
        </template>
        <template v-else>
          <fluent-text-input
            :value="queryParams[qProp.propertyName] || ''"
            :placeholder="t('请输入{0}...', qProp.label || t('检索条件'))"
            :class="['acl-query-control', { 'acl-query-control--grid': isGridLayout }]"
            :style="isGridLayout ? 'flex: 1; min-width: 0;' : 'width: 160px;'"
            @input="(e) => queryParams[qProp.propertyName] = e.target.value"
            @keydown.enter.prevent="(qProp.searchOnEnter || qProp.SearchOnEnter) ? $emit('search') : null"
          ></fluent-text-input>
        </template>
      </div>
    </div>

    <!-- Actions Area (Right Aligned) -->
    <div class="acl-query-actions" :style="actionsStyle">
      <fluent-button appearance="primary" class="acl-action-btn" @click="$emit('search')">
        <iconify-icon slot="start" icon="fluent:search-24-regular"></iconify-icon> {{ t('查询') }}
      </fluent-button>
      <fluent-button appearance="secondary" class="acl-action-btn" @click="$emit('reset')">
        <iconify-icon slot="start" icon="fluent:arrow-counterclockwise-24-regular"></iconify-icon> {{ t('重置查询') }}
      </fluent-button>
    </div>
  </div>
</template>

<script>
import '/_content/ACLPlugins.Core/vue-components/helpers/infoPopover.js';

export default {
  name: 'PageQueryBar',

  props: {
    queryProperties: {
      type: Array,
      default: () => []
    },
    queryParams: {
      type: Object,
      default: () => ({})
    },
    dictCache: {
      type: Object,
      default: () => ({})
    },
    columnDefinitions: {
      type: String,
      default: null
    }
  },
  emits: ['search', 'reset'],
  computed: {
    isGridLayout() {
      return !!this.columnDefinitions && String(this.columnDefinitions).trim().length > 0;
    },
    fieldsAreaStyle() {
      if (!this.isGridLayout) return null;
      return { gridTemplateColumns: this.columnDefinitions };
    },
    actionsStyle() {
      return {
        display: 'flex',
        gap: '6px',
        alignItems: 'center',
        marginLeft: 'auto',
        alignSelf: 'center',
        flexShrink: '0',
        whiteSpace: 'nowrap'
      };
    }
  },
  methods: {
    getItemStyle(qProp) {
      if (!this.isGridLayout) {
        return {
          display: 'flex',
          alignItems: 'center',
          gap: '6px',
          flexShrink: '0'
        };
      }
      const row = qProp?.row || qProp?.Row;
      const col = qProp?.column || qProp?.Column;
      const rowSpan = qProp?.rowSpan || qProp?.RowSpan;
      const colSpan = qProp?.colSpan || qProp?.ColSpan;

      const style = {
        display: 'flex',
        alignItems: 'center',
        gap: '6px',
        minWidth: '0'
      };

      if (row) {
        style.gridRowStart = row;
        if (rowSpan && rowSpan > 1) {
          style.gridRowEnd = `span ${rowSpan}`;
        }
      }
      if (col) {
        style.gridColumnStart = col;
        if (colSpan && colSpan > 1) {
          style.gridColumnEnd = `span ${colSpan}`;
        }
      } else if (colSpan && colSpan > 1) {
        style.gridColumn = `span ${colSpan}`;
      }

      return style;
    },
    resolveInfoText(qProp) {
      return qProp.info || qProp.Info || qProp.tooltip || qProp.Tooltip || '';
    },
    resolveInfoPlacement(qProp) {
      return qProp?.infoPlacement || qProp?.InfoPlacement || 'top';
    },
    onInfoClick(e, qProp) {
      e?.stopPropagation();
      const text = this.resolveInfoText(qProp);
      if (!text) return;
      window.AclInfoPopover?.toggle(e.currentTarget, text, this.resolveInfoPlacement(qProp));
    },
    onInfoMouseEnter(e, qProp) {
      const text = this.resolveInfoText(qProp);
      if (!text) return;
      window.AclInfoPopover?.onMouseEnter(e.currentTarget, text, this.resolveInfoPlacement(qProp));
    },
    onInfoMouseLeave() {
      window.AclInfoPopover?.onMouseLeave();
    },
    editorType(prop) {
      return prop?.editorType || prop?.EditorType || '';
    },
    isBoolEditor(prop) {
      const t = this.editorType(prop).toLowerCase();
      return t === 'bool' || t === 'switch' || t === 'checkbox';
    },
    isDateEditor(prop) {
      const t = this.editorType(prop);
      return t === 'Date' || t === 'DateTime' || t === 'Time';
    },
    dateInputType(prop) {
      const t = this.editorType(prop);
      if (t === 'DateTime') return 'datetime-local';
      if (t === 'Time') return 'time';
      return 'date';
    },
    boolQueryValue(prop) {
      const key = prop.propertyName || prop.PropertyName;
      const val = this.queryParams[key];
      if (val === true || val === 'true') return 'true';
      if (val === false || val === 'false') return 'false';
      return '';
    },
    parseBoolQuery(raw) {
      if (raw === 'true') return true;
      if (raw === 'false') return false;
      return '';
    }
  }
}
</script>

<style scoped>
.acl-query-label {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: var(--acl-font-size-base, 12px);
  font-weight: 500;
  color: var(--acl-color-text-secondary, #616161);
  white-space: nowrap;
  flex-shrink: 0;
  user-select: none;
}

.acl-info-trigger--query {
  display: inline-flex;
  align-items: center;
  cursor: help;
  color: var(--acl-color-text-secondary, #605e5c);
  transition: color 0.15s;
  line-height: 1;
  outline: none;
}
.acl-info-trigger--query:hover,
.acl-info-trigger--query:focus-visible {
  color: var(--acl-color-primary, #0078d4);
}
.acl-info-icon {
  font-size: 13px;
}

.acl-query-separator {
  font-size: var(--acl-font-size-base, 12px);
  color: var(--acl-color-text-secondary, #616161);
  white-space: nowrap;
}

.acl-query-bar {
  box-sizing: border-box;
  display: flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: space-between;
  flex-wrap: wrap;
  margin-bottom: 0;
  padding: var(--acl-padding-query, 4px 10px);
  gap: var(--acl-gap-md, 8px) var(--acl-gap-xl, 16px);
  background: var(--acl-color-bg-card, #ffffff);
  border-bottom: 1px solid var(--acl-color-border-light);
  position: relative;
  z-index: 50;
}

.acl-query-fields {
  display: flex;
  flex: 1 1 auto;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--acl-gap-md, 8px) var(--acl-gap-xl, 16px);
  min-width: 0;
}

.acl-query-fields--grid {
  display: grid;
  align-items: center;
  gap: var(--acl-gap-md, 8px) var(--acl-gap-xl, 16px);
}

fluent-listbox {
  background-color: var(--acl-color-bg-card, #ffffff) !important;
  z-index: 1000 !important;
}
</style>
