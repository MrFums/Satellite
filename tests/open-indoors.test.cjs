const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const client = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
function member(name) {
  const start = client.indexOf('  function ' + name + '(');
  assert.notEqual(start, -1);
  return client.slice(start, client.indexOf('\n  }', start) + 4);
}

test('a page opened with the player indoors: which picture to use is known before the map\'s own is made', () => {
  const level = (overs, zoom) => vm.runInNewContext('(' + member('picLevel').trim() + ')(zoom)', {
    zoom, mapPic: { overs }, map: { tile: 100, small: 1 }, pixelRatio: () => 1
  });
  assert.equal(level([], 2), 's');
  assert.equal(level([], 5), 'm');
  assert.equal(level([], 9), 'l');
  assert.equal(level([{ px: 256 }], 2), '');
  assert.equal(level([{ px: 256 }], 3), 's');
});
