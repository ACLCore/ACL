<template>
  <div class="acl-code-rule-params" @click.stop="openDialog">
    <span v-if="!hasAlgorithm" class="acl-code-rule-params__hint">请先选择编码段</span>
    <span v-else-if="!specs.length && !allowTransforms" class="acl-code-rule-params__hint">无需配置</span>
    <fluent-text-input
      v-else
      class="acl-lookup-fluent-field"
      :value="summary"
      readonly
      placeholder="点击设置参数"
      :title="summary || '点击设置参数'">
      <fluent-button
        slot="end"
        appearance="transparent"
        class="acl-lookup-fluent-btn"
        title="点击设置参数"
        @click.prevent.stop="openDialog">
        <iconify-icon icon="fluent:settings-24-regular" class="acl-lookup-icon"></iconify-icon>
      </fluent-button>
    </fluent-text-input>
  </div>
</template>

<script>
import { openComponentDialog } from '/_content/ACLPlugins.Core/vue-components/helpers/aclDialogHost.js';

export default {
  name: 'CodeRuleParamCell',
  emits: ['change'],
  props: {
    row: { type: Object, required: true },
    col: { type: Object, default: () => ({}) },
    mode: { type: String, default: 'display' }
  },
  data() {
    return { opening: false, prevSpecs: null };
  },
  computed: {
    specs() {
      const list = this.row && (this.row.paramSpecs || this.row.ParamSpecs);
      return Array.isArray(list) ? list : [];
    },
    availableTransforms() {
      const list = this.row && (this.row.availableTransforms || this.row.AvailableTransforms);
      return Array.isArray(list) ? list : [];
    },
    storedTransforms() {
      const raw = this.read(this.row, 'transforms');
      if (!raw) return [];
      if (Array.isArray(raw)) return raw;
      if (typeof raw !== 'string') return [];
      try {
        const parsed = JSON.parse(raw);
        return Array.isArray(parsed) ? parsed : [];
      } catch (e) {
        return [];
      }
    },
    specSignature() {
      return this.specs.map(s => `${s.key || s.Key}:${s.rowField || s.RowField}`).join('|');
    },
    hasAlgorithm() {
      const name = this.read(this.row, 'algorithmClassName');
      return !!(name && String(name).trim());
    },
    dialogTitle() {
      const name = this.read(this.row, 'algorithmName');
      return name ? `${name}参数` : '编码段参数';
    },
    // 仅 Custom(0) 且非 Check(1)；未回填 kind 时不显示加工
    allowTransforms() {
      const kind = Number(this.read(this.row, 'segmentKind'));
      const role = Number(this.read(this.row, 'algorithmRole'));
      return kind === 0 && role !== 1;
    },
    currentValues() {
      const values = {};
      this.specs.forEach(spec => {
        const field = this.draftField(spec);
        if (field) values[field] = this.displayValue(spec);
      });
      return values;
    },
    storedParameters() {
      const raw = this.read(this.row, 'parameters');
      if (!raw || typeof raw !== 'string') return {};
      try {
        const parsed = JSON.parse(raw);
        return parsed && typeof parsed === 'object' ? parsed : {};
      } catch (e) {
        return {};
      }
    },
    summary() {
      const parts = this.specs.map(spec => {
        const val = this.displayValue(spec);
        if (val === '' || val == null) return '';
        if (this.isSelect(spec)) {
          const opt = this.specOptions(spec).find(o => this.optValue(o) === String(val));
          return opt ? this.optLabel(opt) : String(val);
        }
        return String(val);
      }).filter(Boolean);

      if (this.allowTransforms) {
        const transformParts = this.storedTransforms.map(step => this.transformSummary(step)).filter(Boolean);
        if (transformParts.length) parts.push(transformParts.join(' → '));
      }
      return parts.join(' · ');
    }
  },
  watch: {
    specSignature: {
      immediate: true,
      handler() {
        const next = this.specs;
        if (this.prevSpecs && this.signatureOf(this.prevSpecs) !== this.specSignature) {
          this.clearSpecFields(this.prevSpecs);
          this.$emit('change', 'parameters', null);
          this.applyDefaults(true);
          if (!this.allowTransforms) this.$emit('change', 'transforms', '');
        }
        this.prevSpecs = next.slice();
      }
    },
    allowTransforms(allow) {
      if (!allow && this.storedTransforms.length)
        this.$emit('change', 'transforms', '');
    }
  },
  methods: {
    signatureOf(list) {
      return (list || []).map(s => `${s.key || s.Key}:${s.rowField || s.RowField}`).join('|');
    },
    specField(spec) {
      return spec.rowField || spec.RowField || '';
    },
    specKey(spec) {
      return spec.key || spec.Key || '';
    },
    draftField(spec) {
      return this.specField(spec) || this.specKey(spec);
    },
    specOptions(spec) {
      return spec.options || spec.Options || [];
    },
    isSelect(spec) {
      const editor = String(spec.editor || spec.Editor || '').toLowerCase();
      const opts = this.specOptions(spec);
      return editor === 'select' || (Array.isArray(opts) && opts.length > 0);
    },
    isNumber(spec) {
      return String(spec.editor || spec.Editor || '').toLowerCase() === 'number';
    },
    optValue(opt) {
      const v = opt.value !== undefined ? opt.value : (opt.RawValue !== undefined ? opt.RawValue : opt.key || opt.Key);
      return v == null ? '' : String(v);
    },
    optLabel(opt) {
      return opt.label || opt.Label || this.optValue(opt);
    },
    read(row, field) {
      if (!row || !field) return '';
      const camel = field.charAt(0).toLowerCase() + field.slice(1);
      const pascal = field.charAt(0).toUpperCase() + field.slice(1);
      if (row[camel] !== undefined && row[camel] !== null) return row[camel];
      if (row[pascal] !== undefined && row[pascal] !== null) return row[pascal];
      return row[field] ?? '';
    },
    displayValue(spec, ignoreStored = false) {
      const field = this.specField(spec);
      const cur = ignoreStored ? '' : (field ? this.read(this.row, field) : this.storedParameters[this.specKey(spec)]);
      if (cur !== '' && cur != null) return cur;
      return spec.defaultValue ?? spec.DefaultValue ?? '';
    },
    findTransform(key) {
      return this.availableTransforms.find(t => String(t.key || t.Key) === String(key));
    },
    transformSummary(step) {
      const key = step.key || step.Key || '';
      const item = this.findTransform(key);
      const name = item ? (item.name || item.Name || key) : key;
      const specs = item ? (item.paramSpecs || item.ParamSpecs || []) : [];
      const bits = specs.map(spec => {
        const k = this.specKey(spec);
        const val = step[k];
        if (val === '' || val == null) return '';
        if (this.isSelect(spec)) {
          const opt = this.specOptions(spec).find(o => this.optValue(o) === String(val));
          return opt ? this.optLabel(opt) : String(val);
        }
        return String(val);
      }).filter(Boolean);
      return bits.length ? `${name}(${bits.join(',')})` : name;
    },
    clearSpecFields(specs) {
      (specs || []).forEach(spec => {
        const field = this.specField(spec);
        if (field) this.$emit('change', field, null);
      });
    },
    applyDefaults(force) {
      this.specs.forEach(spec => {
        const field = this.specField(spec);
        const def = spec.defaultValue ?? spec.DefaultValue;
        if (!field || def == null || def === '') return;
        const cur = this.read(this.row, field);
        if (force || cur === '' || cur == null) {
          this.$emit('change', field, this.isNumber(spec) ? Number(def) : def);
        }
      });
      if (force && this.specs.some(spec => !this.specField(spec))) {
        this.$emit('change', 'parameters', this.packParameters({}, true));
      }
    },
    async loadAvailableTransforms() {
      const local = this.availableTransforms;
      if (local.length) return local;
      try {
        const res = await fetch('/api/CodeRule/transforms', { credentials: 'include' });
        if (!res.ok) return [];
        const body = await res.json();
        const list = body?.data ?? body?.Data ?? [];
        if (Array.isArray(list) && list.length && this.row) {
          this.$emit('change', 'availableTransforms', list);
        }
        return Array.isArray(list) ? list : [];
      } catch (e) {
        console.error(e);
        return [];
      }
    },
    async openDialog() {
      if (!this.hasAlgorithm || (!this.specs.length && !this.allowTransforms) || this.opening) return;
      this.opening = true;
      try {
        const catalog = this.allowTransforms ? await this.loadAvailableTransforms() : [];
        await openComponentDialog(
          '/_content/ACLPlugins.Core.Foundation/dialogs/CodeRuleParamDialog.vue',
          {
            title: this.dialogTitle,
            specs: this.specs,
            values: this.currentValues,
            transforms: this.allowTransforms ? this.storedTransforms : [],
            availableTransforms: catalog,
            allowTransforms: this.allowTransforms,
            onConfirmed: result => this.onConfirm(result),
            onRequestClose: () => {
              window.setTimeout(() => { this.opening = false; }, 300);
            }
          },
          { $toast: this.$toast }
        );
      } catch (err) {
        this.opening = false;
        console.error(err);
      }
    },
    onConfirm(result) {
      const payload = result || {};
      const updates = payload.values || payload;
      this.specs.forEach(spec => {
        const field = this.specField(spec);
        if (field && field in updates) this.$emit('change', field, updates[field]);
      });
      this.$emit('change', 'parameters', this.packParameters(updates));
      if (this.allowTransforms) {
        const transforms = Array.isArray(payload.transforms) ? payload.transforms : this.storedTransforms;
        this.$emit('change', 'transforms', transforms.length ? JSON.stringify(transforms) : '');
      } else if (this.storedTransforms.length) {
        this.$emit('change', 'transforms', '');
      }
    },
    packParameters(updates, ignoreStored = false) {
      const dict = {};
      this.specs.forEach(spec => {
        const key = this.specKey(spec);
        if (!key) return;
        const val = updates[this.draftField(spec)] ?? this.displayValue(spec, ignoreStored);
        dict[key] = this.isNumber(spec) ? Number(val) : val;
      });
      return JSON.stringify(dict);
    }
  }
};
</script>
