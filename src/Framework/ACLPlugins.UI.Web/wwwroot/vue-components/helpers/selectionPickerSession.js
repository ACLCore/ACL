import { markRaw } from 'vue';
import { createSelectionState } from './selectionState.js';

function plainSelectionItem(item, locked) {
  // 保持目录行为普通对象：Vue 若做成 Proxy，确认时 structuredClone 回填会失败。
  const next = locked ? { ...item, selectable: false } : { ...item };
  if (next.data != null && typeof next.data === 'object') next.data = { ...next.data };
  return markRaw(next);
}

// Shared request/selection lifecycle; it renders no view and owns no table.
export default {
  props: {
    visible: Boolean,
    sourceKey: { type: String, required: true },
    transport: { type: Object, required: true },
    initialKeys: { type: Array, default: () => [] },
    parameters: { type: Object, default: () => ({}) },
    multiple: Boolean,
    mustBeLeaf: Boolean,
    authorizationContext: { type: String, default: null },
    lockedKeys: { type: Array, default: () => [] }
  },
  emits: ['update:visible', 'confirm'],
  data: () => ({
    definition: null,
    items: [],
    keyword: '',
    sortField: null, sortOrder: null, columnFilters: {}, queryParams: {}, appliedQuery: {},
    page: 1,
    pageSize: 20,
    total: 0,
    coversAll: false,
    loading: false,
    error: '',
    ready: false,
    selectedKeys: [],
    unavailableKeys: []
  }),
  watch: {
    visible: {
      immediate: true,
      handler(value) {
        if (value) this.initialize();
        else this.invalidate();
      }
    },
    parameters: {
      deep: true,
      handler() {
        if (this.visible) this.initialize();
      }
    },
    sourceKey() {
      if (this.visible) this.initialize();
    },
    authorizationContext() {
      if (this.visible) this.initialize();
    }
  },
  mounted() {
    this._sessionChanged = () => {
      if (this.visible) this.close();
      else this.invalidate();
    };
    window.addEventListener('acl:session-changed', this._sessionChanged);
  },
  beforeUnmount() {
    window.removeEventListener('acl:session-changed', this._sessionChanged);
    this.invalidate();
  },
  methods: {
    invalidate() {
      this._version = (this._version || 0) + 1;
      this._abort?.abort();
      this._state?.close();
    },
    options() {
      return {
        sourceKey: this.sourceKey,
        parameters: this.parameters,
        authorizationContext: this.authorizationContext
      };
    },
    sync() {
      const state = this._state.snapshot();
      this.selectedKeys = state.keys;
      this.unavailableKeys = state.unavailableKeys;
    },
    async initialize() {
      this.onPickerOpening?.();
      this.invalidate();
      const version = this._version;
      this._abort = new AbortController();
      this._state = createSelectionState(this.initialKeys);
      this.ready = false;
      this.error = '';
      this.items = [];
      this.keyword = '';
      this.sortField = null; this.sortOrder = null; this.columnFilters = {}; this.queryParams = {}; this.appliedQuery = {};
      this.page = 1;
      this.loading = true;
      try {
        const token = this._state.beginResolve();
        const [definition, result] = await Promise.all([
          this.transport.definition(this.sourceKey, { signal: this._abort.signal }),
          this.transport.resolve(this.options(), this.initialKeys, { signal: this._abort.signal })
        ]);
        if (version !== this._version) return;
        this.definition = definition;
        this._state.resolve(
          token,
          result.items.map(item => plainSelectionItem(item, this.lockedKeys.includes(item.key))),
          result.unavailableKeys
        );
        this.sync();
        this.ready = true;
        await this.loadPage(version);
        await this.$nextTick();
        if (version === this._version) this.onPickerReady?.();
      } catch (error) {
        if (version === this._version && error.name !== 'AbortError') {
          this.error = error.message;
          this.ready = false;
        }
      } finally {
        if (version === this._version && !this.ready) this.loading = false;
      }
    },
    async loadPage(sessionVersion = this._version) {
      const queryVersion = this._queryVersion = (this._queryVersion || 0) + 1;
      this.loading = true;
      this.error = '';
      try {
        const result = await this.transport.candidates(
          { ...this.options(), keyword: this.keyword, pageIndex: this.page, pageSize: this.pageSize, sortField:this.sortField, sortOrder:this.sortOrder, columnFilters:this.columnFilters, queryValues:this.appliedQuery },
          { signal: this._abort.signal }
        );
        if (sessionVersion !== this._version || queryVersion !== this._queryVersion) return;
        this.items = result.items.map(item =>
          plainSelectionItem(item, this.lockedKeys.includes(item.key) || (this.mustBeLeaf && item.isLeaf !== true))
        );
        this.total = result.total;
        this.coversAll = !!result.coversAll;
      } catch (error) {
        if (sessionVersion === this._version && queryVersion === this._queryVersion && error.name !== 'AbortError') {
          this.error = error.message;
        }
      } finally {
        if (sessionVersion === this._version && queryVersion === this._queryVersion) this.loading = false;
      }
    },
    search() {
      this.page = 1;
      this.loadPage();
    },
    handlePageChange({ currentPage, pageSize }) {
      this.page = currentPage;
      this.pageSize = pageSize;
      this.loadPage();
    },
    toggle(row, checked) {
      if (!this.ready || this.loading || this.error || row.selectable === false || (this.mustBeLeaf && row.isLeaf !== true)) return;
      if (!this.multiple) {
        for (const key of this._state.snapshot().keys) this._state.remove(key);
      }
      const keys = new Set(this.selectedKeys.filter(key => this.items.some(item => item.key === key)));
      if (!this.multiple) keys.clear();
      if (checked) keys.add(row.key);
      else keys.delete(row.key);
      this._state.setPageSelection(this.items, [...keys]);
      this.sync();
    },
    removeUnavailable(key) {
      if (this.lockedKeys.includes(key)) return;
      this._state.remove(key);
      this.sync();
    },
    confirm() {
      if (!this.ready || this.loading || this.error) return;
      this.$emit('confirm', { ...this._state.confirm(), valueField: this.definition.valueField });
      this.close();
    },
    close() {
      this.invalidate();
      this.$emit('update:visible', false);
      this.onPickerClosed?.();
    }
  }
};
