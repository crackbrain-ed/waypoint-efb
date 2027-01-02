// "On this sector", in the list of the climb and the cruise: every warning up to the next gate, whether they could be read, and the plan's
// winds. The words are those of sectorWeather.ts. That nothing was read, or is over, is said: a silence would read as "no warnings".
import { sectorCard } from '../sectorWeather.ts';
import type { Snapshot } from '../state.ts';
import { hasPlan } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import type { LineStretch } from './linePlace.ts';
import type { StageRow } from './more.ts';
import { unheard } from './sentence.ts';
import type { Page } from './values.ts';

const icons: Record<string, string> = { storm: 'weather-storm', turbulence: 'turbulence' };

/** When the warnings were read, and that not all of them were: without it those shown would pass for all there are. */
function readRow(s: Snapshot, page: Page, planned: boolean): StageRow[] {
  const part = live.sectorRead(s) === 'part', at = live.sectorReadAt(s), time = at && formatTime(at);
  if (page.lost || !planned || !(part || time)) return [];
  return [{ wire: 'more.sector.read', label: 'Real-world SIGMETs', text: part ? ['Not all were read. There may be more warnings.', time && `Read ${time}.`].filter(Boolean).join(' ') : `read ${time}` }];
}

export function sectorRows(s: Snapshot, page: Page): StageRow[] {
  if (live.status(s) !== 'open') return [];
  const planned = !!live.plan(s) && hasPlan(live.start(s)?.scenario), sector = planned ? live.sector(s) ?? null : 'noPlan';
  const card = sectorCard([], sector, page.lost), read = live.simReadAt(s);
  const said = [card.until, ...card.lines.filter((l) => !l.strong).map((l) => l.text)].filter((t) => t !== null);
  // Where the warnings are goes by the aircraft's place: of an old one the time is said.
  if (card.until && !page.lost && unheard(s) && read) said.push(`From where you were at ${formatTime(read)}`);
  return [
    ...card.lines.flatMap((l): StageRow[] => (l.strong ? [{ wire: 'more.sector.warning', label: l.strong, text: l.text.trim(), iconSaid: 'caution', icon: icons[l.icon] }] : [])),
    { wire: 'more.sector', label: 'On this sector', text: said.map((t) => `${t}.`).join(' ') },
    ...readRow(s, page, planned),
    ...card.rows.map((r): StageRow => ({ wire: 'more.sector.wind', label: r.label, text: r.value || 'not on the plan', ...(r.state === 'plan' && { tag: 'plan' }) })),
    ...(card.more ? [{ wire: 'more.sector.points', label: 'Further on', text: card.more }] : []),
  ];
}

const untold = { none: 'SIGMETs not read', over: 'SIGMETs not known' } as const;
/** On the line, up to the gate, where nothing is known of them. That a part was not read stands in the list alone. */
export function untoldStretch(s: Snapshot, from: number, gate: number): LineStretch[] {
  const read = live.sectorRead(s);
  return read && read !== 'whole' && read !== 'part' && gate > from ? [{ from, to: gate, kind: 'untold', label: untold[read] }] : [];
}
