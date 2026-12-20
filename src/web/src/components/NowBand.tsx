import { useEffect, useRef, useState } from 'react';
import { changes } from '../changed.ts';
import type { Vital } from '../flightScreen.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { Measure } from './Measure.tsx';
import { Reading } from './Reading.tsx';
import { Tip } from './Tip.tsx';
import { tips } from '../tips.ts';

export function Value({ parts }: { parts: Vital['value'] }) {
  return parts?.map((part, i) => [part.text, part.unit && <span className="wp-vital__unit" key={i}>{part.unit}</span>]);
}

/** --motion-changed-hold + --motion-changed-fade (design-system/tokens.css): how long a changed value is marked. */
export const CHANGED_MS = 2600;

/** The vitals that changed from one known value to another, with what they were, for as long as the mark lasts. */
export function useChanged(vitals: Vital[]): ReadonlyMap<string, { was: string }> {
  const before = useRef<Vital[] | null>(null);
  const timers = useRef(new Map<string, ReturnType<typeof setTimeout>>());
  const [marked, setMarked] = useState<ReadonlyMap<string, { was: string }>>(new Map());
  useEffect(() => {
    const found = changes(before.current, vitals);
    before.current = vitals;
    if (found.size === 0) return;
    setMarked((now) => new Map([...now, ...found]));
    for (const key of found.keys()) {
      clearTimeout(timers.current.get(key));
      timers.current.set(key, setTimeout(() => {
        timers.current.delete(key);
        setMarked((now) => { const next = new Map(now); next.delete(key); return next; });
      }, CHANGED_MS));
    }
  }, [vitals]);
  useEffect(() => () => timers.current.forEach(clearTimeout), []);
  return marked;
}

export function VitalBox({ vital, lead, alignEnd, changed }: { vital: Vital; lead?: boolean; alignEnd?: boolean; changed?: { was: string } }) {
  const popups = usePopup();
  const id = `measure-${vital.key}`;
  return (
    <div className={lead ? 'wp-vital wp-vital--lead' : 'wp-vital'} data-state={vital.state === 'ok' ? undefined : vital.state}
      data-tone={vital.tone}>
      <span className="wp-anchor">
        <button type="button" className="wp-vital__main" aria-expanded={popups.open === id} aria-controls={id} onClick={() => popups.toggle(id)}>
          <span className="wp-vital__label"><Icon name={vital.icon} />{vital.label}</span>
          {(vital.value || vital.flag) && (
            <span className={vital.words && vital.value ? 'wp-vital__value wp-vital__value--words' : 'wp-vital__value'}>
              {changed ? <span className="wp-changed" data-changed=""><Value parts={vital.value} /></span> : <Value parts={vital.value} />}
              {changed && <span className="wp-changed__was">was {changed.was}</span>}
              {vital.flag && (
                <span className="wp-vital__flag">{vital.state !== 'plan' && <Icon name={vital.state === 'unknown' ? 'unknown' : 'stale'} />}{vital.flag}</span>
              )}
            </span>
          )}
          <span className="wp-visually-hidden">. How measured</span>
        </button>
        <Measure id={id} title={vital.label} measure={vital.measure} alignEnd={alignEnd} />
      </span>
      {vital.also && <p className="wp-vital__also">{vital.also}{vital.key === 'offBlocks' && <Tip id="tip-countdown" about="the countdown to off blocks">{tips.countdown}</Tip>}</p>}
      {vital.reading && <Reading id={vital.reading} />}
      {vital.plan && <p className="wp-vital__plan">{vital.plan}</p>}
    </div>
  );
}

export function NowBand({ vitals }: { vitals: Vital[] }) {
  // The popovers of the last vitals open to the left, or they would leave the board.
  const from = vitals.length >= 5 ? 3 : 2;
  const marked = useChanged(vitals);
  return (
    <section className="wp-now-band" aria-label="Now">
      {vitals.map((vital, i) => <VitalBox vital={vital} lead={i === 0} alignEnd={vitals.length > 3 && i >= from} key={vital.key} changed={marked.get(vital.key)} />)}
    </section>
  );
}
