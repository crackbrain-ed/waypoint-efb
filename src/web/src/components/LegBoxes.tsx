import type { AlsoRow } from '../flightScreen.ts';
import type { AtcBox as Atc } from '../openLeg.ts';
import { Icon } from './Icon.tsx';

/** The smaller figures of the stage. */
export function AlsoBox({ rows }: { rows: AlsoRow[] }) {
  return (
    <section className="ol-box">
      <h2 className="ol-box__title"><Icon name="list" />Also</h2>
      <ul className="ol-rows" aria-label="Also">
        {rows.map((r) => (
          <li key={r.key} data-state={r.state}>
            <span className="ol-rows__k"><Icon name={r.icon} />{r.label}</span>
            <b>{r.value}{r.note && <> <small>{r.note}</small></>}{r.state === 'plan' && <> <span className="wp-vital__flag">plan</span></>}</b>
          </li>
        ))}
      </ul>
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
