const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const web = name => fs.readFileSync(path.join(__dirname, '../web', name), 'utf8');
const source = web('livemap.js');
function section(start, end) {
  const a = source.indexOf(start), b = source.indexOf(end, a + start.length);
  assert.ok(a >= 0 && b > a, start);
  return source.slice(a, b);
}

function viewer({ live = false, fr = false, mods = ['SAIN'], prefs = {} } = {}) {
  const icons = [], ctx = {};
  for (const op of ['save', 'restore', 'rotate', 'beginPath', 'fill', 'stroke', 'arc', 'setLineDash']) ctx[op] = () => {};
  let position;
  ctx.translate = (x, y) => { position = [x, y]; };
  ctx.rect = () => icons.push(position);
  let words = {};
  if (fr) vm.runInNewContext(web('lang/fr.js'), { fumsLang: data => { words = data; } });
  const result = vm.runInNewContext([
    section('  const ORBIT_GOALS', '  function brainOf('),
    section('  function brainOf(', '  // The game\'s own brain'),
    section('  const spaced =', '  // Grenades going off'),
    section('  const SAMPLED_SAIN_ACTIONS', '  function isFullLootSweep'),
    section('  function cometActionEnabled(', '  let visibleGestureTracks'),
    section('  function addEvents(', '  function takeEvents('),
    section('  const MAG_ACTIVE =', '  const HIT_MS'),
    section('  const ACTION_OF_MOVE', '  const actionPics'),
    `const eventsSeen = new Set(), magNow = new Map(), SAIN_LAYERS = {};
     let dirty = false;
     ({ brainOf, currentAction, behaviourOf, actionOf, addEvents, drawMags,
        reset() { eventsSeen.clear(); magNow.clear(); } })`
  ].join('\n'), { replay: live ? null : {}, T: key => words[key] || key, modOn: name => mods.includes(name), tacticsOn: () => mods.includes('SAIN') || mods.includes('COMET'), sainSays: true,
    prefs, ctx, performance, vw: 4000, vh: 4000, offFloor: () => false, toScreen: (x, y) => [1000 + x, 1000 + y] });
  result.icons = () => { icons.length = 0; result.drawMags(1); return icons.slice(); };
  return result;
}

test('ORBIT waiting states use readable labels for active and parked bots', () => {
  const ui = viewer({ mods: ['ORBIT'] });
  for (const [ob, expected] of [
    ['AwaitingObjective (None)', 'Waiting for an objective'],
    ['SelectingLoot (None)', 'Looking for loot in the area'],
    ['NoReachableObjective (None)', 'Looking for a reachable objective'],
  ]) {
    for (const gh of [false, true]) {
      const m = { ly: 'Orbit', ob, gh };
      assert.equal(ui.currentAction(m, ui.brainOf(m)), expected);
    }
  }
});

test('legacy replay uses only confirmed treatment intervals from the same bot', () => {
  const read = vm.runInNewContext([
    section('  function readReplayFrame(', '  function feedReplay('),
    section('  function activityInProgress(', '  function activityAt('),
    section('  function lastAt(', '  // Keep evidence'),
    'readReplayFrame'
  ].join('\n'));
  const markers = [{ pid: 'a', ly: 'OrbitBrainLayer' }, { pid: 'b', ly: 'OrbitBrainLayer' }];
  const a = new Map([['UsingFirstAid', [{ t: 10, on: true }, { t: 20, on: false }]],
    ['UsingStim', [{ t: 30, on: true }]]]);
  const r = { nativeTactics: true, lines: [JSON.stringify({ markers })], times: [15], activities: { bots: new Map([['a', a]]) } };
  assert.deepEqual(Array.from(read(r, 0).markers, m => m.med), ['UsingFirstAid', undefined]);
  for (const t of [9, 20, 30, 45]) { r.times[0] = t; assert.equal(read(r, 0).markers[0].med, undefined); }
  r.times[0] = 15;
  r.hasSampledTreatment = true;
  assert.equal(read(r, 0).markers[0].med, undefined);
});

