import assert from 'node:assert/strict';
import { afterEach, test, type TestContext } from 'node:test';
import { act, click, createElement as h, draw, part } from '../../testing/ui.ts';
import { all, at, focused, key, none, phone, type } from '../../testing/over.ts';

const SelectBox = await part('form/SelectBox'), Row = await part('form/Row');
afterEach(() => phone(false));

const words = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => (n === 1 ? '1 flight' : `${n} flights`) };
const options = [
  { id: 'a', text: 'XX-AAA', second: 'Example Twinjet, XTWN', note: 'in your sim' }, { id: 'b', text: 'XX-AAB', second: 'Example Twinjet, XTWN', disabled: 'booked by someone' },
  { id: 'c', text: 'YY-AAC', second: 'Example Trijet, XTRI', note: 'not in your sim' },
];
function box(more = {}) {
  const picked: string[] = [], props = (now = {}) => ({ label: 'Aircraft', placeholder: 'Choose', options, words, press: 'pick', onPick: (id: string) => { picked.push(id); }, value: { id: 'c', text: 'YY-AAC', second: 'XTRI' }, ...more, ...now });
  const { place, find, again } = draw(h('div', null, h(SelectBox, props()), h('button', { id: 'next' }, 'Next')));
  const button = find('.wl-select-box');
  return { picked, button, place, open: () => { button.focus(); click(button); }, with: (now: object) => again(h('div', null, h(SelectBox, props(now)), h('button', { id: 'next' }, 'Next'))), end: () => again(null) };
}
const search = { hint: 'Registration or type' };
const rows = () => all('[role="option"]').map((r) => r.querySelector('.wl-select-box__text')!.textContent);
const on = () => focused().querySelector('.wl-select-box__text')?.textContent ?? focused().className;
const listed = () => !none('[role="listbox"]');

test('the box says what is chosen and that a list opens; without a choice the word for it, marked as missing', () => {
  const { button, with: again, end } = box({ explain: 'The aircraft that is booked.' });
  assert.equal(button.textContent, 'Aircraft YY-AAC XTRI');
  assert.deepEqual([button.getAttribute('aria-haspopup'), button.getAttribute('aria-expanded')], ['listbox', 'false']);
  click(button);
  assert.equal(button.getAttribute('aria-expanded'), 'true');
  const list = at('[role="listbox"]');
  assert.equal(list.getAttribute('aria-label'), 'Aircraft');
  assert.equal(at(`[id="${list.getAttribute('aria-describedby')}"]`).textContent, 'The aircraft that is booked.');
  again({ value: undefined, need: true });
  assert.equal(button.textContent, 'Aircraft Choose');
  assert.equal(button.dataset.need, 'true');
  end();
});

test('its rows: the chosen one, why one can\'t be taken, and the sign of a service', () => {
  const { open, picked, end } = box({ options: [...options, { id: 'v', text: 'Example Air', icon: 'ticket' }, { id: 'w', text: 'Example Net', app: 'example' }] });
  open();
  assert.deepEqual(all('[role="option"]').map((r) => [r.getAttribute('aria-selected'), r.getAttribute('aria-disabled'), r.querySelector('.wl-select-box__note')?.textContent]), [
    ['false', null, 'in your sim'], ['false', 'true', 'booked by someone'], ['true', null, 'not in your sim'], ['false', null, undefined], ['false', null, undefined]]);
  assert.equal(all('.wl-select-box__option--sign').length, 2);
  assert.ok(all('[role="option"]')[3].firstElementChild!.matches('svg'), 'the sign is before the name');
  click(all('[role="option"]')[1]);
  assert.ok(listed(), 'it stays open');
  assert.deepEqual(picked, []);
  end();
});

test('risk 5: Enter, Space and the arrow down open it, and the focus is on the chosen row', () => {
  const { button, end } = box();
  for (const name of ['Enter', ' ', 'ArrowDown']) {
    button.focus();
    key(name);
    assert.ok(listed(), name);
    assert.equal(on(), 'YY-AAC');
    // Still held down, the key that opened it picks nothing.
    if (name !== 'ArrowDown') assert.equal(key(name, { repeat: true }), false);
    assert.ok(listed());
    key('Escape');
  }
  end();
});

