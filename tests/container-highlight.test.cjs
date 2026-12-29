const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
const start = source.indexOf('  function boxHasValuable(');
assert.notEqual(start, -1);
const highlight = vm.runInNewContext('(' + source.slice(start, source.indexOf('\n  }', start) + 4) + ')');

test('highlights a single qualifying item, not the combined value of cheaper items', () => {
  const names = { cheap: { p: 30000 }, valuable: { p: 50000 } };
  assert.equal(highlight([['cheap', 2]], names, 50000), false);
  assert.equal(highlight([['valuable', 1]], names, 50000), true);
  assert.equal(highlight([['valuable', 1]], names, 100000), false);
  assert.equal(highlight([['valuable', 1]], names, 0), false);
  assert.equal(highlight(null, names, 50000), false);
  assert.equal(highlight([['unknown', 1]], names, 50000), false);
  for (const minimum of [50000, 100000, 150000, 200000]) {
    assert.equal(highlight([['item', 1]], { item: { p: minimum - 1 } }, minimum), false);
    assert.equal(highlight([['item', 1]], { item: { p: minimum } }, minimum), true);
  }
});

test('body highlight follows loot visibility and ignores unlootable carried fallback items', () => {
  const dressStart = source.indexOf('      const dress = (mark, b, kp) => {');
  const dressEnd = source.indexOf('\n      corpsesNow = [];', dressStart);
  assert.ok(dressStart >= 0 && dressEnd > dressStart);
  const body = vm.runInNewContext(`
    const prefs = { boxHighlight: 50000, allCorpses: true };
    const names = { valuable: { p: 50000 }, cheap: { p: 10000 } };
    let visible = true, peek = true, fallback = null;
    const loot = { inside: { body: [['valuable', 1]] }, get carried() { return fallback; } };
    const kindOn = () => true, bodySeen = () => false, wished = () => false, isHidden = () => false;
    const peeking = () => peek, worthOf = (id, count) => names[id].p * count;
    const cantLoot = (names, item) => item[2] === 'SecuredContainer';
    const T = s => s, nameOf = id => id, roubles = n => String(n), tagOf = () => '', markerText = () => '', killerLine = () => '';
    const looking = false;
    const boxHasValuable = ${source.slice(start, source.indexOf('\n  }', start) + 4)};
    function run(hasBody) {
      const tipOn = visible;
      ${source.slice(dressStart, dressEnd)}
      return dress({ pid: 'p', p: [0, 0, 0] }, hasBody ? { id: 'body', side: 'Bear', p: [0, 0, 0] } : null, false).highlight;
    }
    ({ run, hide: () => visible = false, noPeek: () => peek = false, show: () => { visible = true; peek = true; },
       useFallback: items => fallback = { p: items } })`);
  assert.equal(body.run(true), true);
  body.noPeek();
  assert.equal(body.run(true), false);
  body.show();
  body.useFallback([['valuable', 1, 'SecuredContainer']]);
  assert.equal(body.run(false), false);
  body.useFallback([['valuable', 1]]);
  assert.equal(body.run(false), true);
  body.hide();
  assert.equal(body.run(true), false);
});
