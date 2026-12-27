const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const map = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
const functions = ['isFullLootSweep', 'orbitGoalName', 'orbitLetter', 'orbitGoalDetail', 'orbitGoalState'];
const extract = name => {
  const start = map.indexOf('  function ' + name + '(');
  assert.notEqual(start, -1);
  return map.slice(start, map.indexOf('\n  }', start) + 4);
};
const view = vm.runInNewContext(functions.map(extract).join('\n') + '\n({' + functions.join(',') + '})', {
  T: (key, values) => key.replace(/\{(\w+)\}/g, (_, name) => values[name]), ORBIT_LETTER: { Kills: 'K', LootValue: 'L' }, activeOrbitStages: new Set(),
  roubles: value => value + ' ₽'
});

test('only an explicitly flagged loot objective gets the full sweep badge and name', () => {
  for (const fields of [{}, { FullLootSweep: false }]) {
    const goal = { Type: 'LootValue', ...fields };
    assert.equal(view.orbitLetter(goal), 'L');
    assert.equal(view.orbitGoalName(goal), 'Loot area');
  }
  const sweep = { Type: 'LootValue', FullLootSweep: true };
  assert.equal(view.orbitLetter(sweep), 'F');
  assert.equal(view.orbitGoalName(sweep), 'Full loot sweep');
  const hunt = { Type: 'Kills', KillAmbush: true, FullLootSweep: true };
  assert.equal(view.orbitLetter(hunt), 'K');
  assert.equal(view.orbitGoalName(hunt), 'Kill ambush');
});

test('an untimed sweep follows recorded states and reports only a known zone value', () => {
  const goal = { Type: 'LootValue', FullLootSweep: true, LootValueTotal: 1785127 };
  for (const [fields, expected] of [
    [{}, 'planned'], [{ LootValueEnteredAt: 10 }, 'active'],
    [{ LootValueEnteredAt: 10, LootValueInterrupted: true }, 'paused'],
    [{ Completed: true, LootValueInterrupted: true }, 'done']
  ]) {
    assert.equal(view.orbitGoalState({ ...goal, ...fields }), expected);
    assert.equal(view.orbitGoalDetail(goal, expected), '1785127 ₽ of loot');
  }
  assert.equal(view.orbitGoalDetail({ ...goal, LootValueTotal: 0 }, 'active'), '0 ₽ of loot');
  assert.equal(view.orbitGoalDetail({ ...goal, LootValueTotal: null, CampTargetDuration: 60 }, 'active'), '');
});
