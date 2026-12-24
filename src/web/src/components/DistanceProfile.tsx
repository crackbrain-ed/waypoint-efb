// Altitude over distance: the flown line, the plan and the real flight, each along its own path.
import { path, totalOf } from '../ui/lib/distanceProfile.ts';
import type { RealDebrief } from '../state.ts';
import { Figure, lineKey } from './Chart.tsx';

export function DistanceProfile({ profile }: { profile: NonNullable<RealDebrief['profile']> }) {
  const total = totalOf(profile.flown, profile.plan, profile.real);
  const lines: { kind: 'flown' | 'plan' | 'real'; label: string; d: string }[] = [
    { kind: 'plan' as const, label: 'The plan', d: path(profile.plan, total) },
    { kind: 'real' as const, label: 'The real flight', d: path(profile.real, total) },
    { kind: 'flown' as const, label: 'Your flight', d: path(profile.flown, total) },
  ].filter((line) => line.d !== '');
  return (
    <Figure label="Altitude over distance: your flight, the plan and the real flight" size=" wp-chart--lg" keys={lines.map((l) => ({ label: l.label, swatch: lineKey(l.kind) }))}
      caption={`Distance along each line, up to ${Math.round(total)} nm.`}>
      <svg className="wp-chart__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
        {lines.map((l) => <path className="wp-chart__line" data-kind={l.kind} d={l.d} key={l.kind} vectorEffect="non-scaling-stroke" />)}
      </svg>
    </Figure>
  );
}
