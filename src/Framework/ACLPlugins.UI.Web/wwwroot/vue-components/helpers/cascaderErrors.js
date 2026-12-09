/** Cascader user-facing validation; always pass through `t` so en-US.po can translate. */
export const INCOMPLETE_TREE = '级联选择需要完整的树数据';
export const CYCLIC_TREE = '级联数据存在循环';

export function needsCompleteTree(definition, coversAll) {
  return !definition?.tree || !coversAll;
}

export function incompleteTreeError(t) {
  return t(INCOMPLETE_TREE);
}

export function cyclicTreeError(t) {
  return t(CYCLIC_TREE);
}
