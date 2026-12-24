import { shareOf } from '../lib/chart.ts';

/** A goal with an end: how much of it is done, from 0 to 1, and in words what is left. */
export function Progress({ name, left, share }: { name: string; left: string; share: number }) {
  return (
    <div className="wl-progress">
      <span>{name}</span>{' '}
      <span className="wl-progress__left">{left}</span>
      <span className="wl-progress__bar" aria-hidden="true"><span className="wl-progress__share" style={{ width: `${+(shareOf(share) * 100).toFixed(2)}%` }} /></span>
    </div>
  );
}
