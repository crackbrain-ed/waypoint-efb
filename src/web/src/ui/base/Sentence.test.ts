import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Sentence = await part('base/Sentence');
const live = (at: HTMLElement) => at.getAttribute('aria-live');

test('the five tones; it is the status, and only a failure interrupts', () => {
  for (const tone of ['plain', 'working', 'turn', 'caution', 'failed']) {
    const at = draw(h(Sentence, { tone }, 'Ready.')).find('.wl-sentence');
    assert.deepEqual([at.dataset.tone, at.getAttribute('role'), live(at)], [tone, 'status', tone === 'failed' ? 'assertive' : 'polite']);
  }
});

test('a caution is announced once: the same words are not written again, and a minute less is not said', () => {
  const at = (minutes: number) => h(Sentence, { tone: 'caution', icon: 'turbulence' }, `Severe turbulence near XAAAC in about ${minutes} min.`);
  const { find, again } = draw(at(5));
  const sentence = find('.wl-sentence'), words = find('.wl-sentence__words').firstChild!;
  let written = 0;
  const seen = new window.MutationObserver((m) => { written += m.length; });
  seen.observe(sentence, { childList: true, characterData: true, attributes: true, subtree: true });
  again(at(5));
  written += seen.takeRecords().length;
  assert.equal(written, 0);
  assert.equal(live(sentence), 'polite');
  again(at(4));
  assert.equal(find('.wl-sentence__words').textContent, 'Severe turbulence near XAAAC in about 4 min.');
  assert.equal(live(sentence), 'off');
  assert.equal(find('.wl-sentence__words').firstChild, words);
  seen.disconnect();
});

test('what is new is announced: other words, another tone, and a figure that is no waiting time', () => {
  const { find, again } = draw(h(Sentence, { tone: 'turn' }, 'Set squawk 4521.'));
  const sentence = find('.wl-sentence');
  again(h(Sentence, { tone: 'turn' }, 'Set squawk 2201.'));
  assert.equal(live(sentence), 'polite');
  again(h(Sentence, { tone: 'plain' }, 'Top of climb in 6 min.'));
  assert.equal(live(sentence), 'polite');
  again(h(Sentence, { tone: 'plain' }, 'Top of climb in 5 min.'));
  assert.equal(live(sentence), 'off');
  again(h(Sentence, { tone: 'caution' }, 'Top of climb in 5 min.'));
  assert.equal(live(sentence), 'polite');
  again(h(Sentence, { tone: 'failed' }, "The first app didn't start."));
  assert.equal(live(sentence), 'assertive');
});

test('at work: the ring, the words, then the time, which is never announced', () => {
  const { find, again } = draw(h(Sentence, { tone: 'working', icon: 'power', time: '40 s' }, 'The first app is starting.'));
  assert.equal(find('.wl-sentence').textContent, 'The first app is starting. 40 s');
  assert.equal(find('.wl-working-ring').dataset.work, 'on');
  const time = find('.wl-sentence__time');
  assert.deepEqual([time, time.getAttribute('role'), live(time)], [find('.wl-sentence').lastElementChild, 'timer', 'off']);
  again(h(Sentence, { tone: 'working', icon: 'power', time: '45 s', work: false }, 'The first app is starting.'));
  assert.equal(find('.wl-working-ring').dataset.work, 'off');
  assert.equal(live(find('.wl-sentence')), 'polite');
});

test('the tag, the sign, the words, then what to do; a failed app shows its own sign', () => {
  const turn = draw(h(Sentence, { tone: 'turn', tag: 'Your turn', icon: 'hand', second: 'It is one tick.' }, 'Tick the box on its page.'));
  assert.equal(turn.find('.wl-sentence').textContent, 'Your turn Tick the box on its page. It is one tick.');
  assert.deepEqual([...turn.find('.wl-sentence').children].map((c) => c.getAttribute('class')), ['wl-tag', 'wl-icon', 'wl-sentence__words']);
  assert.equal(turn.find('.wl-tag').dataset.tone, 'turn');
  assert.equal(draw(h(Sentence, { tone: 'failed', app: 'example' }, 'It did not start.')).find('.wl-app-icon').dataset.state, 'failed');
});

test('risk 3: markup in a sentence is only text', () => {
  const words = '<img src="x" onerror="alert(1)">';
  const { place, find } = draw(h(Sentence, { tag: words, second: words }, words));
  assert.equal(find('.wl-sentence').textContent, `${words} ${words} ${words}`);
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
