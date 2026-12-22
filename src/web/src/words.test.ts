import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { withoutReads } from './lost.ts';
import type { RealDebrief } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import * as held from './testing/snapshots.ts';

after(close);

/** "Can't tell" alone, or after a colon at the end: what is missing and why is not said. In all three spellings. */
const bare = (text: string) => /^\s*can('|’|&apos;)t (tell|be told)\.?\s*$|: can('|’|&apos;)t tell\.?\s*$/i.test(text);

const all = [...held.names, ...held.startNames, ...held.planNames, ...held.vatsimNames, ...held.vamsysNames, ...held.closingNames, ...held.pegasusNames, ...held.startingNames, ...held.appNames, ...held.twinNames];

/** Every text and every name that is read out. */
function shown(root: Element): string[] {
  const out: string[] = [];
  for (const e of [root, ...root.querySelectorAll('*')]) {
    out.push(...[...e.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent!));
    out.push(...['title', 'aria-label'].flatMap((name) => e.getAttribute(name) ?? []));
    if (/^(P|LI|DD|TD|SPAN|H\d|BUTTON)$/.test(e.tagName)) out.push(e.textContent!);
  }
  return out;
}

test('the search finds the words alone, in every spelling, and leaves a sentence that says what and why', () => {
  for (const text of ["Can't tell", 'can’t tell', 'Can&apos;t tell.', "Address: can't tell", "Online at XEXA: can't tell."]) assert.ok(bare(text), text);
  for (const text of ["Can't tell: wayPoint isn't answering.", "Can't tell if vPilot runs", 'Not known']) assert.ok(!bare(text), text);
});

test("no page says only can't tell, with wayPoint answering and without", () => {
  for (const name of all) {
    const s = held.load(name);
    const page = render(s);
    for (const lost of [false, true]) {
      if (lost) page.update(withoutReads(s), true);
      assert.deepEqual(shown(page.find('.wp-app')).filter(bare), [], `${name}, ${lost ? 'lost' : 'answering'}`);
    }
    page.unmount();
  }
});

test("no source of the page holds can't tell alone between quotes or tags", () => {
  const files = ['./', './components/'].flatMap((folder) => readdirSync(new URL(folder, import.meta.url))
    .filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts')).map((f) => folder + f));
  const found = files.flatMap((file) => readFileSync(new URL(file, import.meta.url), 'utf8').split('\n')
    .filter((line) => !/^\s*(\/\/|\/?\*)/.test(line))
    // A stored sentence of before 1.0.8 is put in new words there.
    .filter((line) => !line.includes('replaceAll("can\'t tell"'))
    .filter((line) => /(["'`>}]|: )can('|\\'|’|&apos;)t (tell|be told)\.?(["'`<]|\$\{|$)/i.test(line)).map((line) => `${file}: ${line.trim()}`));
  assert.deepEqual(found, []);
});

test('a comparison stored before keeps its sentence, and the panel shows it in the new words', async () => {
  const debrief = held.loadDebrief('example');
  debrief.real = { source: 'fr24', outcome: 'found', number: 'XA101', type: null, compare: { state: 'done', credits: 0 },
    lines: [{ topic: 'airTime', words: "In the air: yours 92 min, the real flight can't tell." }] } as RealDebrief;
  const s = held.load('on-stand');
  s.flight!.id = debrief.id;
  const page = render(s, { debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  assert.equal(page.text('.wp-real-lines'), 'In the air: yours 92 min, the real flight not known.');
  assert.match(page.text(), /XA101 · type not in the real flight's data/);
  page.unmount();
});

test('while wayPoint is not answering, the ask for the plan does not say that it is read', () => {
  for (const [name, window] of [['plan-make', undefined], ['vamsys-window-working', 'working']] as const) {
    const s = held.load(name);
    const ask = s.flight!.asks!.find((a) => a.id === 'makePlan')!;
    if (!window) {
      s.flight!.planRead = { ...s.flight!.planRead!, state: 'checking', message: null };
      Object.assign(ask, { title: 'Reading your plan', line: "wayPoint waits for SimBrief's answer. Nothing to press." });
    }
    assert.equal(ask.window ?? undefined, window);
    const page = render(s);
    assert.doesNotMatch(page.text(), /isn't answering\./);
    page.update(withoutReads(s), true);
    assert.match(page.text(), /Can't tell: wayPoint isn't answering\./, name);
    assert.doesNotMatch(page.text(), /Reading your plan|waits for SimBrief/, name);
    page.unmount();
  }
});
