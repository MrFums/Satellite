const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../web/livemap.js'), 'utf8');
function block(start, end) {
  const a = source.indexOf(start), b = source.indexOf(end, a + start.length);
  assert.ok(a >= 0 && b > a, start);
  return source.slice(a, b);
}
function replayView(bindings) {
  return vm.runInNewContext([
    block('  function lastAt(', '  // Keep evidence'),
    block('  const GESTURE_LABELS', '  const GESTURE_MS'),
    block('  const MAGAZINE_LABELS', '  const actionDock ='),
    'let actionFrame, dirty, replay; const save = () => {};',
    '({ indexGestures, indexActivities, activityAt, visibleGestures, setCometActionEnabled, actionTrack, gestureTrack, drawGestures })'
  ].join('\n'), { T: key => key, GESTURE_MS: 3000, sainSays: true, ...bindings });
}
const view = replayView({ prefs: {} });

const gesture = (n, rt, action) => ({ n, rt, p: 'bot-a', k: 'comet.gesture', d: { action } });
const role = (n, rt, action, active, p = 'bot-a') => ({ n, rt, p, k: 'comet.activity', d: { action, active } });

test('SAIN squad states and legacy COMET phases describe the same squad actions', () => {
  const say = vm.runInNewContext(block('  const SQUAD_TACTICS =', '  function squadFoe(') + '\nsquadSaid', { T: key => key });
  const entrance = { f: 'S02', r: 'flank', a: 1 };
  assert.equal(say({ ...entrance, s: 'moving' }), 'Second way in · Moving to it');
  assert.equal(say({ ...entrance, s: 'holding' }), 'Second way in · Watching it');
  assert.equal(say({ ...entrance, s: 'entering' }), 'Second way in · Going in');
  assert.equal(say({ ...entrance, s: 'holding', u: 'opening' }), 'Second way in · Opening it');
  const down = { f: 'S05', a: 1 };
  assert.equal(say({ ...down, s: 'engaged', r: 'trade' }), "Answering a teammate's death · Attacker identified");
  assert.match(say({ ...down, s: 'holding', r: 'hold' }), /Watching where they fell$/);
  assert.match(say({ ...down, s: 'engaged', r: 'push' }), /Pushing the killer$/);
});

test('a later drop counts after another bot recovers the magazine or it becomes unavailable', () => {
  for (const k of ['sain.mag', 'comet.mag']) {
    const mag = (n, st, p = 'a') => ({ k, n, p, rt: n * 100, d: { id: 'm', st } });
    const tracks = view.indexGestures([
      mag(1, 'queued'), mag(2, 'failed'), mag(3, 'queued'), mag(4, 'completed', 'b'),
      mag(5, 'queued'), mag(6, 'unavailable'), mag(7, 'queued'),
      mag(6, 'unavailable'), mag(8, 'queued')
    ], 0, true);
    assert.deepEqual(Array.from(tracks.get('a'), e => [e.t, e.action]), [
      [100, 'DroppedMagazine'], [500, 'DroppedMagazine'], [700, 'DroppedMagazine']
    ]);
    assert.deepEqual(Array.from(tracks.get('b'), e => [e.t, e.action]), [[400, 'RecoveredMagazine']]);
  }
});

test('device on and off gestures are independently opt-in on the map and replay', () => {
  const prefs = {};
  const ui = replayView({ prefs });
  const events = ['SwitchedDevicesOn', 'SwitchedDevicesOff'].map((action, i) =>
    ({ ...gesture(i + 1, 200 + i, action), k: 'sain.gesture' }));
  const track = ui.indexGestures(events, 0, true).get('bot-a');
  const shown = () => Array.from(ui.visibleGestures(track), item => item.name);
  assert.deepEqual(shown(), []);
  ui.setCometActionEnabled('SwitchedDevicesOn', true);
  assert.deepEqual(shown(), ['Switched tactical devices on']);
  ui.setCometActionEnabled('SwitchedDevicesOff', true);
  assert.deepEqual(shown(), ['Switched tactical devices on', 'Switched tactical devices off']);
  ui.setCometActionEnabled('SwitchedDevicesOn', false);
  assert.deepEqual(shown(), ['Switched tactical devices off']);
  assert.deepEqual(Array.from(replayView({ prefs }).visibleGestures(track), item => item.name), shown());
  // COMET's own, while no SAIN says any of this: shown, as they always were
  assert.equal(replayView({ prefs: {}, sainSays: false }).visibleGestures(track).length, 2);
});

