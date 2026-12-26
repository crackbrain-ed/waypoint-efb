// G2-R1: what a check hands to the page as script text is read back as the same value, and the scripts that hand it over say it all through the one helper.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { runInNewContext } from 'node:vm';
import { framed } from '../scripts/frame.mjs';
import { scriptText } from '../scripts/scriptText.mjs';
import { kinds, samples } from '../tablet/kinds.mjs';
import { close, document, window } from './testing/dom.ts';

after(close);
const HARD = 'a </script><script>b</script> // " \' ` ${c} \\ \\u003C \u2028 \u2029 \n end';

test('G2-R1: a value is the same after the page has read it, and no character of it can end the script', () => {
  for (const value of [HARD, '', '</script>\u2028', [HARD, 2, null], { css: HARD, [HARD]: [true, { deep: HARD }] }]) {
    const text = scriptText(value);
    assert.doesNotMatch(text, /[<>/\u2028\u2029]/);
    // Compared as JSON: what another context made has other prototypes.
    assert.equal(JSON.stringify(runInNewContext(`(${text})`)), JSON.stringify(value));
  }
});

test('G2-R1: the four scripts write no value into a script in another way', () => {
  for (const [file, places] of Object.entries({ 'scripts/frame.mjs': 2, 'scripts/tabletFinger.mjs': 3, 'scripts/tabletHosts.mjs': 4, 'tablet/kinds.mjs': 3 })) {
    const text = readFileSync(new URL(`../${file}`, import.meta.url), 'utf8');
    assert.equal(text.split('${scriptText(').length - 1, places, file);
    assert.doesNotMatch(text, /\$\{JSON\.stringify/, file);
  }
});

test('G2-R1: the frame presses the button with exactly these words, by its text or its name', async () => {
  const asked: string[] = [], { press } = framed({
    on: (listener: (m: unknown) => void) => listener({ method: 'Runtime.executionContextCreated', params: { context: { id: 1, origin: 'http://127.0.0.1:1' } } }),
    send: async (_: string, { expression }: { expression?: string }) => { if (expression) asked.push(expression); return { result: { value: [0, 0] } }; },
    evaluate: async () => [0, 0],
  }, 'http://127.0.0.1:1/', 'http://127.0.0.1:2');
  for (const [name, by] of [['other', 'text'], [HARD.trim(), 'text'], [`${HARD}2`, 'name']]) {
    const button = document.body.appendChild(document.createElement('button'));
    if (by === 'text') button.textContent = name; else button.setAttribute('aria-label', name);
    let pressed = false;
    button.scrollIntoView = () => { pressed = true; };
    await press(name);
    window.eval(asked.at(-1)!);
    assert.ok(pressed, name);
  }
});

test('G2-R1: a sample of the look check comes to the page as it is written', async () => {
  const seen: string[] = [], [css, html] = Object.values(samples)[0] as string[];
  const page = { size: async () => {}, go: async () => {}, evaluate: async (text: string) => { seen.push(text); return []; } };
  for await (const _ of kinds(page)) break;
  assert.ok(seen[0].includes(scriptText(css)) && seen[0].includes(scriptText(html)));
  const head = { textContent: '' }, body = { innerHTML: '' };
  runInNewContext(seen[0], { document: { createElement: () => head, head: { appendChild: (e: unknown) => e }, body } });
  assert.deepEqual([head.textContent, body.innerHTML], [css, html]);
});
