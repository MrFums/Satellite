const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const web = name => fs.readFileSync(path.join(__dirname, '../web', name), 'utf8');
const code = web('livemap.js');
function section(start, end) {
  const a = code.indexOf(start), b = code.indexOf(end, a + start.length);
  assert.ok(a >= 0 && b > a, start);
  return code.slice(a, b);
}
function view(fr = false, enabled = true, showAction = a => a !== "MovedHeadInCombat" && a !== "LoweredSightsMoving") {
  let words = {};
  if (fr) vm.runInNewContext(web('lang/fr.js'), { fumsLang: data => { words = data; } });
  return vm.runInNewContext([
    section('  const ORBIT_GOALS', '  function brainOf('),
    section('  function orbitActivity(', '  function brainOwner('),
    section('  const spaced =', '  // Grenades going off'),
    section('  const SAMPLED_SAIN_ACTIONS', '  function isFullLootSweep'),
    section('  function movementContext(', '  const GESTURE_LABELS'),
    "const squadOver = q => q.s === 'ended' || q.u === 'ended';",
    '({ movementContext, currentAction, behaviourOf, doorAction, doorCaptionBreak, plans: DOOR_PLANS, steps: DOOR_STEPS })'
  ].join('\n'), { cometActionEnabled: showAction, T: text => words[text] || text, modOn: () => enabled, tacticsOn: () => enabled, cometMove: text => text, BEH_OF: {} });
}
const sain = { by: 'SAIN', text: 'Combat', fight: true };
const sample = (dc, extra) => ({ dc, ly: 'SAIN : Combat Layer', pid: 'tested-pmc', ...extra });

test('live/replay captions follow each marker sample and both visible names survive the map width limit', () => {
  const ui = view();
  const history = ['SAIN:Door:Trap:MoveToStack', 'SAIN:Door:Trap:Hold', 'SAIN:Reload'].map(dc => sample(dc));
  assert.equal(ui.currentAction(history[1], sain, true), 'Door trap · Holding the doorway');
  assert.equal(ui.currentAction(history[2], sain), 'Reloading');
  assert.equal(ui.currentAction(history[0], sain), 'Door trap · Moving into position');
  assert.deepEqual(Array.from(ui.behaviourOf(history[0])), ['combat', 'Door trap · Moving into position']);
  const long = sample('SAIN:Door:RearGuard:MoveToOverwatch');
  const caption = ui.currentAction(long, sain, true);
  const split = ui.doorCaptionBreak(caption, long.dc, sain);
  assert.deepEqual([caption.slice(0, split), caption.slice(split+3)], ['Door rear guard', 'Moving to the lookout']);
  assert.equal(ui.doorCaptionBreak('A lengthy ordinary objective name', null, sain), -1);
  assert.equal(ui.currentAction(sample('SAIN:DoorTactic'), sain), 'DoorTactic');
});

test('gas variants keep their numbers in live and replay captions and share the exposure toggle', () => {
  for (const variant of ['CS', 'RDA-68', 'RDA-78']) {
    const marker = sample('SAIN:Action:Gas exposure:In ' + variant + ' cloud');
    assert.equal(view(false,true,()=>true).currentAction(marker, sain), 'Gas exposure · In ' + variant + ' cloud');
    assert.equal(view(true,true,()=>true).currentAction(marker, sain), 'Exposition au gaz · Dans un nuage de ' + variant);
    assert.equal(view(false,true,key=>key !== 'InsideGas').currentAction(marker, sain), 'Combat');
  }
});

test('ghost, foreign layer, disabled mod and an empty or malformed step cannot retain a door caption', () => {
  const ui = view();
  const token = 'SAIN:Door:Clear:Hold';
  assert.equal(ui.currentAction(sample(token, {gh:1}), {by:'ORBIT',ghost:true,text:'Ghost'}), 'Ghost');
  assert.equal(ui.currentAction(sample(token, {ly:'simplePatrol'}), {by:'EFT',text:'Patrolling'}), 'Patrolling');
  assert.equal(view(false,false).currentAction(sample(token), sain), 'Combat');
  for (const invalid of ['SAIN:Door:Peek:', 'SAIN:Door:None:Hold', 'SAIN:Door:Trap:None', 'SAIN:Door:Trap:Hold:extra'])
    assert.equal(ui.currentAction(sample(invalid), sain), 'Combat');
  assert.equal(ui.currentAction(sample('SAIN:Door:NewPlan:NewPhase'), sain), 'New Plan · New Phase');
  assert.equal(ui.currentAction(sample('SAIN:SeekCover'), sain, true), 'Taking cover');
});

