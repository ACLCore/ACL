<template>
  <AclDialog
    :visible="open"
    :dialog-id="dialogId"
    title="页面业务配置"
    :subtitle="pageTitle"
    icon="fluent:settings-24-regular"
    :width="dialogWidth"
    confirm-text="保存配置"
    :confirm-loading="saving"
    @close="close"
    @confirm="save">
    <div class="acl-page-config">
      <div class="acl-page-config__meta">
        <span class="acl-page-config__meta-title">{{ pageTitle }}</span>
        <span class="acl-page-config__meta-code">单据页面标识：{{ pageCode }}</span>
      </div>

      <p v-if="items.length === 0" class="acl-page-config__empty">
        当前单据页面暂未声明专属业务开关或单号规则。
      </p>

      <section v-if="numberRuleItems.length" class="acl-page-config__section">
        <h3 class="acl-page-config__section-title">流水号与编码规则绑定</h3>
        <div v-for="item in numberRuleItems" :key="item.configKey" class="acl-page-config__field">
          <label class="acl-page-config__label">{{ item.configName }}</label>
          <fluent-dropdown
            style="width: 100%;"
            @change="e => item.configValue = e.target.value">
            <fluent-listbox>
              <fluent-option value="" :selected="!item.configValue">-- 未绑定规则（不自动生成单号） --</fluent-option>
              <fluent-option
                v-for="rule in codeRules"
                :key="rule.id"
                :value="String(rule.id)"
                :selected="String(rule.id) === String(item.configValue ?? '')">
                {{ rule.displayText || (rule.code + ' - ' + rule.name) }}
              </fluent-option>
            </fluent-listbox>
          </fluent-dropdown>
          <p v-if="item.description" class="acl-page-config__hint">{{ item.description }}</p>
        </div>
      </section>

      <section v-if="printTemplateItems.length" class="acl-page-config__section">
        <h3 class="acl-page-config__section-title">打印模板绑定</h3>
        <div v-for="item in printTemplateItems" :key="item.configKey" class="acl-page-config__field">
          <label class="acl-page-config__label">{{ item.configName }}</label>
          <fluent-dropdown
            style="width: 100%;"
            @change="e => item.configValue = e.target.value">
            <fluent-listbox>
              <fluent-option value="" :selected="!item.configValue">-- 未绑定打印模板 --</fluent-option>
              <fluent-option
                v-for="tpl in printTemplates"
                :key="tpl.id"
                :value="String(tpl.code)"
                :selected="String(tpl.code) === String(item.configValue ?? '') || String(tpl.id) === String(item.configValue ?? '')">
                {{ tpl.displayText || (tpl.code + ' - ' + tpl.name) }}
              </fluent-option>
            </fluent-listbox>
          </fluent-dropdown>
          <p v-if="item.description" class="acl-page-config__hint">{{ item.description }}</p>
        </div>
      </section>

      <section v-if="enableItems.length" class="acl-page-config__section">
        <h3 class="acl-page-config__section-title">业务功能控制开关</h3>
        <div v-for="item in enableItems" :key="item.configKey" class="acl-page-config__switch">
          <label class="acl-page-config__switch-label">
          <fluent-switch
            :aria-label="item.configName"
            :checked="isEnabled(item)"
            @change="e => item.configValue = e.target.checked ? 'true' : 'false'">
          </fluent-switch>
          <span>{{ item.configName }}</span>
          </label>
          <p v-if="item.description" class="acl-page-config__hint">{{ item.description }}</p>
        </div>
      </section>

      <section v-for="item in customFormItems" :key="item.configKey" class="acl-page-config__section">
        <h3 class="acl-page-config__section-title">{{ item.configName }}</h3>
        <p v-if="item.description" class="acl-page-config__hint">{{ item.description }}</p>
        <EntityFormBody
          v-model="item.formDraft"
          :ui-config="item.formConfig"
          :entity-name="'PageConfig.' + item.configKey"
          :is-new="false" />
      </section>

      <section v-if="legacyCustomItems.length" class="acl-page-config__section">
        <h3 class="acl-page-config__section-title">其他扩展配置</h3>
        <div v-for="item in legacyCustomItems" :key="item.configKey" class="acl-page-config__field">
          <label class="acl-page-config__label">{{ item.configName }}</label>
          <fluent-text-input
            :value="item.configValue || ''"
            :placeholder="item.defaultValue || ''"
            style="width: 100%;"
            @input="e => item.configValue = e.target.value">
          </fluent-text-input>
          <p v-if="item.description" class="acl-page-config__hint">{{ item.description }}</p>
        </div>
      </section>
    </div>
  </AclDialog>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import EntityFormBody from '/_content/ACLPlugins.Core/vue-components/views/EntityFormBody.vue';
