const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const client = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
const start = client.indexOf('  function stopsOf(');
assert.notEqual(start, -1);
const run = vm.runInNewContext(`
  const list = v => Array.isArray(v) ? v : [], at3 = p => Array.isArray(p) && p.length === 3;
  ${client.slice(start, client.indexOf('\n  }', start) + 4)}
  raw => JSON.stringify(stopsOf(raw))`);
const stopsOf = raw => JSON.parse(run(raw));
const named = raw => stopsOf(raw).map(s => s.id + ' ' + s.name);

test('each stop has the name of its own id, whatever order they come in', () => {
  assert.deepEqual(named({
    stops: [{ id: 'p10', p: [637, -109, -11] }, { id: 'p4', p: [-2, -139, 8] }, { id: 'p1', p: [178, -718, 23] }],
    stopNames: { p1: 'Scav Bunker', p4: 'Sawmill' }
  }), ['p10 ', 'p4 Sawmill', 'p1 Scav Bunker']);
});

test('a stop that is in the map twice is drawn once', () => {
  const p1 = { id: 'p1', p: [105.66, -940.06, 4.62] }, p9 = { id: 'p9', p: [167.85, -1351.68, 4.61] };
  assert.deepEqual(named({ stops: [p1, p9, { ...p9 }, { ...p1 }], stopNames: { p1: 'Northern Checkpoint' } }), ['p1 Northern Checkpoint', 'p9 ']);
});

test('no names from the server, or an id that is no stop of ours: no name is made up', () => {
  assert.deepEqual(named({ stops: [{ id: 'p1', p: [1, 2, 3] }] }), ['p1 ']);
  assert.deepEqual(named({ stops: [{ id: 'toString', p: [1, 2, 3] }, { p: [4, 5, 6] }], stopNames: { p1: 'Tram' } }), ['toString ', 'undefined ']);
  assert.deepEqual(named({}), []);
});
