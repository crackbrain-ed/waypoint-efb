import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Sentence = await part('base/Sentence');
/** What is spoken, politely and at once. */
const spoken = (place: HTMLElement) => [...place.querySelectorAll('.wl-sentence > .wl-said')].map((n) => n.textContent);
/** What stands on the page. */
const seen = (place: HTMLElement) => { const copy = place.cloneNode(true) as HTMLElement; for (const n of copy.querySelectorAll('.wl-said')) n.remove(); return copy.textContent!.trim(); };

test('the five tones; only a failure interrupts, and only the two hidden parts speak', () => {
  for (const tone of ['plain', 'working', 'turn', 'caution', 'failed']) {
    const { find, place } = draw(h(Sentence, { tone, time: '40 s' }, 'Ready.'));
    assert.equal(find('.wl-sentence').dataset.tone, tone);
    assert.deepEqual(spoken(place), tone === 'failed' ? ['', 'Ready.'] : ['Ready.', '']);
    assert.deepEqual([...place.querySelectorAll('[aria-live], [role]')].map((n) => [n.className, n.getAttribute('role'), n.getAttribute('aria-live')]), [['wl-said', 'status', 'polite'], ['wl-said', 'alert', 'assertive']]);
  }
});

test('after a minute less, a failure is written into a part that already interrupts; no way of speaking ever changes', () => {
  const at = (tone: string, words: string) => h(Sentence, { tone }, words);
  const { place, find, again } = draw(at('caution', 'Severe turbulence near XAAAC in about 5 min.'));
  const records: string[] = [];
  const note = (all: MutationRecord[]) => {
    for (const r of all) {
      const node = r.target as Node, part = (node.nodeType === 1 ? node as Element : node.parentElement!).closest('[aria-live]');
      if (r.type === 'attributes' && r.attributeName !== 'data-tone') records.push(`${r.attributeName} changed`);
      if (part && r.type !== 'attributes') records.push(`${part.getAttribute('aria-live')}: ${part.textContent}`);
    }
  };
  const watch = new window.MutationObserver(note);
  watch.observe(find('.wl-sentence'), { childList: true, characterData: true, attributes: true, subtree: true });
  const after = () => { note(watch.takeRecords()); return [...new Set(records.splice(0))]; };
  again(at('caution', 'Severe turbulence near XAAAC in about 5 min.'));
  assert.deepEqual(after(), []);
  again(at('caution', 'Severe turbulence near XAAAC in about 4 min.'));
  assert.equal(seen(place), 'Severe turbulence near XAAAC in about 4 min.');
  assert.deepEqual(after(), []);
  again(at('failed', "The first app didn't start."));
  assert.deepEqual(after().sort(), ["assertive: The first app didn't start.", 'polite: ']);
  again(at('plain', 'Ready.'));
  assert.deepEqual(after().sort(), ['assertive: ', 'polite: Ready.']);
  watch.disconnect();
});

test('what is new is spoken: other words, a figure that is no waiting time, and the minutes as they are then', () => {
  const { place, again } = draw(h(Sentence, { tone: 'turn' }, 'Set squawk 4521.'));
  again(h(Sentence, { tone: 'turn' }, 'Set squawk 2201.'));
  assert.deepEqual(spoken(place), ['Set squawk 2201.', '']);
  again(h(Sentence, {}, 'Top of climb in 6 min.'));
  again(h(Sentence, {}, 'Top of climb in 5 min.'));
  assert.deepEqual(spoken(place), ['Top of climb in 6 min.', '']);
  again(h(Sentence, { tone: 'caution' }, 'Top of climb in 5 min.'));
  assert.deepEqual(spoken(place), ['Top of climb in 5 min.', '']);
});

test('at work: the ring, the words, then the time, which is never spoken', () => {
  const { place, find, again } = draw(h(Sentence, { tone: 'working', icon: 'power', time: '40 s' }, 'The first app is starting.'));
  assert.equal(seen(place), 'The first app is starting. 40 s');
  assert.equal(find('.wl-working-ring').dataset.work, 'on');
  assert.equal(find('.wl-sentence__time'), find('.wl-sentence').lastElementChild);
  again(h(Sentence, { tone: 'working', icon: 'power', time: '45 s', work: false }, 'The first app is starting.'));
  assert.equal(find('.wl-working-ring').dataset.work, 'off');
  assert.deepEqual(spoken(place), ['The first app is starting.', '']);
});

