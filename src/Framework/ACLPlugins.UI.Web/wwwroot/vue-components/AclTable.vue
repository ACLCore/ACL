<template>
  <div class="acl-table-container" :style="{ '--acl-table-row-height': rowHeight + 'px', '--acl-table-header-height': headerHeight + 'px' }">
    <div v-if="$slots.toolbar" class="acl-table-toolbar">
      <slot name="toolbar"></slot>
    </div>
    
    <div class="acl-vxe-wrapper" @contextmenu="handleHeaderContextMenu">
      <vxe-table
        ref="vxeTableRef"
        v-bind="$attrs"
        border
        keep-source
        show-header-overflow
        show-overflow
        header-align="left"
        size="mini"
        height="100%"
        auto-resize
        :loading="loading"
        :column-config="resolvedColumnConfig"
        :row-config="resolvedRowConfig"
        :cell-config="resolvedCellConfig"
        :header-row-config="resolvedHeaderRowConfig"
        :header-cell-config="resolvedHeaderCellConfig"
        :edit-config="resolvedEditConfig"
        :scroll-y="resolvedScrollY"
        :scroll-x="resolvedScrollX"
        :seq-config="resolvedSeqConfig"
        :row-drag-config="resolvedRowDragConfig"
        :tree-config="resolvedTreeConfig"
        :row-style="resolvedRowStyle"
        :cell-style="resolvedCellStyle"
        :header-cell-style="resolvedHeaderCellStyle"
        :data="currentData"
        :span-method="resolvedSpanMethod"
        @current-change="$emit('current-change', $event)"
        @cell-click="$emit('cell-click', $event)"
        @cell-dblclick="$emit('cell-dblclick', $event)"
        @edit-actived="$emit('edit-actived', $event)"
        @sort-change="handleSortChange"
        @filter-change="$emit('filter-change', $event)"
        @column-resizable-change="handleResizableChange"
        @row-dragover="handleRowDragOver"
        @row-dragend="handleRowDragEnd"
        @toggle-tree-expand="$emit('toggle-tree-expand', $event)"
        class="acl-vxe-table">
        
        <!-- Native VXE Loading Slot Customization (Fluent Progress Ring Style) -->
        <template #loading>
          <div class="acl-native-loading-box">
            <fluent-spinner></fluent-spinner>
            <span class="acl-loading-text">{{ t(loadingText || '数据正在加载中，请稍候...') }}</span>
          </div>
        </template>

        <!-- Sequence column (永远固定在最左侧第一列；TreeGrid 时展开图标挂在此列最前) -->
        <vxe-column
          v-if="showSeqColumn"
          type="seq"
          title=""
          fixed="left"
          :width="seqColumnWidth"
          :align="treeExpandOnSeq ? 'left' : 'center'"
          :header-align="treeExpandOnSeq ? 'left' : 'center'"
          :tree-node="treeExpandOnSeq"
          :drag-sort="effectiveRowDrag"
          class-name="col--seq"
          header-class-name="col--seq">
          <template #header></template>
        </vxe-column>

        <!-- Checkbox selection column (固定在左侧第二列) -->
        <vxe-column
          v-if="showCheckbox"
          fixed="left"
          width="50"
          align="center"
          header-align="center"
          class-name="col--checkbox"
          header-class-name="col--checkbox">
          <template #header>
            <AclFluentCheckbox v-if="selectionMode !== 'single'" aria-label="全选行" :checked="isAllChecked" :indeterminate="isPartiallyChecked" :disabled="!selectableRows.length" @change="toggleSelectAll" />
          </template>
          <template #default="{ row }">
            <fluent-radio v-if="selectionMode === 'single'" :checked="!!row._checked" :disabled.attr="!canSelectRow(row) ? '' : null" aria-label="选择行" @click.stop="toggleSelectRow(row, true)" />
            <AclFluentCheckbox v-else :checked="!!row._checked" :disabled="!canSelectRow(row)" @change="(checked) => toggleSelectRow(row, checked)" />
          </template>
        </vxe-column>

        <!-- Schema / Blazor columns (单一列内核，Vue 列表页与 Blazor 共用) -->
        <template v-for="(col, colIdx) in schemaColumns" :key="(col.field || col.propertyName || 'col') + '-' + colIdx">
          <vxe-column
            v-if="columnKind(col) === 'bool'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            align="center"
            header-align="center"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            class-name="col--bool"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :edit-render="col.editRender">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <AclFluentCheckbox
                :aria-label="columnTitle(col)"
                :checked="isBoolChecked(row, col.propertyName)"
                :disabled="isReadonly(col, row)"
                @change="(checked) => setRowBoolValue(row, col.propertyName, checked)" />
            </template>
            <template #edit="{ row }">
              <AclFluentCheckbox
                :aria-label="columnTitle(col)"
                :checked="isBoolChecked(row, col.propertyName)"
                :disabled="isReadonly(col, row)"
                @change="(checked) => setRowBoolValue(row, col.propertyName, checked)" />
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'image'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            align="center"
            header-align="center"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :sortable="false"
            :edit-render="col.editRender">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <img
                v-if="getRowValue(row, col.propertyName)"
                :src="getRowValue(row, col.propertyName)"
                alt=""
                class="acl-grid-thumb"
                @error="$event.target.style.visibility='hidden'" />
            </template>
            <template #edit="{ row }">
              <input
                v-if="!isReadonly(col, row)"
                class="vxe-default-input acl-cell-editor"
                type="text"
                :value="getRowValue(row, col.propertyName)"
                @input="setRowValue(row, col.propertyName, $event.target.value)"
                placeholder="图片 URL" />
              <img
                v-else-if="getRowValue(row, col.propertyName)"
                :src="getRowValue(row, col.propertyName)"
                alt=""
                class="acl-grid-thumb" />
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'dropdown'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :params="col.vxeParams"
            :edit-render="col.editRender">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <template v-if="col.editorType === 'Dropdown' || col.editorType === 'Enum'">
                <template v-if="col.isMultiSelect">
                  <div class="acl-table-badge-wrap">
                    <fluent-badge v-for="val in getSplitValues(getRowValue(row, col.propertyName))" :key="val" appearance="tint">
                      {{ getEnumLabel(col.propertyName, val, col) }}
                    </fluent-badge>
                  </div>
                </template>
                <span v-else>{{ getEnumLabel(col.propertyName, getRowValue(row, col.propertyName), col) }}</span>
              </template>
              <span v-else class="acl-memo-preview">{{ getRowValue(row, col.propertyName) }}</span>
            </template>
            <template #edit="{ row }">
              <template v-if="!isReadonly(col, row)">
                <div v-if="col.editorType === 'Dropdown' || col.editorType === 'Enum'" class="acl-editor-overlay">
                  <select
                    v-if="!col.isMultiSelect"
                    v-focus
                    class="vxe-default-select acl-cell-editor"
                    :value="getDropdownCellValue(row, col)"
                    @change="onDropdownCellChange(row, col, $event)">
                    <option value="">{{ t('-- 请选择 --') }}</option>
                    <option v-for="opt in getEnumOptions(col)" :key="opt.value" :value="opt.value">{{ opt.label }}</option>
                  </select>
                  <AclMultiSelect
                    v-else
                    :model-value="getRowValue(row, col.propertyName)"
                    @update:model-value="setRowValue(row, col.propertyName, $event)"
                    :options="getEnumOptions(col)"
                    :multiple="true"
                    :placeholder="t('选择类型...')" />
                </div>
                <div v-else class="acl-editor-overlay acl-editor-overlay--memo">
                  <textarea
                    v-focus
                    class="vxe-default-textarea acl-cell-editor"
                    :value="getRowValue(row, col.propertyName)"
                    @input="setRowValue(row, col.propertyName, $event.target.value)"></textarea>
                </div>
              </template>
              <template v-else>
                <span v-if="col.editorType === 'Dropdown' || col.editorType === 'Enum'">{{ getEnumLabel(col.propertyName, getRowValue(row, col.propertyName), col) }}</span>
                <span v-else class="acl-memo-preview">{{ getRowValue(row, col.propertyName) }}</span>
              </template>
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'selection'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="columnSortable(col)"
            :show-overflow="false"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :class-name="col.className">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <AclSelectionInput
                :selection="col.selection"
                :model-value="getRowValue(row, col.propertyName)"
                :host-row="row"
                :transport="selectionTransport()"
                :load-selection-field="loadSelectionField"
                :disabled="isSelectionDisabled(col, row)"
                @mousedown.stop @click.stop @dblclick.stop @keydown.stop
                @selection-change="edit => applySelectionEdit(row, col, edit)" />
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'tag'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="col.align || 'center'"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <fluent-badge appearance="tint" class="acl-table-tag">{{ getRowValue(row, col.propertyName) }}</fluent-badge>
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'custom'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="false"
            :show-overflow="false"
            :edit-render="col.editRender"
            :class-name="col.className">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <component
                v-if="customCellOf(col)"
                :is="customCellOf(col)"
                :row="row"
                :col="col"
                mode="display"
                :disabled="isReadonly(col, row)"
                @open-record="(options) => $emit('open-record', { row, options })"
                @change="(field, val) => setRowValue(row, field, val)" />
              <span v-else>{{ getRowValue(row, col.propertyName) }}</span>
            </template>
            <template #edit="{ row }">
              <component
                v-if="customCellOf(col) && !isReadonly(col, row)"
                :is="customCellOf(col)"
                :row="row"
                :col="col"
                mode="edit"
                @open-record="(options) => $emit('open-record', { row, options })"
                @change="(field, val) => setRowValue(row, field, val)" />
              <div v-else class="acl-cell-readonly">{{ getRowValue(row, col.propertyName) }}</div>
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'code'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :class-name="col.className">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <span class="acl-table-code">{{ getRowValue(row, col.propertyName) }}</span>
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'link'"
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :class-name="col.className">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <a
                v-if="resolveCellLink(row, col)"
                class="acl-table-link"
                :href="resolveCellLink(row, col)"
                @click="onCellLinkClick(row, col, $event)">
                {{ formatCellDisplay(getRowValue(row, col.propertyName), col) }}
              </a>
              <span v-else>{{ formatCellDisplay(getRowValue(row, col.propertyName), col) }}</span>
            </template>
          </vxe-column>

          <vxe-column
            v-else-if="columnKind(col) === 'actions'"
            :field="col.field || ('actions-' + colIdx)"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col) || '操作'"
            :fixed="col.fixed || null"
            :width="col.width || 80"
            :align="col.align || 'center'"
            :class-name="col.className">
            <template #default="{ row, rowIndex }">
              <div class="acl-table-actions">
                <fluent-button
                  v-for="act in (col.actions || [])"
                  :key="act.action"
                  :appearance="actionAppearance(act)"
                  size="small"
                  :title="act.tooltip || act.text"
                  :disabled="isActionDisabled(act, row, rowIndex)"
                  :class="['acl-table-action-btn', act.type === 'danger' ? 'is-danger' : '', act.type === 'icon' ? 'is-icon' : '']"
                  @click.stop="!(isActionDisabled(act, row, rowIndex)) && (onActionClick(act.action, row, rowIndex))">
                  <iconify-icon v-if="act.icon" :icon="act.icon" class="acl-table-action-icon"></iconify-icon>
                  <span v-if="act.text">{{ act.text }}</span>
                </fluent-button>
              </div>
            </template>
          </vxe-column>

          <vxe-column
            v-else
            :field="col.propertyName"
            :tree-node="isSchemaTreeNode(col)"
            :title="columnTitle(col)"
            :fixed="col.fixed || null"
            :width="resolveWidth(col)"
            :min-width="resolveMinWidth(col)"
            :align="columnAlign(col)"
            :sortable="columnSortable(col)"
            :filters="col.filters"
            :filter-render="col.filterRender"
            :edit-render="col.editRender"
            :class-name="col.className">
            <template #header>
              <div class="acl-table-header-content">
                <span class="acl-table-header-title">{{ columnTitle(col) }}</span>
                <span
                  v-if="col.tooltip"
                  class="acl-info-trigger acl-info-trigger--header"
                  tabindex="0"
                  role="button"
                  :aria-label="col.tooltip"
                  @click.stop="onInfoClick($event, col)"
                  @mouseenter="onInfoMouseEnter($event, col)"
                  @mouseleave="onInfoMouseLeave()">
                  <iconify-icon icon="fluent:info-16-regular" class="acl-info-icon"></iconify-icon>
                </span>
              </div>
            </template>
            <template #default="{ row }">
              <span :class="col.className === 'code-font' ? 'acl-table-code-font' : ''">{{ formatCellDisplay(getRowValue(row, col.propertyName), col) }}</span>
            </template>
            <template #edit="{ row }">
              <div v-if="!isReadonly(col, row)" class="acl-editor-overlay">
                <input
                  v-focus
                  class="vxe-default-input acl-cell-editor"
                  :type="cellInputType(col)"
                  :value="formatCellInputValue(getRowValue(row, col.propertyName), col)"
                  :placeholder="col.placeholder || ''"
                  :min="col.min"
                  :max="col.max"
                  @input="onTextInput(row, col, $event)"
                  @keydown.enter.stop
                  @keydown.tab.stop />
              </div>
              <div v-else class="acl-cell-readonly">
                {{ formatCellDisplay(getRowValue(row, col.propertyName), col) }}
              </div>
            </template>
          </vxe-column>
        </template>

        <!-- Pass through extra default slots (custom vxe-column) -->
        <slot></slot>

        <!-- 自动吸收表格右侧剩余空间的无标题占位列 -->
        <vxe-column
          v-if="fillRemainingColumn"
          field="__acl_table_filler__"
          title=""
          :min-width="fillerColumnMinWidth"
          :resizable="false"
          class-name="col--filler"
          header-class-name="col--filler">
          <template #header></template>
        </vxe-column>
      </vxe-table>
    </div>

    <fluent-menu-list ref="copyMenu" class="acl-text-context-menu" role="menu" popover="auto"
      :aria-label="t('文本操作')" :style="{ top: menuY + 'px', left: menuX + 'px' }"
      @contextmenu.prevent @click.stop @keydown.esc.stop>
      <fluent-menu-item ref="copyMenuButton" @change="onCopyCellText">
        <iconify-icon slot="start" icon="fluent:copy-16-regular" width="16" height="16" aria-hidden="true"></iconify-icon>
        <span>{{ t('复制') }}</span>
      </fluent-menu-item>
    </fluent-menu-list>

    <!-- 表头右键上下文菜单 (Fluent UI 风格) -->
    <div
      v-if="showHeaderMenu"
      class="acl-header-context-menu"
      :style="{ top: menuY + 'px', left: menuX + 'px' }"
      @contextmenu.prevent.stop="showHeaderMenu = false"
      @click.stop>
      
      <template v-if="targetField">
        <div v-if="canSortTarget" class="acl-context-menu-item" @click="onSortColumn('asc')">
          <iconify-icon icon="fluent:arrow-sort-up-16-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4);"></iconify-icon>
          <span>{{ t('升序排序 (A → Z)') }}</span>
        </div>
        <div v-if="canSortTarget" class="acl-context-menu-item" @click="onSortColumn('desc')">
          <iconify-icon icon="fluent:arrow-sort-down-16-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4);"></iconify-icon>
          <span>{{ t('降序排序 (Z → A)') }}</span>
        </div>
        <div v-if="canSortTarget && isTargetColumnSorted" class="acl-context-menu-item" @click="onSortColumn(null)">
          <iconify-icon icon="fluent:dismiss-16-regular" style="font-size: 14px; color: var(--acl-color-text-secondary, #666666);"></iconify-icon>
          <span>{{ t('清除当前列排序') }}</span>
        </div>
        <div class="acl-context-menu-divider"></div>
        <div v-if="canFilterTarget" class="acl-context-menu-item" @click="onOpenFilter">
          <iconify-icon icon="fluent:filter-16-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4);"></iconify-icon>
          <span>{{ t('筛选此列...') }}</span>
        </div>
        <div class="acl-context-menu-divider"></div>
        <div class="acl-context-menu-item" @click="onPinColumn('left')">
          <iconify-icon icon="fluent:pin-16-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4); transform: rotate(-45deg);"></iconify-icon>
          <span>{{ t('固定在左侧') }}</span>
        </div>
        <div class="acl-context-menu-item" @click="onPinColumn('right')">
          <iconify-icon icon="fluent:pin-16-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4); transform: rotate(45deg);"></iconify-icon>
          <span>{{ t('固定在右侧') }}</span>
        </div>
        <div class="acl-context-menu-item" @click="onPinColumn(null)">
          <iconify-icon icon="fluent:pin-off-16-regular" style="font-size: 14px; color: var(--acl-color-text-secondary, #666666);"></iconify-icon>
          <span>{{ t('取消固定') }}</span>
        </div>
        <div class="acl-context-menu-item" @click="onHideColumn">
          <iconify-icon icon="fluent:eye-hide-16-regular" style="font-size: 14px; color: var(--acl-color-text-secondary, #666666);"></iconify-icon>
          <span>{{ t('隐藏此列') }}</span>
        </div>
        <div class="acl-context-menu-divider"></div>
      </template>

      <div class="acl-context-menu-item" @click="onOpenSettings">
        <iconify-icon icon="fluent:column-triple-edit-24-regular" style="font-size: 14px; color: var(--acl-color-primary, #0078d4);"></iconify-icon>
        <span>{{ t('自定义列设置...') }}</span>
      </div>

      <div class="acl-context-menu-item" @click="onResetLayout">
        <iconify-icon icon="fluent:arrow-counterclockwise-24-regular" style="font-size: 14px; color: var(--acl-color-danger, #ff4d4f);"></iconify-icon>
        <span>{{ t('恢复默认列宽与布局') }}</span>
      </div>
    </div>

    <div v-if="showPager" class="acl-pager-container">
      <AclTablePager :page-index="isServerPaging ? pageIndex : pagerConfig.currentPage"
        :page-size="isServerPaging ? pageSize : pagerConfig.pageSize"
        :total="isServerPaging ? serverTotal : data.length" :total-capped="isServerPaging && serverTotalCapped"
        :page-sizes="pageSizes" @page-change="handlePageChange" />
    </div>
  </div>
