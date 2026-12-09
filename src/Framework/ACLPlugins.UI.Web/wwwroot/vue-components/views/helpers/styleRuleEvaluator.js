import { normalizeMeta } from './normalizeMeta.js';
import { getRowValue } from './columnSchema.js';

export function parseCssText(cssText) {
  const style = {};
  if (!cssText) return style;
  String(cssText).split(';').forEach(part => {
    const idx = part.indexOf(':');
    if (idx <= 0) return;
    const key = part.slice(0, idx).trim();
    const val = part.slice(idx + 1).trim();
    if (!key) return;
    const camel = key.replace(/-([a-z])/g, (_, c) => c.toUpperCase());
    style[camel] = val;
  });
  return style;
}

export function evalRowExpression(expression, row, readValue = getRowValue) {
  try {
    let expr = String(expression);
    const names = new Set();
    const idRe = /[A-Za-z_][A-Za-z0-9_]*/g;
    let m;
    while ((m = idRe.exec(expr)) !== null) {
      const token = m[0];
      if (['true', 'false', 'null', 'undefined', 'and', 'or', 'not'].includes(token.toLowerCase())) continue;
      names.add(token);
    }

    for (const name of names) {
      const val = readValue(row, name);
      const num = Number(val);
      const lit = (val === null || val === undefined || val === '')
        ? '0'
        : (Number.isFinite(num) ? String(num) : JSON.stringify(String(val)));
      expr = expr.replace(new RegExp(`\\b${name}\\b`, 'g'), lit);
    }

    expr = expr
      .replace(/&&/g, '&&')
      .replace(/\|\|/g, '||')
      .replace(/\bAND\b/gi, '&&')
      .replace(/\bOR\b/gi, '||');

    if (!/^[\d\s.<>=!&|()+\-*/]+$/.test(expr)) return false;
    // eslint-disable-next-line no-new-func
    return !!Function(`"use strict"; return (${expr});`)();
  } catch {
    return false;
  }
}

export function resolveRowStyle(rules, row, uiRules = typeof window !== 'undefined' ? window.AclUiRules : null) {
  if (!Array.isArray(rules) || rules.length === 0) return null;

  if (uiRules?.resolveRowStyle) {
    return uiRules.resolveRowStyle(rules, row, {
      isNew: !!(row?.isNew || (!row?.id && !row?.Id))
    });
  }

  for (const rawRule of rules) {
    const rule = normalizeMeta(rawRule);
    const expr = rule?.legacyExpression || rule?.expression;
    const styleText = (rule?.style && typeof rule.style === 'object' ? rule.style.inlineStyle : rule?.style) || '';
    if (!expr || !evalRowExpression(expr, row)) continue;

    const style = parseCssText(typeof styleText === 'string' ? styleText : '');
    const cssClass = (rule?.style && typeof rule.style === 'object' ? rule.style.cssClass : null) || rule?.cssClass;
    if (cssClass) style.className = cssClass;
    return style;
  }
  return null;
}

export function resolveCellStyle(visibleColumns, row, field, uiRules = typeof window !== 'undefined' ? window.AclUiRules : null) {
  if (!row || !field || !uiRules?.getFieldStyle) return null;
  const cols = visibleColumns || [];
  const col = cols.find(c => String(c.propertyName || '').toLowerCase() === String(field).toLowerCase());
  if (!col) return null;
  const rules = col.dynamicRules || [];
  if (!Array.isArray(rules) || rules.length === 0) return null;

  const merged = uiRules.getFieldStyle(col, row, {
    isNew: !!(row.isNew || row._isNew || (!row.id && !row.Id))
  });
  const inline = merged?.inlineStyle;
  if (!inline || typeof inline !== 'object' || Object.keys(inline).length === 0) return null;
  return inline;
}