test('risk 5: up and down pass what can not be taken and stop at the ends, Home and End jump, a letter goes to the row that starts with it', () => {
  const { open, end } = box();
  open();
  for (const [name, to] of [['ArrowDown', 'YY-AAC'], ['ArrowUp', 'XX-AAA'], ['ArrowUp', 'XX-AAA'], ['ArrowDown', 'YY-AAC'], ['End', 'YY-AAC'], ['Home', 'XX-AAA'], ['y', 'YY-AAC']]) {
    key(name);
    assert.equal(on(), to, name);
  }
  end();
});

test('risk 5: with a field the focus is there; down goes into the rows, up from the first back, a letter back too', () => {
  const { open, end } = box({ search });
  open();
  const field = at('input');
  assert.equal(focused(), field);
  key('ArrowDown');
  assert.equal(on(), 'XX-AAA');
  key('ArrowUp');
  assert.equal(focused(), field);
  key('ArrowDown');
  assert.equal(key('x'), true, 'the letter is typed there');
  assert.equal(focused(), field);
  end();
});

test('risk 5: Enter or Space picks; Escape, a press beside it and the chosen row pick nothing; the focus is back each time', () => {
  const { button, open, picked, end } = box();
  const ways: [string, () => void, string[]][] = [
    ['Enter', () => { key('Home'); key('Enter'); }, ['a']], ['Space', () => { key('Home'); key(' '); }, ['a']], ['a press', () => click(all('[role="option"]')[0]), ['a']],
    ['Escape', () => { key('Home'); key('Escape'); }, []], ['beside', () => click(at('.wl-scrim')), []], ['the chosen row', () => key('Enter'), []],
  ];
  for (const [name, way, gives] of ways) {
    open();
    way();
    assert.ok(!listed(), name);
    assert.deepEqual(picked.splice(0), gives, name);
    assert.equal(focused(), button, name);
  }
  end();
});

test('risk 5: Tab closes it and goes on from the box; nothing is trapped', () => {
  const { button, place, open, picked, end } = box();
  open();
  assert.equal(key('Tab'), true, 'the browser goes on by itself');
  assert.ok(!listed());
  assert.equal(focused(), button, 'from here');
  assert.equal(place.closest('[inert]'), null);
  assert.deepEqual(picked, []);
  end();
});

test('it finds as is typed, in every word of a row; Enter takes what is written in full, else the first that can be taken', () => {
  const { open, picked, end } = box({ search });
  open();
  type('xtwn twin');
  assert.deepEqual(rows(), ['XX-AAA', 'XX-AAB']);
  assert.equal(at('input').getAttribute('aria-activedescendant'), all('[role="option"]')[0].id);
  key('Enter');
  assert.deepEqual(picked.splice(0), ['a']);
  open();
  key('Enter');
  assert.deepEqual([listed(), picked.length], [true, 0], 'nothing is typed yet');
  type('booked');
  key('Enter');
  assert.deepEqual([listed(), picked.length], [true, 0], 'the only one can\'t be taken');
  type('zzz');
  assert.deepEqual(rows(), []);
  assert.match(at('.wl-select-box__panel').textContent!, /Nothing matches\./);
  end();
  const exact = box({ search, value: undefined, options: [{ id: '1', text: 'XEXAB' }, { id: '2', text: 'XEXA' }] });
  exact.open();
  type('xexa');
  key('Enter');
  assert.deepEqual(exact.picked, ['2']);
  exact.end();
});

test('the count is read out when the typing stops', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const { open, end } = box({ search }), said = () => at('.wl-said[role="status"]').textContent;
  open();
  type('x');
  type('xx');
  assert.equal(said(), '');
  act(() => t.mock.timers.tick(700));
  assert.equal(said(), '2 flights');
  type('zz');
  act(() => t.mock.timers.tick(700));
  assert.equal(said(), 'Nothing matches.');
  end();
});