test('the tag, the sign, the words, then what to do; a failed app shows its own sign', () => {
  const turn = draw(h(Sentence, { tone: 'turn', tag: 'Your turn', icon: 'hand', second: 'It is one tick.' }, 'Tick the box on its page.'));
  assert.equal(seen(turn.place), 'Your turn Tick the box on its page. It is one tick.');
  assert.deepEqual(spoken(turn.place), ['Your turn Tick the box on its page. It is one tick.', '']);
  assert.deepEqual([...turn.find('.wl-sentence').children].map((c) => c.getAttribute('class')), ['wl-said', 'wl-said', 'wl-tag', 'wl-sentence__sign', 'wl-sentence__words']);
  assert.equal(turn.find('.wl-tag').dataset.tone, 'turn');
  assert.equal(draw(h(Sentence, { tone: 'failed', app: 'example' }, 'It did not start.')).find('.wl-app-icon').dataset.state, 'failed');
});

test('risk 3: markup in a sentence is only text', () => {
  const words = '<img src="x" onerror="alert(1)">';
  const { place } = draw(h(Sentence, { tag: words, second: words }, words));
  assert.equal(seen(place), `${words} ${words} ${words}`);
  assert.equal(spoken(place)[0], `${words} ${words} ${words}`);
  assert.equal(place.querySelector('img'), null);
});

test('risk 2: a caution and a failure are larger and stand out no less than on today\'s banner, on a PC and on a phone', () => {
  const read = (file: string) => readFileSync(new URL(`../../../../../design-system/${file}`, import.meta.url), 'utf8');
  const line = read('line/tokens.css'), old = read('tokens.css');
  const light = line.slice(line.indexOf('[data-wl-theme="light"] {'));
  const colour = (css: string, name: string): string => {
    const value = new RegExp(`${name}: ([^;]+);`).exec(css)?.[1] ?? new RegExp(`${name}: ([^;]+);`).exec(line)![1];
    return value.startsWith('var(') ? colour(css, value.slice(4, -1)) : value;
  };
  const luminance = (hex: string) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4)).reduce((sum, c, i) => sum + c * [0.2126, 0.7152, 0.0722][i], 0);
  const contrast = (a: string, b: string) => { const [x, y] = [luminance(a), luminance(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };
  // The banner's amber: 300 on 950 in dark, 700 on 50 in light.
  assert.match(old, /--color-status-mismatch-fg: var\(--p-amber-300\);\s+--color-status-mismatch-bg: var\(--p-amber-950\);/);
  assert.match(old, /--color-status-mismatch-fg: var\(--p-amber-700\);\s+--color-status-mismatch-bg: var\(--p-amber-50\);/);
  for (const [theme, css, fg, bg] of [['dark', line, 300, 950], ['light', light, 700, 50]] as const) {
    const banner = contrast(colour(old, `--p-amber-${fg}`), colour(old, `--p-amber-${bg}`));
    for (const tone of ['caution', 'danger']) {
      const now = contrast(colour(css, `--wl-color-${tone}`), colour(css, '--wl-color-ground'));
      assert.ok(now >= banner || now >= 7, `${theme}, ${tone}: ${now.toFixed(1)}, the banner ${banner.toFixed(1)}`);
    }
  }
  const sizes = [...line.matchAll(/--wl-type-lead: 400 (\d+)px/g)].map((m) => Number(m[1])), banner = [...old.matchAll(/--type-label-size: var\(--p-text-(\d+)\)/g)].map((m) => Number(m[1]));
  assert.deepEqual([sizes.length, banner.length > 0], [2, true]);
  assert.ok(Math.min(...sizes) > Math.max(...banner), `${sizes} and ${banner}`);
  const css = read('line/components/sentence.css');
  assert.match(css, /\.wl-sentence \{[^}]*font: var\(--wl-type-lead\)/);
  assert.match(css, /\[data-tone="caution"\] \{ color: var\(--wl-color-caution\); \}/);
  assert.match(css, /\[data-tone="failed"\] \{ color: var\(--wl-color-danger\); \}/);
});
