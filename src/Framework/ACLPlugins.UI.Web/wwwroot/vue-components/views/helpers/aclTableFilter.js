import { pickField } from './viewPageMode.js';

export function registerAclTableFilter(AclColumnFilter) {
  const vxe = window.VXETable || window.VxeTable;
  if (!vxe?.renderer?.mixin) return;
  if (window.__aclFilterRendererRegistered === 'v4-nofooter') return;

  const createElement = window.Vue && typeof window.Vue.h === 'function'
    ? window.Vue.h
    : (typeof Vue !== 'undefined' && typeof Vue.h === 'function' ? Vue.h : null);
  if (!createElement || !AclColumnFilter) return;

  vxe.renderer.mixin({
    FilterContent: {
      showTableFilterFooter: false,
      renderFilter(renderOpts, params) {
        const enumOptions = renderOpts && (renderOpts.enumOptions
          || (renderOpts.props && renderOpts.props.enumOptions));
        return [createElement(AclColumnFilter, {
          params: Object.assign({}, params, enumOptions ? { enumOptions } : null)
        })];
      },
      filterResetMethod({ options }) {
        (options || []).forEach(option => {
          option.data = { vals: [], sVal: '' };
          option.checked = false;
        });
      },
      filterMethod({ option, row, column }) {
        const vals = (option && option.data && option.data.vals) || [];
        if (!vals.length) return true;
        const field = column.property || column.field;
        const cell = pickField(row, field);
        const key = cell === null || cell === undefined ? '' : String(cell);
        return vals.map(String).includes(key);
      }
    }
  });
  window.__aclFilterRendererRegistered = 'v4-nofooter';
}
