// Opens the page before a flight as beforeViews.ts has it.
import { beforeGets, FIRST, calledNames, type BeforeView } from './beforeViews.ts';
import { document, window, act, pageTools } from './dom.ts';
import { wholeCatalogue } from './plugins.ts';
import { openLine, tick } from './line.ts';

export function write(field: HTMLInputElement, text: string) {
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}
const steady = async (times = 6) => { for (let i = 0; i < times; i++) await tick(); };
export async function openBefore(view: BeforeView, { profiles, ...more }: { lost?: boolean; still?: boolean; /** What the core says of the planner's profiles; null: nothing. */ profiles?: object | null } = {}) {
  const names = calledNames(view);
  if (names) pageTools.learn(names);
  const gets = beforeGets(view), asked = async () => { if (profiles === null) throw new Error('no answer'); return profiles ?? gets['/api/simbrief/profiles?'](); }, opened = await openLine(view.snapshot, { gets, lock: { here: view.device ? 'device' : 'pc' }, setup: () => view.setup, lists: { view: async () => structuredClone(view.lists!), profiles: asked as never, events: async () => gets['/api/events']() as never }, ...more });
  await steady();
  const { page, sent } = opened, of = (press: string) => page.find<HTMLElement>(`[data-press="${press}"]`), boxOf = (press: string) => page.find<HTMLElement>(`.wl-select-box[data-press="${press}"]`);
  if (view.where) { write(of('fly.pick.where') as HTMLInputElement, view.where); await steady(3); }
  if (view.press) { page.click(of(view.press)); await tick(); }
  if (view.open) { page.click(boxOf(view.open)); await tick(); }
  if (view.first) { page.click([...document.querySelectorAll<HTMLElement>('[data-press="fly.events.first"]')].find((b) => b.textContent === FIRST[view.first!])!); await tick(); }
  const options = () => [...document.querySelectorAll<HTMLElement>('[role="option"]')];
  return {
    ...opened, of, boxOf, options, end: () => { opened.end(); if (names) pageTools.learn(wholeCatalogue()); },
    /** Opens a box, and takes the row that begins so. */
    take: async (press: string, text: string) => { page.click(boxOf(press)); await tick(); const row = options().find((o) => o.querySelector('.wl-select-box__text')!.textContent === text); if (!row) throw new Error(`${text}: ${options().map((o) => o.textContent).join(' | ')}`); page.click(row); await steady(3); },
    /** Opens a box, types and presses Enter. */
    typed: async (press: string, text: string) => { page.click(boxOf(press)); await tick(); const field = document.querySelector<HTMLInputElement>('.wl-select-box__typed')!; write(field, text); await new Promise((ok) => setTimeout(ok, 170)); await steady(3); act(() => { field.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); }); await steady(3); },
    asked: () => sent.map((x) => x.url), starts: () => sent.filter((x) => x.url === '/api/flights').map((x) => x.body as Record<string, unknown>),
    said: () => page.find('.wl-app-shell__stage :is(.wl-greeting, .wl-sentence)').textContent!, value: (press: string) => boxOf(press).querySelector('.wl-select-box__value')!.textContent!.trim(),
  };
}
