<template>
  <AclDialog
    :visible="open"
    :dialog-id="dialogId"
    :title="title || '编码段参数'"
    width="520px"
    :overflow-visible="true"
    @close="close"
    @confirm="confirm">
    <div class="acl-code-rule-param-dialog">
      <section v-if="specs.length" class="acl-code-rule-param-dialog__section">
        <div class="acl-code-rule-param-dialog__title">算法参数</div>
        <EntityFormBody
          v-model="draft"
          :ui-config="formConfig"
          entity-name="CodeRuleDetail"
          :is-new="false" />
      </section>
      <section v-if="allowTransforms" class="acl-code-rule-param-dialog__section">
        <div class="acl-code-rule-param-dialog__title-row">
          <div class="acl-code-rule-param-dialog__title">加工</div>
          <fluent-button appearance="transparent" @click.prevent="addStep">添加</fluent-button>
        </div>
        <p class="acl-code-rule-param-dialog__hint">仅自定义段常用：截取、大小写、补位、替换。</p>
        <div v-if="!steps.length" class="acl-code-rule-param-dialog__empty">未添加加工</div>
        <div
          v-for="(step, index) in steps"
          :key="step._id"
          class="acl-code-rule-param-dialog__step">
          <div class="acl-code-rule-param-dialog__step-head">
            <span class="acl-code-rule-param-dialog__step-index">{{ index + 1 }}</span>
            <fluent-dropdown
              class="acl-code-rule-param-dialog__control"
              :aria-label="'加工步骤 ' + (index + 1)"
              @change="e => onStepKeyChange(step, e.target.value)">
              <fluent-listbox>
                <fluent-option value="" :selected="!step.key">选择加工</fluent-option>
                <fluent-option
                  v-for="item in availableTransforms"
                  :key="item.key || item.Key"
                  :value="String(item.key || item.Key)"
                  :selected="String(step.key) === String(item.key || item.Key)">
                  {{ item.name || item.Name }}
                </fluent-option>
              </fluent-listbox>
            </fluent-dropdown>
            <fluent-button appearance="transparent" title="上移" :disabled="index === 0" @click.prevent="moveStep(index, -1)">↑</fluent-button>
            <fluent-button appearance="transparent" title="下移" :disabled="index === steps.length - 1" @click.prevent="moveStep(index, 1)">↓</fluent-button>
            <fluent-button appearance="transparent" title="删除" @click.prevent="removeStep(index)">×</fluent-button>
          </div>
          <div v-if="stepSpecs(step).length" class="acl-code-rule-param-dialog__step-body">
            <label
              v-for="spec in stepSpecs(step)"
              :key="spec.key || spec.Key"
              class="acl-code-rule-param-dialog__field">
              <span>{{ spec.label || spec.Label || spec.key || spec.Key }}</span>
              <fluent-dropdown
                v-if="isSelect(spec)"
                class="acl-code-rule-param-dialog__control"
                :aria-label="spec.label || spec.Label || spec.key || spec.Key"
                @change="e => setStepParam(step, spec, e.target.value)">
                <fluent-listbox>
                  <fluent-option
                    v-for="opt in specOptions(spec)"
                    :key="optValue(opt)"
                    :value="optValue(opt)"
                    :selected="String(stepParam(step, spec)) === optValue(opt)">
                    {{ optLabel(opt) }}
                  </fluent-option>
                </fluent-listbox>
              </fluent-dropdown>
              <fluent-text-input
                v-else-if="isNumber(spec)"
                class="acl-code-rule-param-dialog__control"
                type="number"
                :aria-label="spec.label || spec.Label || spec.key || spec.Key"
                :min="spec.min ?? spec.Min"
                :max="spec.max ?? spec.Max"
                :value="stepParam(step, spec)"
                @input="e => setStepParam(step, spec, e.target.value === '' ? null : Number(e.target.value))" />
              <fluent-text-input
                v-else
                class="acl-code-rule-param-dialog__control"
                type="text"
                :aria-label="spec.label || spec.Label || spec.key || spec.Key"
                :placeholder="spec.placeholder || spec.Placeholder || ''"
                :value="stepParam(step, spec)"
                @input="e => setStepParam(step, spec, e.target.value)" />
            </label>
          </div>
        </div>
      </section>
    </div>
  </AclDialog>