test('D15 distinguishes the request from the confirmed kick, and every plan and phase has a French caption', () => {
  const en = view(), fr = view(true);
  assert.equal(fr.currentAction(sample('SAIN:Door:Trap:Hold'), sain), 'Piège à la porte · Tient la porte');
  for (const [phase, text] of [['Approaching','Approaching the door'],['Interacting','Interacting with the door'],
    ['Breached','Door kicked open'],['Crossing','Entering through the door']]) {
    const active = sample('SAIN:Door:Entry:' + phase);
    assert.equal(en.currentAction(active,sain), 'Door entry · ' + text);
    assert.equal(en.behaviourOf(active)[1], en.currentAction(active,sain));
  }
  for (const [key,label] of en.plans) assert.notEqual(fr.plans.get(key),label,key);
  for (const [key,label] of en.steps) assert.notEqual(fr.steps.get(key),label,key);
  assert.equal(fr.currentAction(sample('SAIN:Door:Entry:Crossing'),sain), 'Entrée par la porte · Franchit la porte');
});

test('the intended door jump, an accepted jump, and a grounded peek render independently', () => {
  const ui = view();
  for (const [token,label] of [
    ['JumpPeek:PeekOut','Door jump peek · Peeking out'], ['JumpPeek:JumpOut','Door jump peek · Jumping out'],
    ['JumpPeek:PeekBack','Door jump peek · Returning from the peek'], ['JumpPeek:JumpBack','Door jump peek · Jumping back'],
    ['GroundPeek:PeekOut','Door peek on foot · Peeking out'], ['GroundPeek:PeekBack','Door peek on foot · Returning from the peek'],
    ['Peek:RunByAcross','Door peek · Running past the doorway'], ['Peek:StepPeekOut','Door peek · Stepping out to peek']
  ]) assert.equal(ui.currentAction(sample('SAIN:Door:' + token),sain),label);
});

test('recorded native actions can be scrubbed in either direction and respect actor visibility and settings', () => {
  const ui = view();
  const values = ['SAIN:Action:Prefire:Shot fired', 'SAIN:Action:Surgery:Procedure interrupted', 'SAIN:Reload'].map(dc => sample(dc));
  assert.deepEqual([0,1,2,0].map(i => ui.currentAction(values[i], sain)),
    ['Prefire · Shot fired', 'Surgery · Procedure interrupted', 'Reloading', 'Prefire · Shot fired']);
  assert.equal(ui.behaviourOf(values[0])[1], ui.currentAction(values[0], sain));
  assert.equal(view(true).currentAction(values[1], sain), 'Chirurgie · Intervention interrompue');
  for (const dc of ['SAIN:Action:Moving:Lowered sights','SAIN:Action:Combat lean:Moved head','SAIN:Action:Prefire:<script>'])
    assert.equal(ui.currentAction(sample(dc),sain), 'Combat');
  assert.equal(view(false,true,()=>true).currentAction(sample('SAIN:Action:Moving:Lowered sights'),sain), 'Moving · Lowered sights');
  assert.equal(ui.currentAction(sample(values[0].dc,{ly:'OrbitBrainLayer'}),{by:'ORBIT',text:'Patrolling'}),'Patrolling');
});

test('SAIN push context comes from the active decision or a live squad assignment', () => {
  const ui = view();
  const injured = sample('SAIN:Action:Pushing:Target looks badly hurt');
  assert.equal(ui.currentAction(injured, sain), 'Pushing · Target looks badly hurt');
  assert.equal(view(true).currentAction(injured, sain), 'Pousse · La cible semble grièvement blessée');
  const advance = sample('SAIN:RushEnemy', { sq: { f:'S06', a:1, why:'hurt' } });
  assert.equal(ui.movementContext(advance, sain), 'Target looks injured');
  const disabled = view(false, true, key => key !== 'PushContext');
  assert.equal(disabled.movementContext(advance, sain), '');
  assert.equal(disabled.currentAction(injured, sain), 'Combat');
  advance.sq.s = 'ended';
  assert.equal(ui.movementContext(advance, sain), '');
  assert.equal(ui.currentAction(sample('SAIN:RushEnemy'), sain), 'Pushing');
});
