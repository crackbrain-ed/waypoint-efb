import { Tag } from '../base/Tag.tsx';
import { ChartKey, type Signs } from '../data/Chart.tsx';
import { FormTape, type FormTapeProps } from '../data/FormTape.tsx';

/** The form, from data that was worked out once. The tests of the scenes that draw it hold it to the page. */
export interface FormData {
  form: { title: string; signs: Signs; rows: (Omit<FormTapeProps, 'children'> & { id: string; before: string; value: string; after: string; tag?: string })[] };
}

export const FormPart = ({ title, signs, rows }: FormData['form']) => (
  <div className="wl-page-logbook__narrow">
    <section className="wl-page-insights__section" aria-labelledby="form">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="form">{title}</h2></div>
      <ChartKey signs={signs} />
      <ul className="wl-page-insights-form__rows" data-v="ins.form">{rows.map(({ id, before, value, after, tag, ...tape }) => <li key={id}><FormTape {...tape}>{before}{value && <> <b>{value}</b></>}{after}{tag && <> <Tag>{tag}</Tag></>}</FormTape></li>)}</ul>
    </section>
  </div>
);
