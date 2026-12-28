// "Where on the runway do I come down?": the last landings from above, the place of the newest, and from ten on how many came down far along and
// on which side. A place that was worked out from the recording is "about". The drawing and its words are those of an airport's own page.
import { formatNumber } from '../../wire/format.ts';
import type { Asked, Insights, PlaceOn, RunwayPage } from '../../state.ts';
import { capital, feetOff } from './answers/words.ts';
import { answerIn } from './answers.ts';
import { changedOf } from './changed.ts';
import { lastLabel, NOT_KNOWN, rowOf, type LandingDrawn, type LandingFigure } from './landings.ts';
import { besideOf, landedAt, onRunway, runwayWords, type LandedOn } from './onRunway.ts';

const about = ({ exact }: PlaceOn) => (exact ? '' : 'about ');
function placedOf(l: PlaceOn, view: Insights): LandedOn {
  const row = rowOf(view, l.id);
  return { ...l, end: l.to ?? (row ? landedAt(row) : null), past: l.point, rate: row?.rate ?? null };
}

function figuresOf({ landings, beyond, beyondOf, left, right, sideOf }: RunwayPage, view: Insights): LandingFigure[] {
  const last = landings.at(-1)!, { point, side } = last, on = left !== null && right !== null ? sideOf - left - right : 0;
  return [
    { id: 'last', label: lastLabel(last, view), ...(point === null ? { sign: NOT_KNOWN } : { figure: `${about(last)}${formatNumber(Math.abs(point))}`, unit: point < 0 ? 'ft before' : 'ft' }), under: last.runway ? `runway ${last.runway}` : undefined },
    // Under 5 ft has no side.
    { id: 'side', label: 'Off the centreline', ...(side === null ? { sign: NOT_KNOWN } : side ? { figure: `${about(last)}${formatNumber(Math.abs(side))}`, unit: 'ft', under: side > 0 ? 'right' : 'left' } : { figure: feetOff(0) }) },
    ...(beyond === null ? [] : [{ id: 'beyond', label: 'More than 2,500 ft past', figure: `${beyond} of ${beyondOf}` }]),
    ...(left === null || right === null ? [] : [{ id: 'sides', label: 'Side', figure: `${left} left, ${right} right`, under: `${on ? `${on} under 5 ft, ` : ''}of ${sideOf} with a centreline` }]),
  ].map((f) => ({ ...f, ...(f.figure && { figure: capital(f.figure) }) }));
}

export function runwayDrawn(page: RunwayPage, view: Insights, choice: Asked | null = null): LandingDrawn {
  const all = choice?.range === 'all', most = all ? Infinity : Number(choice?.range ?? 20);
  const landings = page.landings.map((l) => placedOf(l, view)), drawn = onRunway([...landings].reverse(), view), beside = besideOf(page.landings, view), { type } = answerIn(view, 'runway')!;
  const of = Math.max(page.landings.length, type === null ? 1 : Math.min(most, view.logbook.filter((r) => r.aircraft === type).length)), placed = drawn?.placed ?? 0, first = drawn?.chart.landings.find((l) => l.past !== null);
  return {
    figures: figuresOf(page, view), changed: changedOf(view, 'runway'), says: [], rose: null, title: null,
    sub: placed > 1 ? `${placed === of ? `${all ? 'All' : 'Your last'} ${placed}` : `${placed} of ${all ? 'all' : 'your last'} ${of}`} landings on this type, each in its own landing direction.` : null,
    chart: drawn && { kind: 'runway', line: drawn.chart }, empty: drawn ? null : runwayWords.empty,
    only: placed === 1 && first ? { id: first.id, said: `${first.name}: ${first.place}, ${first.figure}.` } : null, notes: beside ? [beside] : [], groups: null,
  };
}
