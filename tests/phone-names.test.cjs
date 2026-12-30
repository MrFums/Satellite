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
const phoneNames = vm.runInNewContext(`
  const prefs = { textScale: 1 }, inkOf = c => c;
  const wordPic = text => ({ w: text.length * 7, inkTop: 0, inkBottom: 12 });
  ${member('stackLines')}
  ${member('phoneNames')}
  phoneNames`);
const bot = (x, y, name, more) => ({ x, y, r: 8, top: y + 11, lines: [{ name: true, text: name, px: 12 }, { text: more, px: 10 }] });
const said = b => b.place ? b.lines.filter(l => !l.hidden).map(l => l.text) : [];

test('on its own a bot has its name and what it is like', () => {
  const a = bot(200, 200, 'Radik', 'Normal');
  phoneNames([a], 3, 1);
  assert.deepEqual(said(a), ['Radik', 'Normal']);
});

test('two standing together both keep their names, and nothing overlaps', () => {
  const a = bot(200, 200, 'Pasha Lyzhi', 'Normal'), b = bot(204, 203, 'Romchik Dukh', 'Normal');
  phoneNames([a, b], 3, 1);
  assert.equal(said(a)[0], 'Pasha Lyzhi');
  assert.equal(said(b)[0], 'Romchik Dukh');
  const [p, q] = [a.place, b.place];
  assert.ok(p.right <= q.left || q.right <= p.left || p.bottom <= q.top || q.bottom <= p.top);
});
