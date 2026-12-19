import type { AlsoRow, Screen } from '../flightScreen.ts';
import { Icon } from './Icon.tsx';

const stateIcons = { ok: 'ok', waiting: 'hourglass', 'needs-you': 'mismatch' };

const Rows = ({ rows }: { rows: AlsoRow[] }) => rows.map((row) => (
  <div className="wp-also__row" data-state={row.state} key={row.key}>
    <dt><Icon name={row.icon} />{row.label}</dt>
    <dd>
      {row.status
        ? <span className="wp-also__state" data-status={row.status}><Icon name={stateIcons[row.status]} />{row.value}</span>
        : row.value}
      {row.state === 'plan' && <span className="wp-vital__flag">plan</span>}
      {row.note && <span className="wp-also__note">{row.note}</span>}
    </dd>
  </div>
));

export function AlsoList({ also }: { also: Screen['also'] }) {
  if (!also) return null;
  if ('rows' in also) return <dl className="wp-also wp-only-wide" aria-label={also.label}><Rows rows={also.rows} /></dl>;
  return (
    <div className="wp-also-group wp-only-wide">
      {also.groups.map((group, i) => (
        <section aria-labelledby={`also-${i}`} key={group.title}>
          <h2 className="wp-also__title" id={`also-${i}`}><Icon name={group.icon} />{group.title}</h2>
          <dl className="wp-also wp-also--col"><Rows rows={group.rows} /></dl>
        </section>
      ))}
    </div>
  );
}