test('accepted avoidance pulses show the motive on the right marker and replay clock', () => {
  const avoid = (n, p, action, reason) => ({ ...gesture(n, 9000, action), p, performedAt: 1500 + n, d: { action, reason } });
  const wait = avoid(1, 'rat', 'LetEnemyPass', 'valuable-cargo');
  const events = [wait, wait, avoid(2, 'coward', 'BreakContact', 'extracting'),
    avoid(3, 'rat', 'BreakContact', 'wounded'), avoid(4, 'rat', 'LetEnemyPass', 'unaware-scav'),
    avoid(5, 'coward', 'BreakContact', undefined), avoid(6, 'coward', 'BreakContact', 'unknown')];
  const tracks = view.indexGestures(events, 500, true);
  assert.deepEqual(Array.from(tracks.get('rat'), g => [g.t, g.name, g.jump]), [
    [1001, 'Letting enemy pass · Valuable loot', false], [1003, 'Breaking contact · Wounded', false],
    [1004, 'Letting enemy pass · Unaware scav', false]]);
  assert.deepEqual(Array.from(tracks.get('coward'), g => g.name), [
    'Breaking contact · Extracting', 'Breaking contact', 'Breaking contact']);
});

test('combat setbacks have distinct captions and resuming a retreat adds no pulse', () => {
  const reasons = ['last-squadmate-down', 'squadmate-down', 'outnumbered', 'no-suitable-meds', 'low-usable-ammo', 'withdrawal-resumed'];
  const events = reasons.map((reason, i) => ({ ...gesture(i, 100+i, 'BreakContact'), d: {action:'BreakContact', reason} }));
  const track = view.indexGestures(events, 0, true).get('bot-a');
  assert.deepEqual(Array.from(track, row => row.name), [
    'Last squadmate down', 'Squadmate down', 'Outnumbered', 'No suitable meds', 'Low on ammo'
  ].map(reason => 'Breaking contact · ' + reason));
});

test('a bot breaking contact and zigzagging draws both rows during playback and after a seek', () => {
  const written = [];
  const draw = replayView({ prefs: {}, chased: null, reducedMotion: { matches: false },
    write: (name, size, x, y) => written.push({ name, y }) }).drawGestures;
  const flee = gesture(1, 4000, 'BreakContact');
  flee.d.reason = 'extracting';
  const replay = { hasGestures: true, gestures: view.indexGestures([flee, gesture(2, 4000, 'Zigzag')], 0, true) };
  const frame = at => {
    replay.at = at;
    written.length = 0;
    draw({ pid: 'bot-a', id: 42 }, replay, 150, 100, 1);
    return written.map(row => ({ ...row }));
  };
  assert.deepEqual(frame(3999), []);
  const together = frame(4200);
  assert.deepEqual(together.map(row => row.name), ['Zigzag', 'Breaking contact · Extracting']);
  assert.equal(together[0].y - together[1].y, 16);
  assert.deepEqual(frame(7000), []);
  assert.deepEqual(frame(4200), together);
});

test('normal replay keeps door preparation, actual crossing and legacy gestures distinct', () => {
  const actions = ['PreparingRoomEntry', 'CheckingRoom', 'KickedDoorOpen', 'CrossedBreachedDoor',
    'EnteredRoomToSearch', 'EnteredRoomAsPlanned', 'FakeHeal', 'FakeStim', 'EnteredRoom'];
  const events = actions.map((a, i) => gesture(i + 1, i, a));
  events.push(events[0], gesture(20, 20, 'unrecognised'));
  const tracks = view.indexGestures(events, 0, true);
  assert.deepEqual(Array.from(tracks.get('bot-a'), g => g.name), [
    'Preparing a room entry', 'Preparing to check a room', 'Kicked the door open', 'Passed through the breached door',
    'Entered room to search', 'Made a prepared entry', 'Fake heal', 'Fake stim', 'Entered room'
  ]);
  assert.equal(tracks.size, 1);
});

