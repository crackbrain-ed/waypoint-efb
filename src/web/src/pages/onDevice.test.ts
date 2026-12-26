// Risk 2 of the turn: every page, drawn as on a phone. No press that is for the PC alone stands on any of them, and no address of the PC's own page.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { answerTo } from '../../scripts/held.mjs';
import { act, close, document, source, window } from '../testing/dom.ts';
import { openLine, tick } from '../testing/line.ts';
import { pageViews, type Press } from '../testing/pageViews.ts';

after(close);
const { may } = await source('/src/wire/place.ts') as typeof import('../wire/place.ts');
type Id = Parameters<typeof may>[0];
const OWN = 'http://127.0.0.1:50001/';

/** What a page asks is answered as in the program (scripts/held.mjs); what it leaves to the program has no answer here. */
const answered = (answers: object | undefined, count: Map<string, number>) => new Proxy({}, { get: (_, url: string) => () => {
  const said = answerTo({ url: new URL(url, OWN).href, method: 'GET' }, OWN, answers as Record<string, never>, count) as { status?: number; type?: string; body?: Buffer; gone?: boolean } | null;
  if (said?.gone) return Promise.reject(new TypeError('no answer'));
  return said?.body ? new Response(new Uint8Array(said.body), { status: said.status, headers: { 'Content-Type': said.type! } }) : undefined;
} }) as Record<string, () => unknown>;

/** The core tells the pilot's name to the PC's own window alone. */
const unnamed = (answers: object = {}) => Object.fromEntries(Object.entries(answers).map(([to, told]) => { const { callMe: _, ...rest } = (told ?? {}) as { callMe?: string }; return [to, told && typeof told === 'object' && 'callMe' in told ? rest : told]; }));

/** What is pressed on the way to a view, as the browser does it. What a phone has not is not pressed. */
async function go(all: readonly Press[] = []) {
  for (const what of all) {
    const { press, text, row, type } = typeof what === 'string' ? { press: what } as { press: string; text?: string; row?: string; type?: string } : { ...what, press: 'press' in what ? what.press : null };
    for (let i = 0; i < 3; i++) await tick();
    if (!press) continue;
    const within = row === undefined ? document : document.getElementById(row)?.closest('.wl-row');
    const one = [...within?.querySelectorAll<HTMLElement>(press) ?? []].find((e) => text === undefined || e.textContent!.trim() === text);
    if (type === undefined) act(() => one?.click());
  }
}

/** The presses that are drawn at each view, by the scene and the view. */
async function drawn(here: 'device' | 'pc', only: (scene: string) => boolean = () => true) {
  const all = new Map<string, string[]>();
  for (const [scene, views] of Object.entries(pageViews).filter(([scene]) => only(scene))) for (const [view, make] of Object.entries(views)) {
    const held = make();
    if (held.lost || !held.told) continue;
    window.history.replaceState(null, '', `/?${(held.at ?? '').slice(1)}`);
    const { page, end } = await openLine(held.told, { lock: { ...held.lock, here }, gets: answered(here === 'pc' ? held.answers : unnamed(held.answers), new Map()) });
    await go(held.presses);
    // What stands there while a page is on its way has no page's own part.
    for (const end = Date.now() + 15000; page.all('.wl-page-around').length && Date.now() < end;) await tick();
    for (let i = 0; i < 6; i++) await tick();
    assert.equal(page.all('.wl-page-around').length, 0, `${scene}/${view}: the page is there`);
    all.set(`${scene}/${view}`, page.all('[data-press]').map((e) => e.getAttribute('data-press')!));
    end();
  }
  window.history.replaceState(null, '', '/');
  return all;
}
const forPc = (all: Map<string, string[]>) => [...all].flatMap(([view, ids]) => ids.filter((id) => !may(id as Id, 'device')).map((id) => `${view}: ${id}`));

test('risk 2: no page drawn on a phone shows a press that is for the PC alone', async () => {
  const phone = await drawn('device');
  assert.ok(phone.size > 100 && [...phone.values()].filter((ids) => ids.length > 3).length > 100, `${phone.size} views`);
  assert.deepEqual(forPc(phone), []);
  // The same pages on the PC show them, so the look would find one.
  const pc = new Set(forPc(await drawn('pc', (scene) => /^(settings|first|flows)/.test(scene))).map((one) => one.split(': ')[1]));
  assert.ok(pc.size > 15, [...pc].join());
});
