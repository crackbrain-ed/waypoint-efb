// What the tablet's app and the toolbar's panel both keep: the asking, the line, the frame, and the two words.
import assert from 'node:assert/strict';
import { test } from 'node:test';

const PAGE = 'http://127.0.0.1:9317/tablet/', HERE = 'http://127.0.0.1:9317/tablet/here';
export const LINE = "wayPoint isn't running on this PC. Start it, and this page opens by itself.";

/**
 * `make` gives a stand-in with the script `built` run on it. `ways` are the names of the ways it is put away, `installed` the
 * calls it makes to the sim before it is opened, and `plain` every global name it may use. `cards`: it also shows wayPoint's cards.
 */
export function rules({ built, make, HOLD, RELEASE, ways, installed, plain, cards = false }) {
  test('until wayPoint answers: the line, and a question every 2 s; the answer opens the one frame', async () => {
    let runs = false;
    const t = await make({ answers: () => runs });
    await t.open();
    assert.equal(t.line, LINE);
    await t.pass(6000);
    assert.deepEqual(t.asked, [0, 2000, 4000, 6000].map((at) => [HERE, { mode: 'no-cors' }, at]));
    assert.equal(t.frame, null);
    runs = true;
    await t.pass(2000);
    assert.equal(t.frame.src, PAGE);
    assert.equal(t.line, '');
    await t.pass(60000);
    assert.equal(t.document.querySelectorAll('iframe').length, 1);
  });

  for (const [how, silence] of [['refuses', false], ['hangs', undefined]]) {
    test(`with the frame open a question every 5 s; the third without an answer takes it away (wayPoint ${how})`, async () => {
      let answer = true;
      const t = await make({ answers: () => answer });
      await t.open();
      t.asked.length = 0;
      await t.pass(10000);
      assert.deepEqual(t.asked.map((a) => a[2]), [5000, 10000]);
      const { frame } = t;
      answer = silence;
      await t.pass(10000);
      answer = true;
      await t.pass(5000);
      answer = silence;
      await t.pass(10000);
      assert.equal(t.frame, frame, 'two in a row are not enough');
      await t.pass(how === 'hangs' ? 10000 : 5000);
      assert.equal(t.frame, null);
      assert.equal(t.line, LINE);
      answer = true;
      await t.pass(2000);
      assert.equal(t.frame.src, PAGE);
      assert.notEqual(t.frame, frame);
    });
  }

  for (const away of ways) {
    test(`${away}: the frame goes, the asking stops, and a late answer opens nothing`, async () => {
      let answer = true;
      const t = await make({ answers: () => answer });
      await t.open();
      assert.ok(t.frame);
      t.ways[away]();
      assert.equal(t.frame, null);
      assert.equal(t.timers, 0);
      if (cards) assert.equal(t.cardTimers, away === 'destroy' ? 0 : 1, 'the cards go on until the end');
      const before = t.asked.length;
      await t.pass(60000);
      assert.equal(t.asked.length, before);
      if (away === 'destroy') return;
      let late;
      answer = new Promise((done) => { late = done; });
      await t.again();
      t.ways[away]();
      late({});
      await t.settle();
      assert.equal(t.frame, null);
      answer = true;
      await t.again();
      assert.equal(t.frame.src, PAGE);
    });
  }

  test('risk 1: only the two words, from the frame\'s own window, reach the sim', async () => {
    const t = await make();
    await t.open();
    const other = t.document.createElement('iframe');
    t.document.body.append(other);
    for (const word of ['field', 'nofield']) {
      for (const source of [t.window, other.contentWindow, null]) t.say(word, { source });
      for (const origin of ['http://127.0.0.1:9318', 'http://localhost:9317', 'https://127.0.0.1:9317', 'http://127.0.0.1:9317.example.com', 'HTTP://EXAMPLE.COM']) t.say(word, { origin });
    }
    for (const data of ['FIELD', 'field ', 'NoField', 'open', '', null, undefined, true, 1, {}, ['field'], { data: 'field' }, { toString: () => 'field' }, 'FOCUS_INPUT_FIELD']) t.say(data);
    assert.deepEqual(t.sim, []);
    t.say('field');
    assert.deepEqual(t.sim, [HOLD]);
    for (const source of [t.window, other.contentWindow, null]) t.say('nofield', { source });
    assert.deepEqual(t.sim, [HOLD]);
    t.say('nofield');
    assert.deepEqual(t.sim, [HOLD, RELEASE]);
  });

  test('risk 1: whatever the browser calls the frame, a field holds the keyboard; a plain other web address gives it back', async () => {
    const t = await make();
    await t.open();
    for (const origin of ['http://127.0.0.1:9317', 'http://127.0.0.1:9317/', '', 'null', 'file://', 'coui://', 'coui://html_ui', 'odd']) {
      t.say('field', { origin });
      assert.deepEqual(t.sim.splice(0), [HOLD], origin);
      t.say('nofield', { origin });
      assert.deepEqual(t.sim.splice(0), [RELEASE], origin);
    }
    // No name at all.
    t.sayBare('field');
    t.sayBare('nofield');
    assert.deepEqual(t.sim.splice(0), [HOLD, RELEASE]);
    for (const data of ['field', 'nofield', 'other']) {
      t.say('field');
      t.say(data, { origin: 'http://example.com' });
      t.say(data, { origin: 'http://example.com' });
      assert.deepEqual(t.sim.splice(0), [HOLD, RELEASE], data);
    }
  });

  test('risk 2: the keyboard is given back once, whichever way the frame goes, and "field" twice holds it once', async () => {
    for (const [how, go] of Object.entries({
      ...Object.fromEntries(ways.map((way) => [way, (t) => t.ways[way]()])),
      lost: (t, stop) => { stop(); return t.pass(20000); },
      all: (t) => ways.forEach((way) => t.ways[way]()),
    })) {
      let runs = true;
      const t = await make({ answers: () => runs });
      await t.open();
      const source = t.frame.contentWindow;
      t.say('field');
      t.say('field');
      assert.deepEqual(t.sim, [HOLD], how);
      await go(t, () => { runs = false; });
      assert.equal(t.frame, null, how);
      assert.deepEqual(t.sim, [HOLD, RELEASE], how);
      t.say('field', { source });
      t.say('field', { source: null });
      assert.deepEqual(t.sim, [HOLD, RELEASE], `${how}: a word from a frame that is gone`);
    }
  });

  test('risk 3: over its whole life the script touches nothing of the sim but its registration and the keyboard', async () => {
    let runs = true, id = 0;
    const t = await make({ answers: () => runs, ...(cards && { cards: () => runs && { v: 1, cards: [{ id: ++id, look: 'atcAhead', title: 'Example', text: 'Example' }] } }) });
    assert.deepEqual(t.installed, installed);
    await t.open();
    const sent = [];
    t.frame.contentWindow.postMessage = (...words) => sent.push(words);
    t.say('field');
    t.say('nofield');
    // The tablet's own call in each frame it draws.
    t.view?.onUpdate(16);
    await t.pass(20000);
    assert.deepEqual(sent, [], 'nothing is sent into the frame');
    runs = false;
    await t.pass(30000);
    runs = true;
    await t.pass(5000);
    t.say('field');
    t.ways[ways[0]]();
    await t.again();
    for (const way of ways) t.ways[way]();
    assert.deepEqual(t.sim, [HOLD, RELEASE, HOLD, RELEASE]);
    // Every global name the script used, in all of that.
    assert.deepEqual([...t.touched].filter((name) => !plain.includes(name)), []);
    // And in the parts that did not run: every way to the sim that is written in the script.
    assert.deepEqual([...built.matchAll(/Coherent\b[^(]*\("?(\w+)/g)].map((m) => m[1]), [...installed.map((call) => call[1]), 'FOCUS_INPUT_FIELD', 'UNFOCUS_INPUT_FIELD']);
    if (!cards) {
      assert.doesNotMatch(built, /SimVar|RegisterViewListener|ViewListener|DataStore|localStorage|\bengine\b|eval\(|KEY_|SET_/);
      return;
    }
    assert.doesNotMatch(built, /SimVar|DataStore|localStorage|\bengine\b|eval\(|KEY_|SET_/);
    assert.deepEqual([...built.matchAll(/\w*ViewListener\b[^;,\n]*/g)].map((m) => m[0]), ['RegisterViewListener("JS_LISTENER_NOTIFICATIONS")']);
    // The cards: shown and taken away, by these two calls alone, in what ran and in what is written.
    assert.deepEqual(t.listeners, [['JS_LISTENER_NOTIFICATIONS']]);
    assert.deepEqual([...new Set(t.cardCalls.map((c) => c[0]))].sort(), ['HideNotification', 'SendNewNotification']);
    assert.deepEqual([...built.matchAll(/triggerToAllSubscribers(?:\(\s*("\w+"))?/g)].map((m) => m[1]).sort(), ['"HideNotification"', '"SendNewNotification"']);
    assert.doesNotMatch(built, /SetInputEvent|\bK:|\bcall\(["']|\.on\(/);
  });

  test('the framed page loads anew with a field held: its first word gives the keyboard back, and a new field may take it before the load ends', async () => {
    const t = await make();
    await t.open();
    const loaded = () => t.frame.dispatchEvent(new t.window.Event('load'));
    t.say('field');
    // The old page's word at pagehide comes without a sender, as Edge gives it; the new page's first word has one (finger.ts).
    t.say('nofield', { source: null });
    assert.deepEqual(t.sim, [HOLD]);
    t.say('nofield');
    assert.deepEqual(t.sim, [HOLD, RELEASE]);
    // The PIN's field has the focus while the page still loads.
    t.say('field');
    loaded();
    assert.deepEqual(t.sim, [HOLD, RELEASE, HOLD]);
  });

  test('a framed page that dies without a word: the keyboard is given back at close or at the next lost connection', async () => {
    for (const go of [(t) => t.ways[ways[0]](), (t, stop) => { stop(); return t.pass(20000); }]) {
      let runs = true;
      const t = await make({ answers: () => runs });
      await t.open();
      t.say('field');
      t.frame.dispatchEvent(new t.window.Event('load'));
      await t.pass(10000);
      assert.deepEqual(t.sim, [HOLD]);
      await go(t, () => { runs = false; });
      assert.deepEqual(t.sim, [HOLD, RELEASE]);
    }
  });

  test('put away without a field open, no keyboard is given back: it may be the other one\'s', async () => {
    const t = await make();
    await t.open();
    for (const way of ways) t.ways[way]();
    assert.deepEqual(t.sim, []);
  });
}
