import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';

/** The one frame of the bar, directly under the header of the debrief and the flows. */
export function BarFrame({ children, quiet }: { children: ReactNode; quiet?: boolean }) {
  return <footer className="wp-app__bar wp-action-bar" role="region" aria-label="Next" data-quiet={quiet ? '' : undefined}>{children}</footer>;
}

/** One thing said and its presses. */
export function NextBar({ icon, title, line, children }: { icon: string; title: string; line: string; children?: ReactNode }) {
  return (
    <BarFrame>
      <section className="wp-ask">
        <span className="wp-icon-tile wp-ask__tile" data-tint="azure"><Icon name={icon} /></span>
        <div className="wp-ask__body">
          <h2 className="wp-ask__title">{title}</h2>
          <p className="wp-ask__line"><span>{line}</span></p>
        </div>
        <div className="wp-ask__actions">{children}</div>
      </section>
    </BarFrame>
  );
}
