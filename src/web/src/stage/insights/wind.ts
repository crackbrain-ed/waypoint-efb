// "What does crosswind do to my landings?": each landing's wind across against its feet off the centreline, and two groups side by side. Of the
// touchdown of the two nothing is said to be different: the core counts only the centreline.
import { plural } from '../../insights.ts';
import type { Insights, PlaceOn, WindPage } from '../../state.ts';
import { aboutFeet, capital } from './answers/words.ts';
import { answerIn } from './answers.ts';
import { groupHead, groupRows, groupWays, NO_CENTRELINE, nameOf, rowOf, TOGETHER, type LandingDrawn } from './landings.ts';
import { besideOf, landedAt, roseOf, runwayWords, type LandedOn } from './onRunway.ts';

/** "about 10 ft off": the place of an old flight is worked out, that of a new one is the sim's own. */
const offOf = ({ side, exact }: PlaceOn) => (side === null ? NO_CENTRELINE : side ? `${exact ? '' : 'about '}${Math.abs(side)} ft off` : 'under 5 ft off');

/** The same landings by the direction of their wind. */
function roseDrawn(landings: readonly PlaceOn[], view: Insights): LandingDrawn['rose'] {
  const rows = landings.map((l): LandedOn => { const row = rowOf(view, l.id); return { ...l, end: l.to ?? (row ? landedAt(row) : null), past: l.point, rate: row?.rate ?? null }; }).reverse();
  const line = roseOf(rows, view, 'The wind at your last landings on this type, seen in the landing direction'), of = landings.length, drawn = line?.landings.length ?? 0;
  return line && { title: `The wind at your last ${plural(of, 'landing')}`, sub: drawn < of ? `${drawn} of them are drawn. The wind from ahead or behind is not known for the rest.` : null, line };
}

export function windDrawn({ landings, touchdown }: WindPage, view: Insights): LandingDrawn {
  const { centreline } = (answerIn(view, 'wind') as { values: { centreline: WindPage['touchdown'] } }).values, beside = besideOf(landings, view), { beyond, more, together } = runwayWords.words;
  return {
    figures: [], changed: [], says: [], rose: roseDrawn(landings, view), title: `Wind across and feet off the centreline, last ${landings.length}`, sub: null, empty: null, only: null,
    chart: {
      kind: 'field', line: {
        label: `Wind across and feet off the centreline at your last ${landings.length} landings`, along: { unit: 'kt', step: 10, to: 20, most: 40 }, up: { unit: 'ft', step: 20, to: 40, most: 100 },
        words: { beyond, more, together }, head: ['Flight', 'Wind and place', 'Touchdown'], signs: { newest: 'newest', each: 'a landing', none: NO_CENTRELINE }, empty: runwayWords.empty,
        points: landings.filter((l) => l.across !== null).map((l) => ({ id: l.id, name: nameOf(l, view), along: Math.abs(l.across!), up: l.side === null ? null : Math.abs(l.side), place: `${Math.abs(l.across!)} kt across, ${offOf(l)}`, figure: l.g === null ? 'touchdown not recorded' : `${l.g.toFixed(2)} G` })),
      },
    },
    notes: beside ? [beside] : [],
    groups: {
      title: 'All your landings on this type', note: TOGETHER,
      table: { head: groupHead('Wind across'), least: 420, rows: groupRows([{ name: '10 kt and more', off: centreline.first, touch: touchdown.first, ways: groupWays('first', centreline, touchdown) }, { name: 'Under 5 kt', off: centreline.second, touch: touchdown.second, ways: groupWays('second', centreline, touchdown) }], (v) => capital(aboutFeet(v))) },
    },
  };
}
