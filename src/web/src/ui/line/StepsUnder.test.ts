import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { STEP_WORDS as words } from '../gallery/flight.ts';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const StepsUnder = await part('line/StepsUnder');
const ALL = ['toCome', 'work', 'done', 'turn', 'failed', 'stopped', 'unknown'] as const;

test('risk 9: each of the seven states has words of its own, and its tick has a look of its own', () => {
  const { place } = draw(h(StepsUnder, { words, work: true, steps: ALL.map((state) => ({ name: 'Step', state })) }));
  const steps = [...place.querySelectorAll<HTMLElement>('.wl-steps-under__step')];
  assert.deepEqual(steps.map((s) => s.dataset.state), [...ALL]);
  assert.deepEqual(steps.map((s) => s.textContent), ['Step, to come', 'Step, at work', 'Step, done', 'Your turn Step', 'Step, failed', 'Step, stopped', 'Step, not known']);
  // What failed and what was stopped say it where everybody sees it.
  for (const s of steps.slice(4)) assert.equal(s.querySelector('.wl-said'), null);
  const css = readFileSync(new URL('../../../../../design-system/line/components/steps-under.css', import.meta.url), 'utf8');
  const looks = ALL.map((state) => [...css.matchAll(new RegExp(`\\[data-state="${state}"\\] \\.wl-steps-under__tick(?:::after)? \\{([^}]*)\\}`, 'g'))].map((m) => m[1].replace(/animation[^;]*;/, '')).join());
  assert.equal(new Set(looks).size, 7);
  // Not told by colour alone: a check, a full point, a diamond, a square.
  assert.match(looks[2], /content: ""/); assert.match(looks[3], /background/); assert.match(looks[4], /rotate\(45deg\)/); assert.match(looks[5], /border-radius: 0/); assert.match(looks[6], /dashed/);
  assert.doesNotMatch(looks[1], /border-radius|background|rotate/);
});

test('a row with words of its own says them once: to everybody where its sign does not tell it, else only aloud', () => {
  const { place, find } = draw(h(StepsUnder, { words, work: false, steps: [{ name: 'A', state: 'done', said: 'running' }, { name: 'B', state: 'toCome', said: 'starts with the sim', seen: true }, { name: 'C', state: 'turn', said: 'your turn' }] }));
  assert.deepEqual([...place.querySelectorAll('.wl-steps-under__name')].map((s) => s.textContent), ['A, running', 'B, starts with the sim', 'C, your turn']);
  assert.deepEqual([...place.querySelectorAll('ol .wl-said')].map((s) => s.textContent), [', running', ', your turn']);
  assert.equal(find('[role="status"]').textContent, 'C, your turn');
});

test('risk 8: a name with markup in it is shown as it was typed', () => {
  const name = '<img src=x onerror=alert(1)>', { place, find } = draw(h(StepsUnder, { words, work: false, before: name, after: name, steps: [{ name, state: 'failed', words: name, press: { id: 'again', label: name, run() {} } }] }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(find('.wl-steps-under__name').textContent, `${name}, failed`);
  assert.equal(find('.wl-steps-under__why').textContent, name);
});

test('what is left out stands above and below, with its count', () => {
  const { place } = draw(h(StepsUnder, { words, work: true, before: '7 running', after: '3 to come', steps: [{ name: 'Example Tracker', state: 'work' }] }));
  assert.deepEqual([...place.querySelectorAll('ol > li')].map((li) => li.textContent), ['7 running', 'Example Tracker, at work', '3 to come']);
});

test('a press anywhere on the list opens all the steps, once; the press of a failed step is only its own', () => {
  let all = 0, again = 0;
  const { find } = draw(h(StepsUnder, { words, work: false, onAll: () => all++, steps: [{ name: 'Example Tracker', state: 'failed', words: 'It closed.', press: { id: 'example', label: 'Start it again', run: () => again++ } }] }));
  click(find('.wl-steps-under__name'));
  assert.deepEqual([all, again], [1, 0]);
  click(find('[data-press="steps.all"]'));
  assert.deepEqual([all, again], [2, 0]);
  click(find('[data-press="example"]'));
  assert.deepEqual([all, again], [2, 1]);
});

test('it says the step it is at, turns its tick only while there is work, and stands on the left where it is told', () => {
  const steps = [{ name: 'Open the page', state: 'done' }, { name: 'Send', state: 'work' }], { find, again } = draw(h(StepsUnder, { words, work: true, steps }));
  assert.equal(find('[role="status"]').textContent, 'Send, at work');
  assert.equal(find('ol').getAttribute('data-work'), 'on');
  again(h(StepsUnder, { words, work: false, left: true, steps: [{ name: 'Tick the box', state: 'turn' }] }));
  assert.equal(find('[role="status"]').textContent, 'Tick the box, your turn');
  assert.equal(find('ol').getAttribute('data-work'), 'off');
  assert.ok(find('ol').matches('.wl-steps-under--left'));
});

test('a long name is cut before its state, never the state', () => {
  const { place } = draw(h(StepsUnder, { words, work: false, steps: [{ name: 'A long name', state: 'failed' }, { name: 'Another', state: 'stopped' }] }));
  assert.deepEqual([...place.querySelectorAll('.wl-steps-under__cut')].map((e) => e.textContent), ['A long name', 'Another']);
  assert.deepEqual([...place.querySelectorAll('.wl-steps-under__state')].map((e) => e.textContent), [', failed', ', stopped']);
  assert.match(readFileSync(new URL('../../../../../design-system/line/components/steps-under.css', import.meta.url), 'utf8'), /__state \{ flex: none; \}/);
});
