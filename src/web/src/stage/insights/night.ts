// "Do I land differently at night?": the touchdown of each landing since the sim's time is kept, filled at night and hollow by day, and the two
// groups side by side. Which it was is the core's, by the sun over the airport in the sim.
import { dayText, monthWord } from '../../insights.ts';
import type { AnswerValues, Insights, NightOn, NightPage } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { aboutFeet, capital } from './answers/words.ts';
import { answerIn } from './answers.ts';
import { G_SCALE, G_SIDE } from './landing.ts';
import { groupHead, groupRows, groupWays, NO_CENTRELINE, nameOf, TOGETHER, type LandingDrawn } from './landings.ts';
import { besideOf } from './onRunway.ts';

const NO_G = 'G not recorded', atNight = (night: boolean) => (night ? 'at night' : 'by day');
function saidOf(l: NightOn, view: Insights): string {
  const off = l.side === null ? NO_CENTRELINE : `${l.side ? `${l.exact ? '' : 'about '}${Math.abs(l.side)}` : 'under 5'} ft off the centreline`;
  return `${nameOf(l, view)}, ${atNight(l.night)}: ${[l.g === null ? NO_G : `${l.g.toFixed(2)} G`, ...(l.rate === null ? [] : [`${formatNumber(l.rate)} ft/min`]), off].join(', ')}.`;
}

export function nightDrawn({ landings }: NightPage, view: Insights): LandingDrawn {
  const { touchdown, centreline } = answerIn(view, 'night')!.values as AnswerValues['night'], beside = besideOf(landings, view);
  return {
    figures: [], changed: [], says: [], rose: null, title: `Touchdown, last ${landings.length} landings with this type`, sub: null, empty: null, only: null,
    chart: {
      kind: 'trend', line: {
        form: 'dots', label: 'G at touchdown of your landings at night and by day, # in all', head: ['Day', 'G at touchdown'], scale: G_SCALE, side: G_SIDE, lines: true, also: { name: 'In the sim', none: NO_G }, none: NO_G,
        signs: { in: 'at night', out: 'by day', none: NO_G, newest: 'newest' },
        points: landings.map((l, i) => ({
          id: l.id, name: dayText(l.date, view.today), value: l.g, inBand: l.night, figure: l.g === null ? NO_G : `${l.g.toFixed(2)} G`, also: atNight(l.night), said: saidOf(l, view), ...(l.g !== null && { strong: `${l.g.toFixed(2)} G` }),
          ...(l.date.slice(0, 7) !== landings[i - 1]?.date.slice(0, 7) && { month: monthWord(l.date) }),
        })),
      },
    },
    notes: beside ? [beside] : [],
    groups: {
      title: 'All your landings on this type since 1.0.16', note: TOGETHER,
      table: { head: groupHead('In the sim'), least: 340, rows: groupRows([{ name: 'At night', off: centreline.first, touch: touchdown.first, ways: groupWays('first', centreline, touchdown) }, { name: 'By day', off: centreline.second, touch: touchdown.second, ways: groupWays('second', centreline, touchdown) }], (v) => capital(aboutFeet(v))) },
    },
  };
}
