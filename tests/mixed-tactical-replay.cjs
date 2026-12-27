const assert = require('node:assert/strict');
const { test } = require('node:test');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../web/livemap.js'), 'utf8');
function section(a, b) {
  const start = source.indexOf(a), end = source.indexOf(b, start);
  assert(start >= 0 && end > start);
  return source.slice(start, end);
}
const prefs = {}, requests = [];
const reader = vm.runInNewContext([
  section('  const GESTURE_LABELS','  const GESTURE_MS'),
  section('  const MAGAZINE_LABELS','  const actionDock ='),
  section('  const whyOf = new Map()', '  // COMET\'s word for a reason'),
  section('    const hasOf = k =>','    const shown ='),
  '({mergeTacticalEvents, indexGestures, indexActivities, visibleGestures, whyLoad, hasOf, rememberActions, nativeEvidence})'
].join('\n'), {T: x => x, sainSays: true, prefs, replay: null, fetch: url => { requests.push(url); return Promise.resolve({ok:true,json:async()=>({ev:[]})}); }, r: {nativeTactics:true, legacyTactics:true}});
const e = (k,n,p='bot-a',t=45, action='TacticalJump',d={}) => ({k,n,p,rt:t+10,performedAt:t,d:{action,...d}});
const sequence = [
  e('comet.gesture',1),e('sain.gesture',2),e('comet.gesture',1),
  e('sain.gesture',3),e('comet.gesture',4,'bot-b'),e('comet.gesture',5,'bot-a',46),
  e('sain.gesture',6,'bot-a',47,'MovedHeadInCombat'),
  e('sain.activity',7,'bot-a',50,'UsingStim',{active:true}),
  e('comet.activity',8,'bot-a',50,'UsingStim',{active:true}),
  e('comet.activity',9,'bot-a',61,'UsingStim',{active:false})
];
const merged = reader.mergeTacticalEvents(sequence);
assert.deepEqual(merged.map(x=>x.n),[2,3,4,5,6,7,9]);
const track = reader.indexGestures(merged,0,true).get('bot-a');
assert.equal(reader.visibleGestures(track).length,3);
assert.equal(reader.indexActivities(merged,0).bots.get('bot-a').get('UsingStim').length,2);
assert.equal(reader.hasOf('cometDebug'),undefined);
prefs.hpDebug = true;
assert.equal(reader.hasOf('cometDebug'),true);
assert.equal(reader.hasOf('cometReports'),true);
const index = new Map(), marker = { pid:'bot-a', ly:'SAIN : Combat Layer', dc:'SAIN:FirstAid' };
reader.rememberActions(index, [marker], 50);
reader.rememberActions(index, [marker], 51);
reader.rememberActions(index, [{ ...marker, med:'UsingFirstAid' }], 60);
const choice = e('sain.decision', 91, 'bot-a', 55, 'Cover', { result:'accepted', score:'43', contact:'visible' });
const got = reader.whyLoad({nativeTactics:true, sampledActions:index, events:[choice,choice], lead:10}, 'bot-a');
assert.equal(got.state,'native');
assert.equal(got.ev.map(x=>x.t).join(','),'40,45,50');
assert.equal(got.ev[1].d.result,'accepted');
assert.equal(got.ev[2].d.med,'UsingFirstAid');
assert.equal(reader.nativeEvidence({sampledActions:index,events:[choice]},'bot-b').ev.length,0);
assert.equal(reader.whyLoad({nativeTactics:true,legacyTactics:true,about:{id:'mixed'}},'bot-a').state,'loading');
assert.equal(reader.whyLoad({nativeTactics:false,about:{id:'old'}},'bot-a').state,'loading');
assert.deepEqual(requests,['api/history/comet?id=mixed&p=bot-a','api/history/comet?id=old&p=bot-a']);
test('mixed replay uses native decisions for bots missing COMET evidence and retries a failed request', async () => {
  let now = 0;
  const history = { ev: [{ t: 70, d: { stage:'selected', feature:'A01', decision:'Push' } }] };
  const replies = new Map([['empty', { ev:[] }], ['missing', { none:true }], ['legacy', history]]);
  const load = vm.runInNewContext(section('  const whyOf = new Map()', '  // COMET\'s word for a reason') + '\nwhyLoad', {
    performance: { now: () => now }, replay: null,
    fetch: async url => {
      const pid = url.split('&p=')[1];
      return { ok: replies.has(pid), json: async () => replies.get(pid) };
    }
  });
  const raid = { about:{ id:'mixed' }, nativeTactics:true, legacyTactics:true, lead:10,
    events:['empty','missing','failed','legacy'].map((p,i) => ({ ...choice, p, n:i+1 })) };
  const results = ['empty','missing','failed','legacy'].map(pid => load(raid, pid));
  await new Promise(resolve => setImmediate(resolve));
  for (const result of results.slice(0, 3)) {
    assert.equal(result.state, 'native');
    assert.equal(result.ev[0].t, 45);
    assert.equal(result.ev[0].d.action, 'Cover');
  }
  assert.equal(results[3].state, 'ok');
  assert.equal(results[3].choices[0].t, 60);
  assert.equal(load(raid, 'failed'), results[2]);
  replies.set('failed', history);
  now += 10001;
  const retried = load(raid, 'failed');
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(retried.state, 'ok');
  assert.equal(retried.choices[0].d.decision, 'Push');
});
// Render the native sidebar itself and follow its time links in both directions.
const element = (tag, cls, text) => ({
  tag, cls, text, kids: [], dataset: {}, style: {}, querySelector: () => null,
  append(...nodes) { this.kids.push(...nodes); },
  appendChild(node) { this.kids.push(node); return node; },
});
let jumped;
const view = vm.runInNewContext([
  section('  const whyOf = new Map()', '  // COMET\'s word for a reason'),
  section('  const codeSaid =', '  function recentMove('),
  section('  function sideWhy(', '  function cometFields('),
  'sideWhy',
].join('\n'), {
  T: s => s, whyBot: () => marker, brainOf: () => ({ by: 'SAIN' }), currentAction: m => m.med || 'Preparing first aid',
  markerText: () => 'Test bot', ONE: {}, KINDS: {}, OTHER: {}, clockText: t => String(t), mapContext: () => '',
  rvSection: (box, title) => box.append(element('h3', '', title)), mk: element, modOn: () => true, sainSays: true,
  cometMove: s => s, seekReplay: t => { jumped = t; }, replayShown: '', showReplay: () => {},
});
const rejected = e('sain.decision', 92, 'bot-a', 59, 'Search', { result:'enemyVisible', score:'40', contact:'visible' });
const sidebar = at => {
  const box = element('div');
  view(box, { at, about: { id:'new' }, nativeTactics:true, sampledActions:index, events:[choice,choice,rejected], lead:10 });
  const history = box.kids.find(node => node.tag === 'details');
  if (!history) return [];
  assert.equal(history.open, false);
  assert.equal(history.kids[0].tag, 'summary');
  assert.equal(history.kids[0].text, 'Recent decisions and actions');
  return history.kids.find(node => node.cls === 'whyBefore').kids;
};
assert.equal(sidebar(44).length, 0);
const buttons = sidebar(49);
assert.equal(buttons.length, 2);
assert.match(buttons[0].kids[1].text, /Rejected.*Enemy visible.*Score 40/);
assert.match(buttons[1].kids[1].text, /Selected.*Score 43/);
buttons[1].onclick();
assert.equal(jumped, 45);
assert.equal(sidebar(jumped).length, 1);
console.log('Mixed replay: both producers, public/advanced visibility, unique edges, genuine repeated gestures and historical evidence passed.');