/** A page that finds the rows; each question is answered by hand. */
function asking(t: TestContext) {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const asked: { text: string; answer: (rows: object[]) => Promise<void>; fail: () => Promise<void> }[] = [];
  const onSearch = (text: string) => new Promise((yes, no) => {
    const settle = (does: () => void) => act(async () => { does(); await Promise.resolve(); });
    asked.push({ text, answer: (r) => settle(() => yes(r)), fail: () => settle(() => no(new Error('x'))) });
  });
  return { asked, wait: () => act(() => t.mock.timers.tick(150)), props: { search: { ...search, onSearch, failed: 'The list was not read.' } } };
}

test('risk 3: answers out of order: the newest wins, and Enter never takes a row of an older text', async (t) => {
  const { asked, wait, props } = asking(t), { open, picked, end } = box({ ...props, value: undefined });
  open();
  type('X');
  type('XE');
  wait();
  type('XEX');
  key('Enter');
  assert.ok(listed(), 'not answered yet');
  wait();
  assert.deepEqual(asked.map((a) => a.text), ['XE', 'XEX'], 'one question when the typing stops');
  await asked[1].answer([{ id: 'new', text: 'XEXA' }]);
  await asked[0].answer([{ id: 'old', text: 'XEAB' }]);
  assert.deepEqual(rows(), ['XEXA']);
  type('XEXB');
  key('Enter');
  assert.deepEqual([listed(), picked.length], [true, 0]);
  wait();
  await asked[2].fail();
  assert.match(at('.wl-select-box__panel').textContent!, /was not read/);
  type('XEXC');
  wait();
  key('Escape');
  await asked[3].answer([{ id: 'late', text: 'XEXC' }]);
  assert.ok(!listed(), 'an answer after closing is nothing');
  end();
});

test('risk 3: rows of another text are gone at once, so no press takes one; those of a shorter text stay while it is read', async (t) => {
  const { asked, wait, props } = asking(t), { open, end } = box({ ...props, value: undefined });
  open();
  type('XE');
  wait();
  await asked[0].answer([{ id: 'one', text: 'XEXA' }]);
  type('XEX');
  assert.deepEqual(rows(), ['XEXA']);
  type('');
  type('AB');
  assert.deepEqual(rows(), []);
  wait();
  await asked[1].answer([{ id: 'two', text: 'ABXA' }]);
  assert.deepEqual(rows(), ['ABXA']);
  end();
});

test('risk 4: typed text that fails its check picks nothing, sends nothing and says why; one that passes is taken as typed', () => {
  const taken: string[] = [], free = { check: (text: string) => (/^[A-Z]{4}$/.test(text) ? null : 'Four letters, like XEXC.'), onTake: (text: string) => { taken.push(text); } };
  const { button, open, picked, end } = box({ search, free });
  open();
  type('X');
  key('Enter');
  assert.deepEqual([listed(), taken, picked], [true, [], []]);
  const field = at('input');
  assert.equal(at(`[id="${field.getAttribute('aria-describedby')}"]`).textContent, 'Four letters, like XEXC.');
  assert.equal(field.getAttribute('aria-invalid'), 'true');
  type('XEXC');
  assert.equal(field.getAttribute('aria-invalid'), null, 'the reason goes with the next letter');
  key('Enter');
  assert.deepEqual([listed(), taken, picked], [false, ['XEXC'], []]);
  assert.equal(focused(), button);
  end();
});

test('risk 2: markup in a row, in the box and in the words shows as it is typed', () => {
  const bad = '<img src="x" onerror="alert(1)">', { open, end } = box({ search, explain: bad, value: { id: 'x', text: bad }, options: [{ id: 'x', text: bad, second: bad, note: bad, group: bad }] });
  open();
  assert.equal(window.document.querySelector('img'), null);
  assert.deepEqual(rows(), [bad]);
  end();
});

