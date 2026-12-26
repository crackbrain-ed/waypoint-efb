import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';

const ValueGrid = await part('base/ValueGrid'), Value = await part('base/Value'), LeadValue = await part('base/LeadValue');
const value = (n: number) => h(Value, { wire: `x.${n}`, label: `Value ${n}`, figure: String(n), key: n });
const values = (n: number) => Array.from({ length: n }, (_, i) => value(i + 1));

test('one row with up to three small values, rows of three beside the large one from four on', () => {
  const name = (lead: boolean, n: number) => draw(h(ValueGrid, lead ? { lead: value(0) } : {}, values(n))).find('ul').className;
  assert.deepEqual([0, 3, 4, 7].map((n) => name(true, n)), ['wl-value-grid wl-value-grid--row', 'wl-value-grid wl-value-grid--row', 'wl-value-grid', 'wl-value-grid']);
  assert.equal(name(false, 6), 'wl-value-grid wl-value-grid--plain');
});

test('a value that draws nothing is not counted and has no place, small, large or below', () => {
  const none = (key: string, more = {}) => h(Value, { wire: 'x.none', label: 'None', key, figure: null, ...more });
  const grid = (props: object, ...children: unknown[]) => { const { find, place } = draw(h(ValueGrid, props, ...children as [])); return [find('ul').className, place.querySelectorAll('li').length]; };
  const lead = { lead: h(LeadValue, { wire: 'x.0', figure: '1' }) };
  assert.deepEqual(grid(lead, values(6), none('a')), ['wl-value-grid', 7]);
  assert.deepEqual(grid(lead, values(3), none('a')), ['wl-value-grid wl-value-grid--row', 4]);
  assert.deepEqual(grid(lead, values(3), none('a', { state: 'sign' }), none('b', { state: 'sign', figure: '5' })), ['wl-value-grid wl-value-grid--row', 4]);
  assert.deepEqual(grid(lead, values(3), none('a', { state: 'sign', sign: 'no reading' })), ['wl-value-grid', 5]);
  assert.deepEqual(grid({ lead: h(LeadValue, { wire: 'x.0', figure: null }), under: none('u') }, values(6)), ['wl-value-grid wl-value-grid--plain', 6]);
});

test('when a value before it is no longer drawn, a value stays the same one, with the focus on it', () => {
  const more = { press: 'x', open: false, onPress: () => {} };
  const named = (first: string | null) => h(ValueGrid, {}, [h(Value, { key: 'a', wire: 'x.a', figure: first }), h(Value, { key: 'b', wire: 'x.b', figure: '2', more })]);
  const placed = (first: string | null) => h(ValueGrid, {}, h(Value, { wire: 'x.a', figure: first }), h(Value, { wire: 'x.b', figure: '2', more }));
  for (const grid of [named, placed]) {
    const { find, again } = draw(grid('1'));
    const button = find<HTMLButtonElement>('button');
    button.focus();
    for (const first of [null, '1']) {
      again(grid(first));
      // Compared here: a failure would print the whole page.
      assert.ok(find('button') === button, 'it is another button');
      assert.ok(document.activeElement === button, 'the focus is lost');
    }
  }
});

test('a list: the large value first, the row for the frequency last, and a missing value has no place', () => {
  const { place } = draw(h(ValueGrid, { lead: value(0), under: value(9) }, value(1), null, false, value(2)));
  assert.deepEqual([...place.querySelectorAll('li')].map((li) => li.querySelector<HTMLElement>('[data-v]')!.dataset.v), ['x.0', 'x.1', 'x.2', 'x.9']);
  assert.match(place.querySelector('li')!.className, /__lead$/);
  assert.match([...place.querySelectorAll('li')].at(-1)!.className, /__under$/);
});

test('two long units take two columns on a phone, one or a short one do not', () => {
  const grid = (...units: string[]) => draw(h(ValueGrid, { lead: value(0) }, units.map((unit, i) => h(Value, { wire: `x.${i}`, label: 'Value', figure: '1', unit, key: i })))).find('ul').className;
  assert.match(grid('of 5,900 kg', 'wind 3 kt from the right', 'kt', 'kg'), /wl-value-grid--two/);
  assert.doesNotMatch(grid('of 5,900 kg', 'kt', 'kg', 'NM'), /--two/);
  assert.doesNotMatch(grid('kt, M .70', 'kt', 'kg', 'NM'), /--two/);
});

test('steps that need more than the place has give way, so no value is cut, and come back in a wider window', () => {
  let needs = 900;
  const own = window.HTMLElement.prototype.getBoundingClientRect;
  // The grid is 800 px wide; its values reach as far as they need, unless they stand close.
  window.HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) { return { right: this.matches('ul') ? 800 : this.closest('ul')!.dataset.close ? 780 : needs } as DOMRect; };
  try {
    const { find } = draw(h(ValueGrid, {}, values(2)));
    assert.equal(find('.wl-value-grid').dataset.close, 'true');
    needs = 700;
    act(() => { window.dispatchEvent(new window.Event('resize')); });
    assert.equal(find('.wl-value-grid').dataset.close, undefined);
  } finally { window.HTMLElement.prototype.getBoundingClientRect = own; }
});

test('a large word is told apart, so that the first row stands on its line also in two columns', () => {
  const name = (word: boolean) => draw(h(ValueGrid, { lead: h(LeadValue, { wire: 'x.0', figure: 'Planning', word }) }, ...values(3))).find('ul').className;
  assert.deepEqual([name(true), name(false)], ['wl-value-grid wl-value-grid--row wl-value-grid--word', 'wl-value-grid wl-value-grid--row']);
});

test('where a unit is still cut the air between them goes, then a column, and two columns stay while only the digits change', () => {
  // The unit reaches past its own place until the grid stands so close.
  let enough = 'less';
  const own = window.HTMLElement.prototype.getBoundingClientRect;
  window.HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) {
    const close = this.closest('ul')!.dataset.close, fits = close === enough || close === 'two';
    return { right: this.matches('ul') ? 800 : !close ? 900 : this.matches('li') || fits ? 780 : 790 } as DOMRect;
  };
  const at = (figure: string, label = 'Climbing') => h(ValueGrid, { lead: value(0) }, ...values(3), h(Value, { wire: 'x.vs', label, figure, unit: 'ft/min', key: 'vs' }));
  try {
    const { find, again } = draw(at('2,000')), close = () => find('.wl-value-grid').dataset.close;
    assert.equal(close(), 'less');
    enough = 'two';
    again(at('2,100'));
    assert.equal(close(), 'two');
    enough = 'less';
    again(at('2,200'));
    assert.equal(close(), 'two', 'a digit more moves nothing');
    again(at('2,200', 'Rate'));
    assert.equal(close(), 'less');
  } finally { window.HTMLElement.prototype.getBoundingClientRect = own; }
});
