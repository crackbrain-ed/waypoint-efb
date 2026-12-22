import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import postcss from 'postcss';
import { parseSync } from 'vite';
import { tellFields, titleAt } from './finger.ts';

/** The page in a frame, with a parent that writes down every message. */
function framed(body: string) {
  const dom = new JSDOM(`<!doctype html><body>${body}</body>`, { pretendToBeVisual: true });
  const told: unknown[][] = [];
  Object.defineProperty(dom.window, 'parent', { value: { postMessage: (...all: unknown[]) => { told.push(all); } } });
  tellFields(dom.window as never);
  assert.deepEqual(told.splice(0), [['nofield', '*']], 'its first word, as it loads');
  const at = (selector: string) => dom.window.document.querySelector<HTMLInputElement>(selector)!;
  return { told, at, window: dom.window, words: () => told.map(([word]) => word), settle: () => new Promise((ok) => setTimeout(ok)) };
}

test('a text field, and only that, is told as it is entered and left', () => {
  const { at, words } = framed(`<input id="none"><input type="text"><input type="search"><input type="number"><input type="password"><textarea></textarea><div contenteditable="true" tabindex="0">x</div>
    <input type="checkbox"><input type="radio"><input type="range"><input type="button"><button>b</button><select><option>1</option></select><div contenteditable="false" tabindex="0">x</div>`);
  const enter = (selector: string) => { const from = words().length; at(selector).focus(); at(selector).blur(); return words().slice(from); };
  for (const field of ['#none', '[type=text]', '[type=search]', '[type=number]', '[type=password]', 'textarea', '[contenteditable=true]']) assert.deepEqual(enter(field), ['field', 'nofield'], field);
  for (const other of ['[type=checkbox]', '[type=radio]', '[type=range]', '[type=button]', 'button', 'select', '[contenteditable=false]']) assert.deepEqual(enter(other), [], other);
});

test('straight from one field to the next the words end with "field"; on to a button with "nofield"', () => {
  const { at, words } = framed('<input><textarea></textarea><button>b</button>');
  at('input').focus();
  at('textarea').focus();
  at('input').focus();
  assert.deepEqual(words(), ['field']);
  at('button').focus();
  assert.deepEqual(words(), ['field', 'nofield']);
});

test('a field that is taken away or turned off with the focus in it is left; turned on again it is entered', async () => {
  const { at, words, settle } = framed('<p><input></p><textarea></textarea>');
  at('textarea').focus();
  at('textarea').disabled = true;
  await settle();
  assert.deepEqual(words(), ['field', 'nofield']);
  at('textarea').disabled = false;
  await settle();
  assert.deepEqual(words().slice(2), at('textarea').ownerDocument.activeElement === at('textarea') ? ['field'] : []);
  at('input').focus();
  at('p').remove();
  await settle();
  assert.equal(words().at(-1), 'nofield');
});

test('nothing but the two words goes to the parent, whatever is typed; without a parent nothing at all', async () => {
  const { at, told, window, settle } = framed('<input type="password"><input type="text" id="callsign">');
  for (const [selector, typed] of [['[type=password]', '73519264'], ['#callsign', 'XMARK77']]) {
    at(selector).focus();
    for (const key of typed) {
      at(selector).dispatchEvent(new window.KeyboardEvent('keydown', { key, bubbles: true }));
      at(selector).value += key;
      at(selector).dispatchEvent(new window.Event('input', { bubbles: true }));
    }
    at(selector).dispatchEvent(new window.Event('change', { bubbles: true }));
    at(selector).setAttribute('value', typed);
    await settle();
  }
  window.dispatchEvent(new window.Event('pagehide'));
  assert.deepEqual(told, [['field', '*'], ['nofield', '*']]);

  const alone = new JSDOM('<!doctype html><input>');
  const sent: unknown[] = [];
  alone.window.postMessage = ((...all: unknown[]) => { sent.push(all); }) as never;
  tellFields(alone.window as never);
  alone.window.document.querySelector('input')!.focus();
  assert.deepEqual(sent, []);
});

test('a press tells a title, but not where the words are in sight or the press is a button\'s own', () => {
  const { window, at } = framed(`<span id="dash" title="not recorded"><i>–</i><span>not recorded</span></span><span id="name" title="Exampleton">Exampleton</span>
    <div id="cut" style="overflow:hidden"><span title="Exampleton">Exampleton</span></div><a><b title="Cup · 18:00 to 22:00">Event</b></a><button title="Swap From and To"><i>x</i></button><p>x</p>
    <svg><rect><title>10 January: 2 flights</title></rect></svg>`);
  globalThis.getComputedStyle = window.getComputedStyle.bind(window) as never;
  assert.equal(titleAt(at('#dash i')), 'Not recorded');
  assert.equal(titleAt(at('#name')), null);
  assert.equal(titleAt(at('b')), 'Cup · 18:00 to 22:00');
  assert.equal(titleAt(at('button i')), null);
  assert.equal(titleAt(at('p')), null);
  assert.equal(titleAt(at('rect')), '10 January: 2 flights');
  Object.defineProperty(at('#cut'), 'scrollWidth', { value: 90 });
  assert.equal(titleAt(at('#cut span')), 'Exampleton');
});

test('nothing is shown only while a mouse rests on it', () => {
  const styles = ['../../../design-system/components.css', '../../../design-system/flight.css', '../../../design-system/insights.css', './app.css', './layout.css', './fly.css'];
  let rules = 0;
  for (const name of styles) {
    postcss.parse(readFileSync(new URL(name, import.meta.url), 'utf8')).walkRules(/:hover/, (rule) => {
      rules++;
      rule.walkDecls((d) => { assert.doesNotMatch(d.prop, /^(display|visibility|opacity|content|clip-path|(max-|min-)?(width|height)|overflow.*|position)$/, `${name}: ${rule.selector} { ${d.prop} }`); });
    });
  }
  assert.ok(rules > 50, `${rules} rules`);
});

test('a title on a button says what its press does; every other one is told by a press', () => {
  const folder = new URL('./components/', import.meta.url), on: string[] = [];
  for (const file of readdirSync(folder).filter((f) => f.endsWith('.tsx'))) {
    const source = readFileSync(new URL(file, folder), 'utf8');
    const look = (n: unknown): void => {
      if (!n || typeof n !== 'object') return;
      if (Array.isArray(n)) { n.forEach(look); return; }
      const node = n as { type?: string; name?: { name?: string }; attributes?: { name?: { name?: string } }[] };
      if (node.type === 'JSXOpeningElement' && /^[a-z]/.test(node.name?.name ?? '') && node.attributes!.some((a) => a.name?.name === 'title')) on.push(`${file} ${node.name!.name}`);
      Object.values(n).forEach(look);
    };
    look(parseSync(file, source, { lang: 'tsx' }).program);
  }
  assert.equal(on.length, 10);
  // What was offered (its note says the rest once pressed), the gate that opens, and the swap.
  assert.deepEqual(on.filter((x) => /button|a$/.test(x)), ['AirportField.tsx button', 'GateChip.tsx button', 'StartScreen.tsx button']);
});
