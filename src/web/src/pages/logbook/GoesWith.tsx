// What stands on the pages of the approach and of the descent alike: what goes with a late start down, and the habit against the pilot's aim.
import { habitOf } from '../../stage/insights/form.ts';
import { goesWith, words } from '../../stage/insights/goesWith.ts';
import type { FormRow, Insights, Pair } from '../../state.ts';
import { ChartKey } from '../../ui/data/Chart.tsx';
import { FormTape } from '../../ui/data/FormTape.tsx';
import { formatNumber } from '../../wire/format.ts';
import { Ways } from './Ways.tsx';
import { TwoCounts } from '../../ui/data/TwoCounts.tsx';

export function GoesWith({ pair }: { pair: Pair }) {
  const found = goesWith(pair);
  return (
    <section className="wl-page-insights__section" aria-labelledby="goes-with">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="goes-with">{words.title}</h2></div>
      <div data-v="ans.goes">{'groups' in found ? <><TwoCounts groups={found.groups} word={words.word} counted={words.counted} show={(n, id, which) => <Ways text={formatNumber(n)} ways={found.groups.find((g) => g.id === id)!.ways?.[which]} />} /><p className="wl-page-insights__sub">{words.note}</p></> : <p className="wl-page-logbook__quiet">{found.waits}</p>}</div>
    </section>
  );
}

export function Habit({ view, of, form }: { view: Insights; of: 'approach' | 'descent'; form: FormRow }) {
  const habit = habitOf(view, of, form);
  if (!habit) return null;
  const { title, signs, row: { id: _, before, value, after, ...tape } } = habit;
  return (
    <section className="wl-page-insights__section" aria-labelledby="habit">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="habit">{title}</h2></div>
      <ChartKey signs={signs} />
      <div data-v="ans.habit"><FormTape {...tape}>{before}{value && <> <b>{value}</b></>}{after}</FormTape></div>
    </section>
  );
}
