import type { AheadItem, Measure } from '../flightScreen.ts';
import { Icon } from './Icon.tsx';
import { HowMeasured } from './Measure.tsx';

/** What is ahead: the ATC online, then with a plan its list, without one a line saying so. */
export function Ahead({ text, items = [], measure }: { text: string | null; items?: AheadItem[]; measure?: Measure }) {
  const first = items.findIndex((item) => !item.atc);
  const title = <h2 className="wp-ahead__title" id="ahead-title"><Icon name="route" />Ahead</h2>;
  return (
    <section className="wp-ahead" aria-labelledby="ahead-title">
      {measure ? <div className="wp-ahead__head">{title}<HowMeasured id="measure-atc" title="ATC ahead" measure={measure} /></div> : title}
      {items.length > 0 && (
        <ol className="wp-ahead__list">
          {items.map((item, i) => (
            <li className="wp-ahead__item" data-atc={item.atc ? '' : undefined} data-next={i === first ? '' : undefined} key={item.name || item.note}>
              <span className="wp-ahead__icon"><Icon name={item.icon} size={i === first ? 'md' : undefined} /></span>
              <span className="wp-ahead__text">
                {item.name && <span className="wp-ahead__name">{item.name}</span>}
                <span className="wp-ahead__note">{item.note}</span>
              </span>
              {item.when && <span className="wp-ahead__when">{item.when}{item.min && <span className="wp-ahead__min">{item.min}</span>}</span>}
            </li>
          ))}
        </ol>
      )}
      {(text || items.length === 0) && <p className="wp-wx__note">{text}</p>}
    </section>
  );
}
