/**
 * ACLPlugins Blazor AclTable 薄宿主
 * 只负责 mount / 传 JSON / 回传事件，列渲染全部走 AclTable.vue。
 */
(function () {
  function parseConfig(configJson) {
    if (configJson == null || configJson === '') return {};
    if (typeof configJson === 'object') return configJson;
    try {
      return JSON.parse(configJson);
    } catch (err) {
      console.error('[AclTableBlazor] invalid config JSON', err);
      return {};
    }
  }

  function stringifyRow(row) {
    try {
      return JSON.stringify(row ?? {});
    } catch (_) {
      return '{}';
    }
  }

  function pickRowKey(row, keyField) {
    if (!row || !keyField) return null;
    const camel = keyField.charAt(0).toLowerCase() + keyField.slice(1);
    const pascal = keyField.charAt(0).toUpperCase() + keyField.slice(1);
    const val = row[keyField] ?? row[camel] ?? row[pascal];
    return val == null || val === '' ? null : String(val);
  }

  window.AclTableBlazor = window.AclTableBlazor || {
    instances: {},

    mount: async function (containerId, dotNetRef, configJson) {
      this.destroy(containerId);

      const container = document.getElementById(containerId);
      if (!container) return;

      const loaderOptions = (window.AclEnsureVueLoaderOptions && window.AclEnsureVueLoaderOptions())
        || window.vueLoaderOptions;
      if (!window.Vue || !loaderOptions || !window['vue3-sfc-loader']) {
        console.error('[AclTableBlazor] Vue loader is not ready');
        return;
      }

      const { loadModule } = window['vue3-sfc-loader'];
      let AclTableComponent;
      try {
        AclTableComponent = await loadModule('/_content/ACLPlugins.Core/vue-components/AclTable.vue', loaderOptions);
      } catch (err) {
        console.error('[AclTableBlazor] Failed to load AclTable.vue', err);
        return;
      }

      const config = parseConfig(configJson);
      const { reactive, h } = window.Vue;
      const state = reactive({
        data: config.items || [],
        columns: config.columns || [],
        selectedId: config.selectedId == null ? null : String(config.selectedId),
        rowHeight: config.rowHeight || 24,
        headerHeight: config.headerHeight || 26,
        showPager: config.showPager !== undefined ? config.showPager : true,
        serverTotal: config.serverTotal !== undefined ? config.serverTotal : -1,
        pageIndex: config.pageIndex || 1,
        pageSize: config.pageSize || 25,
        pageSizes: config.pageSizes || [25, 50, 100, 500, 1000, 2500, 5000],
        keyField: config.keyField || 'id',
        loading: !!config.loading,
        rowDrag: !!config.rowDrag,
        treeConfig: config.treeConfig || null,
        schemaEditable: !!config.schemaEditable
      });

      const app = window.Vue.createApp({
        setup() {
          const selectRow = (row, rowIndex) => {
            if (!row) return;
            const nextId = pickRowKey(row, state.keyField);
            if (nextId && nextId === state.selectedId) return;
            state.selectedId = nextId;
            dotNetRef.invokeMethodAsync('OnJsRowSelect', stringifyRow(row), rowIndex ?? -1);
          };

          const onCurrentChange = (event) => {
            selectRow(event && (event.row || event.newValue), event && event.rowIndex);
          };

          const onCellClick = (event) => {
            const column = event && event.column;
            const className = column && column.className;
            if (className && String(className).includes('col--checkbox')) return;
            selectRow(event && event.row, event && event.rowIndex);
          };

          const onSortChange = (params) => {
            const field = params.property || params.field || '';
            const order = params.order || '';
            dotNetRef.invokeMethodAsync('OnJsSortChange', field, order);
          };

          const onPageChange = (params) => {
            if (state.pageIndex === params.currentPage && state.pageSize === params.pageSize) return;
            state.pageIndex = params.currentPage;
            state.pageSize = params.pageSize;
            dotNetRef.invokeMethodAsync('OnJsPageChange', params.currentPage, params.pageSize);
          };

          const onCellChange = (payload) => {
            const field = payload && payload.field;
            const row = payload && payload.row;
            const val = payload && payload.value;
            const rowIndex = payload && payload.rowIndex;
            dotNetRef.invokeMethodAsync('OnJsCellChange', field || '', stringifyRow(row), val, rowIndex ?? -1);
          };

          const onRowAction = (payload) => {
            const action = payload && payload.action;
            const row = payload && payload.row;
            const rowIndex = payload && payload.rowIndex;
            dotNetRef.invokeMethodAsync('OnJsRowAction', action || '', stringifyRow(row), rowIndex ?? -1);
          };

          const onRowDragEnd = (payload) => {
            const rows = payload && payload.rows;
            if (Array.isArray(rows)) {
              state.data = rows;
            }
            dotNetRef.invokeMethodAsync('OnJsRowDragEnd', JSON.stringify(Array.isArray(rows) ? rows : []));
          };

          const onToggleTreeExpand = (payload) => {
            const expanded = !!(payload && payload.expanded);
            const row = payload && payload.row;
            dotNetRef.invokeMethodAsync('OnJsToggleTreeExpand', expanded, stringifyRow(row));
          };

          return () => h(AclTableComponent, {
            data: state.data,
            columns: state.columns,
            selectedId: state.selectedId,
            keyField: state.keyField,
            rowHeight: state.rowHeight,
            headerHeight: state.headerHeight,
            showPager: state.showPager,
            serverTotal: state.serverTotal,
            pageIndex: state.pageIndex,
            pageSize: state.pageSize,
            pageSizes: state.pageSizes,
            loading: state.loading,
            rowDrag: state.rowDrag,
            treeConfig: state.treeConfig,
            schemaEditable: state.schemaEditable,
            editConfig: { trigger: 'dblclick', mode: 'cell', showStatus: true, showIcon: false },
            keepSource: true,
            onCurrentChange,
            onCellClick,
            onSortChange,
            onPageChange,
            onCellChange,
            onRowAction,
            onRowDragend: onRowDragEnd,
            onToggleTreeExpand
          });
        }
      });

      if (window.AclConfigureVueApp) {
        window.AclConfigureVueApp(app);
      } else {
        if (window.VxeUI) app.use(window.VxeUI);
        if (window.VXETable) app.use(window.VXETable);
      }

      app.mount(container);

      this.instances[containerId] = { app, state, dotNetRef };
    },

    setConfig: function (containerId, configJson) {
      const inst = this.instances[containerId];
      if (!inst) return;
      const config = parseConfig(configJson);
      if (config.items !== undefined) inst.state.data = config.items || [];
      if (config.columns !== undefined) inst.state.columns = config.columns || [];
      if (config.selectedId !== undefined) {
        inst.state.selectedId = config.selectedId == null ? null : String(config.selectedId);
      }
      if (config.showPager !== undefined) inst.state.showPager = config.showPager;
      if (config.serverTotal !== undefined) inst.state.serverTotal = config.serverTotal;
      if (config.pageIndex !== undefined) inst.state.pageIndex = config.pageIndex;
      if (config.pageSize !== undefined) inst.state.pageSize = config.pageSize;
      if (config.pageSizes !== undefined) inst.state.pageSizes = config.pageSizes;
      if (config.loading !== undefined) inst.state.loading = !!config.loading;
      if (config.keyField) inst.state.keyField = config.keyField;
      if (config.rowDrag !== undefined) inst.state.rowDrag = !!config.rowDrag;
      if (config.treeConfig !== undefined) inst.state.treeConfig = config.treeConfig || null;
      if (config.schemaEditable !== undefined) inst.state.schemaEditable = !!config.schemaEditable;
    },

    setData: function (containerId, itemsJson, selectedId) {
      const inst = this.instances[containerId];
      if (!inst) return;
      if (itemsJson !== undefined) {
        const items = typeof itemsJson === 'string' ? parseConfig(itemsJson) : (itemsJson || []);
        inst.state.data = Array.isArray(items) ? items : [];
      }
      if (selectedId !== undefined) {
        inst.state.selectedId = selectedId == null ? null : String(selectedId);
      }
    },

    destroy: function (containerId) {
      const inst = this.instances[containerId];
      if (inst) {
        try { inst.app.unmount(); } catch (_) {}
        delete this.instances[containerId];
      }
    }
  };
})();
