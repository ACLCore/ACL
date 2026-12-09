<template>
  <div class="acl-filter-content" style="padding: 12px; width: 230px; background: #ffffff; border: 1px solid #e1e1e1; border-radius: 6px; box-shadow: 0 4px 16px rgba(0,0,0,0.15); font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;">
    <!-- Search Box -->
    <div style="margin-bottom: 8px;">
      <input
        v-model="searchText"
        type="text"
        placeholder="搜索..."
        style="width: 100%; height: 28px; padding: 2px 8px; font-size: 12px; border: 1px solid #ccc; border-radius: 4px; box-sizing: border-box; outline: none; transition: border-color 0.2s;"
        @input="onSearch"
      />
    </div>

    <!-- Checkbox List -->
    <div style="max-height: 180px; overflow-y: auto; margin-bottom: 10px; border: 1px solid #eee; border-radius: 4px; padding: 4px; background: #fafafa;">
      <div v-if="filteredList.length > 0">
        <!-- Select All Checkbox -->
        <label style="display: flex; align-items: center; padding: 4px 6px; border-bottom: 1px solid #e5e5e5; margin-bottom: 4px; cursor: pointer; user-select: none;">
          <input
            type="checkbox"
            :checked="isAllChecked"
            :indeterminate.prop="isIndeterminate"
            style="margin-right: 6px; cursor: pointer;"
            @change="toggleSelectAll"
          />
          <span style="font-size: 12px; font-weight: 600; color: #333;">(全选)</span>
        </label>

        <!-- Individual Option Checkboxes -->
        <div v-for="(item, idx) in filteredList" :key="idx" style="padding: 3px 6px;">
          <label style="display: flex; align-items: center; font-size: 12px; color: #444; cursor: pointer; user-select: none;">
            <input
              type="checkbox"
              v-model="item.checked"
              style="margin-right: 6px; cursor: pointer;"
              @change="updateSelectState"
            />
            <span style="white-space: nowrap; text-overflow: ellipsis; overflow: hidden; flex: 1;" :title="item.label">
              {{ item.label }}
            </span>
          </label>
        </div>
      </div>
      <div v-else style="font-size: 12px; color: #999; text-align: center; padding: 16px;">
        无匹配项
      </div>
    </div>

    <!-- Action Buttons -->
    <div style="display: flex; justify-content: flex-end; gap: 8px;">
      <button
        type="button"
        style="height: 26px; padding: 0 14px; font-size: 12px; background: #0078d4; color: #ffffff; border: none; border-radius: 4px; cursor: pointer; font-weight: 500; transition: background 0.2s;"
        @click="confirmFilter"
      >
        确认
      </button>
      <button
        type="button"
        style="height: 26px; padding: 0 14px; font-size: 12px; background: #f3f2f1; color: #333333; border: 1px solid #d1d1d1; border-radius: 4px; cursor: pointer; font-weight: 500; transition: background 0.2s;"
        @click="resetFilter"
      >
        重置
      </button>
    </div>
  </div>
</template>

<script>
import { getEnumLabel } from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnSchema.js';

export default {
  name: 'AclColumnFilter',
  props: {
    params: Object
  },
  data() {
    return {
      searchText: '',
      allValues: [],
      filteredList: [],
      isAllChecked: false,
      isIndeterminate: false,
      option: null
    };
  },
  watch: {
    params: {
      immediate: true,
      handler() {
        this.initData();
      }
    }
  },
  methods: {
    initData() {
      if (!this.params) return;
      const { $table, column } = this.params;
      const { fullData } = $table.getTableData();
      this.option = column.filters[0];
      const selectedVals = (this.option && this.option.data && this.option.data.vals) || [];

      // 去重提取唯一列数据值
      const valueMap = new Map();
      (fullData || []).forEach(row => {
        let val = row[column.property];
        if (val === undefined && column.property) {
          const camel = column.property.charAt(0).toLowerCase() + column.property.slice(1);
          const pascal = column.property.charAt(0).toUpperCase() + column.property.slice(1);
          val = row[camel] !== undefined ? row[camel] : row[pascal];
        }
        let label = val;

        // 如果列配置了 formatter，进行翻译 (如枚举或字典翻译)
        if (typeof column.formatter === 'function') {
          label = column.formatter({ cellValue: val, row, column });
        }

        if (val === null || val === undefined) {
          val = '';
          label = '(空)';
        } else {
          const enumOptions = (column.params && column.params.enumOptions)
            || (column.filterRender && column.filterRender.enumOptions)
            || (this.params && this.params.enumOptions);
          if (enumOptions && enumOptions.length) {
            const translated = getEnumLabel(column.property, val, {
              propertyName: column.property,
              enumOptions
            });
            if (translated) label = translated;
          }
          val = String(val);
          label = String(label || val);
        }

        if (!valueMap.has(val)) {
          valueMap.set(val, {
            value: val,
            label: label,
            checked: selectedVals.includes(val)
          });
        }
      });

      this.allValues = Array.from(valueMap.values());
      this.onSearch();
    },
    onSearch() {
      const q = (this.searchText || '').trim().toLowerCase();
      if (!q) {
        this.filteredList = [...this.allValues];
      } else {
        this.filteredList = this.allValues.filter(item =>
          item.label.toLowerCase().includes(q) || item.value.toLowerCase().includes(q)
        );
      }
      this.updateSelectState();
    },
    toggleSelectAll(e) {
      const checked = e.target ? e.target.checked : !this.isAllChecked;
      this.filteredList.forEach(item => {
        item.checked = checked;
      });
      this.updateSelectState();
    },
    updateSelectState() {
      if (!this.filteredList.length) {
        this.isAllChecked = false;
        this.isIndeterminate = false;
        return;
      }
      const checkedCount = this.filteredList.filter(item => item.checked).length;
      this.isAllChecked = checkedCount === this.filteredList.length;
      this.isIndeterminate = checkedCount > 0 && checkedCount < this.filteredList.length;
    },
    confirmFilter(evnt) {
      if (!this.option || !this.params) return;
      const checkedVals = this.allValues.filter(item => item.checked).map(item => item.value);
      this.option.data.vals = checkedVals;
      const isChecked = checkedVals.length > 0;
      this.option.checked = isChecked;
      
      const { $panel, $table } = this.params;
      if ($panel) {
        $panel.changeOption(evnt || new Event('click'), isChecked, this.option);
      }
      // saveFilterPanelByEvent 是 $table 上的方法（非 $panel）
      if ($table && typeof $table.saveFilterPanelByEvent === 'function') {
        $table.saveFilterPanelByEvent(evnt || new Event('click'));
      } else if ($panel && typeof $panel.confirmFilter === 'function') {
        // 最终 fallback: 传入 event 避免触发废弃警告
        $panel.confirmFilter(evnt || new Event('click'));
      }
    },
    resetFilter(evnt) {
      this.allValues.forEach(item => { item.checked = false; });
      this.searchText = '';
      if (this.option && this.option.data) {
        this.option.data.vals = [];
        this.option.checked = false;
      }
      const { $panel, $table } = this.params;
      // resetFilterPanelByEvent 是 $table 上的方法（非 $panel）
      if ($table && typeof $table.resetFilterPanelByEvent === 'function') {
        $table.resetFilterPanelByEvent(evnt || new Event('click'));
      } else if ($panel && typeof $panel.resetFilter === 'function') {
        $panel.resetFilter(evnt || new Event('click'));
      }
    }
  }
};
</script>