test('door roles scrub by bot, including simultaneous roles and an incomplete recording', () => {
  const covering = role(2, 3, 'CoveringDoorEntry', true);
  const events = [role(5, 9, 'ReservedDoor', false), covering, role(1, 2, 'ReservedDoor', true),
    role(4, 6, 'CoveringDoorEntry', false), covering, role(3, 4, 'GuardingDoorRear', true, 'bot-b')];
  const activities = view.indexActivities(events, 0);
  const at = (t, p = 'bot-a') => view.activityAt({ at: t, activities }, p);
  assert.match(at(4), /Door reserved for this bot/);
  assert.match(at(4), /Covering the team's entry/);
  assert.equal(at(7), 'Door reserved for this bot');
  assert.equal(at(1), '');
  assert.equal(at(10), '');
  assert.equal(at(5, 'bot-b'), '');
  const pulses = view.indexGestures(events, 0, true);
  assert.equal(pulses.get('bot-a').length, 2);
  assert.equal(pulses.get('bot-b')[0].name, "Guarding the entry team's rear");
});

test('squad fire, movement and search actions follow the source clock', () => {
  const events = ['WithheldFriendlyShot', 'SteppedClearOfFriendlyFire', 'FiredFromCrossfireAngle', 'EndedEmptySearch']
    .map((a, i) => ({ ...gesture(i, 100, a), performedAt: 30 + i }));
  events.push(gesture(10, 100, 'LoweredSightsMoving'), gesture(11, 100, 'MovedHeadInCombat'));
  const track = view.visibleGestures(view.indexGestures(events, 25, true).get('bot-a'));
  assert.deepEqual(Array.from(track, g => g.t), [5, 6, 7, 8]);
  assert.equal(track[0].name, 'Held fire to protect a teammate');
  assert.equal(track[3].name, 'Abandoned an empty search');
});

test('action settings apply at the current playhead to gestures, magazine pulses and timed roles', () => {
  const prefs = {}, viewer = replayView({ prefs });
  const events = [
    gesture(1, 100, 'LoweredSightsMoving'), gesture(2, 100, 'Zigzag'),
    { ...gesture(3, 100, null), k: 'comet.mag', d: { st: 'queued', id: 'm' } },
    { ...gesture(4, 110, null), k: 'comet.mag', d: { st: 'completed', id: 'm' } },
    role(5, 100, 'WatchingDoorExit', true), role(6, 200, 'WatchingDoorExit', false),
    gesture(7, 112, 'MovedHeadInCombat')
  ];
  const replay = { at: 120, hasGestures: true, gestures: viewer.indexGestures(events, 0, true),
    activities: viewer.indexActivities(events, 0) };
  const names = () => Array.from(viewer.gestureTrack(replay, 'bot-a', false), e => e.action);
  assert.deepEqual(names(), ['Zigzag', 'DroppedMagazine', 'WatchingDoorExit', 'RecoveredMagazine']);
  assert.equal(viewer.activityAt(replay, 'bot-a'), 'Watching the doorway exit');
  viewer.setCometActionEnabled('WatchingDoorExit', false);
  viewer.setCometActionEnabled('DroppedMagazine', false);
  viewer.setCometActionEnabled('LoweredSightsMoving', true);
  assert.equal(viewer.activityAt(replay, 'bot-a'), '');
  assert.deepEqual(names(), ['LoweredSightsMoving', 'Zigzag', 'RecoveredMagazine']);
  viewer.setCometActionEnabled('MovedHeadInCombat', true);
  assert.deepEqual(names(), ['LoweredSightsMoving', 'Zigzag', 'RecoveredMagazine', 'MovedHeadInCombat']);
  const reopened = replayView({ prefs: JSON.parse(JSON.stringify(prefs)) });
  assert.deepEqual(Array.from(reopened.gestureTrack(replay, 'bot-a', false), e => e.action), names());
  viewer.setCometActionEnabled('WatchingDoorExit', true);
  assert.equal(viewer.activityAt(replay, 'bot-a'), 'Watching the doorway exit');
});

test('archived evidence and modern reports use the same per-action setting', () => {
  const viewer = replayView({ prefs: {} });
  const track = viewer.actionTrack([{ t: 200, d: { stage: 'evaluated', feature: 'M12',
    tacticalJump: { takeoffObserved: true, attempt: 1, sourceFeature: 'D02' } } }]);
  const replay = { gestures: new Map(), legacyGestures: new Map([['bot-a', track]]) };
  assert.equal(viewer.gestureTrack(replay, 'bot-a', false)[0].jump, true);
  viewer.setCometActionEnabled('DoorwayJump', false);
  assert.equal(viewer.gestureTrack(replay, 'bot-a', false).length, 0);
  viewer.setCometActionEnabled('DoorwayJump', true);
  assert.equal(viewer.gestureTrack(replay, 'bot-a', false)[0].name, 'Doorway jump');
});

test('squad events from SAIN and historical recordings both appear in the replay log', () => {
  const declaration = block('  const EVENT_KEPT =', '  // (least:');
  const kept = vm.runInNewContext(declaration + '\nEVENT_KEPT');
  assert.ok(kept.has('sain.squad'));
  assert.ok(kept.has('comet.squad'));
});
