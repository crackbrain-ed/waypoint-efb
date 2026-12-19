import type { Milestone } from '../score.ts';
import { Icon } from './Icon.tsx';

export function FirstFlight({ sub, lines }: { sub: string; lines: Milestone[] }) {
  return (
    <section className="wp-panel" aria-labelledby="first-title">
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id="first-title"><Icon name="award" />Your first flight with wayPoint</h2>
          <p className="wp-panel__sub">{sub}</p>
        </div>
      </header>
      <ul className="wp-milestones">
        {lines.map((line) => (
          <li className="wp-milestone" data-state={line.next ? 'next' : undefined} key={line.name}>
            <span className="wp-icon-tile wp-icon-tile--lg" data-tint={line.tint}><Icon name={line.icon} /></span>
            <span className="wp-milestone__text">
              <span className="wp-milestone__name">{line.name}</span>
              <span className="wp-milestone__when">{line.when}</span>
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
