// The top of a flight as the scenes of the gallery hold it, and the presses that lead there on the page.
import type { LastFlight } from '../stage/insights/last.ts';
import type { FlightPage, MeasureId } from '../state.ts';
import { source, type Page } from './dom.ts';
import { settle } from './logbook.ts';
import type { Minutes, Pressed } from './momentViews.ts';

const { stripWords } = await source('/src/stage/insights/last.ts') as typeof import('../stage/insights/last.ts');
const { slipWords } = await source('/src/stage/insights/slip.ts') as typeof import('../stage/insights/slip.ts');
const { chosenWords, dotsSay } = await source('/src/stage/insights/chosen.ts') as typeof import('../stage/insights/chosen.ts');
const { insideOf } = await source('/src/stage/insights/inside.ts') as typeof import('../stage/insights/inside.ts');
const { minuteWords, nowOf, placesOf, standing, timeAt } = await source('/src/stage/insights/minutes.ts') as typeof import('../stage/insights/minutes.ts');
const { streamOf } = await source('/src/stage/insights/stream.ts') as typeof import('../stage/insights/stream.ts');
const { stepWords } = await source('/src/stage/insights/evenings.ts') as typeof import('../stage/insights/evenings.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../ui/lib/skyline.ts');
const city = (code: string | null) => code && skylineOf(code).replace('sky-', '');

export function drawnTop(of: (pressed: MeasureId | null) => LastFlight, from: Parameters<typeof insideOf>[1] | null, { minutes, page, pressed = {} }: { minutes: Minutes; page: FlightPage | null; pressed?: Pressed }) {
  const { ends, slip, strip, stands, chosen, id, ...last } = of(pressed.value ?? null), part = slip && pressed.part, first = of(null);
  const told = typeof minutes === 'object' && 'rows' in minutes ? minutes : null, places = told && slip ? placesOf(told, slip) : [];
  const { now, place } = slip ? standing(slip, places, part || stands) : { now: -1, place: null }, here = places[now];
  const inside = part ? insideOf(part, from!, page) : null, says = told && here ? nowOf(told, here, slip!.base) : null, stream = told && slip && streamOf(told, slip);
  return {
    ...last, id, strip: strip && { ...stripWords, ...strip, value: chosen?.id ?? null },
    ...(chosen && { chosen: { last: chosen.last && { ...chosen.last, label: dotsSay(chosen.last.title)(chosen.last.points.length), signs: chosenWords.signs }, open: chosenWords.open, ask: chosen.ask?.text ?? null, back: first.lead.landing || !from?.usual.stoodOut ? chosenWords.first : chosenWords.back } }),
    slip: slip && { ...slipWords, ...slip, ...(stream && { stream: { ...stream, notes: undefined } }), notes: [...slip.notes, ...stream?.notes ?? []], cities: { from: city(ends.from), to: city(ends.to) } }, ...(part && { part }), stands: place?.at ?? null, high: here ? here.over : place?.ground ? 0 : undefined, here: place?.part ?? null,
    ...(slip && { now: {
      wind: says?.wind ?? null,      values: says?.values ?? (place ? [timeAt(slip.base, place.at)] : []), ground: place?.ground === true, says: says?.says ?? [],
      ...(says && { moves: { from: places[0].at, to: places.at(-1)!.at, now, name: minuteWords.control, words: says.words } }),
      ...(!told && { state: minutes === 'reading' ? { reading: minuteWords.reading } : { unread: minuteWords.unread, second: (minutes as { refused: string }).refused, again: minuteWords.again } }),
    } }),
    ...(inside && { inside: { steps: inside.steps && { ...stepWords, ...inside.steps }, notes: inside.notes, rows: inside.rows } }),
  };
}

export async function pressTop(page: Page, wire: 'ins.last' | 'fl', { value, part }: Pressed = {}) {
  if (value) page.click(page.find(`[data-press="${wire}.value"][value="${value}"]`));
  if (part) { page.click(page.find(`[data-press="${wire}.part"][value="${part}"]`)); await settle(); }
}

/** The tags of a drawing with their attributes in one order: an element that got one later has it at its end. */
export const inOrder = (tags: string[]) => tags.map((tag) => tag.replace(/^(<[\w-]+)((?:\s[\w:-]+="[^"]*")+)/, (_, name: string, all: string) => name + all.match(/\s[\w:-]+="[^"]*"/g)!.sort().join('')));
