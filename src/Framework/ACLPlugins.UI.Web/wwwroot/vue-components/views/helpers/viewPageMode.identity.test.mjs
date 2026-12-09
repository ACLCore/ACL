import test from 'node:test';
import assert from 'node:assert/strict';
import {
  GRID_ROW_KEY,
  isPresentId,
  persistedRowId,
  isUnsavedRow,
  entityIdEq,
  assignGridRowKey,
  prepareEntityPayload
} from './viewPageMode.js';

test('the id property is the entity id, whatever its shape', () => {
  assert.equal(isPresentId(null), false);
  assert.equal(isPresentId(''), false);
  assert.equal(isPresentId(0), false);
  assert.equal(isPresentId('0'), false);
  assert.equal(isPresentId(42), true);
  assert.equal(isPresentId('42'), true);
  assert.equal(isPresentId('6f1e1b7a-9c2d-4e5f-a1b2-3c4d5e6f7081'), true);
  assert.equal(isPresentId('ORG-01'), true);
  assert.equal(isPresentId('899990677322989568'), true);

  assert.equal(persistedRowId({ id: 42 }), '42');
  assert.equal(persistedRowId({ Id: 'ORG-01' }), 'ORG-01');
  assert.equal(persistedRowId({ id: '899990677322989568' }), '899990677322989568');
  assert.equal(persistedRowId({}), null);
  assert.equal(persistedRowId({ id: null, Id: 7 }), '7');
  assert.equal(persistedRowId({ id: 0 }), null);
});

test('a row with no id is unsaved and does not build a child filter', () => {
  const staged = { userId: '899990677322989568', orgId: '上菱' };
  assert.equal(persistedRowId(staged), null);
  assert.equal(isUnsavedRow(staged), true);
  assert.equal(entityIdEq('UserOrgId', persistedRowId(staged)), null);
  assert.equal(entityIdEq('UserOrgId', '899990677322989568'), 'UserOrgId eq 899990677322989568');
});

test('the grid key is a different property from id', () => {
  const staged = { userId: '1' };
  assignGridRowKey(staged);
  assert.equal(staged.id, undefined);
  assert.equal(staged.Id, undefined);
  assert.equal(typeof staged[GRID_ROW_KEY], 'string');
  assert.ok(staged[GRID_ROW_KEY].length > 0);

  const saved = { id: '899990677322989568' };
  assignGridRowKey(saved);
  assert.equal(saved.id, '899990677322989568');
  assert.equal(saved[GRID_ROW_KEY], '899990677322989568');
});

test('prepareEntityPayload drops the grid key and leaves the entity id', () => {
  const record = {
    id: '880020339940130816',
    [GRID_ROW_KEY]: 'k1',
    _X_ROW_KEY: 'row_4',
    roles: [{ id: '1', [GRID_ROW_KEY]: 'k2' }]
  };
  prepareEntityPayload(record);
  assert.equal(record.id, '880020339940130816');
  assert.equal(record[GRID_ROW_KEY], undefined);
  assert.equal(record._X_ROW_KEY, undefined);
  assert.equal(record.roles[0].id, '1');
  assert.equal(record.roles[0][GRID_ROW_KEY], undefined);
});