</template>

<script>
import AclDialog from '/_content/ACLPlugins.Core/vue-components/AclDialog.vue';
import EntityFormBody from '/_content/ACLPlugins.Core/vue-components/views/EntityFormBody.vue';

let stepSeq = 0;

export default {
  name: 'CodeRuleParamDialog',
  components: { AclDialog, EntityFormBody },
  props: {
    title: { type: String, default: '编码段参数' },
    specs: { type: Array, default: () => [] },
    values: { type: Object, default: () => ({}) },
    transforms: { type: Array, default: () => [] },
    availableTransforms: { type: Array, default: () => [] },
    // 由单元格按 SegmentKind=Custom 且 Role≠Check 算出后传入
    allowTransforms: { type: Boolean, default: false },
    onConfirmed: { type: Function, default: null },
    onRequestClose: { type: Function, default: null }
  },
  data() {
    return {
      open: true,
      draft: {},
      steps: [],
      dialogId: `code-rule-param-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
    };
  },
  computed: {
    formConfig() {
      return {
        formColumns: 1,
        defaultGroupStyle: 'plain',
        detailProperties: (this.specs || []).map(spec => this.specToProp(spec)).filter(p => p.propertyName)
      };
    }
  },
  created() {
    this.resetDraft();
    this.resetSteps();
  },
  methods: {
    specToProp(spec) {
      const editor = String(spec.editor || spec.Editor || 'text').toLowerCase();
      const opts = spec.options || spec.Options || [];
      const isSelect = editor === 'select' || (Array.isArray(opts) && opts.length > 0);
      return {
        propertyName: this.specField(spec),
        label: spec.label || spec.Label || spec.key || spec.Key || '',
        editorType: isSelect ? 'Dropdown' : (editor === 'number' ? 'Number' : 'Text'),
        placeholder: spec.placeholder || spec.Placeholder || '',
        isRequired: !!(spec.isRequired || spec.IsRequired),
        min: spec.min ?? spec.Min,
        max: spec.max ?? spec.Max,
        enumOptions: opts.map(o => ({
          key: o.key || o.Key,
          value: o.value !== undefined ? o.value : o.RawValue,
          label: o.label || o.Label
        }))
      };
    },
    specField(spec) {
      return spec.rowField || spec.RowField || spec.key || spec.Key || '';
    },
    specKey(spec) {
      return spec.key || spec.Key || '';
    },
    isSelect(spec) {
      const editor = String(spec.editor || spec.Editor || '').toLowerCase();
      const opts = this.specOptions(spec);
      return editor === 'select' || (Array.isArray(opts) && opts.length > 0);
    },
    isNumber(spec) {
      return String(spec.editor || spec.Editor || '').toLowerCase() === 'number';
    },
    specOptions(spec) {
      return spec.options || spec.Options || [];
    },
    optValue(opt) {
      const v = opt.value !== undefined ? opt.value : (opt.RawValue !== undefined ? opt.RawValue : opt.key || opt.Key);
      return v == null ? '' : String(v);
    },
    optLabel(opt) {
      return opt.label || opt.Label || this.optValue(opt);
    },
    findTransform(key) {
      return (this.availableTransforms || []).find(t => String(t.key || t.Key) === String(key));
    },
    stepSpecs(step) {
      const item = this.findTransform(step.key);
      return item ? (item.paramSpecs || item.ParamSpecs || []) : [];
    },
    stepParam(step, spec) {
      const key = this.specKey(spec);
      const cur = step[key];
      if (cur !== undefined && cur !== null && cur !== '') return cur;
      return spec.defaultValue ?? spec.DefaultValue ?? '';
    },
    setStepParam(step, spec, value) {
      const key = this.specKey(spec);
      if (!key) return;
      step[key] = value;
    },
    applyDefaults(step, key) {
      const item = this.findTransform(key);
      const next = { _id: step._id, key };
      (item?.paramSpecs || item?.ParamSpecs || []).forEach(spec => {
        const k = this.specKey(spec);
        if (!k) return;
        const def = spec.defaultValue ?? spec.DefaultValue;
        next[k] = this.isNumber(spec) ? Number(def ?? 0) : (def ?? '');
      });
      return next;
    },
    onStepKeyChange(step, key) {
      const index = this.steps.indexOf(step);
      if (index < 0) return;
      this.steps.splice(index, 1, this.applyDefaults(step, key));
    },
    addStep() {
      const first = this.availableTransforms[0];
      const key = first ? (first.key || first.Key || '') : '';
      this.steps.push(this.applyDefaults({ _id: `t${++stepSeq}` }, key));
    },
    removeStep(index) {
      this.steps.splice(index, 1);
    },
    moveStep(index, delta) {
      const next = index + delta;
      if (next < 0 || next >= this.steps.length) return;
      const copy = this.steps.slice();
      const [item] = copy.splice(index, 1);
      copy.splice(next, 0, item);
      this.steps = copy;
    },
    resetDraft() {
      const next = {};
      (this.specs || []).forEach(spec => {
        const field = this.specField(spec);
        if (!field) return;
        const cur = this.values[field];
        const def = spec.defaultValue ?? spec.DefaultValue;
        next[field] = cur !== undefined && cur !== null && cur !== '' ? cur : (def ?? '');
      });
      this.draft = next;
    },
    resetSteps() {
      this.steps = (this.transforms || []).map(raw => {
        const key = raw.key || raw.Key || '';
        const step = this.applyDefaults({ _id: `t${++stepSeq}` }, key);
        Object.keys(raw || {}).forEach(k => {
          if (k === 'key' || k === 'Key' || k === '_id') return;
          step[k] = raw[k];
        });
        return step;
      });
    },
    packSteps() {
      if (!this.allowTransforms) return [];
      return this.steps
        .filter(step => step.key)
        .map(step => {
          const packed = { key: step.key };
          this.stepSpecs(step).forEach(spec => {
            const k = this.specKey(spec);
            if (!k) return;
            packed[k] = this.isNumber(spec) ? Number(this.stepParam(step, spec)) : this.stepParam(step, spec);
          });
          return packed;
        });
    },
    close() {
      this.open = false;
      this.onRequestClose?.();
    },
    confirm() {
      this.onConfirmed?.({
        values: { ...this.draft },
        transforms: this.packSteps()
      });
      this.close();
    }
  }
};
</script>

<style scoped>
.acl-code-rule-param-dialog {
  display: flex;
  flex-direction: column;
  gap: var(--acl-form-col-gap, 12px);
}
.acl-code-rule-param-dialog__section {
  display: flex;
  flex-direction: column;
  gap: var(--acl-form-row-gap, 8px);
}
.acl-code-rule-param-dialog__title-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--acl-form-row-gap, 8px);
}
.acl-code-rule-param-dialog__title {
  font-weight: 600;
  font-size: var(--acl-font-size-base, 12px);
  color: var(--acl-color-text-primary);
}
.acl-code-rule-param-dialog__hint,
.acl-code-rule-param-dialog__empty {
  margin: 0;
  color: var(--acl-color-text-secondary);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-code-rule-param-dialog__step {
  border: 1px solid var(--acl-color-border);
  border-radius: var(--acl-radius-md, var(--acl-control-border-radius));
  padding: var(--acl-form-card-padding, 8px 10px);
  display: flex;
  flex-direction: column;
  gap: var(--acl-form-row-gap, 8px);
}
.acl-code-rule-param-dialog__step-head {
  display: flex;
  align-items: center;
  gap: var(--acl-form-item-gap, 4px);
}
.acl-code-rule-param-dialog__step-index {
  min-width: 1.2em;
  color: var(--acl-color-text-secondary);
  font-size: var(--acl-font-size-base, 12px);
}
.acl-code-rule-param-dialog__step-body {
  display: flex;
  flex-direction: column;
  gap: var(--acl-form-row-gap, 8px);
  padding-left: calc(var(--acl-form-col-gap, 12px) + 0.4em);
}
.acl-code-rule-param-dialog__field {
  display: flex;
  flex-direction: column;
  gap: var(--acl-form-item-gap, 4px);
  font-size: var(--acl-font-size-base, 12px);
  color: var(--acl-color-text-primary);
}
.acl-code-rule-param-dialog__control {
  width: 100%;
  min-height: var(--acl-control-height, 26px);
  box-sizing: border-box;
}
</style>
