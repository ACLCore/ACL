/**
 * 统一 UI 规则 AST 求值器：条件、数值表达式、行为、样式、校验、计算字段。
 * vue3-sfc-loader 不能解析 ES module，本文件必须是普通脚本。
 */
(function (global) {
  const Behavior = {
    Visible: 0,
    Readonly: 1,
    Required: 2,
    Disabled: 3,
    Alert: 4,
    Style: 5
  };

  const ValidationKind = {
    Regex: 0,
    Range: 1,
    MinLength: 2,
    MaxLength: 3
  };

  const EvaluateTrigger = {
    OnChange: 0,
    OnBlur: 1,
    OnSave: 2
  };

  function pick(obj, key) {
    if (!obj || key == null) return undefined;
    if (obj[key] !== undefined) return obj[key];
    const camel = String(key).charAt(0).toLowerCase() + String(key).slice(1);
    const pascal = String(key).charAt(0).toUpperCase() + String(key).slice(1);
    if (obj[camel] !== undefined) return obj[camel];
    if (obj[pascal] !== undefined) return obj[pascal];
    return undefined;
  }

  function getRules(prop) {
    const rules = pick(prop, 'dynamicRules');
    return Array.isArray(rules) ? rules : [];
  }

  function getValidationRules(prop) {
    const rules = pick(prop, 'validationRules');
    return Array.isArray(rules) ? rules : [];
  }

  function getEditorSwitchRules(prop) {
    const rules = pick(prop, 'editorSwitchRules');
    return Array.isArray(rules) ? rules : [];
  }

  function behaviorOf(rule) {
    const b = pick(rule, 'behavior');
    if (typeof b === 'number') return b;
    if (typeof b === 'string') {
      const map = { visible: 0, readonly: 1, required: 2, disabled: 3, alert: 4, style: 5 };
      return map[b.toLowerCase()] ?? -1;
    }
    return -1;
  }

  function isNewRow(formData, context) {
    if (context && context.isNew != null) return !!context.isNew;
    if (!formData) return true;
    if (formData.isNew === true || formData.IsNew === true) return true;
    const id = formData.id ?? formData.Id;
    return id == null || id === '' || id === 0 || id === '0';
  }

  function resolveField(formData, field, context) {
    if (field === '__isNew') return isNewRow(formData, context);
    return pick(formData, field);
  }

  function toNumber(v) {
    if (v === null || v === undefined || v === '') return NaN;
    if (typeof v === 'number') return v;
    if (typeof v === 'boolean') return v ? 1 : 0;
    return Number(v);
  }

  function round(value, precision) {
    const n = typeof value === 'number' ? value : toNumber(value);
    if (!Number.isFinite(n)) return n;
    const pNum = toNumber(precision);
    const p = Number.isFinite(pNum) ? Math.max(0, Math.min(8, pNum | 0)) : 2;
    const m = Math.pow(10, p);
    return Math.round(n * m) / m;
  }

  function setField(obj, key, value) {
    if (!obj || key == null || key === '') return;
    const name = String(key);
    const camel = name.charAt(0).toLowerCase() + name.slice(1);
    const pascal = name.charAt(0).toUpperCase() + name.slice(1);
    obj[name] = value;
    obj[camel] = value;
    obj[pascal] = value;
  }

  function valuesEqual(left, right) {
    if (left === right) return true;
    if (left == null && right == null) return true;
    if (left == null || right == null) return false;
    if (typeof left === 'boolean' || typeof right === 'boolean') return !!left === !!right;
    const ln = toNumber(left);
    const rn = toNumber(right);
    if (!Number.isNaN(ln) && !Number.isNaN(rn) && String(left).trim() !== '' && String(right).trim() !== '') {
      return ln === rn;
    }
    return String(left) === String(right);
  }

  function compare(left, op, right) {
    switch (op) {
      case '==': return valuesEqual(left, right);
      case '!=': return !valuesEqual(left, right);
      case '>': return toNumber(left) > toNumber(right);
      case '>=': return toNumber(left) >= toNumber(right);
      case '<': return toNumber(left) < toNumber(right);
      case '<=': return toNumber(left) <= toNumber(right);
      default: return false;
    }
  }

  function evaluateValueExpression(expr, formData, context) {
    if (!expr) return null;
    const kind = (pick(expr, 'kind') || '').toUpperCase();

    if (kind === 'FIELD') return resolveField(formData, pick(expr, 'field'), context);
    if (kind === 'CONST') return pick(expr, 'value');

    const args = pick(expr, 'args') || [];
    if (kind === 'ADD') return toNumber(evaluateValueExpression(args[0], formData, context)) + toNumber(evaluateValueExpression(args[1], formData, context));
    if (kind === 'SUB') return toNumber(evaluateValueExpression(args[0], formData, context)) - toNumber(evaluateValueExpression(args[1], formData, context));
    if (kind === 'MUL') return toNumber(evaluateValueExpression(args[0], formData, context)) * toNumber(evaluateValueExpression(args[1], formData, context));
    if (kind === 'DIV') {
      const d = toNumber(evaluateValueExpression(args[1], formData, context));
      return d === 0 ? NaN : toNumber(evaluateValueExpression(args[0], formData, context)) / d;
    }
    return null;
  }

  function evaluate(condition, formData, context) {
    if (!condition) return true;
    const logic = (pick(condition, 'logic') || '').toUpperCase();

    if (logic === 'CONST') return !!pick(condition, 'value');
    if (logic === 'AND') {
      const children = pick(condition, 'children') || [];
      return children.every(c => evaluate(c, formData, context));
    }
    if (logic === 'OR') {
      const children = pick(condition, 'children') || [];
      return children.some(c => evaluate(c, formData, context));
    }
    if (logic === 'NOT') {
      const children = pick(condition, 'children') || [];
      const inner = children[0];
      return !(inner ? evaluate(inner, formData, context) : false);
    }
    if (logic === 'COMPARE') {
      const left = evaluateValueExpression(pick(condition, 'leftValue'), formData, context);
      const right = evaluateValueExpression(pick(condition, 'rightValue'), formData, context);
      return compare(left, pick(condition, 'operator') || '==', right);
    }

    const field = pick(condition, 'field');
    const op = pick(condition, 'operator') || '==';
    const expected = pick(condition, 'value');
    const actual = resolveField(formData, field, context);
    return compare(actual, op, expected);
  }

  function rulesOfType(prop, behavior) {
    return getRules(prop).filter(r => behaviorOf(r) === behavior);
  }

  function isVisible(prop, formData, context) {
    const visibles = rulesOfType(prop, Behavior.Visible);
    if (visibles.length === 0) return true;
    return visibles.every(r => evaluate(pick(r, 'condition'), formData, context));
  }

  function isReadonly(prop, formData, context) {
    if (pick(prop, 'isReadonly')) return true;
    const isNew = isNewRow(formData, context);
    if (isNew && pick(prop, 'isReadonlyOnInsert')) return true;
    if (!isNew && pick(prop, 'isReadonlyOnUpdate')) return true;
    return rulesOfType(prop, Behavior.Readonly).some(r => evaluate(pick(r, 'condition'), formData, context));
  }

  function isRequired(prop, formData, context) {
    if (pick(prop, 'isRequired')) return true;
    return rulesOfType(prop, Behavior.Required).some(r => evaluate(pick(r, 'condition'), formData, context));
  }

  function isDisabled(prop, formData, context) {
    return rulesOfType(prop, Behavior.Disabled).some(r => evaluate(pick(r, 'condition'), formData, context));
  }

  function getAlerts(prop, formData, context) {
    return rulesOfType(prop, Behavior.Alert)
      .filter(r => evaluate(pick(r, 'condition'), formData, context))
      .map(r => pick(r, 'message') || '')
      .filter(Boolean);
  }

  function getFieldStyle(prop, formData, context) {
    const styles = rulesOfType(prop, Behavior.Style)
      .filter(r => evaluate(pick(r, 'condition'), formData, context))
      .map(r => pick(r, 'style') || {});

    const merged = { cssClass: '', inlineStyle: {}, maxWidth: null };
    for (const s of styles) {
      const cssClass = pick(s, 'cssClass');
      const inlineStyle = pick(s, 'inlineStyle');
      const maxWidth = pick(s, 'maxWidth');
      if (cssClass) merged.cssClass = merged.cssClass ? `${merged.cssClass} ${cssClass}` : cssClass;
      if (maxWidth) merged.maxWidth = maxWidth;
      if (inlineStyle) Object.assign(merged.inlineStyle, parseCssText(inlineStyle));
    }
    return merged;
  }

  function resolveEditorMeta(prop, formData, context) {
    const base = {
      editorType: pick(prop, 'editorType') || 'Text'
    };
    const switches = getEditorSwitchRules(prop);
    for (const rule of switches) {
      if (!evaluate(pick(rule, 'condition'), formData, context)) continue;
      return {
        editorType: pick(rule, 'editorType') || base.editorType
      };
    }
    return base;
  }

  function shouldRunValidation(rule, trigger) {
    const on = pick(rule, 'evaluateOn');
    const t = typeof on === 'number' ? on : EvaluateTrigger.OnChange;
    if (trigger === 'save') return t === EvaluateTrigger.OnSave || t === EvaluateTrigger.OnChange;
    if (trigger === 'blur') return t === EvaluateTrigger.OnBlur || t === EvaluateTrigger.OnChange;
    return t === EvaluateTrigger.OnChange;
  }

  function validateField(prop, value, formData, context, trigger) {
    const errors = [];
    for (const rule of getValidationRules(prop)) {
      if (!shouldRunValidation(rule, trigger || 'change')) continue;
      const when = pick(rule, 'when');
      if (when && !evaluate(when, formData, context)) continue;

      const kind = pick(rule, 'kind');
      const message = pick(rule, 'message') || '校验未通过';
      const str = value == null ? '' : String(value);

      if (kind === ValidationKind.Regex || kind === 'Regex') {
        try {
          const re = new RegExp(pick(rule, 'pattern'));
          if (!re.test(str)) errors.push(message);
        } catch (_) { /* ignore invalid pattern at runtime */ }
      } else if (kind === ValidationKind.Range || kind === 'Range') {
        const n = toNumber(value);
        const min = pick(rule, 'min');
        const max = pick(rule, 'max');
        if (min != null && n < toNumber(min)) errors.push(message);
        if (max != null && n > toNumber(max)) errors.push(message);
      } else if (kind === ValidationKind.MinLength || kind === 'MinLength') {
        if (str.length < toNumber(pick(rule, 'min'))) errors.push(message);
      } else if (kind === ValidationKind.MaxLength || kind === 'MaxLength') {
        if (str.length > toNumber(pick(rule, 'max'))) errors.push(message);
      }
    }
    return errors;
  }

  function applyComputedFields(computedFields, formData, context) {
    if (!Array.isArray(computedFields) || !formData) return;
    for (const field of computedFields) {
      const visibleWhen = pick(field, 'visibleWhen');
      if (visibleWhen && !evaluate(visibleWhen, formData, context)) continue;
      const name = pick(field, 'name');
      const expr = pick(field, 'expression');
      if (!name || !expr) continue;
      let val = evaluateValueExpression(expr, formData, context);
      if (typeof val === 'number' && Number.isNaN(val)) continue;
      if (typeof val === 'number' && Number.isFinite(val)) {
        val = round(val, 4);
      }
      setField(formData, name, val);
    }
  }

  function resolveRowStyle(rowStyleRules, row, context) {
    const rules = Array.isArray(rowStyleRules) ? rowStyleRules : [];
    for (const rule of rules) {
      const legacy = pick(rule, 'legacyExpression');
      const condition = pick(rule, 'condition');
      const stylePayload = pick(rule, 'style') || {};

      let matched = false;
      if (condition && (pick(condition, 'logic') || pick(condition, 'field'))) {
        matched = evaluate(condition, row, context || { isNew: isNewRow(row, null) });
      } else if (legacy) {
        matched = evalLegacyExpression(legacy, row);
      }

      if (!matched) continue;

      const style = parseCssText(pick(stylePayload, 'inlineStyle') || pick(rule, 'style') || '');
      const cssClass = pick(stylePayload, 'cssClass');
      if (cssClass) style.className = cssClass;
      return style;
    }
    return null;
  }

  function evalLegacyExpression(expression, row) {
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
        const val = pick(row, name);
        const num = Number(val);
        const lit = (val === null || val === undefined || val === '')
          ? '0'
          : (Number.isFinite(num) ? String(num) : JSON.stringify(String(val)));
        expr = expr.replace(new RegExp(`\\b${name}\\b`, 'g'), lit);
      }
      if (!/^[\d\s.<>=!&|()+\-*/]+$/.test(expr)) return false;
      // eslint-disable-next-line no-new-func
      return !!Function(`"use strict"; return (${expr});`)();
    } catch (_) {
      return false;
    }
  }

  function parseCssText(cssText) {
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

  global.AclUiRules = {
    Behavior,
    ValidationKind,
    EvaluateTrigger,
    evaluate,
    evaluateValueExpression,
    isVisible,
    isReadonly,
    isRequired,
    isDisabled,
    getAlerts,
    getFieldStyle,
    resolveEditorMeta,
    validateField,
    applyComputedFields,
    resolveRowStyle,
    isNewRow,
    parseCssText,
    pick,
    setField,
    toNumber,
    round
  };
})(window);
