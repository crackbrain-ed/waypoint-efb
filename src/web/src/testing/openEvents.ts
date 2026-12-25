// Opens the page of the events as eventsViews.ts has it: by its link on the page before a flight, or during a flight by its address.
import type { EventsView } from '../events.ts';
import { act, source, window, type Options, type Page } from './dom.ts';
import { eventsGets, lists, type EventsCase } from './eventsViews.ts';
import { openLine, tick } from './line.ts';

// Its code is there already: the first look at it would wait for it.
await source('/src/pages/fly/Events.tsx');
export const steady = async (times = 6) => { for (let i = 0; i < times; i++) await tick(); };
type More = Omit<Options, 'line' | 'actions' | 'lock' | 'lists'> & Pick<NonNullable<Parameters<typeof openLine>[1]>, 'still' | 'lock'>;
const answer = (events: EventsCase['events']) => (): Promise<EventsView> => (events === 'reading' ? new Promise(() => {}) : events === 'gone' ? Promise.reject(new Error('no answer')) : Promise.resolve(structuredClone(events)));

/** `opened` false stays on the page it is opened from. */
export async function openEvents(one: EventsCase, { opened = true, ...more }: More & { opened?: boolean } = {}) {
  window.history.replaceState(null, '', one.flight && opened ? `/?p=events${one.picked ? `&key=${one.picked}` : ''}` : '/');
  const told = one.flight ?? one.before.snapshot, line = await openLine(told, {
    gets: eventsGets(one), setup: () => one.before.setup, ...more,
    lists: { view: async () => structuredClone(lists(one)), profiles: async () => eventsGets(one)['/api/simbrief/profiles?']() as never, events: answer(one.events) },
  }), { page } = line;
  await steady();
  const of = (press: string, text?: string) => { const all = page.all(`[data-press="${press}"]`), found = text === undefined ? all[0] : all.find((e) => e.textContent!.includes(text)); if (!found) throw new Error(`no ${press} ${text ?? ''}: ${page.text()}`); return found; };
  const press = async (id: string, text?: string) => { page.click(of(id, text)); await steady(2); };
  if (opened && !one.flight) await press('evt.open');
  await steady(3);
  if (opened) for (const [id, text] of one.press ?? []) await press(id, text);
  return { ...line, of, press, main: () => page.text('.wl-app-shell__page'), posts: () => line.sent.map((x) => x.url), end: () => { line.end(); window.history.replaceState(null, '', '/'); } };
}
export type Opened = Awaited<ReturnType<typeof openEvents>> & { page: Page };
/** A press by hand on a drawing: down and up at the same spot. */
export const wait = (ms: number) => act(async () => { await new Promise((ok) => setTimeout(ok, ms)); });