</template>

<script>
import { defineAsyncComponent } from 'vue';
import AclTablePager from './AclTablePager.vue';
import { copyPlainText } from './helpers/clipboard.js';
import { loadVueComponent } from './helpers/aclDialogHost.js';
const AclSelectionInput = defineAsyncComponent(() => loadVueComponent('/_content/ACLPlugins.Core/vue-components/AclSelectionInput.vue'));
import { getBrowserDataSourceTransport } from './helpers/dataSourceTransport.js';
import { missingSelectionDependencies, markSelectionCollectionEdited, clearDependentSelections } from './helpers/selectionDependencies.js';
import AclFluentCheckbox from '/_content/ACLPlugins.Core/vue-components/AclFluentCheckbox.vue';
import AclMultiSelect from '/_content/ACLPlugins.Core/vue-components/AclMultiSelect.vue';
import AclColumnFilter from '/_content/ACLPlugins.Core/vue-components/AclColumnFilter.vue';
import { registerAclTableFilter } from '/_content/ACLPlugins.Core/vue-components/views/helpers/aclTableFilter.js';
import '/_content/ACLPlugins.Core/vue-components/helpers/infoPopover.js';
import {
  resolveColumnMinWidth,
  resolveColumnWidth,
  getRowValue,
  isBoolChecked,
  formatCellDisplay,
  cellInputType,
  formatCellInputValue,
  fromSiteInputValue,
  getEnumOptions,
  getEnumLabel,
  getColumnTitle,
  getColumnAlign,
  getDropdownCellValue,
  getSplitValues,
  normalizeTableColumn,
  resolveColumnKind,
  columnHasEditRender,
  columnSupportsFilter,
  isColumnSortable,
  setRowFieldValue,
  isCellReadonly,
  coerceIfSafeNumber,
  canCompareAsNumber
} from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnSchema.js';
import { createColumnSpanMethod } from '/_content/ACLPlugins.Core/vue-components/views/helpers/columnMerge.js';
import { GRID_ROW_KEY, stampGridRowKeys } from '/_content/ACLPlugins.Core/vue-components/views/helpers/viewPageMode.js';

