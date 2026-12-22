import { useState } from 'react';
import type { SectorCardView } from '../sectorWeather.ts';
import type { WeatherCardView, WeatherRow } from '../weatherWords.ts';
import { formatNumber } from '../viewModel.ts';
import { Icon } from './Icon.tsx';

const covers: Record<string, string> = { FEW: 'few', SCT: 'broken', BKN: 'broken', OVC: 'overcast', VV: 'overcast' };
const names: Record<string, string> = { FEW: 'few', SCT: 'scattered', BKN: 'broken', OVC: 'overcast', VV: 'sky hidden' };

/** The cloud layers over the ground, each at its height. */
function Sky({ layers }: { layers: WeatherCardView['sky'] }) {
  const top = Math.max(5000, ...layers.map((l) => l.baseFt));
  // Layers close to each other keep their words apart.
  let last = Infinity;
  const drawn = layers.map((l) => {
    const y = 78 - (l.baseFt * 64) / top;
    const label = Math.min(y, last - 14);
    last = label;
    return { ...l, y, label };
  });
  return (
    <svg className="ol-wx__sky" role="img" aria-label={`Cloud layers: ${layers.map((l) => `${names[l.cover] ?? l.cover} at ${formatNumber(l.baseFt)} ft`).join(', ')}`}
      width="136" height="88" viewBox="0 0 136 88" focusable="false">
      <line className="ol-g-ground" x1="0" y1="82" x2="136" y2="82" />
      {drawn.map((l, i) => (
        <g key={i}>
          <line className="ol-g-cloud" data-kind={covers[l.cover] ?? 'broken'} x1="78" y1={l.y} x2="132" y2={l.y} />
          <text className="ol-g-t ol-g-mono" x="66" y={l.label + 4} textAnchor="end">{formatNumber(l.baseFt)} ft</text>
        </g>
      ))}
    </svg>
  );
}

const Rows = ({ rows }: { rows: WeatherRow[] }) => <ul className="ol-wx__rows">{rows.map((r) => <li key={r.key}><Icon name={r.icon} /><span>{r.text}</span></li>)}</ul>;

/** The weather of the part being flown: the sim's at the aircraft, the plan's ahead, and the warnings on the way. */
export function SectorCard({ card }: { card: SectorCardView }) {
  return (
    <section className="ol-box ol-wx">
      <h2 className="ol-box__title"><Icon name="cloud" />On this sector{card.until && <span className="ol-wx__src">{card.until}</span>}</h2>
      <ul className="ol-rows ol-rows1" aria-label="On this sector">
        {card.rows.map((r) => (
          <li key={r.key} data-state={r.state}>
            <span className="ol-rows__k"><Icon name={r.icon} />{r.label}</span>
            <b>{r.value}{r.value && ' '}{r.source && <small>{r.source}</small>}{r.source && r.flag && ' '}{r.flag && <span className="wp-vital__flag">{r.flag}</span>}</b>
          </li>
        ))}
      </ul>
      {card.more && <p className="ol-read">{card.more}</p>}
      {card.lines.length > 0 && (
        <ul className="ol-wx__rows ol-wx__warned">
          {card.lines.map((l, i) => <li key={i} data-warn={l.strong ? '' : undefined}><Icon name={l.icon} /><span>{l.strong && <b>{l.strong}</b>}{l.text}</span></li>)}
        </ul>
      )}
      {card.foot && <p className="ol-read">{card.foot}</p>}
    </section>
  );
}

/** One airport's weather in words, where it comes from, and the report itself a press away. */
export function WeatherCard({ card }: { card: WeatherCardView }) {
  const [shown, setShown] = useState(false);
  return (
    <section className="ol-box ol-wx">
      <h2 className="ol-box__title">
        <Icon name="cloud" />{card.title}
        {card.source && (
          <span className="ol-wx__src">
            {card.letter && <span className={card.was ? 'wp-changed' : undefined} data-changed={card.was ? '' : undefined}><span className="ol-wx__letter" aria-hidden="true">{card.letter}</span></span>}
            {card.was && <span className="ol-wx__was">was {card.was}</span>}
            {card.source}
          </span>
        )}
      </h2>
      {card.none ? (
        <>
          <p className="ol-wx__none"><Icon name="unknown" />{card.none.title}</p>
          {card.none.why && <p className="ol-read">{card.none.why}</p>}
        </>
      ) : (
        <>
          <div className="ol-wx__body">
            <Rows rows={card.rows} />
            {card.sky.length > 0 && <Sky layers={card.sky} />}
          </div>
          {card.more.length > 0 && <Rows rows={card.more} />}
        </>
      )}
      {(card.differs || card.original) && (
        <p className="ol-wx__foot">
          {card.differs ? <span className="ol-wx__differs"><Icon name="info" />{card.differs}</span> : <span />}
          {card.original && <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={shown} onClick={() => setShown(!shown)}>{card.originalName}</button>}
        </p>
      )}
      {shown && card.original && <p className="ol-wx__text">{card.original}</p>}
    </section>
  );
}
