import type { ReactNode } from 'react';

/** One state of a component, under its name. */
export function State({ name, children }: { name: string; children: ReactNode }) {
  return (
    <section className="g-state">
      <h3>{name}</h3>
      <div className="g-show">{children}</div>
    </section>
  );
}