export default {
  name: 'AclTable',
  inheritAttrs: false,
  components: { AclSelectionInput, AclFluentCheckbox, AclMultiSelect, AclTablePager },
  directives: {
    focus: {
      mounted(el) {
        el.focus();
      }
    }
  },
  props: {
    loadSelectionField: { type: Function, default: null },
    data: {
      type: Array,
      default: () => []
    },
    columns: {
      type: Array,
      default: () => []
    },
    keyField: {
      type: String,
      default: 'id'
    },
    selectedId: {
      type: [String, Number],
      default: null
    },
    showSeq: {
      type: Boolean,
      default: false
    },
    showCheckbox: {
      type: Boolean,
      default: false
    },
    selectionMode: { type: String, default: 'multiple', validator: value => ['single','multiple'].includes(value) },
    canSelectRow: { type: Function, default: () => true },
    canEditRow: { type: Function, default: () => true },
    schemaEditable: {
      type: Boolean,
      default: false
    },
    dictCache: {
      type: Object,
      default: () => ({})
    },
    entityName: {
      type: String,
      default: ''
    },
    rowHeight: {
      type: Number,
      default: 28
    },
    headerHeight: {
      type: Number,
      default: 30
    },
    showPager: {
      type: Boolean,
      default: true
    },
    loading: {
      type: Boolean,
      default: false
    },
    loadingText: {
      type: String,
      default: '数据正在加载中，请稍候...'
    },
    serverTotal: {
      type: Number,
      default: -1
    },
    /** serverTotal 只是下限（服务端数到上限就停了）。 */
    serverTotalCapped: {
      type: Boolean,
      default: false
    },
    pageIndex: {
      type: Number,
      default: 1
    },
    pageSize: {
      type: Number,
      default: 25
    },
    pageSizes: {
      type: Array,
      default: () => [25, 50, 100, 500, 1000, 2500, 5000]
    },
    columnMinWidth: {
      type: Number,
      default: 40
    },
    fillRemainingColumn: {
      type: Boolean,
      default: true
    },
    fillerColumnMinWidth: {
      type: Number,
      default: 80
    },
    rowDrag: {
      type: Boolean,
      default: false
    },
    /**
     * 树形表格配置（对接 vxe-table tree-config）。
     * true / 对象均可；RootParentValue 仅用于入表前归一，不会原样下发给 vxe。
     */
    treeConfig: {
      type: [Object, Boolean],
      default: null
    },
    /**
     * 行条件样式：Function | Object（与 vxe-table row-style 一致）。
     * 背景色会合并进 cell-style，避免 border--full 的单元格 background-image 盖掉行底色。
     */
    rowStyle: {
      type: [Function, Object],
      default: null
    },
    /**
     * 单元格条件样式解析：({ row, column, field }) => CSSStyleObject | null
     * 与固定行高样式合并后交给 vxe-table cell-style。
     */
    cellStyleResolver: {
      type: Function,
      default: null
    }
  },
  emits: [
    'page-change', 'reset-table-config', 'open-column-settings', 'pin-column', 'hide-column',
    'current-change', 'cell-click', 'cell-dblclick', 'edit-actived', 'sort-change', 'filter-change',
    'column-resizable-change', 'resizable-change', 'cell-change', 'row-action', 'selection-change',
    'row-dragover', 'row-dragend', 'toggle-tree-expand', 'open-record'
  ],
  data() {
    return {
      showHeaderMenu: false,
      cellTextToCopy: '',
      menuX: 0,
      menuY: 0,
      targetField: null,
      targetColumn: null,
      customCellMap: {},
      /** 树拖拽：光标落在目标行中部时视为「挂到该节点下」（vxe 默认要 Ctrl） */
      _treeDragNestIntent: false,
      pagerConfig: {
        currentPage: 1,
        pageSize: 25
      }
    }
  },
  computed: {
    isServerPaging() {
      return this.serverTotal >= 0;
    },
    targetSchemaColumn() { return this.schemaColumns.find(column=>column.propertyName===this.targetField || column.field===this.targetField); },
    canSortTarget() { return this.targetSchemaColumn ? this.columnSortable(this.targetSchemaColumn) : !!this.targetColumn?.sortable; },
    canFilterTarget() { return this.targetSchemaColumn ? columnSupportsFilter(this.targetSchemaColumn) : !!this.targetColumn?.filters?.length; },
    isTargetColumnSorted() {
      if (!this.targetField || !this.$refs.vxeTableRef) return false;
      const sortColumns = (this.$refs.vxeTableRef.getSortColumns && this.$refs.vxeTableRef.getSortColumns()) || [];
      return sortColumns.some(s => s.property === this.targetField || s.field === this.targetField);
    },
    treeConfigSource() {
      return this.treeConfig ?? this.$attrs['tree-config'] ?? this.$attrs.treeConfig ?? null;
    },
    rawTreeConfig() {
      const source = this.treeConfigSource;
      if (!source) return null;
      return typeof source === 'object' ? source : {};
    },
    resolvedTreeConfig() {
      if (!this.treeConfigSource) return null;
      const source = this.rawTreeConfig || {};
      const showLine = (source.showLine ?? source.line ?? source.Line) !== false;
      const indent = source.indent ?? source.Indent;
      // omit 业务字段与废弃 line，避免 vxe delProp 警告；rootParentValue 不进 vxe
      const rest = { ...source };
      delete rest.line;
      delete rest.Line;
      delete rest.rootParentValue;
      delete rest.RootParentValue;
      delete rest.indent;
      delete rest.Indent;
      delete rest.showLine;
      return Object.assign({
        childrenField: 'children',
        rowField: this.keyField || 'id',
        parentField: 'parentId',
        transform: false,
        expandAll: false,
        showLine,
        indent: indent ?? 16,
        accordion: false,
        reserve: true
      }, rest, { showLine, indent: indent ?? 16 });
    },
    /** TreeGrid + 序号列：展开三角挂在最左侧序号列，业务列不再重复 tree-node */
    treeExpandOnSeq() {
      return Boolean(this.resolvedTreeConfig && this.showSeqColumn);
    },
    /**
     * 行拖拽：扁平表只调 SortOrder；TreeGrid 开启时配合 isCrossDrag 可改 ParentId（Taxonomy 术语树）。
     */
    effectiveRowDrag() {
      return !!this.rowDrag;
    },
    seqColumnWidth() {
      // 预留约 4 级缩进（indent 默认 16），避免深树把三角/序号挤没
      if (this.treeExpandOnSeq) return this.effectiveRowDrag ? 128 : 112;
      return this.effectiveRowDrag ? 54 : 46;
    },
    /**
     * 表格数据（transform 根父级归一在 watch 里做一次，避免 computed 副作用）。
     * 仍复用行对象引用，供 keep-source / 脏追踪；保存时由 PageListView 把 null 映射回 RootParentValue。
     */
    normalizedTableData() {
      return this.data || [];
    },
    currentData() {
      const tableData = this.normalizedTableData;
      const isTransformTree = Boolean(this.resolvedTreeConfig && this.resolvedTreeConfig.transform);
      if (this.isServerPaging || !this.showPager || isTransformTree) return tableData;
      const start = (this.pagerConfig.currentPage - 1) * this.pagerConfig.pageSize;
      const end = start + this.pagerConfig.pageSize;
      return tableData.slice(start, end);
    },
    schemaColumns() {
      return (this.columns || [])
        .map((raw, idx) => {
          const col = normalizeTableColumn(raw);
          if (!col || resolveColumnKind(col) === 'seq') return null;
          if (resolveColumnKind(col) === 'actions' && !col.field) {
            col.field = 'actions-' + idx;
            col.propertyName = col.field;
          }
          const supportsFilter = columnSupportsFilter(col);
          const enumOptions = getEnumOptions(col);
          col.vxeParams = enumOptions.length ? { enumOptions } : null;
          col.filters = supportsFilter ? [{ data: { vals: [], sVal: '' } }] : null;
          col.filterRender = supportsFilter
            ? { name: 'FilterContent', enumOptions: enumOptions.length ? enumOptions : null }
            : null;
          if (this.schemaEditable) {
            col.editRender = col.isReadonly ? null : {};
          } else if (columnHasEditRender(col)) {
            col.editRender = resolveColumnKind(col) === 'custom' ? {} : { autofocus: '.acl-cell-editor' };
          } else {
            col.editRender = null;
          }
          return col;
        })
        .filter(Boolean);
    },
    showSeqColumn() {
      if (this.showSeq) return true;
      return (this.columns || []).some(col => String((col && (col.type || col.Type)) || '').toLowerCase() === 'seq');
    },
    selectableRows() { return (this.currentData || []).filter(row => this.canSelectRow(row)); },
    isAllChecked() { return this.selectableRows.length > 0 && this.selectableRows.every(row => !!row._checked); },
    isPartiallyChecked() { return !this.isAllChecked && this.selectableRows.some(row => !!row._checked); },
    resolvedColumnConfig() {
      return Object.assign({ resizable: true, minWidth: this.columnMinWidth }, this.$attrs['column-config'] || {});
    },
    resolvedRowConfig() {
      return Object.assign({
        isHover: true,
        isCurrent: true,
        useKey: true,
        drag: this.effectiveRowDrag
      }, this.$attrs['row-config'] || {}, {
        // 放在最后：调用方的 keyField=id 不能盖回来，否则 vxe 会把 row_N 写进主键。
        keyField: GRID_ROW_KEY
      });
    },
    resolvedCellConfig() {
      return Object.assign({ height: this.rowHeight }, this.$attrs['cell-config'] || {});
    },
    resolvedHeaderRowConfig() {
      return Object.assign({}, this.$attrs['header-row-config'] || {});
    },
    resolvedHeaderCellConfig() {
      return Object.assign({ height: this.headerHeight }, this.$attrs['header-cell-config'] || {});
    },
    resolvedEditConfig() {
      return Object.assign({ trigger: 'dblclick', mode: 'cell', showStatus: true, showIcon: false }, this.$attrs['edit-config'] || this.$attrs['editConfig'] || {});
    },
    columnSpanMethod() {
      // 简单版仅支持平面列表，树形行不能跨父子层级合并。
      return this.resolvedTreeConfig ? null : createColumnSpanMethod(this.schemaColumns, getRowValue);
    },
    resolvedSpanMethod() {
      return this.columnSpanMethod || this.$attrs['span-method'] || this.$attrs.spanMethod;
    },
    resolvedScrollY() {
      if (this.columnSpanMethod) return { enabled: false };
      return Object.assign({ enabled: true, gt: 60, oSize: 20 }, this.$attrs['scroll-y'] || this.$attrs['scrollY'] || {});
    },
    resolvedScrollX() {
      if (this.columnSpanMethod) return { enabled: false };
      return Object.assign({ enabled: true, gt: 30 }, this.$attrs['scroll-x'] || this.$attrs['scrollX'] || {});
    },
    resolvedSeqConfig() {
      const startIndex = this.isServerPaging
        ? (this.pageIndex - 1) * this.pageSize
        : (this.pagerConfig.currentPage - 1) * this.pagerConfig.pageSize;
      return Object.assign({ startIndex }, this.$attrs['seq-config'] || this.$attrs['seqConfig'] || {});
    },
    resolvedRowDragConfig() {
      if (!this.effectiveRowDrag) return null;
      const tree = !!this.resolvedTreeConfig;
      return Object.assign({
        showIcon: true,
        trigger: 'default',
        showDragTip: true,
        // 树表：同级排序 + 跨级改父 + 拖成目标子节点（isPeerDrag 必须开，否则同级拖不动）
        isPeerDrag: true,
        isCrossDrag: tree,
        isToChildDrag: tree
      }, this.$attrs['row-drag-config'] || this.$attrs['rowDragConfig'] || {});
    },
    resolvedRowStyle() {
      return this.rowStyle ?? this.$attrs['row-style'] ?? this.$attrs.rowStyle ?? null;
    },
    resolvedCellStyle() {
      const base = {
        height: this.rowHeight + 'px',
        paddingTop: '0px',
        paddingBottom: '0px'
      };
      const rowStyleSource = this.resolvedRowStyle;
      const hasRowStyle = rowStyleSource != null;
      const hasCellResolver = typeof this.cellStyleResolver === 'function';
      if (!hasRowStyle && !hasCellResolver) return base;

      return (params) => {
        const style = Object.assign({}, base);
        const row = params?.row;
        const column = params?.column;
        const field = column?.property || column?.field || '';

        // 行底色/行文字色落到 td：border--full 用 background-image 画在 column 上，仅设 tr 看不见
        if (hasRowStyle) {
          let rowStyle = null;
          try {
            rowStyle = typeof rowStyleSource === 'function' ? rowStyleSource(params) : rowStyleSource;
          } catch (_) {
            rowStyle = null;
          }
          if (rowStyle && typeof rowStyle === 'object') {
            const bg = rowStyle.backgroundColor || rowStyle.background;
            if (bg) {
              style.backgroundColor = bg;
              style.backgroundImage = 'none';
            }
            if (rowStyle.color) style.color = rowStyle.color;
          }
        }

        if (hasCellResolver) {
          let extra = null;
          try {
            extra = this.cellStyleResolver({ row, column, field, ...params });
          } catch (_) {
            extra = null;
          }
          if (extra && typeof extra === 'object') {
            Object.assign(style, extra);
            if (extra.backgroundColor || extra.background) {
              style.backgroundImage = 'none';
            }
          }
        }
        return style;
      };
    },
    resolvedHeaderCellStyle() {
      return { height: this.headerHeight + 'px', paddingTop: '0px', paddingBottom: '0px' };
    }
  },
  watch: {
    data: {
      immediate: true,
      handler() {
        this._originalDataCache = null;
        this.stampRowKeys(this.data);
        this.applyTransformRootParentNormalize(this.data);
        if (!this.isServerPaging) {
          this.pagerConfig.currentPage = 1;
        }
        this.$nextTick(() => {
          this.syncCurrentRow();
          this.applyTreeExpandAll();
        });
      }
    },
    treeConfig: {
      deep: true,
      handler() {
        this.applyTransformRootParentNormalize(this.data);
        this.$nextTick(() => this.applyTreeExpandAll());
      }
    },
    selectedId() {
      this.$nextTick(() => this.syncCurrentRow());
    },
    currentData() {
      this.$nextTick(() => this.syncCurrentRow());
    },
    columns: {
      immediate: true,
      handler() {
        this.ensureCustomCells();
      }
    }
  },
  mounted() {
    registerAclTableFilter(AclColumnFilter);
    this._closeMenuHandler = event => {
      if (!this.showHeaderMenu) return;
      const target=event.target;
      if (this.$el.contains(target) && target.closest('.acl-header-context-menu')) return;
      if (event.type === 'contextmenu' && this.$el.contains(target) && target.closest('.vxe-table--header-wrapper')) return;
      this.showHeaderMenu = false;
    };
    this._menuKeyHandler = event => {
      if (event.key === 'Escape' && this.showHeaderMenu) {
        this.showHeaderMenu=false;event.preventDefault();event.stopPropagation();
      }
    };
    document.addEventListener('click', this._closeMenuHandler, true);
    document.addEventListener('contextmenu', this._closeMenuHandler, true);
    document.addEventListener('keydown', this._menuKeyHandler, true);
    this.$nextTick(() => this.syncCurrentRow());
  },
  beforeUnmount() {
    if (this._closeMenuHandler) {
      document.removeEventListener('click', this._closeMenuHandler, true);
      document.removeEventListener('contextmenu', this._closeMenuHandler, true);
      document.removeEventListener('keydown', this._menuKeyHandler, true);
    }
  },
  methods: {
    selectionTransport() { return getBrowserDataSourceTransport(); },
    applySelectionEdit(row, col, edit) {
      if (!row || this.isSelectionDisabled(col, row)) return;
      const changes = [{field:col.propertyName, value:edit.value},
        ...Object.entries(edit.updates).map(([field,value]) => ({field,value}))]
        .map(change => ({...change, oldValue:this.getRowValue(row, change.field)}));
      for (const change of changes) {
        if (JSON.stringify(change.value) !== JSON.stringify(change.oldValue))
          clearDependentSelections(row, this.columns, change.field);
      }
      for (const change of changes) {
        setRowFieldValue(row, change.field, change.value);
        this.refreshEditStatus(row, change.field);
      }
      markSelectionCollectionEdited(row, col);
      this.$emit('cell-change', {...changes[0], row, changes, rowIndex:this.rowIndexOf(row)});
    },
    /** 供自定义页行内新增/修改：把光标落到指定行的第一个可编辑列（或 preferredField）。 */
    beginEditRow(row, preferredField) {
      const $table = this.$refs.vxeTableRef;
      if (!$table || !row) return Promise.resolve();
      const schema = this.schemaColumns || [];
      const editable = (field) => {
        const col = schema.find(c => c.field === field);
        return !!col && !!col.editRender && !this.isReadonly(col, row);
      };
      const vxeCols = ($table.getColumns && $table.getColumns()) || [];
      let col = preferredField
        ? vxeCols.find(c => c.field === preferredField && editable(c.field))
        : null;
      if (!col) col = vxeCols.find(c => c.field && editable(c.field));
      if (col && $table.setEditCell) return Promise.resolve($table.setEditCell(row, col));
      if ($table.setEditRow) return Promise.resolve($table.setEditRow(row));
      return Promise.resolve();
    },
    getCurrentRecord() {
      const $table = this.$refs.vxeTableRef;
      if ($table && $table.getCurrentRecord) return $table.getCurrentRecord();
      return null;
    },
    async onCopyCellText() {
      this.$refs.copyMenu.hidePopover();
      try {
        await copyPlainText(this.cellTextToCopy);
        if (this.$toast?.success) this.$toast.success('已复制');
        else window.HostUI?.showSuccess('已复制');
      } catch (_) {
        if (this.$toast?.error) this.$toast.error('复制失败，请检查浏览器的剪贴板权限后重试');
        else window.HostUI?.showError('复制失败，请检查浏览器的剪贴板权限后重试');
      }
    },
    handleHeaderContextMenu(e) {
      const cell = e.target?.closest('.vxe-body--column');
      const editable = e.composedPath().some(node => node.matches?.('input, textarea, [contenteditable="true"]'));
      if (cell && !editable && cell.innerText.trim()) {
        e.preventDefault();
        e.stopPropagation();
        this.showHeaderMenu = false;
        this.cellTextToCopy = cell.innerText.trim();
        const menu = this.$refs.copyMenu;
        const rect = cell.getBoundingClientRect();
        this.menuX = e.clientX || rect.left;
        this.menuY = e.clientY || rect.bottom;
        menu.showPopover();
        const bounds = menu.getBoundingClientRect();
        this.menuX = Math.max(4, Math.min(this.menuX, window.innerWidth - bounds.width - 4));
        this.menuY = Math.max(4, Math.min(this.menuY, window.innerHeight - bounds.height - 4));
        if (!e.clientX && !e.clientY) this.$refs.copyMenuButton.focus({ preventScroll: true });
        return;
      }
      const headerWrapper = e.target && e.target.closest('.vxe-table--header-wrapper');
      if (headerWrapper) {
        e.preventDefault();
        e.stopPropagation();
        
        let field = null;
        let column = null;
        const colEl = e.target && e.target.closest('.vxe-header--column');
        if (colEl && this.$refs.vxeTableRef) {
          const colId = colEl.getAttribute('data-colid') || colEl.getAttribute('colid');
          const columns = (this.$refs.vxeTableRef.getTableColumn && this.$refs.vxeTableRef.getTableColumn().fullColumn) || this.$refs.vxeTableRef.getColumns() || [];
          for (const col of columns) {
            if (col.property && (
              (colId && col.id === colId) ||
              colEl.classList.contains(`col_${col.id}`) ||
              colEl.classList.contains(`col--${col.id}`) ||
              colEl.classList.contains(`col_${col.property}`) ||
              colEl.classList.contains(`col--${col.property}`)
            )) {
              field = col.property;
              column = col;
              break;
            }
          }
        }

        if(this.showHeaderMenu && this._menuHeader === colEl) {
          this.showHeaderMenu=false;return;
        }
        this._menuHeader=colEl;
        this.targetField = field;
        this.targetColumn = column;
        this.menuX = e.clientX;
        this.menuY = e.clientY;
        this.showHeaderMenu = true;
      } else {
        this.showHeaderMenu = false;
      }
    },
    executeClientSort(field, order) {
      const $table = this.$refs.vxeTableRef;
      const isRemote = this.$attrs['sort-config']?.remote ?? this.$attrs['sortConfig']?.remote ?? false;
      const listToSort = (Array.isArray(this.data) && this.data.length > 0) ? this.data : this.currentData;
      if (!isRemote && Array.isArray(listToSort) && listToSort.length > 0) {
        if (!this._originalDataCache) {
          this._originalDataCache = [...listToSort];
        }
        if (order && field) {
          const isAsc = order === 'asc';
          listToSort.sort((a, b) => {
            const valA = a ? (a[field] ?? a[field.charAt(0).toLowerCase() + field.slice(1)]) : null;
            const valB = b ? (b[field] ?? b[field.charAt(0).toLowerCase() + field.slice(1)]) : null;
            if (valA === valB) return 0;
            if (valA == null || valA === '') return 1;
            if (valB == null || valB === '') return -1;
            if (canCompareAsNumber(valA) && canCompareAsNumber(valB)) {
              return isAsc ? Number(valA) - Number(valB) : Number(valB) - Number(valA);
            }
            const res = String(valA).localeCompare(String(valB), 'zh-CN', { numeric: true });
            return isAsc ? res : -res;
          });
        } else {
          // 第 3 次点击取消排序时，还原回最初的原始顺序
          if (this._originalDataCache) {
            listToSort.splice(0, listToSort.length, ...this._originalDataCache);
            this._originalDataCache = null;
          }
        }
        if ($table) {
          $table.loadData(this.currentData);
        }
      }
    },
    handleSortChange(params) {
      const field = params.property || params.field;
      const order = params.order;
      this.executeClientSort(field, order);
      this.$emit('sort-change', { ...params, field, property: field, order });
    },
    /** vxe 同一次拖动会派发 column-resizable-change 和 resizable-change 两个名字，
     *  这里只接前者，对外仍保留两个名字给已有调用方。 */
    handleResizableChange(params) {
      this.$emit('resizable-change', params);
      this.$emit('column-resizable-change', params);
    },
    /**
     * vxe 仅 top/bottom 半区 + Ctrl=挂子级。行中部（约 30%–70%）也记为挂子级意图，
     * 便于「拖到产线里面」这类操作不必按修饰键。
     */
    handleRowDragOver(params) {
      if (!this.resolvedTreeConfig) {
        this._treeDragNestIntent = false;
        return;
      }
      const e = (params && (params.$event || params.event)) || null;
      const rowEl = e && (e.currentTarget || (e.target && e.target.closest && e.target.closest('.vxe-body--row')));
      if (!e || !rowEl || typeof e.clientY !== 'number') {
        this._treeDragNestIntent = false;
        return;
      }
      const rect = rowEl.getBoundingClientRect();
      const h = rect.height || 1;
      const ratio = (e.clientY - rect.top) / h;
      this._treeDragNestIntent = ratio >= 0.3 && ratio <= 0.7;
    },
    handleRowDragEnd(params) {
      const $table = this.$refs.vxeTableRef;
      const tableData = $table && $table.getTableData ? $table.getTableData() : null;
      const rows = (tableData && (tableData.fullData || tableData.visibleData)) || this.currentData || [];
      const nestIntent = !!this._treeDragNestIntent;
      this._treeDragNestIntent = false;
      this.$emit('row-dragend', {
        rows,
        dragRow: params && (params.dragRow || params.oldRow),
        newRow: params && params.newRow,
        dragPos: params && params.dragPos,
        // Ctrl/Cmd（vxe dragToChild）或拖到行中部
        dragToChild: !!(params && params.dragToChild) || nestIntent
      });
    },
    onSortColumn(order) {
      if(!this.canSortTarget)return;
      this.showHeaderMenu = false;
      const $table = this.$refs.vxeTableRef;
      if (!$table || !this.targetField) return;

      if (order) {
        $table.sort(this.targetField, order);
      } else {
        $table.clearSort();
      }

      this.executeClientSort(this.targetField, order);

      this.$emit('sort-change', {
        field: this.targetField,
        property: this.targetField,
        order: order || null,
        column: this.targetColumn
      });
    },
    onOpenFilter() {
      if(!this.canFilterTarget)return;
      this.showHeaderMenu = false;
      const $table = this.$refs.vxeTableRef;
      if (!$table || !this.targetField) return;

      // 1. 优先调用 VXE-Table 官方 API
      if (typeof $table.openFilter === 'function') {
        try {
          $table.openFilter(this.targetColumn || this.targetField);
        } catch (_) {}
      }

      // 2. 模拟点击目标列的过滤按钮，确保弹出过滤浮层
      const colId = this.targetColumn?.id;
      const btn = this.$el.querySelector(`.col_${colId} .vxe-filter--btn, .col--${this.targetField} .vxe-filter--btn, [data-colid="${colId}"] .vxe-filter--btn`);
      if (btn) {
        btn.click();
      }
    },
    onPinColumn(side) {
      this.showHeaderMenu = false;
      const $table = this.$refs.vxeTableRef;
      if ($table && this.targetField && typeof $table.setColumnFixed === 'function') {
        try { $table.setColumnFixed(this.targetField, side); } catch (_) {}
      }
      if (this.targetField) {
        this.$emit('pin-column', { field: this.targetField, fixed: side });
      }
    },
    onHideColumn() {
      this.showHeaderMenu = false;
      const $table = this.$refs.vxeTableRef;
      if ($table && this.targetColumn && typeof $table.hideColumn === 'function') {
        try { $table.hideColumn(this.targetColumn); } catch (_) {}
      }
      if (this.targetField) {
        this.$emit('hide-column', { field: this.targetField });
      }
    },
    onOpenSettings() {
      this.showHeaderMenu = false;
      this.$emit('open-column-settings');
    },
    onResetLayout() {
      this.showHeaderMenu = false;
      const $table = this.$refs.vxeTableRef;
      if ($table && typeof $table.resetColumn === 'function') {
        try { $table.resetColumn(true); } catch (_) {}
      }
      this.$emit('reset-table-config');
    },
    handlePageChange({ currentPage, pageSize }) {
      if (this.isServerPaging) {
        this.$emit('page-change', { currentPage, pageSize });
      } else {
        this.pagerConfig.currentPage = currentPage;
        this.pagerConfig.pageSize = pageSize;
        this.$emit('page-change', { currentPage, pageSize });
      }
    },
    columnKind(col) {
      return resolveColumnKind(col);
    },
    /** 有序号列时展开已挂在 seq；业务列的 AsTreeNode 不再重复出三角 */
    isSchemaTreeNode(col) {
      if (this.treeExpandOnSeq) return false;
      return !!(col && col.treeNode);
    },
    /**
     * transform 树：把 rootParentValue（如 0/"0"）归一为 null，供 vxe 识别根节点。
     * 只在数据/配置变更时调用；保存前由列表页把 null 映射回 RootParentValue。
     */
    applyTransformRootParentNormalize(data) {
      const cfg = this.rawTreeConfig;
      const list = data || [];
      if (!this.treeConfigSource || !cfg || !(cfg.transform ?? cfg.Transform)) return;
      const parentField = cfg.parentField || cfg.ParentField || 'parentId';
      const rootVal = String(cfg.rootParentValue ?? cfg.RootParentValue ?? '0');
      for (const item of list) {
        if (!item || typeof item !== 'object') continue;
        const key = this.resolveTreeParentKey(item, parentField);
        const pVal = item[key];
        if (pVal !== null && pVal !== undefined && String(pVal) === rootVal) {
          item[key] = null;
        }
      }
    },
    /**
     * tree-config.expandAll 只在首次同步绑定时生效；异步 load 后需显式展开。
     */
    applyTreeExpandAll() {
      const cfg = this.resolvedTreeConfig;
      if (!cfg || !(cfg.expandAll ?? cfg.ExpandAll)) return;
      const $table = this.$refs.vxeTableRef;
      if (!$table || typeof $table.setAllTreeExpand !== 'function') return;
      try {
        $table.setAllTreeExpand(true);
      } catch (_) { /* vxe 未就绪时忽略，下次 data/treeConfig 变更会再试 */ }
    },
    resolveTreeParentKey(item, parentField) {
      if (!item || !parentField) return parentField || 'parentId';
      if (Object.prototype.hasOwnProperty.call(item, parentField)) return parentField;
      const camel = parentField.charAt(0).toLowerCase() + parentField.slice(1);
      const pascal = parentField.charAt(0).toUpperCase() + parentField.slice(1);
      if (Object.prototype.hasOwnProperty.call(item, camel)) return camel;
      if (Object.prototype.hasOwnProperty.call(item, pascal)) return pascal;
      return parentField;
    },
    columnTitle(col) {
      return getColumnTitle(col);
    },
    resolveInfoText(col) {
      return col.tooltip || col.info || col.Tooltip || col.Info || '';
    },
    resolveInfoPlacement(col) {
      return col.infoPlacement || col.InfoPlacement || 'top';
    },
    onInfoClick(e, col) {
      e?.stopPropagation();
      const text = this.resolveInfoText(col);
      if (!text) return;
      window.AclInfoPopover?.toggle(e.currentTarget, text, this.resolveInfoPlacement(col));
    },
    onInfoMouseEnter(e, col) {
      const text = this.resolveInfoText(col);
      if (!text) return;
      window.AclInfoPopover?.onMouseEnter(e.currentTarget, text, this.resolveInfoPlacement(col));
    },
    onInfoMouseLeave() {
      window.AclInfoPopover?.onMouseLeave();
    },
    columnAlign(col) {
      return getColumnAlign(col);
    },
    columnSortable(col) {
      return isColumnSortable(col);
    },
    resolveWidth(col) {
      return resolveColumnWidth(col);
    },
    resolveMinWidth(col) {
      return resolveColumnMinWidth(col);
    },
    missingDependencies(col, row) {
      return missingSelectionDependencies(col, row);
    },
    isSelectionDisabled(col, row) {
      return this.isReadonly(col, row) || this.missingDependencies(col, row).length > 0;
    },
    isReadonly(col, row) {
      return !this.canEditRow(row) || isCellReadonly(col, row);
    },
    customCellOf(col) {
      const url = col && (col.cellComponent || col.CellComponent);
      return url ? this.customCellMap[url] : null;
    },
    async ensureCustomCells() {
      const urls = [...new Set((this.columns || [])
        .map(c => c && (c.cellComponent || c.CellComponent))
        .filter(Boolean))];
      const loader = window.AclEnsureVueLoaderOptions && window.AclEnsureVueLoaderOptions();
      const loadModule = window['vue3-sfc-loader'] && window['vue3-sfc-loader'].loadModule;
      if (!loadModule || !loader) return;
      for (const url of urls) {
        if (this.customCellMap[url]) continue;
        try {
          const comp = await loadModule(url, loader);
          this.customCellMap = { ...this.customCellMap, [url]: comp };
        } catch (err) {
          console.error('[AclTable] Failed to load cell component', url, err);
        }
      }
    },
    fillRowTemplate(row, template) {
      if (!template) return '';
      let missing = false;
      const url = String(template).replace(/\{(\w+)\}/g, (_, field) => {
        const value = getRowValue(row, field);
        if (value == null || String(value).trim() === '') {
          missing = true;
          return '';
        }
        // 雪花 ID 是 19 位整型，务必按字符串取用，任何数值转换都会截断末位
        return String(value);
      });
      return missing ? '' : url;
    },
    resolveCellLink(row, col) {
      const url = this.fillRowTemplate(row, col && col.linkUrlTemplate);
      if (!url) return '';
      return url.split('/').map((seg, i) => (i === 0 ? seg : encodeURIComponent(seg))).join('/');
    },
    resolveCellLinkTitle(row, col) {
      const fromTemplate = this.fillRowTemplate(row, col && col.linkTitleTemplate);
      if (fromTemplate) return fromTemplate;
      const value = formatCellDisplay(getRowValue(row, col.propertyName), col);
      return [getColumnTitle(col), value].filter(Boolean).join(' ');
    },
    onCellLinkClick(row, col, event) {
      // 带修饰键/中键的点击交还浏览器，用户想开新标签就让他开
      if (event && (event.ctrlKey || event.metaKey || event.shiftKey || event.button === 1)) return;
      if (event) {
        event.preventDefault();
        event.stopPropagation();
      }

      const url = this.resolveCellLink(row, col);
      if (!url) return;

      const target = String((col && col.linkTarget) || 'tab').toLowerCase();
      if (target === 'blank') {
        window.open(url, '_blank', 'noopener');
        return;
      }

      const host = window.HostUI;
      if (target === 'tab' && host && typeof host.openTab === 'function') {
        host.openTab(url, this.resolveCellLinkTitle(row, col));
      } else if (host && typeof host.navigateTo === 'function') {
        host.navigateTo(url);
      } else {
        window.location.href = url;
      }
    },
    getRowValue(row, propName) {
      return getRowValue(row, propName);
    },
    isBoolChecked(row, propName) {
      return isBoolChecked(row, propName);
    },
    formatCellDisplay(val, col) {
      return formatCellDisplay(val, col);
    },
    cellInputType(col) {
      return cellInputType(col);
    },
    formatCellInputValue(val, col) {
      return formatCellInputValue(val, col);
    },
    getEnumOptions(col) {
      return getEnumOptions(col, this.dictCache);
    },
    getEnumLabel(propertyName, val, col) {
      return getEnumLabel(propertyName, val, col, this.dictCache);
    },
    getDropdownCellValue(row, col) {
      return getDropdownCellValue(row, col, this.dictCache);
    },
    getSplitValues(val) {
      return getSplitValues(val);
    },
    rowIndexOf(row) {
      const list = this.currentData || [];
      return list.indexOf(row);
    },
    setRowValue(row, propName, val) {
      if (!this.canEditRow(row)) return;
      const oldValue = this.getRowValue(row, propName);
      setRowFieldValue(row, propName, val);
      this.refreshEditStatus(row, propName);
      this.$emit('cell-change', { field: propName, row, value: val, oldValue, rowIndex: this.rowIndexOf(row) });
    },
    refreshEditStatus(row, propName) {
      try {
        const vxe = this.$refs.vxeTableRef;
        if (vxe && vxe.updateStatus) {
          vxe.updateStatus({ row, column: { property: propName } });
        }
      } catch (_) {}
    },
    setRowBoolValue(row, propName, checked) {
      this.setRowValue(row, propName, Boolean(checked));
    },
    onTextInput(row, col, e) {
      const raw = e.target.value;
      const editorType = col.editorType || col.EditorType || '';
      if (editorType === 'Number' || col.template === 'number') {
        this.setRowValue(row, col.propertyName, raw === '' ? null : coerceIfSafeNumber(raw));
        return;
      }
      if (editorType === 'DateTime') {
        this.setRowValue(row, col.propertyName, fromSiteInputValue(raw, 'DateTime'));
        return;
      }
      this.setRowValue(row, col.propertyName, raw || null);
    },
    onDropdownCellChange(row, col, e) {
      const val = e.target.value;
      if (val === '' || val === null || val === undefined) {
        this.setRowValue(row, col.propertyName, null);
        return;
      }
      const opts = this.getEnumOptions(col);
      const matched = opts.find(o => String(o.value) === String(val) || String(o.key || o.name || '').toLowerCase() === String(val).toLowerCase());
      const finalVal = matched && matched.value !== undefined
        ? matched.value
        : coerceIfSafeNumber(val);
      this.setRowValue(row, col.propertyName, finalVal);
    },
    onActionClick(action, row, rowIndex) {
      this.$emit('row-action', { action, row, rowIndex });
    },
    actionAppearance(act) {
      if (act.type === 'primary') return 'primary';
      if (act.type === 'icon' || act.type === 'danger') return 'transparent';
      return 'secondary';
    },
    isActionDisabled(act, row, rowIndex) {
      const cond = act.disableCondition || act.DisableCondition;
      if (!cond) return false;
      if (cond === 'first') return rowIndex === 0;
      if (cond === 'last') return rowIndex === (this.currentData || []).length - 1;
      const val = getRowValue(row, cond);
      return val === true || val === 1 || val === 'true';
    },
    toggleSelectAll(checked) {
      if (this.selectionMode === 'single') return;
      const list = this.selectableRows;
      const next = typeof checked === 'boolean' ? checked : !this.isAllChecked;
      list.forEach(row => { row._checked = next; });
      this.emitSelection();
    },
    toggleSelectRow(row, checked) {
      if (!row || !this.canSelectRow(row)) return;
      if (this.selectionMode === 'single') (this.currentData || []).forEach(item => { item._checked = false; });
      row._checked = typeof checked === 'boolean' ? checked : !row._checked;
      this.emitSelection();
    },
    emitSelection() {
      const list = this.currentData || [];
      const rows = list.filter(r => r._checked);
      this.$emit('selection-change', { rows, isAllChecked: this.isAllChecked });
    },
    stampRowKeys(rows) {
      const childrenField = this.resolvedTreeConfig?.childrenField || 'children';
      stampGridRowKeys(rows, childrenField);
    },
    pickRowKey(row) {
      if (!row) return null;
      const key = this.keyField || 'id';
      const val = row[key] ?? row[key.charAt(0).toLowerCase() + key.slice(1)] ?? row[key.charAt(0).toUpperCase() + key.slice(1)];
      return val == null ? null : String(val);
    },
    syncCurrentRow() {
      const $table = this.$refs.vxeTableRef;
      if (!$table || typeof $table.setCurrentRow !== 'function') return;
      if (this.selectedId == null || this.selectedId === '') return;
      const target = String(this.selectedId);
      const current = (typeof $table.getCurrentRecord === 'function' && $table.getCurrentRecord())
        || (typeof $table.getCurrentRow === 'function' && $table.getCurrentRow())
        || null;
      if (current && this.pickRowKey(current) === target) return;
      const row = (this.currentData || []).find(r => this.pickRowKey(r) === target);
      if (row) {
        $table.setCurrentRow(row);
      }
    }
  }
}
</script>

