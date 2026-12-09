import test from 'node:test';
import assert from 'node:assert/strict';
import {
  incompleteTreeError,
  cyclicTreeError,
  needsCompleteTree
} from './cascaderErrors.js';

test('incomplete cascader tree error goes through t', () => {
  const t = (msgid) =>
    msgid === '级联选择需要完整的树数据' ? 'Cascader requires a complete tree' : msgid;
  assert.equal(incompleteTreeError(t), 'Cascader requires a complete tree');
});

test('cyclic cascader data error goes through t', () => {
  const t = (msgid) =>
    msgid === '级联数据存在循环' ? 'Cascader data contains a cycle' : msgid;
  assert.equal(cyclicTreeError(t), 'Cascader data contains a cycle');
});

test('cascader needs a complete tree definition', () => {
  assert.equal(needsCompleteTree({ tree: true }, true), false);
  assert.equal(needsCompleteTree({ tree: true }, false), true);
  assert.equal(needsCompleteTree({ tree: false }, true), true);
  assert.equal(needsCompleteTree(null, true), true);
});
