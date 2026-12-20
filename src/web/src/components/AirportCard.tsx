import type { ReactNode } from 'react';
import type { AirportCard as Card } from '../network.ts';
import { Icon } from './Icon.tsx';
import { AirportName } from './AirportSuggest.tsx';

/** An airport as VATSIM's data has it: no name, time, weather or art, which wayPoint doesn't read. The children say when. */
export function AirportCard({ card, children }: { card: Card; children?: ReactNode }) {
  return (
    <article className="wp-city-card" aria-label={`${card.kind}, ${card.code}`}>
      <div className="wp-city-card__body">
        <div className="wp-city-card__head">
          <p className="wp-city-card__kind"><Icon name={card.icon} />{card.kind}</p>
        </div>
        <div className="wp-city-card__facts">
          <span className="wp-airport"><span className="wp-airport__code">{card.code}</span><AirportName code={card.code} /></span>
        </div>
        <div className="wp-city-card__wx">
          <p className="wp-wx__head"><Icon name="radio-tower" />{card.head}</p>
          {card.notes.map((note) => <p className="wp-wx__note" key={note}>{note}</p>)}
          {children}
        </div>
      </div>
    </article>
  );
}