import { normalizeMeta } from '/_content/ACLPlugins.Core/vue-components/views/helpers/normalizeMeta.js';

function visibleRules(spec) {
  const values = spec.visibleWhenValues;
  if (!Array.isArray(values) || values.length === 0) return [];
  const field = spec.visibleWhenField || 'provider';
  const children = values.map(v => ({ field, operator: '==', value: v }));
  const condition = children.length === 1 ? children[0] : { logic: 'OR', children };
  return [{ behavior: 'Visible', condition }];
}

function specToProp(spec) {
  const editor = String(spec.editor || 'text').toLowerCase();
  const opts = spec.options || [];
  const isSelect = editor === 'select' || (Array.isArray(opts) && opts.length > 0);
  return {
    propertyName: spec.rowField || '',
    label: spec.label || spec.key || '',
    editorType: isSelect ? 'Dropdown' : (editor === 'number' ? 'Number' : (editor === 'password' ? 'Password' : 'Text')),
    placeholder: spec.placeholder || '',
    isRequired: !!spec.isRequired,
    min: spec.min,
    max: spec.max,
    enumOptions: opts.map(o => ({
      key: o.key,
      value: o.value !== undefined ? o.value : o.rawValue,
      label: o.label
    })),
    dynamicRules: visibleRules(spec)
  };
}

function parseObject(raw) {
  if (!raw || typeof raw !== 'string') return {};
  try {
    const obj = JSON.parse(raw);
    return obj && typeof obj === 'object' && !Array.isArray(obj) ? obj : {};
  } catch {
    return {};
  }
}

function buildFormDraft(specs, configValue, defaultValue) {
  const values = { ...parseObject(defaultValue), ...parseObject(configValue) };
  const draft = {};
  (specs || []).forEach(spec => {
    const field = spec.rowField || '';
    if (!field) return;
    const camel = field.charAt(0).toLowerCase() + field.slice(1);
    const pascal = field.charAt(0).toUpperCase() + field.slice(1);
    const cur = values[field] ?? values[camel] ?? values[pascal];
    draft[field] = cur !== undefined && cur !== null && cur !== '' ? cur : (spec.defaultValue ?? '');
  });
  return draft;
}

