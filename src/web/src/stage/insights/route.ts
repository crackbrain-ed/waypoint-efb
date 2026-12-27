// The page of "The same route again?": every flight from there to there with this type, the newest first. The values are the core's (Insights/AnswerPages.cs).
import { dayText } from '../../insights.ts';
import type { Insights, RoutePage } from '../../state.ts';
import type { FigureCell, FigureTableProps } from '../../ui/data/FigureTable.tsx';
import { hours } from './answers/route.ts';
import { lateBy, measures } from './measures.ts';
import { alongText } from './told.ts';

const cell = <T,>(value: T | null, say: (value: T) => string, more: Partial<FigureCell> = {}): FigureCell => (value === null ? { text: 'not known', quiet: true } : { text: say(value), ...more });

export type RouteDrawn = Pick<FigureTableProps, 'label' | 'head' | 'rows' | 'least'>;
export function routeDrawn({ flights }: RoutePage, view: Insights): RouteDrawn {
  return {
    label: 'The flights on this route', head: ['Flight', 'Air time', 'Plan', 'Wind', 'Start of descent', 'Touchdown', 'On stand'], least: 760,
    rows: [...flights].reverse().map(({ id, date, air, airPlan, wind, descent, g, word, stand }) => {
      const row = view.logbook.find((r) => r.id === id), elsewhere = !!row && row.to === null && row.landedAt !== null, against = (value: number | null, say: (n: number) => string): FigureCell => (elsewhere ? { text: 'no plan', quiet: true } : cell(value, say));
      return {
        id, name: dayText(date, view.today), ...(elsewhere && { under: 'planned to another airport' }),
        cells: [cell(air, hours, { strong: true }), against(airPlan, hours), cell(wind, alongText), against(descent, measures.descent.figure as (n: number) => string), cell(g, (v) => `${v.toFixed(2)} G`, word ? { under: word } : {}), against(stand, (n) => lateBy(n, 'on time'))],
      };
    }),
  };
}
