import { useId, useRef, useState } from 'react';
import { Icon } from '../base/Icon.tsx';

export interface HowMeasuredProps {
  /** The link: "How measured", "How scored". */
  label: string;
  /** What is measured: the name of what opens. */
  title: string;
  measure: { source: string; age?: string; stale?: boolean; method: string; footer?: string };
  /** The names of the three facts. */
  words: { source: string; age: string; method: string };
  press: string;
}

/** A quiet link to where a figure comes from. It opens under the link; a second press or Escape closes it. */
export function HowMeasured({ label, title, measure, words, press }: HowMeasuredProps) {
  const [open, setOpen] = useState(false), id = useId(), link = useRef<HTMLButtonElement>(null);
  const facts = [{ name: words.source, text: measure.source }, ...(measure.age ? [{ name: words.age, text: measure.age, stale: measure.stale }] : []), { name: words.method, text: measure.method }];
  return (
    <div onKeyDown={(e) => { if (e.key === 'Escape' && open) { e.stopPropagation(); setOpen(false); link.current?.focus(); } }}>
      <button type="button" className="wl-how-measured" ref={link} aria-expanded={open} aria-controls={id} data-press={press} onClick={() => setOpen(!open)}>{label}</button>
      <div className="wl-how-measured__sheet" id={id} role="region" aria-label={title} hidden={!open}>
        <p className="wl-how-measured__title">{title}</p>
        <dl>
          {facts.map((f) => (
            <div key={f.name}>
              <dt className="wl-how-measured__name">{f.name}</dt>
              <dd className="wl-how-measured__text">{'stale' in f && f.stale && <Icon name="stale" size={18} />}{f.text}</dd>
            </div>
          ))}
        </dl>
        {measure.footer && <p className="wl-how-measured__name">{measure.footer}</p>}
      </div>
    </div>
  );
}