export default {
  name: 'PageConfigDialog',
  components: { AclDialog, EntityFormBody },
  props: {
    model: { type: Object, default: () => ({}) },
    onRequestClose: { type: Function, default: null }
  },
  data() {
    const src = normalizeMeta(this.model || {});
    const rules = (src.availableCodeRules || []).map(r => ({
      id: String(r.id ?? ''),
      code: r.code || '',
      name: r.name || '',
      displayText: r.displayText || ''
    }));
    const printTemplates = (src.availablePrintTemplates || []).map(t => ({
      id: String(t.id ?? ''),
      code: t.code || '',
      name: t.name || '',
      engine: t.engine || '',
      displayText: t.displayText || ''
    }));
    const items = (src.items || []).map(i => {
      let configValue = i.configValue ?? '';
      const configType = i.configType;
      if (configType === 'NumberRule' && configValue) {
        const matched = rules.find(r => r.code === configValue || r.id === configValue);
        if (matched) {
          configValue = matched.id;
        }
      }
      const fieldSpecs = i.fieldSpecs || [];
      const defaultValue = i.defaultValue ?? '';
      const formDraft = fieldSpecs.length
        ? buildFormDraft(fieldSpecs, configValue, defaultValue)
        : {};
      return {
        configKey: i.configKey,
        configName: i.configName,
        configType,
        configValue,
        defaultValue,
        description: i.description || '',
        fieldSpecs,
        formDraft,
        formConfig: {
          formColumns: fieldSpecs.length >= 4 ? 2 : 1,
          defaultGroupStyle: 'plain',
          detailProperties: fieldSpecs.map(specToProp).filter(p => p.propertyName)
        }
      };
    });
    return {
      open: true,
      saving: false,
      dialogId: `page-config-${Date.now()}`,
      pageCode: src.pageCode || '',
      viewCode: src.viewCode || '',
      pageTitle: src.pageTitle || '',
      orgId: src.orgId ?? null,
      items,
      codeRules: rules,
      printTemplates
    };
  },
  computed: {
    numberRuleItems() {
      return this.items.filter(i => i.configType === 'NumberRule');
    },
    printTemplateItems() {
      return this.items.filter(i => i.configType === 'PrintTemplate' && !(Array.isArray(i.fieldSpecs) && i.fieldSpecs.length > 0));
    },
    dialogWidth() {
      return this.customFormItems.length ? '760px' : '520px';
    },
    enableItems() {
      return this.items.filter(i => i.configType === 'Enable');
    },
    customFormItems() {
      return this.items.filter(i =>
        (i.configType === 'Custom' || i.configType === 'PrintTemplate')
        && Array.isArray(i.fieldSpecs)
        && i.fieldSpecs.length > 0);
    },
    legacyCustomItems() {
      return this.items.filter(i =>
        i.configType !== 'NumberRule'
        && i.configType !== 'Enable'
        && i.configType !== 'PrintTemplate'
        && !(Array.isArray(i.fieldSpecs) && i.fieldSpecs.length > 0));
    }
  },
  methods: {
    isEnabled(item) {
      const raw = item.configValue || item.defaultValue || '';
      return raw === 'true' || raw === 'True' || raw === '1';
    },
    close() {
      this.open = false;
      this.onRequestClose?.();
    },
    async save() {
      if (!window.HostUI?.executeCommand) {
        this.$toast?.error('Host UI 桥接未就绪');
        return;
      }
      this.saving = true;
      try {
        const items = this.items.map(item => {
          if (Array.isArray(item.fieldSpecs) && item.fieldSpecs.length > 0) {
            return {
              ...item,
              configValue: JSON.stringify(item.formDraft || {})
            };
          }
          return item;
        });
        const res = normalizeMeta(await window.HostUI.executeCommand('PageConfigDrawer', {
          action: 'save',
          pageCode: this.pageCode,
          viewCode: this.viewCode,
          orgId: this.orgId,
          items
        }));
        if (res && res.successStatus === false) {
          throw new Error(res.message || '保存失败');
        }
        if (res?.message) this.$toast?.success(res.message);
        this.close();
      } catch (err) {
        this.$toast?.error(err.message || '保存页面配置失败');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>

<style>
.acl-page-config {
  display: flex;
  flex-direction: column;
  gap: var(--acl-gap-lg, 12px);
  font-family: var(--acl-font-family);
  color: var(--acl-color-text-primary);
  font-size: var(--acl-font-size-base);
}

.acl-page-config__meta {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: var(--acl-gap-md, 8px) var(--acl-gap-lg, 12px);
  background: var(--acl-color-bg-surface, var(--acl-color-bg-hover));
  border: 1px solid var(--acl-color-border-light);
  border-radius: var(--acl-radius-md, 6px);
}

.acl-page-config__meta-title {
  font-weight: 600;
}

.acl-page-config__meta-code {
  font-size: var(--acl-font-size-xs, 11px);
  color: var(--acl-color-text-muted);
}

.acl-page-config__empty {
  margin: 0;
  padding: 28px 8px;
  text-align: center;
  color: var(--acl-color-text-muted);
}

.acl-page-config__section-title {
  margin: 0 0 var(--acl-gap-sm, 6px);
  font-size: var(--acl-font-size-base);
  font-weight: 600;
}

.acl-page-config__field,
.acl-page-config__switch {
  display: flex;
  flex-direction: column;
  gap: 4px;
  margin-bottom: var(--acl-gap-md, 8px);
}

.acl-page-config__label {
  font-size: var(--acl-font-size-sm, 12px);
  font-weight: 500;
}

.acl-page-config__hint {
  margin: 0 0 var(--acl-gap-sm, 6px);
  font-size: var(--acl-font-size-xs, 11px);
  color: var(--acl-color-text-muted);
}
</style>
