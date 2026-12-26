import { useRef, useState } from 'react';
import { Icon } from '../base/Icon.tsx';
import { Popover } from '../overlay/Popover.tsx';

export interface HowMeasuredProps {
  /** The link: "How measured", "How scored". */
  label: string;
  /** What is measured: the name of what opens. */
  title: string;
  measure: { source: string; age?: string; stale?: boolean; method: string; footer?: string };
  /** The names of the three facts. */
  words: { source: string; age: string; method: string };
  /** The word on the close button a phone has. */
  close: string;
  press: string;
}

/** Where a figure comes from. For what opens from another control than the link: a figure that is pressed. */
export function Measures({ measure, words }: Pick<HowMeasuredProps, 'measure' | 'words'>) {
  const facts = [{ name: words.source, text: measure.source }, ...(measure.age ? [{ name: words.age, text: measure.age, stale: measure.stale }] : []), { name: words.method, text: measure.method }];
  return (
    <div className="wl-how-measured__sheet">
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
  );
}

/** A quiet link to where a figure comes from. It opens beside the link, on a phone from the lower edge. */
export function HowMeasured({ label, title, measure, words, close, press }: HowMeasuredProps) {
  const [open, setOpen] = useState(false), link = useRef<HTMLButtonElement>(null);
  return (
    <>
      <button type="button" className="wl-how-measured" ref={link} aria-haspopup="dialog" aria-expanded={open} data-press={press} onClick={() => setOpen(!open)}>{label}</button>
      <Popover anchor={link} open={open} onClose={() => setOpen(false)} title={title} heading close={close}>
        <Measures measure={measure} words={words} />
      </Popover>
    </>
  );
}