test('risk 6: of 500 rows 200 are drawn, with the words how to find the others, and the search finds in all', () => {
  const many = Array.from({ length: 500 }, (_, i) => ({ id: String(i), text: `XAMPLE${i}` })), { open, end } = box({ search, options: many, value: { id: '450', text: 'XAMPLE450' } });
  open();
  assert.equal(rows().length, 201);
  assert.equal(rows()[0], 'XAMPLE450', 'the chosen one is seen');
  assert.match(at('.wl-select-box__panel').textContent!, /Type to find more\./);
  type('XAMPLE499');
  assert.deepEqual(rows(), ['XAMPLE499']);
  assert.doesNotMatch(at('.wl-select-box__panel').textContent!, /Type to find more/);
  end();
});

test('a list that is read, that could not be read and that is empty says so, in place of rows', () => {
  let again = 0;
  const failed = { text: 'The list was not read.', again: 'Check again', press: 'again', onAgain: () => { again++; } }, one = box({ loading: true });
  one.open();
  assert.deepEqual([rows().length, at('.wl-select-box__state').textContent], [0, 'Reading the list.']);
  assert.ok(listed());
  one.with({ loading: false, failed });
  assert.equal(at('.wl-select-box__state [role="status"]').textContent, failed.text);
  click(at('[data-press="again"]'));
  assert.equal(again, 1);
  one.with({ loading: false, options: [], value: undefined, empty: 'No aircraft here.' });
  assert.equal(at('.wl-select-box__state').textContent, 'No aircraft here.');
  one.with({ loading: false });
  assert.equal(rows().length, 3);
  key('Home');
  assert.equal(on(), 'XX-AAA', 'the keys go on when the rows come');
  one.end();
});

test('a row does not say again what the name of its group says, and the tab key does not stop at one that can not be taken', () => {
  const { open, end } = box({ value: undefined, options: [{ id: '1', text: 'A', group: 'Gone', disabled: 'gone' }, { id: '2', text: 'B', group: 'Here', disabled: 'gone' }, { id: '3', text: 'C', group: 'Here' }] });
  open();
  assert.deepEqual(all('[role="option"]').map((r) => [r.querySelector('.wl-select-box__note')?.textContent, r.getAttribute('aria-disabled'), (r as HTMLElement).tabIndex]), [[undefined, 'true', -1], ['gone', 'true', -1], [undefined, null, 0]]);
  end();
});

test('rows of a group stand under its name', () => {
  const { open, end } = box({ options: [{ id: '1', text: 'A', group: 'Yours' }, { id: '2', text: 'B', group: 'Yours' }, { id: '3', text: 'C', group: 'Others' }] });
  open();
  assert.deepEqual(all('.wl-select-box__group').map((g) => g.textContent), ['Yours', 'Others']);
  end();
});

test('at 390 a sheet holds the focus, on the chosen row and not in the field, so no keys come up unasked', () => {
  phone(true);
  const { button, open, end } = box({ search });
  open();
  assert.ok(at('.wl-bottom-sheet[role="dialog"] [role="listbox"]'));
  assert.equal(on(), 'YY-AAC');
  assert.equal(key('Tab'), false);
  assert.ok(at('.wl-bottom-sheet').contains(focused()));
  assert.ok(listed(), 'Tab goes round in it');
  key('Escape');
  assert.equal(focused(), button);
  end();
});

test('a disabled box opens nothing, and one that turns disabled closes', () => {
  const { button, open, with: again, end } = box();
  open();
  again({ disabled: true });
  assert.ok(!listed());
  assert.equal((button as HTMLButtonElement).disabled, true);
  again({});
  assert.ok(!listed(), 'and stays closed');
  end();
});

test('in a Row it is called by the row and its value, and the row\'s label is not drawn twice', () => {
  const { find, again } = draw(h(Row, { label: 'Wind unit' }, h(SelectBox, { label: 'Wind unit', placeholder: 'Choose', options, words, press: 'p', onPick: () => {}, value: { id: 'a', text: 'Knots' } })));
  const box = find('.wl-select-box'), name = box.getAttribute('aria-labelledby')!.split(' ').map((id) => at(`[id="${id}"]`).textContent).join(' ');
  assert.equal(name, 'Wind unit Knots');
  assert.equal(box.textContent, 'Knots');
  again(null);
});

