import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const StepList = await part('data/StepList');
const step = (id: string, on: boolean, more = {}) => ({ id, icon: 'file', name: id, by: 'you', on, open: false, children: h('p', null, `rows of ${id}`), ...more });
const words = { press: { open: 'step.open', on: 'step.on' }, controlName: (name: string) => `Do it: ${name}`, onOpen: () => {}, onSwitch: () => {} };

test('a step says whether wayPoint does it, opens its rows by its name, and is switched beside it', () => {
  const told: unknown[] = [], at = (open: boolean) => h(StepList, { ...words, steps: [step('Plan', true, { open }), step('File', false)], onOpen: (...a: unknown[]) => told.push(['open', ...a]), onSwitch: (...a: unknown[]) => told.push(['switch', ...a]) });
  const { place, find, again } = draw(at(false));
  assert.deepEqual([...place.querySelectorAll('li')].map((s) => s.dataset.on), ['true', 'false']);
  const name = find('[data-press="step.open"]');
  assert.deepEqual([name.getAttribute('aria-expanded'), name.textContent, place.textContent!.includes('rows of')], ['false', 'Plan you', false]);
  click(name);
  click(place.querySelectorAll('[role="switch"]')[1]);
  assert.deepEqual(told, [['open', 'Plan', true], ['switch', 'File', true]]);
  again(at(true));
  assert.equal(name.getAttribute('aria-expanded'), 'true');
  assert.equal(place.ownerDocument.getElementById(name.getAttribute('aria-controls')!)!.textContent, 'rows of Plan');
});

test('what stands under a shut step gives its place to the rows', () => {
  const at = (open: boolean) => h(StepList, { ...words, steps: [step('Launch', true, { open, shut: 'add one' }), step('File', false)] }), { place, again } = draw(at(false));
  const told = () => [...place.querySelectorAll('li')].map((s) => [s.textContent!.includes('add one'), s.textContent!.includes('rows of')]);
  assert.deepEqual(told(), [[true, false], [false, false]]);
  again(at(true));
  assert.deepEqual(told(), [[false, true], [false, false]]);
});

test('a link stands in place of the switch, and a device has a word and no switch', () => {
  let went = 0;
  const { place, find, again } = draw(h(StepList, { ...words, steps: [step('Connect', false, { link: { text: 'Plugins', press: 'go', onPress: () => went++ } })] }));
  click(find('[data-press="go"]'));
  assert.deepEqual([went, place.querySelector('[role="switch"]')], [1, null]);
  again(h(StepList, { ...words, readOnly: { on: 'On', off: 'Off' }, steps: [step('Plan', true), step('File', false, { link: { text: 'Plugins', press: 'go', onPress: () => {} } })] }));
  assert.deepEqual([place.querySelector('[role="switch"]'), place.querySelector('[data-press="go"]')], [null, null]);
  assert.deepEqual([...place.querySelectorAll('li')].map((s) => s.lastElementChild!.textContent), ['On', 'Off']);
});

test('a step can have a word in place of the switch, a mark, sentences that are seen while it is shut, and a control that waits', () => {
  const told: unknown[] = [];
  const { place } = draw(h(StepList, { ...words, onSwitch: (...a: unknown[]) => told.push(a), steps: [step('Plan', true, { word: 'By itself' }), step('File', false, { state: { text: 'Not set up', tone: 'caution' }, notes: ['Read this.'], wire: 'a.value', still: true })] }));
  const [plan, file] = place.querySelectorAll<HTMLElement>('li');
  assert.deepEqual([plan.querySelector('[role="switch"]'), plan.lastElementChild!.textContent], [null, 'By itself']);
  assert.deepEqual([file.querySelector('[data-tone="caution"]')!.textContent, file.querySelectorAll('.wl-step-list__state svg').length, file.querySelector('[role="status"]')!.textContent, file.querySelector('[data-v="a.value"]')!.textContent], ['Not set up', 1, 'Read this.', 'you']);
  click(file.querySelector('[role="switch"]')!);
  assert.deepEqual(told, []);
});

test('the control of a step is another part than the switch of a setting, and while it is saved a press does nothing', async () => {
  const Switch = await part('form/Switch'), told: unknown[] = [];
  const own = draw(h(StepList, { ...words, onSwitch: (...a: unknown[]) => told.push(a), steps: [step('Plan', true, { busy: true })] })), other = draw(h(Switch, { on: true, label: 'Plan', press: 'x', onPress: () => {} }));
  const classes = (of: Element) => [of, ...of.querySelectorAll('*')].flatMap((e) => [...e.classList]).filter((c) => !c.startsWith('wl-working-ring') && !c.startsWith('wl-icon'));
  const control = own.find('.wl-step-list__does'), shared = classes(control).filter((c) => classes(other.place).includes(c));
  assert.deepEqual([shared, own.place.querySelector('[class*="wl-switch"]')], [[], null]);
  const button = own.find('[role="switch"]');
  assert.deepEqual([button.getAttribute('aria-label'), button.getAttribute('aria-checked')], ['Do it: Plan', 'true']);
  click(button);
  assert.deepEqual(told, []);
});
