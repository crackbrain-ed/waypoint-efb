// The examples of Windows' notifications say what the core says: the words are held to its own source.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { wholeCatalogue } from '../testing/plugins.ts';
import { learn } from '../tools.ts';
import { samples } from './setNotify.ts';

const core = (file: string) => readFileSync(new URL(`../../../WayPoint.Core/${file}`, import.meta.url), 'utf8');
/** Every text of a piece of C#, with "{}" where something is filled in. */
function textsOf(code: string): string[] {
  const out: string[] = [];
  for (let i = 0; i < code.length; i++) {
    if (code[i] !== '"') continue;
    const fills = code[i - 1] === '$';
    let text = '', deep = 0;
    for (i++; code[i] !== '"' || deep; i++) {
      if (fills && code[i] === '{') { if (!deep++) text += '{}'; } else if (fills && code[i] === '}') deep--; else if (!deep) text += code[i];
    }
    out.push(text);
  }
  return out;
}
const asRule = (text: string) => new RegExp(`^${text.split('{}').map((part) => part.replace(/[.*+?^$()|[\]\\{}]/g, '\\$&')).join('.*')}$`);
/** One that is nearly all filled in, as "{} in {}", would be any sentence. */
const says = (code: string, words: string) => textsOf(code).filter((t) => t.replace(/\{\}|\P{L}/gu, '').length > 2).some((t) => asRule(t).test(words));

test('V1e: each example of a notification has the words and the buttons the core has for it', () => {
  learn(wholeCatalogue());
  const toasts = core('Notifications/Toasts.cs'), asks = core('Plans/PlanFlow.cs'), shown = samples();
  /** From the tag of a notification to the next one. */
  const block = (tag: string) => { const from = toasts.indexOf(`new($"${tag}-`); assert.ok(from > 0, tag); const to = toasts.indexOf('yield return', from); return toasts.slice(from, to < 0 ? undefined : to); };
  assert.deepEqual(shown.map((s) => s.buttons), [['Open wayPoint'], ['Stop', 'Open wayPoint'], ['Open debrief'], ['Open wayPoint']]);
  for (const [i, tag] of (['needs', 'countdown', 'done', 'update'] as const).entries()) {
    const { title, body, buttons } = shown[i], own = block(tag);
    assert.ok(says(own, title), `${tag}: "${title}"`);
    // What the pilot has to do is the ask's own title and line.
    if (tag === 'needs') { const [first, ...rest] = body.split('. '); assert.ok(says(asks, first) && says(asks, rest.join('. ')), body); } else assert.ok(says(own, body), `${tag}: "${body}"`);
    for (const button of buttons) assert.ok(own.includes(`new("${button}"`), `${tag}: ${button}`);
  }
  // The rule finds the old words: they were of no notification.
  assert.ok(!says(block('update'), 'wayPoint 1.0.2 is ready') && !says(block('update'), 'Restart wayPoint to update. Your flights and settings stay.'));
  assert.ok(!says(asks, 'Import the plan in your aircraft'));
});
