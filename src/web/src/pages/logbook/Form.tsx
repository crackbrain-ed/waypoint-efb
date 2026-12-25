// Your form: the first ten flights against the last ten, each habit on its tape with the aim.
import { formOf, words } from '../../stage/insights/form.ts';
import { Tag } from '../../ui/base/Tag.tsx';
import { ChartKey } from '../../ui/data/Chart.tsx';
import { FormTape } from '../../ui/data/FormTape.tsx';
import type { TabProps } from './tab.ts';

export default function Form({ view }: TabProps) {
  const { signs, rows } = formOf(view);
  return (
    <section className="wl-page-insights__section" aria-labelledby="form">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="form">{words.title}</h2></div>
      <ChartKey signs={signs} />
      <ul className="wl-page-insights-form__rows" data-v="ins.form">
        {rows.map(({ id, before, value, after, tag, ...tape }) => (
          <li key={id}><FormTape {...tape}>{before}{value && <> <b>{value}</b></>}{after}{tag && <> <Tag>{tag}</Tag></>}</FormTape></li>
        ))}
      </ul>
    </section>
  );
}
