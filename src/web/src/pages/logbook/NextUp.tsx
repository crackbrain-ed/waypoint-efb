// Next up: the next full ten in a row and the next round number of hours.
import { nextOf, words } from '../../stage/insights/form.ts';
import { Progress } from '../../ui/data/Progress.tsx';
import type { TabProps } from './tab.ts';

export default function NextUp({ view }: TabProps) {
  const next = nextOf(view);
  if (!next.length) return null;
  return (
    <section className="wl-page-insights__section" aria-labelledby="next">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="next">{words.next}</h2></div>
      <ul className="wl-page-insights-form__rows" data-v="ins.next">{next.map(({ id, ...row }) => <li key={id}><Progress {...row} /></li>)}</ul>
    </section>
  );
}
