// "How do I touch down?": every landing on the type with the middle of the last ten, what is usual, and the range. Softer is not better: no
// landing leads by its softness, and no figure is praised.
import { dayText, monthWord, plural } from '../../insights.ts';
import type { Asked, Insights, LandingPage, LandingWord, TouchdownOn } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { ratesAlone } from './answers/landing.ts';
import { typeName } from './answers/words.ts';
import { answerIn } from './answers.ts';
import { CHANGED_FROM } from './answers/words.ts';
import { changedOf } from './changed.ts';
import { ALONE, lastLabel, nameOf, type LandingDrawn, type LandingFigure } from './landings.ts';

const WORDS: LandingWord[] = ['soft', 'good', 'firm', 'hard'], gOf = (g: number) => `${g.toFixed(2)} G`, rateOf = (rate: number | null) => (rate === null ? null : `${formatNumber(rate)} ft/min`);
/** The lines at the two limits that hold for every type. */
export const G_SIDE = [{ at: 1.5, text: '1.50 G' }, { at: 1.2, text: '1.20 G' }], G_SCALE = { from: 1.1, to: 1.55 };
const list = (...parts: (string | null | undefined)[]) => parts.filter(Boolean).join(', ');

function figuresOf({ landings, usual, form }: LandingPage, view: Insights, whole: boolean): LandingFigure[] {
  const { type } = answerIn(view, 'landing')!, last = landings.at(-1)!, all = landings.map((l) => l.g), [first10, last10] = [form.first10, form.last10.value];
  // What is usual counts before the newest flight on the type, also when that one has no G and is not the landing shown first.
  const newest = view.logbook.find((r) => r.aircraft === type), before = !newest || newest.id === last.id ? 'it' : nameOf(newest, view), { touchdownTo } = view.home.form;
  const aim = view.coaching.goals.some((g) => g.id === 'touchdown' && g.chosen);
  return [
    { id: 'last', label: lastLabel(last, view), figure: last.g.toFixed(2), unit: 'G', under: list(last.word, rateOf(last.rate)) || undefined },
    ...(usual?.usual ? [{ id: 'usual', label: 'Your usual', figure: `${usual.usual.from.toFixed(2)} to ${usual.usual.to.toFixed(2)}`, unit: 'G', under: `${usual.usual.inside} of the ${usual.usual.all} before ${before}` }] : []),
    ...(aim ? [{ id: 'aim', label: 'Your aim', figure: `up to ${touchdownTo.toFixed(2)}`, unit: 'G', under: last10 === null ? undefined : `${Number(last10.toFixed(2)) <= touchdownTo ? 'in' : 'outside'} your aim: ${last10.toFixed(2)} G, last ${form.last10.counted}` }] : []),
    ...(landings.length >= ALONE ? [{ id: 'range', label: whole ? 'All of them' : 'Lowest and highest', figure: `${Math.min(...all).toFixed(2)} to ${Math.max(...all).toFixed(2)}`, unit: 'G', under: plural(all.length, 'landing') }] : []),
    ...(form.told >= CHANGED_FROM && first10 !== null && last10 !== null ? [{ id: 'tens', label: 'First ten and last ten', figure: `${first10.toFixed(2)} and ${last10.toFixed(2)}`, unit: 'G', under: 'the middle of each' }] : []),
  ];
}

const saidOf = (l: TouchdownOn, view: Insights) => `${nameOf(l, view)}: ${list(gOf(l.g), l.word, rateOf(l.rate), l.across === null ? null : `${Math.abs(l.across)} kt across`)}.`;

export function landingDrawn(page: LandingPage, view: Insights, choice: Asked | null = null): LandingDrawn {
  const whole = !choice || choice.range === 'all' || Number(choice.range) >= choice.flights;
  const { landings, toGo } = page, { type } = answerIn(view, 'landing')!, n = landings.length, hard = landings.some((l) => l.word === 'hard');
  // Recorded with a rate alone: they stand on no scale of G.
  const without = ratesAlone(view, type);
  const counts = WORDS.map((w) => [landings.filter((l) => l.word === w).length, w] as const).filter(([count]) => count > 0);
  return {
    figures: figuresOf(page, view, whole), changed: changedOf(view, 'landing'), says: ['Softer is not better: a long flare costs runway.'],
    rose: null, title: n > 1 ? list(type === null ? null : typeName(view, type), plural(n, 'landing')) : null, sub: null, empty: null,
    chart: n < 2 ? null : {
      kind: 'trend', line: {
        form: 'dots', label: `G at touchdown of your landings, ${whole ? '# in all' : 'the last #'}`, head: ['Day', 'G at touchdown'], scale: G_SCALE, side: G_SIDE, lines: true, also: { name: 'Landing rate', none: 'Not recorded' }, usual: 'Middle of the last 10', none: 'none yet',
        signs: { in: 'soft or good', out: hard ? 'firm or hard' : 'firm', newest: 'newest', usual: 'middle of the last 10' },
        points: landings.map((l, i) => ({
          id: l.id, name: dayText(l.date, view.today), value: l.g, inBand: l.word !== 'firm' && l.word !== 'hard', figure: gOf(l.g), also: rateOf(l.rate), said: saidOf(l, view), strong: gOf(l.g),
          usual: l.middle === null ? null : { value: l.middle, figure: gOf(l.middle) }, ...(l.date.slice(0, 7) !== landings[i - 1]?.date.slice(0, 7) && { month: monthWord(l.date) }),
        })),
      },
    },
    only: n === 1 ? { id: landings[0].id, said: saidOf(landings[0], view) } : null,
    notes: [
      ...(n >= ALONE ? [`${counts.map(([count, w]) => `${count} ${w}`).join(', ')}.`] : []),
      ...(toGo ? [`${plural(toGo, 'older flight')} on this type ${toGo === 1 ? 'is' : 'are'} still being worked out.`] : []),
      ...(without && !toGo ? [`${plural(without, 'more landing')} on this type ${without === 1 ? 'has' : 'have'} a landing rate and no G.`] : []),
    ],
    groups: null,
  };
}
