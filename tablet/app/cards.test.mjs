// The cards over the cockpit: what the app draws, and the built script on a stand-in for the sim. No sim is asked here.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { cardIcons, script } from '../build.mjs';
import { tablet } from '../testing/standIn.mjs';
import { IDS, LOOKS, TONES, cardsOf, drawn, harmless } from './cards.js';

const built = await script(), icons = cardIcons();
/** The app's own part without its comments. */
const source = readFileSync(new URL('cards.js', import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\/|^\s*\/\/.*$/gm, '');
const HERE = 'http://127.0.0.1:9317/tablet/here', CARDS = 'http://127.0.0.1:9317/tablet/cards?v=1';
const card = (id, more = {}) => ({ id, look: 'atcAhead', title: `Card ${id}`, text: 'Example', ...more });
const list = (...cards) => ({ v: 1, cards });
/** What the texts of a card may be made of. */
const SAFE = /^(&#\d+;([A-Za-z0-9 ]|&#\d+;)*)?$/;
const hides = (ids) => ids.map((id) => ['HideNotification', 'STACKABLE', 'GAMEPLAY', id]);

/** The app with a wayPoint whose answer the test changes, and the calls since the last look. */
async function app(how = {}) {
  const wp = { says: list() };
  const t = await tablet(built, { cards: () => wp.says, ...how });
  await t.settle();
  return Object.assign(t, {
    wp,
    calls: () => t.cardCalls.splice(0),
    /** wayPoint says this from now on, and a second goes by. */
    async next(says) { wp.says = says; await t.pass(1000); return t.cardCalls.splice(0); },
  });
}
const shown = (calls) => calls.filter((c) => c[0] === 'SendNewNotification').map((c) => c[1]);

test('from the start, with the tablet closed: all six ids are taken away first, then a question every second', async () => {
  const t = await app({ cards: () => list(card(1)) });
  const calls = t.calls();
  assert.deepEqual(calls.slice(0, 6), hides(IDS));
  assert.equal(shown(calls).length, 1);
  await t.pass(3000);
  assert.deepEqual(t.cardsAsked, [0, 1000, 2000, 3000].map((at) => [CARDS, undefined, at]));
  assert.deepEqual(t.asked, [], 'wayPoint\'s page is not asked for');
});

test('the object the sim gets, key for key, for every kind; its colour, its ground and its icon', async () => {
  for (const [look, [, tone]] of Object.entries(LOOKS)) {
    const t = await app();
    t.calls();
    const calls = await t.next(list(card(7, { look, title: 'EXMP_CTR', text: 'On 199.998' })));
    assert.equal(calls.length, 1, look);
    const [name, sent, ...more] = calls[0];
    assert.deepEqual([name, more], ['SendNewNotification', []]);
    const { params, ...outer } = sent;
    assert.deepEqual(outer, { __Type: 'NotificationData', id: 'WP1', type: 'STACKABLE', theme: 'GAMEPLAY', style: 'ASSISTANCE', title: '', description: '',
      image: '', buttons: [], hasGauge: false, priority: 0, sound: '', deletable: true });
    assert.ok(params instanceof t.sims.PopUp.NotiticationParams);
    assert.deepEqual({ ...params }, { title: ' ', description: ' ', style: 'ASSISTANCE', contentData: JSON.stringify({ header: drawn('WP1', look, 'EXMP_CTR', 'On 199.998', icons) }) });
    const { header } = JSON.parse(params.contentData), [ink, ground] = TONES[tone];
    assert.ok(header.includes(`rgba(${ground},0.68)`) && header.includes(`solid ${ink};`) && header.includes(`base64,${icons[look]})`), look);
  }
  assert.deepEqual(Object.keys(LOOKS).filter((l) => LOOKS[l][1] === 'red'), ['offNetwork', 'wrongAltimeter']);
  assert.deepEqual(LOOKS.pilotMessage, ['user', 'grey'], 'another pilot is not taken for ATC');
  assert.deepEqual(LOOKS.connected, ['plug', 'green'], 'on the network again is good news');
});

test('the drawing is the one that was seen in the sim', () => {
  assert.equal(drawn('WP2', 'atcAhead', 'ATC ahead', 'EXMP_CTR', { atcAhead: 'ICON' }), '<div style="display:block"><style style="display:none!important">'
    + '[notifid="WP2"]{width:37.037vh!important;padding:0!important;background:none!important}[notifid="WP2"] [name="BackgroundBlock"],[notifid="WP2"] [name="Content"],[notifid="WP2"] [name="Debug"]{display:none!important}'
    + '[notifid="WP2"] [name="Header"]{display:block!important;padding:0!important;width:100%!important}</style>'
    + '<div style="display:flex;flex-direction:row;align-items:center;box-sizing:border-box;width:37.037vh;padding:0.741vh 1.296vh 0.741vh 1.111vh;background-color:rgba(11,13,16,0.68);border-left:0.278vh solid #8ccbff;border-radius:0.370vh;color:#f1f4f8;line-height:1.3">'
    + '<div style="display:block;flex:none;width:2.222vh;height:2.222vh;margin-right:1.111vh;background-image:url(data:image/svg+xml;base64,ICON);background-size:100% 100%;background-repeat:no-repeat"></div>'
    + '<div style="display:flex;flex-direction:column;align-items:flex-start;flex:1 1 auto;min-width:0">'
    + '<div style="display:block;width:100%;text-align:left;word-wrap:break-word;font-size:1.481vh;font-weight:700;color:#f1f4f8">&#65;TC ahead</div>'
    + '<div style="display:block;width:100%;text-align:left;word-wrap:break-word;font-size:1.296vh;font-weight:400;color:#d3dae2">&#69;XMP&#95;CTR</div></div></div></div>');
});

test('a card listed is shown once, and taken away when it is listed no more; the ids go round', async () => {
  const t = await app();
  t.calls();
  assert.deepEqual(shown(await t.next(list(card(1)))).map((c) => c.id), ['WP1']);
  assert.deepEqual(await t.next(list(card(1))), [], 'asked again, not shown again');
  assert.deepEqual(shown(await t.next(list(card(1), card(2)))).map((c) => c.id), ['WP2']);
  assert.deepEqual(await t.next(list(card(2))), hides(['WP1']));
  assert.deepEqual(await t.next(list()), hides(['WP2']));
  // One after another, always beside an old one: no id is given while it is on the screen.
  const on = new Map();
  for (let n = 10; n < 30; n++) {
    for (const [name, it, , id] of await t.next(list(card(n), card(n + 1), card(n + 2)))) {
      if (name === 'HideNotification') { assert.ok(on.delete(id)); continue; }
      assert.ok(!on.has(it.id) && IDS.includes(it.id), `${it.id} at ${n}`);
      on.set(it.id, true);
    }
    assert.equal(on.size, 3);
  }
});

test('the same number with other words is taken away and shown anew', async () => {
  const t = await app();
  await t.next(list(card(1, { title: '1 message is waiting' })));
  const calls = await t.next(list(card(1, { title: '2 messages are waiting' })));
  assert.deepEqual(calls[0], hides(['WP1'])[0]);
  assert.match(calls[1][1].params.contentData, /&#50; messages are waiting/);
  assert.equal(calls.length, 2);
});

test('risk 4: wayPoint gone, every card is taken away within three questions, and nothing shows until it answers', async () => {
  for (const how of [false, 'hangs', { status: 403 }, 'not a list']) {
    let wakes;
    const gone = how === 'hangs' ? new Promise((done) => { wakes = done; }) : how;
    const t = await app();
    await t.next(list(card(1), card(2)));
    t.calls();
    assert.deepEqual([...await t.next(gone), ...await t.next(gone)], [], 'two are not enough');
    // One that hangs counts when the next is due.
    if (wakes) assert.deepEqual(await t.next(gone), []);
    assert.deepEqual(await t.next(gone), hides(['WP1', 'WP2']), String(how));
    for (let i = 0; i < 40; i++) assert.deepEqual(await t.next(gone), []);
    wakes?.(list());
    await t.settle();
    assert.equal(shown(await t.next(list(card(2)))).length, 1, 'and it is asked again by itself');
  }
});

test('answers that hang never take more than three connections, and a late one to an older question changes nothing', async () => {
  const waiting = [];
  const t = await app({ cards: () => new Promise((done) => { waiting.push(done); }) });
  await t.pass(20000);
  assert.equal(waiting.length, 3);
  t.calls();
  waiting[2](list(card(3)));
  await t.settle();
  assert.equal(shown(t.calls()).length, 1);
  waiting[0](list(card(1)));
  await t.settle();
  assert.deepEqual(t.calls(), []);
});

test('wayPoint frozen for 10 minutes gets 3 questions; awake again, or closed and started again, it is asked on', async () => {
  for (const end of ['wakes', 'closes']) {
    const t = await app(), hung = [];
    const asked = t.cardsAsked.length;
    let frozen = true;
    Object.defineProperty(t.wp, 'says', { get: () => (frozen ? new Promise((done, fail) => { hung.push(end === 'wakes' ? () => done(list(card(1))) : () => fail(new TypeError('Failed to fetch'))); }) : list(card(1))) });
    await t.pass(600000);
    assert.equal(t.cardsAsked.length - asked, 3, end);
    // The page put to its end and made anew holds the same three places.
    t.ways.destroy();
    await t.open();
    await t.pass(5000);
    assert.equal(t.cardsAsked.length - asked, 3, end);
    t.calls();
    frozen = false;
    hung.forEach((go) => go());
    await t.settle();
    await t.pass(5000);
    assert.equal(t.cardsAsked.length - asked, 8, end);
    assert.equal(shown(t.calls()).length, 1, end);
  }
});

test('a look wayPoint has and this app does not know is a plain card, and the others stay as they are', async () => {
  for (const look of ['newKind', '', 'atcahead', 'constructor', '__proto__', 'toString', '<b>']) {
    const t = await app();
    const [red, plain] = shown(await t.next(list(card(1, { look: 'wrongAltimeter' }), card(2, { look }))));
    assert.equal(JSON.parse(red.params.contentData).header, drawn('WP1', 'wrongAltimeter', 'Card 1', 'Example', icons));
    assert.equal(JSON.parse(plain.params.contentData).header, drawn('WP2', 'test', 'Card 2', 'Example', icons), look);
    assert.deepEqual(await t.next(list(card(1, { look: 'wrongAltimeter' }), card(2, { look }))), []);
  }
});

test('risk 4: taking away is always these three values, a failed call is tried again, and a card half shown goes too', async () => {
  const calls = [];
  let fails = 'SendNewNotification';
  const t = await app({ sims: { RegisterViewListener: () => ({ triggerToAllSubscribers: (...call) => { calls.push(call); if (call[0] === fails) throw new Error('no'); } }) } });
  await t.next(list(card(1)));
  fails = 'HideNotification';
  calls.length = 0;
  await t.next(list());
  await t.next(list());
  fails = '';
  await t.next(list());
  await t.next(list());
  assert.deepEqual(calls, hides(['WP1', 'WP1', 'WP1']));
});

test('the tablet\'s page opened and put away changes nothing; its end takes every card away, and a page made anew brings them back', async () => {
  const t = await app();
  await t.next(list(card(1), card(2)));
  t.calls();
  await t.open();
  t.ways.onPause();
  t.ways.onClose();
  assert.deepEqual(await t.next(list(card(1), card(2))), []);
  assert.equal(t.cardTimers, 1);
  t.ways.destroy();
  assert.deepEqual(t.calls(), hides(['WP1', 'WP2']));
  assert.equal(t.cardTimers, 0);
  assert.deepEqual(await t.next(list(card(1))), []);
  await t.open();
  const calls = t.calls();
  assert.deepEqual(calls.slice(0, 6), hides(IDS));
  assert.equal(shown(calls).length, 1);
  assert.equal(t.cardTimers, 1);
  assert.equal(t.listeners.length, 1);
});

test('without the sim\'s names nothing is shown or asked, so Windows takes over; nothing breaks, and wayPoint\'s page opens', async () => {
  for (const without of [['PopUp'], ['RegisterViewListener'], ['PopUp', 'RegisterViewListener']]) {
    const t = await app({ sims: Object.fromEntries(without.map((name) => [name, undefined])) });
    assert.deepEqual(shown(await t.next(list(card(1)))), []);
    await t.pass(10000);
    assert.equal(t.cardsAsked.length, 0, `${without}`);
    await t.open();
    assert.ok(t.frame);
    t.ways.destroy();
  }
});

test('the sim\'s card class gone in a flight: the asking stops, the cards go, and it asks again when the class is back', async () => {
  const t = await app(), { PopUp } = t.sims, { NotiticationParams } = PopUp;
  await t.next(list(card(1)));
  const asked = t.cardsAsked.length;
  t.calls();
  delete PopUp.NotiticationParams;
  await t.pass(3000);
  assert.deepEqual(t.calls(), hides(['WP1']));
  await t.pass(10000);
  assert.equal(t.cardsAsked.length, asked);
  PopUp.NotiticationParams = NotiticationParams;
  assert.equal(shown(await t.next(list(card(1)))).length, 1);
});

// What a controller could write, and what was seen to run in the sim.
const NASTY = ['<img src=x onerror="window.ran=1">', '<b>bold</b>', '**stars**', '[a](b)', 'TT:MENU.OK', '@A', '$$B', '&#60;b&#62;', '"><script>1</script>', '\'}</style>', '</div></div>',
  'a\u0000b\u0007c\nd\u009fe', '\ud83d', 'x\udc00y', '\u202eevil', '1\u200b2\u200f3\u061c4\u20605\u20696\u202a7\ufeff8', '\u2028line\u2029', 'Z\u00fcrich \ud83d\ude00', '\\u003cb\\u003e', '`${1}`', '<'.repeat(5000), '\ud83d\ude00'.repeat(5000), 'a'.repeat(5000), '', ' ', '\n'];

test('risk 1: whatever the words are, the card holds letters, digits, spaces and numbers of characters, within the limits', () => {
  for (const [most, at] of [[60, (n) => ['WP1', 'atcMessage', n, 'x', icons]], [200, (n) => ['WP1', 'atcMessage', 'x', n, icons]]]) {
    for (const nasty of NASTY) {
      const safe = harmless(nasty, most);
      assert.match(safe, SAFE, JSON.stringify(nasty.slice(0, 40)));
      assert.ok((safe.match(/&#\d+;|[A-Za-z0-9 ]/g) ?? []).length <= most);
      for (const [, number] of safe.matchAll(/&#(\d+);/g)) assert.ok(number >= 32 && !(number >= 127 && number < 160) && !(number >= 0xd800 && number < 0xe000)
        && ![0x61c, 0xfeff].includes(+number) && !(number >= 0x200b && number <= 0x200f) && !(number >= 0x2028 && number <= 0x202e) && !(number >= 0x2060 && number <= 0x2069), number);
      // The markup around the words is letter for letter the same, whatever they are.
      const whole = drawn(...at(nasty)), none = drawn(...at(''));
      const i = most === 60 ? whole.indexOf('font-weight:700') : whole.indexOf('font-weight:400');
      const from = whole.indexOf('>', i) + 1;
      assert.equal(whole.slice(from, from + safe.length), safe);
      assert.equal(whole.slice(0, from) + whole.slice(from + safe.length), none);
    }
  }
  assert.equal(harmless('  Z\u00fcrich \ud83d\ude00\n1.2 G', 60), '&#90;&#252;rich &#128512; 1&#46;2 G');
  assert.equal(harmless('1\u200b2\u200f3\u061c4\u20605\u20696\u202a7\u202e8\ufeff9', 60), '&#49;23456789', 'no mark nobody sees');
  assert.equal(harmless('\ud83d\ude00'.repeat(9), 3), '&#128512;'.repeat(3), 'whole characters are counted');
});

test('risk 1: in the built script too, the words of an answer reach the sim only this way', async () => {
  for (const nasty of NASTY.filter((n) => n.length < 100)) {
    const t = await app();
    const [sent] = shown(await t.next(list(card(1, { look: 'atcMessage', title: nasty, text: nasty }))));
    assert.deepEqual(JSON.parse(sent.params.contentData), { header: drawn('WP1', 'atcMessage', nasty, nasty, icons) });
    // Drawn in a page, it is its words and nothing else: no element, no attribute of theirs.
    const { document } = t.window, page = document.createElement('div');
    page.innerHTML = JSON.parse(sent.params.contentData).header;
    assert.equal(page.querySelectorAll('*').length, 7);
    assert.equal(page.querySelectorAll('img, script, b, [onerror]').length, 0);
    const clean = nasty.replace(/[\u061c\u200b-\u200f\u202a-\u202e\u2060-\u2069\ufeff]/g, '').replace(/[\u0000-\u001f\u007f-\u009f\u2028\u2029]+/g, ' ').replace(/(?<![\ud800-\udbff])[\udc00-\udfff]|[\ud800-\udbff](?![\udc00-\udfff])/g, '').trim();
    assert.deepEqual([...page.querySelectorAll('div')].filter((d) => !d.children.length).map((d) => d.textContent), ['', clean, clean]);
  }
});

test('risk 2: another program on wayPoint\'s port gets nothing into the call but a look of the list, a title and a text', async () => {
  const more = { style: 'WARNING', type: 'MESSAGE', theme: 'TIPS', contentData: '{"header":"<b>x</b>"}', image: 'https://example.invalid/x.png', buttons: [{ title: 'x' }], sound: 'x', priority: 9,
    icon: 'https://example.invalid/x.svg', colour: 'red', notifid: 'x', params: { title: 'x' }, duration: 1, __proto__: null };
  const plain = await app(), odd = await app();
  assert.equal(JSON.stringify(await odd.next({ ...list({ ...more, ...card(5) }), run: 'x', sound: 'x' })), JSON.stringify(await plain.next(list(card(5)))));

  const wrong = [undefined, null, '', 'x', '[]', 'null', '1', '"v"', '{', '{"cards":[]}', '{"v":1}', JSON.stringify({ v: 2, cards: [card(1)] }), JSON.stringify({ v: '1', cards: [card(1)] }),
    { v: 1, cards: { length: 1, 0: card(1) } }, list(card(1), card(2), card(3), card(4)), list(card(1), card(1)), list(null), list([]), list('x'),
    ...[1.5, '1', null, -0.1, 1e30, '__proto__', undefined].map((id) => list(card(id))),
    ...[['atcAhead'], null, 1, undefined, {}, true].map((look) => list(card(1, { look }))),
    ...[null, 1, ['x'], { toString: 'x' }, undefined].flatMap((x) => [list(card(1, { title: x })), list(card(1, { text: x }))]),
    // One wrong card spoils the answer, so nothing half right is shown.
    list(card(1), card(2, { look: 1 })), `${' '.repeat(20001)}${JSON.stringify(list(card(1)))}`];
  for (const is of wrong) assert.equal(cardsOf(typeof is === 'object' && is ? JSON.stringify(is) : is), null, JSON.stringify(is)?.slice(0, 90));
  const t = await app();
  t.calls();
  for (const is of wrong.filter((w) => w !== undefined && w !== null)) assert.deepEqual(await t.next(is), []);
  assert.deepEqual(cardsOf(JSON.stringify(list({ ...card(1), more: 'x' }))), [card(1)]);
});

test('risk 5: over its whole life it asks two addresses, with nothing of the pilot or the sim in them, and sends no more', async () => {
  const t = await app();
  await t.next(list(card(1, { title: 'EXMP_CTR', text: 'Contact me' })));
  await t.open();
  await t.pass(20000);
  t.wp.says = false;
  await t.pass(5000);
  t.ways.onPause();
  await t.again();
  t.ways.destroy();
  assert.deepEqual([...new Set(t.asked.map((a) => a[0]))], [HERE]);
  assert.deepEqual([...new Set(t.cardsAsked.map((a) => a[0]))], [CARDS]);
  assert.ok(t.cardsAsked.every((a) => a[1] === undefined));
  // And no word of a card in the console.
  assert.doesNotMatch(source, /console/);
});

test('it uses nothing the sim\'s browser came too early for', () => {
  assert.doesNotMatch(source, /Object\.(entries|values|fromEntries)|\.(flat|flatMap|at|replaceAll|matchAll|padStart|padEnd|trimStart|trimEnd|finally|isWellFormed)\(|\basync\b|\bawait\b|AbortController|\*\*|\{ \.\.\.|\?\?|\?\.|\/u\b/);
});
