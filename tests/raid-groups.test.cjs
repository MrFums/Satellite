const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

// The raid history lists the recordings of one Fika raid (one "rid") as one raid: the longest first.
const client = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
function grouping() {
  const time = client.slice(client.indexOf('  const raidTime'), client.indexOf('\n', client.indexOf('  const raidTime')));
  const start = client.indexOf('  function raidGroups(');
  assert.notEqual(start, -1);
  const fn = client.slice(start, client.indexOf('\n  }', start) + 4);
  return vm.runInContext(time + '\n' + fn + '\nraidGroups', vm.createContext({ Map }));
}

test('recordings with one rid are one raid, the longest first, where the newest of them is', () => {
  const raidGroups = grouping();
  const list = [
    { id: '3', rid: 'solo', ms: 50000 },
    { id: '2', rid: 'fika', ms: 54000, name: 'B' },
    { id: '1', rid: 'fika', ms: 81000, lead: 1000, name: 'A' },
    { id: '0', ms: 60000 },
    { id: '-1', ms: 60000 },
  ];
  const groups = JSON.parse(JSON.stringify(raidGroups(list).map(g => g.map(r => r.id))));
  assert.deepEqual(groups, [['3'], ['1', '2'], ['0'], ['-1']]);
});

test('recordings without a rid (older ones, imported) stay one each', () => {
  const raidGroups = grouping();
  assert.equal(raidGroups([{ id: 'a' }, { id: 'b', rid: '' }, { id: 'c' }]).length, 3);
});