<style scoped>
.acl-text-context-menu:not(:popover-open) {
  display: none;
}

.acl-text-context-menu {
  position: fixed;
  inset: auto;
  margin: 0;
  min-inline-size: 96px;
  box-sizing: border-box;
  border-color: var(--acl-context-menu-border, #e2e8f0);
  box-shadow: var(--acl-context-menu-shadow, 0 4px 16px rgba(0, 0, 0, 0.12));
}

.acl-text-context-menu fluent-menu-item {
  min-block-size: 28px;
  font-size: var(--acl-font-size-base, 12px);
}

.acl-header-context-menu {
  position: fixed;
  z-index: 99999;
  background: var(--acl-color-bg-card, #ffffff);
  border: 1px solid var(--acl-color-border-light, #e2e8f0);
  border-radius: 4px;
  box-shadow: var(--acl-shadow-lg, 0 4px 16px rgba(0, 0, 0, 0.12));
  padding: 4px 0;
  min-width: 160px;
}

.acl-context-menu-divider {
  height: 1px;
  background-color: var(--acl-color-border-light, #e2e8f0);
  margin: 4px 0;
}

.acl-context-menu-item {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 12px;
  font-size: 12px;
  color: var(--acl-color-text-primary, #333333);
  cursor: pointer;
  user-select: none;
  transition: background-color 0.15s ease, color 0.15s ease;
}

.acl-context-menu-item:hover {
  background-color: var(--acl-color-bg-hover, #f0f5ff);
  color: var(--acl-color-primary, #1890ff);
}

.acl-table-container {
  padding: 0;
  height: 100%;
  min-height: 0;
  display: flex;
  flex-direction: column;
  box-sizing: border-box;
  overflow: hidden;
}

.acl-pager-container {
  flex-shrink: 0;
  display: flex;
  justify-content: flex-end;
  align-items: center;
  padding: 0 8px;
  height: var(--acl-pager-height, 28px);
  min-height: var(--acl-pager-height, 28px);
  box-sizing: border-box;
  overflow: visible;
  position: relative;
  z-index: 10;
  border-top: 1px solid var(--acl-color-border-light, #e2e8f0);
  margin-top: -1px;
  background-color: var(--acl-color-bg-card, #ffffff);
}

.acl-vxe-table .vxe-table--fixed-left-wrapper {
  border-bottom: none !important;
}

.acl-table-toolbar {
  padding: 3px 6px;
  margin-bottom: 0;
  display: flex;
  align-items: center;
  justify-content: flex-start;
  gap: 8px;
  flex-shrink: 0;
  border-bottom: 1px solid var(--acl-color-border-light, #e2e8f0);
  background-color: var(--acl-color-bg-card, #ffffff);
}

.acl-vxe-wrapper {
  flex: 1 1 0;
  min-height: 0;
  height: 0;
  position: relative;
  overflow: hidden;
  display: flex;
  flex-direction: column;
}

.acl-vxe-table {
  width: 100%;
  height: 100%;
  flex: 1;
  min-height: 0;
  overflow: hidden;
  --vxe-ui-font-family: var(--acl-font-family, 'Segoe UI', system-ui, sans-serif);
  --vxe-ui-font-size-default: var(--acl-table-font-size, 12px);
  --vxe-ui-font-size-medium: var(--acl-table-font-size, 12px);
  --vxe-ui-font-size-small: var(--acl-table-font-size, 12px);
  --vxe-ui-font-size-mini: var(--acl-table-font-size, 12px);
  --vxe-ui-font-color: var(--acl-color-text-primary, #333333);
  --vxe-ui-table-header-font-color: var(--acl-table-header-color, #333333);
  --vxe-ui-table-header-background-color: var(--acl-table-header-bg, #f0f2f5);
  --vxe-ui-table-border-color: var(--acl-table-border-color, #d9d9d9);
  --vxe-ui-table-row-hover-background-color: var(--acl-table-row-hover-bg, #f5f7fa);
  --vxe-ui-table-row-current-background-color: var(--acl-table-row-selected-bg, #e6f7ff);
  --vxe-ui-table-row-height-default: var(--acl-table-row-height, 28px) !important;
  --vxe-ui-table-row-height-medium: var(--acl-table-row-height, 28px) !important;
  --vxe-ui-table-row-height-small: var(--acl-table-row-height, 28px) !important;
  --vxe-ui-table-row-height-mini: var(--acl-table-row-height, 28px) !important;
  --vxe-ui-table-header-row-height-default: var(--acl-table-header-height, 30px) !important;
  --vxe-ui-table-header-row-height-medium: var(--acl-table-header-height, 30px) !important;
  --vxe-ui-table-header-row-height-small: var(--acl-table-header-height, 30px) !important;
  --vxe-ui-table-header-row-height-mini: var(--acl-table-header-height, 30px) !important;
}

:deep(.vxe-cell) {
  padding-left: var(--acl-table-cell-padding-x, 6px) !important;
  padding-right: var(--acl-table-cell-padding-x, 6px) !important;
  font-size: var(--acl-table-font-size, 12px) !important;
  transition: padding 0.15s ease;
}

/* 排序/筛选激活时微调内边距，释放空间防文字省略 */
:deep(.vxe-header--column:has(.sort--active) .vxe-cell),
:deep(.vxe-header--column:has(.sort--asc) .vxe-cell),
:deep(.vxe-header--column:has(.sort--desc) .vxe-cell),
:deep(.vxe-header--column.is--filter-active .vxe-cell) {
  padding-left: 3px !important;
  padding-right: 2px !important;
}

:deep(.vxe-header--column:not(.col--checkbox):not(.col--bool) .vxe-cell) {
  display: flex !important;
  align-items: center !important;
  justify-content: flex-start !important;
  width: 100% !important;
  box-sizing: border-box !important;
  position: relative !important;
}

:deep(.vxe-header--column .vxe-cell--title) {
  flex: 0 1 auto !important;
  max-width: 100% !important;
  overflow: hidden !important;
  text-overflow: ellipsis !important;
  white-space: nowrap !important;
  min-width: 0 !important;
}

:deep(.vxe-header--column .vxe-cell--sort),
:deep(.vxe-header--column .vxe-cell--filter) {
  position: absolute !important;
  right: 4px !important;
  top: 50% !important;
  transform: translateY(-50%) !important;
  opacity: 0 !important;
  pointer-events: none !important;
  z-index: 1 !important;
}

/* 1. 升序状态：在列头文字右侧流式呈现精致 10px Fluent UI 向上单箭头 */
:deep(.vxe-cell--sort.sort--asc),
:deep(.vxe-cell--sort:has(.vxe-sort--asc-btn.sort--active)) {
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  position: static !important;
  transform: none !important;
  flex-shrink: 0 !important;
  margin-left: 2px !important;
  opacity: 1 !important;
  z-index: 2 !important;
  pointer-events: auto !important;
}

:deep(.vxe-cell--sort.sort--asc .vxe-sort--desc-btn),
:deep(.vxe-cell--sort:has(.vxe-sort--asc-btn.sort--active) .vxe-sort--desc-btn) {
  display: none !important;
}

:deep(.vxe-cell--sort.sort--asc .vxe-sort--asc-btn),
:deep(.vxe-cell--sort:has(.vxe-sort--asc-btn.sort--active) .vxe-sort--asc-btn) {
  display: inline-block !important;
  width: 11px !important;
  height: 11px !important;
  background-color: var(--acl-color-primary, #0078d4) !important;
  -webkit-mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M8.707 2.293a1 1 0 0 0-1.414 0l-4.5 4.5a1 1 0 0 0 1.414 1.414L7 5.414V13a1 1 0 1 0 2 0V5.414l2.793 2.793a1 1 0 0 0 1.414-1.414l-4.5-4.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M8.707 2.293a1 1 0 0 0-1.414 0l-4.5 4.5a1 1 0 0 0 1.414 1.414L7 5.414V13a1 1 0 1 0 2 0V5.414l2.793 2.793a1 1 0 0 0 1.414-1.414l-4.5-4.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
}

:deep(.vxe-cell--sort.sort--asc .vxe-sort--asc-btn::before),
:deep(.vxe-cell--sort:has(.vxe-sort--asc-btn.sort--active) .vxe-sort--asc-btn::before) {
  display: none !important;
}

/* 2. 降序状态：在列头文字右侧流式呈现加粗版 Fluent UI 向下单箭头 */
:deep(.vxe-cell--sort.sort--desc),
:deep(.vxe-cell--sort:has(.vxe-sort--desc-btn.sort--active)) {
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  position: static !important;
  transform: none !important;
  flex-shrink: 0 !important;
  margin-left: 2px !important;
  opacity: 1 !important;
  z-index: 2 !important;
  pointer-events: auto !important;
}

:deep(.vxe-cell--sort.sort--desc .vxe-sort--asc-btn),
:deep(.vxe-cell--sort:has(.vxe-sort--desc-btn.sort--active) .vxe-sort--asc-btn) {
  display: none !important;
}

:deep(.vxe-cell--sort.sort--desc .vxe-sort--desc-btn),
:deep(.vxe-cell--sort:has(.vxe-sort--desc-btn.sort--active) .vxe-sort--desc-btn) {
  display: inline-block !important;
  width: 11px !important;
  height: 11px !important;
  background-color: var(--acl-color-primary, #0078d4) !important;
  -webkit-mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M7.293 13.707a1 1 0 0 0 1.414 0l4.5-4.5a1 1 0 0 0-1.414-1.414L9 10.586V3a1 1 0 1 0-2 0v7.586L4.207 7.793a1 1 0 0 0-1.414 1.414l4.5 4.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M7.293 13.707a1 1 0 0 0 1.414 0l4.5-4.5a1 1 0 0 0-1.414-1.414L9 10.586V3a1 1 0 1 0-2 0v7.586L4.207 7.793a1 1 0 0 0-1.414 1.414l4.5 4.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
}

:deep(.vxe-cell--sort.sort--desc .vxe-sort--desc-btn::before),
:deep(.vxe-cell--sort:has(.vxe-sort--desc-btn.sort--active) .vxe-sort--desc-btn::before) {
  display: none !important;
}

/* 3. 过滤激活状态：在列头文字右侧流式呈现标准的 10px Fluent UI 漏斗 */
:deep(.vxe-header--column.is--filter-active .vxe-cell--filter) {
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  position: static !important;
  transform: none !important;
  flex-shrink: 0 !important;
  margin-left: 2px !important;
  opacity: 1 !important;
  z-index: 2 !important;
  pointer-events: auto !important;
}

:deep(.is--filter-active .vxe-cell--filter .vxe-filter--btn) {
  display: inline-block !important;
  width: 10px !important;
  height: 10px !important;
  background-color: var(--acl-color-primary, #0078d4) !important;
  -webkit-mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M1.5 2.5A.5.5 0 0 1 2 2h12a.5.5 0 0 1 .38.825L9.5 8.356V13a.5.5 0 0 1-.74.439l-2-1A.5.5 0 0 1 6.5 12V8.356L1.62 2.825A.5.5 0 0 1 1.5 2.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M1.5 2.5A.5.5 0 0 1 2 2h12a.5.5 0 0 1 .38.825L9.5 8.356V13a.5.5 0 0 1-.74.439l-2-1A.5.5 0 0 1 6.5 12V8.356L1.62 2.825A.5.5 0 0 1 1.5 2.5z'/%3E%3C/svg%3E") no-repeat center / contain !important;
}

:deep(.is--filter-active .vxe-cell--filter .vxe-filter--btn::before) {
  display: none !important;
}

:deep(.col--seq .vxe-cell--drag-handle),
:deep(.col--seq .vxe-cell--drag-btn),
:deep(.col--seq .vxe-drag--btn) {
  color: var(--acl-color-text-muted, #94a3b8);
  cursor: grab;
}

:deep(.col--seq .vxe-cell--drag-handle:active),
:deep(.col--seq .vxe-cell--drag-btn:active),
:deep(.col--seq .vxe-drag--btn:active) {
  cursor: grabbing;
}

:deep(.col--checkbox .vxe-cell),
:deep(.col--bool .vxe-cell) {
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  height: 100% !important;
  min-height: inherit !important;
  padding: 0 !important;
  line-height: normal !important;
}

:deep(.col--checkbox .vxe-cell > *),
:deep(.col--bool .vxe-cell > *) {
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  width: 100% !important;
  height: 100% !important;
  line-height: normal !important;
}

:deep(.col--bool td),
:deep(td.col--bool),
:deep(td.col--checkbox) {
  vertical-align: middle !important;
}

:deep(.vxe-cell fluent-checkbox) {
  margin: 0 !important;
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  vertical-align: middle !important;
}

/* 单元格已修改脏状态提示（左上角精致红色小三角，与系统 1:1 对齐） */
:deep(.vxe-body--column.col--dirty::before),
:deep(.col--dirty::before) {
  content: "" !important;
  position: absolute !important;
  top: 0 !important;
  left: 0 !important;
  width: 0 !important;
  height: 0 !important;
  border-style: solid !important;
  border-width: 6px 6px 0 0 !important;
  border-color: var(--acl-color-danger, #f56c6c) transparent transparent transparent !important;
  z-index: 5 !important;
  pointer-events: none !important;
}

/* ──────────────────────────────────────────────────────────
   VXE Table Loading Overlay (统一 Fluent Progress Ring 风格)
   ────────────────────────────────────────────────────────── */

:deep(.vxe-table--loading) {
  display: flex !important;
  align-items: center !important;
  justify-content: center !important;
  background-color: rgba(255, 255, 255, 0.82) !important;
  backdrop-filter: blur(2px) !important;
  z-index: 99 !important;
}

:deep(.vxe-table--loading .acl-native-loading-box) {
  display: flex !important;
  flex-direction: column !important;
  align-items: center !important;
  justify-content: center !important;
  gap: 12px !important;
  background: transparent !important;
  border: none !important;
  box-shadow: none !important;
  padding: 0 !important;
}

:deep(.vxe-table--loading fluent-spinner) {
  width: 32px !important;
  height: 32px !important;
}

:deep(.vxe-table--loading .acl-loading-text) {
  font-size: 13px !important;
  color: var(--acl-color-text-secondary, #444444) !important;
  font-weight: 500 !important;
  letter-spacing: 0.2px !important;
  font-family: var(--acl-font-family, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif) !important;
}

.acl-table-actions {
  display: inline-flex;
  gap: 4px;
  align-items: center;
  justify-content: center;
}

.acl-table-action-btn {
  min-width: 42px;
  height: 20px;
  padding: 0 4px;
}

.acl-table-action-btn.is-icon {
  min-width: 22px;
  padding: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
}

.acl-table-action-btn.is-danger {
  color: var(--acl-color-danger, #d13438);
}

.acl-table-action-icon {
  font-size: 13px;
}

.acl-table-code {
  font-family: Consolas, monospace;
  color: var(--acl-color-primary, #0078d4);
  font-weight: 600;
}

.acl-table-code-font {
  font-family: Consolas, monospace;
}

.acl-table-link {
  color: var(--acl-color-link, #006bb7);
  text-decoration: none;
  cursor: pointer;
}

.acl-table-link:hover {
  text-decoration: underline;
}

.acl-table-tag {
  font-size: var(--acl-font-size-sm, 11px);
}

.acl-table-badge-wrap {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}

.acl-cell-readonly {
  padding: 0 8px;
  line-height: 24px;
  color: var(--acl-color-text-secondary, #909399);
  width: 100%;
  height: 100%;
}

/* ── InfoLabel ─ 列头 ⓘ 辅助提示 ── */
.acl-table-header-content {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  max-width: 100%;
  overflow: hidden;
}
.acl-table-header-title {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  min-width: 0;
}
.acl-info-trigger--header {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  font-size: 12px;
  color: var(--acl-color-text-secondary, #605e5c);
  cursor: help;
  outline: none;
  transition: color 0.15s;
  line-height: 1;
}
.acl-info-trigger--header:hover,
.acl-info-trigger--header:focus-visible {
  color: var(--acl-color-primary, #0078d4);
}
.acl-info-icon {
  font-size: 13px;
}

/* ── TreeGrid：Fluent Chevron + 导轨线（vxe 用 .vxe-cell--tree-btn；旧版 .vxe-tree--node-btn 一并覆盖） ── */
:deep(.vxe-cell--tree-btn),
:deep(.vxe-tree--node-btn) {
  display: inline-flex !important;
  align-items: center !important;
  justify-content: center !important;
  width: 16px !important;
  height: 16px !important;
  border-radius: var(--acl-btn-border-radius, 3px) !important;
  color: var(--acl-color-text-secondary, #605e5c) !important;
  cursor: pointer !important;
  transition: background-color 0.15s ease, color 0.15s ease !important;
  vertical-align: middle !important;
  margin-right: 4px !important;
  background-color: transparent !important;
}
:deep(.vxe-cell--tree-btn:hover),
:deep(.vxe-tree--node-btn:hover) {
  background-color: var(--acl-color-bg-hover, #f3f2f1) !important;
  color: var(--acl-color-primary, #0078d4) !important;
}
:deep(.vxe-cell--tree-btn::before),
:deep(.vxe-tree--node-btn::before) {
  display: none !important;
}
/* 隐藏 vxe 字体图标，改用 Fluent mask chevron */
:deep(.vxe-cell--tree-btn > i) {
  display: none !important;
}
:deep(.vxe-cell--tree-btn::after),
:deep(.vxe-tree--node-btn::after) {
  content: "" !important;
  display: inline-block !important;
  width: 12px !important;
  height: 12px !important;
  background-color: currentColor !important;
  -webkit-mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M6.22 3.22a.75.75 0 0 1 1.06 0l4.25 4.25a.75.75 0 0 1 0 1.06l-4.25 4.25a.75.75 0 0 1-1.06-1.06L9.94 8 6.22 4.28a.75.75 0 0 1 0-1.06z'/%3E%3C/svg%3E") no-repeat center / contain !important;
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Cpath fill='currentColor' d='M6.22 3.22a.75.75 0 0 1 1.06 0l4.25 4.25a.75.75 0 0 1 0 1.06l-4.25 4.25a.75.75 0 0 1-1.06-1.06L9.94 8 6.22 4.28a.75.75 0 0 1 0-1.06z'/%3E%3C/svg%3E") no-repeat center / contain !important;
  transition: transform 0.15s ease !important;
}
:deep(.vxe-cell--tree-node.is--active > .vxe-cell--tree-btn::after),
:deep(.vxe-cell--tree-btn:has(> i.rotate90)::after),
:deep(.vxe-tree--node-btn.rotate90::after),
:deep(.vxe-tree--node-btn.is--active::after),
:deep(.vxe-tree--node-btn.is--expand::after) {
  transform: rotate(90deg) !important;
}
:deep(.vxe-tree--line) {
  border-color: var(--acl-color-border-light, #e2e8f0) !important;
}
:deep(.vxe-tree-cell) {
  display: inline-flex !important;
  align-items: center !important;
  min-height: var(--acl-table-row-height, 28px) !important;
  font-size: var(--acl-table-font-size, 12px) !important;
}
</style>