test('a colour stands before its name, in the box and in the list; one that is no colour of its own has the ground', () => {
  const colours = [{ id: 'n', text: 'None', swatch: 'none' }, { id: 'b', text: 'Blue', swatch: 'rgb(18, 49, 92)' }], { button, end } = box({ options: colours, swatch: colours[1].swatch, value: colours[1] });
  assert.equal(button.querySelector<HTMLElement>('.wl-select-box__swatch')!.style.background, 'rgb(18, 49, 92)');
  click(button);
  assert.deepEqual(all('[role="option"] .wl-select-box__swatch').map((s) => s.style.background), ['', 'rgb(18, 49, 92)']);
  assert.equal(at('[aria-selected="true"]').textContent!.trim(), 'Blue');
  end();
});

test('what was read stands under the rows with its press; a row is found by a name that is not drawn; a closed box says that its list is read', () => {
  let again = 0;
  const { button, place, open, with: redraw, end } = box({
    wire: { value: 'v', notes: 'n' }, search: { hint: 'Airport', press: 'find' }, options: [{ id: 'a', text: 'XEXB', note: 'near', find: 'Łódź lodz' }, { id: 'b', text: 'XEXC' }],
    again: { said: 'Read 09:50Z.', text: 'Check again', name: 'Read the list again', press: 'read', onAgain: () => { again++; } },
  });
  open();
  assert.equal(place.querySelector<HTMLElement>('.wl-select-box__value')!.dataset.v, 'v');
  assert.deepEqual([at('.wl-select-box__read').textContent, at('.wl-select-box__note').dataset.v, at('.wl-select-box__typed').dataset.press], ['Read 09:50Z.Check again', 'n', 'find']);
  for (const typed of ['Łódź', 'lodz']) { type(typed); assert.deepEqual(rows(), ['XEXB']); }
  assert.equal(at('[role="listbox"]').textContent!.includes('Łódź'), false);
  click(at('.wl-select-box__read button'));
  assert.equal(again, 1);
  redraw({ value: undefined, loading: true });
  assert.equal(button.querySelector('.wl-select-box__value')!.textContent, words.reading);
  assert.ok(button.querySelector('.wl-working-ring'));
  end();
});

test('where one line has room for all options they stand in it, each a press; else the box with its list', async () => {
  const LineOrBox = await part('form/SelectBox', 'LineOrBox'), seven = ['Start of descent', 'Speed at 1,000 ft', 'Touchdown', 'Past the threshold', 'Off the centreline', 'Air time without wind', 'Dispatch to off blocks'].map((text, i) => ({ id: `${i}`, text }));
  const own = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'clientWidth'), picked: string[] = [];
  const at = (width: number) => { Object.defineProperty(HTMLElement.prototype, 'clientWidth', { get: () => width, configurable: true }); return draw(h(LineOrBox, { label: 'Show', placeholder: '', options: seven, words, press: 'pick', value: seven[2], onPick: (id: string) => { picked.push(id); } })).place; };
  try {
    const radios = [...at(1112).querySelectorAll('[role="radio"]')];
    assert.deepEqual(radios.map((r) => [r.textContent, r.getAttribute('aria-checked')]), seven.map(({ text }) => [text, `${text === 'Touchdown'}`]));
    click(radios[4]);
    assert.deepEqual(picked, ['4']);
    const narrow = at(880);
    assert.deepEqual([narrow.querySelectorAll('[role="radio"]').length, narrow.querySelector('.wl-select-box')!.textContent], [0, 'Show Touchdown']);
  } finally { if (own) Object.defineProperty(HTMLElement.prototype, 'clientWidth', own); else delete (HTMLElement.prototype as { clientWidth?: number }).clientWidth; }
});
