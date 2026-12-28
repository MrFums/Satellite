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
// The page's own tracking and drawing of the circles, on a canvas that only counts the ones drawn.
function page() {
  const clock = { now: 0 }, said = [];
  const nothing = () => {};
  const ctx = { save: nothing, restore: nothing, beginPath: nothing, arc: nothing, fill: nothing, stroke: nothing, setLineDash: nothing };
  const context = vm.createContext({ performance: { now: () => clock.now }, said, ctx });
  const p = vm.runInContext(`
    const prefs = { areaKinds: ['Boss', 'Goon'], areaR: 70 }, KINDS = {}, OTHER = { col: '#fff' }, ONE = {};
    let live = [], zoom = 1, vw = 1000, vh = 1000, dirty = false;
    const areas = new Map(), isHidden = () => false, inkOf = c => c, toScreen = (x, y) => [x, y], T = (s, o) => o.kind;
    const write = (text, size, x, y, col, alpha) => said.push({ text, alpha });
    const inArea = m => prefs.areaKinds.includes(m.c);
    ${member('trackAreas')}
    ${member('drawAreas')}
    ({ report: markers => { live = markers; trackAreas(performance.now()); }, areas,
       draw: () => { said.length = 0; drawAreas(1); return said.map(s => s.text); } })`, context);
  return Object.assign(p, { clock });
}
const bot = (id, c, x, more) => Object.assign({ id, c, p: [x, 500, 0] }, more);

test('one that never moves has a circle from the first report, and keeps it', () => {
  const v = page();
  v.report([bot(1, 'Boss', 500)]);
  assert.equal(v.draw().length, 1);
  v.clock.now = 10 * 60 * 1000;
  v.report([bot(1, 'Boss', 500)]);
  assert.equal(v.draw().length, 1);
});

test('all three goons have a circle while two of them stand still', () => {
  const v = page();
  for (let i = 0; i < 100; i++) {
    v.clock.now = i * 1000;
    v.report([bot(1, 'Goon', 300 + i), bot(2, 'Goon', 500), bot(3, 'Goon', 510)]);
  }
  assert.equal(v.draw().length, 3);
});

test('one parked by ORBIT as a ghost has a circle too', () => {
  const v = page();
  v.report([bot(1, 'Boss', 500, { gh: 1 })]);
  assert.equal(v.draw().length, 1);
});

test('the circle holds them, stays put while they stand still, and goes when they die', () => {
  const v = page();
  v.report([bot(1, 'Boss', 500)]);
  const { x, y } = v.areas.get(1);
  assert.ok(Math.hypot(x - 500, y - 500) < 70);
  v.report([bot(1, 'Boss', 500)]);
  assert.deepEqual([v.areas.get(1).x, v.areas.get(1).y], [x, y]);
  v.report([bot(1, 'Corpse', 500)]);
  assert.equal(v.draw().length, 0);
});
