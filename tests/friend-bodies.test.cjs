const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const client = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
const start = client.indexOf('  const friendBody = ');
const code = client.slice(start, client.indexOf('\n  };', start) + 5);
const make = (prefs, kills = {}) => vm.runInNewContext(`const killOf = m => kills[m.pid] || null;\n${code}\nfriendBody`, { prefs, kills });

test('a friend\'s body counts, by what the marker says or by the kill', () => {
  const f = make({ friendCorpses: true }, { a: { d: { vk: 'Friendly Player' } }, b: { d: { vk: 'Scav' } } });
  assert.equal(f({ was: 'Friendly Player' }), true);
  assert.equal(f({ pid: 'a' }), true);
  assert.equal(f({ pid: 'b' }), false);
  assert.equal(f({ was: 'Enemy Player' }), false);
  assert.equal(!!f({}), false);
});

test('switched off, it goes by the other switches', () => {
  assert.equal(make({ friendCorpses: false })({ was: 'Friendly Player' }), false);
});
