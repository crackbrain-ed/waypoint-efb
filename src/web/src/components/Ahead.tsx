import type { AheadItem } from '../flightScreen.ts';
import { Icon } from './Icon.tsx';

/** What is ahead: with a plan its list, without one a line saying so. */
export function Ahead({ text, items = [] }: { text: string | null; items?: AheadItem[] }) {
  return (
    <section className="wp-ahead" aria-labelledby="ahead-title">
      <h2 className="wp-ahead__title" id="ahead-title"><Icon name="route" />Ahead</h2>
      {items.length === 0 ? <p className="wp-wx__note">{text}</p> : (
        <ol className="wp-ahead__list">
          {items.map((item, i) => (
            <li className="wp-ahead__item" data-next={i === 0 ? '' : undefined} key={item.name}>
              <span className="wp-ahead__icon"><Icon name={item.icon} size={i === 0 ? 'md' : undefined} /></span>
              <span className="wp-ahead__text">
                <span className="wp-ahead__name">{item.name}</span>
                <span className="wp-ahead__note">{item.note}</span>
              </span>
              {item.when && <span className="wp-ahead__when">{item.when}{item.min && <span className="wp-ahead__min">{item.min}</span>}</span>}
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
