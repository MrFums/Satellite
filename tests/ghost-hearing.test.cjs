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
function viewer() {
  const v = {
    now: 10000, replay: null, HIST: false, prefs: { orbitHear: true }, vw: 900, vh: 600,
    performance: { now: () => v.now }, modOn: () => true, pidShown: p => p !== 'hidden',
    offFloor: (x, y, z) => z > 3, toScreen: (x, y) => [x, y], showSquadPane() {},
    otherEvents: [], eventsSeen: new Set(), squadPanePrint: '', dirty: false, noSignals: []
  };
  const state = client.slice(client.indexOf('  const FIGHT_MS'), client.indexOf('  function drawGhostFights('));
  vm.runInNewContext(state + ['addEvents', 'lastAt', 'indexMapSignals', 'recentSignals'].map(member).join('\n'), v);
  v.render = (scale = 1) => {
    const marks = { waves: [], arrows: 0, sources: 0, colors: [] };
    v.ctx = {
      save() {}, restore() {}, translate() {}, rotate() {}, scale() {}, beginPath() {}, moveTo() {},
      fill() {}, setLineDash() {}, stroke() { marks.colors.push(this.strokeStyle); },
      rect() { marks.sources++; }, arc(x, y, r) { marks.waves.push(r); },
      lineTo(x, y) { if (y === 4) marks.arrows++; }
    };
    v.drawGhostHearing(scale);
    return marks;
  };
  return v;
}
function hear(n, p, t, d = {}) {
  return { k: 'orbit.hear', n, p, t, rt: t + 200, performedAt: t,
    d: { l: [n * 20, 200, 1], s: [480, 250, 1], r: 350, ...d } };
}

test('one sound can produce distinct reactions without drawing hearing ranges', () => {
  const v = viewer();
  const a = hear(1, 'a', 100);
  v.addEvents([a, a, hear(2, 'b', 100, { r: 200 }), hear(3, 'c', 100, { inv: 1 })], true, 100);
  const marks = v.render(20);
  assert.equal(marks.sources, 1);
  assert.deepEqual(marks.waves, [12, 17, 12, 17]);
  assert.equal(marks.arrows, 2);
  assert.ok(marks.colors.includes('#8cdcff') && marks.colors.includes('#7fffc1'));
});

test('live rendering ignores backfill and stale reports and keeps the latest reaction per bot', () => {
  const v = viewer();
  v.addEvents([hear(1, 'a', 9900)], false);
  v.addEvents([hear(2, 'b', 5000)], true, 10000);
  assert.equal(v.render().sources, 0);
  v.addEvents([hear(3, 'a', 9000, { inv: 1 }), hear(4, 'a', 8500, { s: [120, 80] })], true, 10000);
  assert.equal(v.render().arrows, 2);
  assert.equal(v.render().sources, 1);
  v.now += 4000;
  assert.equal(v.render().sources, 0);
});

test('replay uses the event time when paused or seeking, including the loading offset', () => {
  const v = viewer(), a = hear(1, 'a', 2000), b = hear(2, 'b', 8000);
  delete b.performedAt;
  v.HIST = true;
  v.replay = { at: 1499, signals: v.indexMapSignals([b, a, a], 500) };
  assert.deepEqual(Array.from(v.replay.signals.hearing, h => h.t), [1500, 8200]);
  assert.equal(v.render().sources, 0);
  v.replay.at = 1500;
  assert.equal(v.render().sources, 1);
  v.now += 30000;
  assert.equal(v.render().sources, 1);
  v.replay.at = 6500;
  assert.equal(v.render().sources, 0);
  v.replay.at = 3200;
  assert.equal(v.render().sources, 1);
  for (const key of ['hpNoPeople', 'hpNoEvents']) {
    v.prefs[key] = true;
    assert.equal(v.render().sources, 0);
    v.prefs[key] = false;
  }
});

test('invalid coordinates, map filters and hidden listeners cannot leave stray marks', () => {
  const v = viewer();
  v.addEvents([hear(1, 'a', 100, { s: [null, 100] }), hear(2, 'b', 100, { l: [] }),
    hear(3, 'hidden', 100), hear(4, 'c', 100, { l: [5, 5, 4] }), hear(5, 'd', 100, { s: [5, 5, 4] }),
    hear(6, 'e', 100, { s: [-50, 20], l: [1000, 20] })], true, 100);
  assert.equal(v.render().colors.length, 0);
  v.addEvents([hear(7, 'f', 100)], true, 100);
  assert.equal(v.render().sources, 1);
  v.prefs.orbitHear = false;
  assert.equal(v.render().colors.length, 0);
  v.prefs.orbitHear = true;
  v.modOn = () => false;
  assert.equal(v.render().colors.length, 0);
});
