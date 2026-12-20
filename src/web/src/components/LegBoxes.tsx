import type { AheadItem, AlsoRow } from '../flightScreen.ts';
import type { AtcBox as Atc } from '../openLeg.ts';
import { Icon } from './Icon.tsx';

/** `tight`: in the place of the brief's lines. */
export function Rows({ rows, label, tight }: { rows: AlsoRow[]; label: string; tight?: boolean }) {
  return (
    <ul className={tight ? 'ol-rows ol-rows1 ol-swap' : 'ol-rows'} aria-label={label}>
      {rows.map((r) => (
        <li key={r.key} data-state={r.state} data-warn={r.warn ? '' : undefined}>
          <span className="ol-rows__k"><Icon name={r.icon} />{r.label}</span>
          <b>{r.value}{r.note && <> <small>{r.note}</small></>}{r.state === 'plan' && <> <span className="wp-vital__flag">plan</span></>}</b>
        </li>
      ))}
    </ul>
  );
}

/** The smaller figures of the stage. */
export function AlsoBox({ rows }: { rows: AlsoRow[] }) {
  return (
    <section className="ol-box">
      <h2 className="ol-box__title"><Icon name="list" />Also</h2>
      <Rows rows={rows} label="Also" />
    </section>
  );
}

/** The next waypoints in the climb; from cruise on the picture shows them. */
export function RouteBox({ items }: { items: AheadItem[] }) {
  return (
    <section className="ol-box">
      <h2 className="ol-box__title"><Icon name="route" />Route ahead</h2>
      <ol className="wp-ahead__list" aria-label="Route ahead">
        {items.map((item) => (
          <li className="wp-ahead__item" key={item.name}>
            <span className="wp-ahead__icon"><Icon name={item.icon} /></span>
            <span className="wp-ahead__text"><span className="wp-ahead__name">{item.name}</span><span className="wp-ahead__note">{item.note}</span></span>
            <span className="wp-ahead__when">{item.when}{item.min && <span className="wp-ahead__min">{item.min}</span>}</span>
          </li>
        ))}
      </ol>
    </section>
  );
}

/** Who is online where it matters now. The names are VATSIM's, drawn as text. */
export function AtcBox({ atc }: { atc: Atc }) {
  return (
    <section className="ol-box">
      <h2 className="ol-box__title"><Icon name="headset" />ATC online</h2>
      {atc.rows.length > 0 && (
        <ul className="ol-rows" aria-label="ATC online">
          {atc.rows.map((r) => <li key={`${r.name} ${r.frequency}`}><span><strong>{r.name}</strong>{r.note && ` · ${r.note}`}</span><b>{r.frequency}</b></li>)}
        </ul>
      )}
      {atc.empty && <p className="wp-wx__note">{atc.empty}</p>}
      {atc.foot && <p className="ol-read">{atc.foot}</p>}
    </section>
  );
}