test('actual treatment overrides patrol on the map and replay and clears on the next full sample', () => {
  for (const live of [true, false]) {
    const ui = viewer({ live, fr: true, mods: ['ORBIT'] });
    const patrol = { ly: 'OrbitBrainLayer', ob: 'Synthetic (Moving)' };
    for (const [med, caption] of [['UsingFirstAid', 'Premiers soins'], ['PerformingSurgery', 'Opération en cours'], ['UsingStim', "S'injecte un stimulant"]]) {
      const m = { ...patrol, med };
      assert.equal(ui.currentAction(m, ui.brainOf(m), true), caption);
      assert.deepEqual(Array.from(ui.behaviourOf(m)), ['medical', caption]);
      assert.equal(ui.actionOf(m), 'heal');
      assert.ok(!ui.brainOf({ ...m, gh: 1 }).medical);
      assert.ok(!ui.brainOf({ ...m, was: 'Scav' }).medical);
      assert.equal(viewer({ mods: [] }).brainOf(m), null);
      const hidden = viewer({ mods: ['ORBIT'], prefs: { hpCometActions: { [med]: false } } });
      assert.ok(!hidden.brainOf(m).medical);
    }
    assert.ok(!ui.brainOf(patrol).medical);
    assert.equal(ui.actionOf(patrol), null);
    assert.equal(ui.currentAction(patrol, ui.brainOf(patrol)), 'Se déplace');
    assert.equal(ui.brainOf({ med: 'UsingFirstAid' }).by, 'EFT');
  }
});

test('map and replay show the active recovery layer until another layer takes over', () => {
  for (const live of [true, false]) {
    const ui = viewer({ live, fr: true });
    const m = { ly: 'Recover magazine', dc: '9018' };
    function caption(text) {
      const brain = ui.brainOf(m);
      assert.equal(brain.by, 'SAIN');
      assert.equal(ui.currentAction(m, brain, true), text);
      assert.equal(ui.behaviourOf(m)[1], text);
    }
    caption('Cherche le chargeur au sol');
    m.dc = 'SAIN:Reload';
    caption('Cherche le chargeur au sol');
    m.ly = 'SAIN : Recover magazine';
    m.dc = 'SAIN:Action:Magazine recovery:Picking up magazine';
    caption('Récupération du chargeur · Ramasse le chargeur');
    m.ly = 'SAIN : Combat Layer';
    assert.doesNotMatch(ui.currentAction(m, ui.brainOf(m)), /chargeur/i);
    m.ly = 'Recover magazine';
    m.gh = 1;
    assert.equal(ui.brainOf(m).ghost, true);
    assert.doesNotMatch(ui.currentAction(m, ui.brainOf(m)), /chargeur/i);
  }
  const m = {ly:'Recover magazine', dc:'9015'};
  assert.equal(viewer({mods:[]}).brainOf(m), null);
  const hidden = viewer({prefs:{hpCometActions:{MagazineRecovery:false}}});
  assert.equal(hidden.currentAction(m, hidden.brainOf(m)), '');
  assert.equal(hidden.behaviourOf(m)[1], '');
});

test('ground icons are keyed by item and survive a failed attempt until pickup or disappearance', () => {
  for (const channel of ['sain.mag', 'comet.mag']) {
    const evt = (n, id, st, x, p = 'bot') => ({ n, p, k: channel, d: {id, st, at:[x, 6, 0]} });
    const drops = [evt(1, 'a', 'queued', 12), evt(2, 'b', 'queued', 41)];
    const failed = evt(3, 'a', 'failed', 12);
    const pickup = evt(4, 'a', 'completed', 12, 'other');
    const gone = evt(5, 'b', 'unavailable', 41);
    for (const live of [false, true]) {
      const ui = viewer({ live });
      ui.addEvents([...drops, failed], false);
      assert.deepEqual(ui.icons(), [[1012,1006], [1041,1006]]);
      ui.addEvents([pickup, gone], false);
      assert.deepEqual(ui.icons(), []);
      // Initial live backlog may arrive after a newer frame containing the pickup.
      ui.reset();
      ui.addEvents([pickup, ...drops], false);
      assert.deepEqual(ui.icons(), [[1041,1006]]);
      // A backward seek rebuilds the visible state from events up to the playhead.
      ui.reset();
      ui.addEvents(drops, false);
      assert.deepEqual(ui.icons(), [[1012,1006], [1041,1006]]);
    }
  }
});
