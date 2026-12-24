import { useState } from 'react';
import { AppIcon } from './AppIcon.tsx';
import { Icon } from './Icon.tsx';
import { Tag } from './Tag.tsx';
import { WorkingRing } from './WorkingRing.tsx';

export interface SentenceProps {
  tone?: 'plain' | 'working' | 'turn' | 'caution' | 'failed';
  /** The words. Always text. */
  children: string;
  icon?: string | null;
  /** The sign of the app it is about, in place of `icon`. */
  app?: string;
  /** What to do about it. */
  second?: string;
  /** "Your turn", before the sign. */
  tag?: string;
  /** While at work: how much is done, from 0 to 1, and how long it has taken, as "40 s". */
  share?: number;
  time?: string | null;
  /** False: the ring of a working sentence stands, as when the page has lost the core. */
  work?: boolean;
}

/** The same words but for how far or how long: "in about 5 min" and "in about 4 min". Any other figure is something new. */
const without = (words: string) => words.replace(/\d[\d,.:]*(?= (h|min|s|nm)\b)/g, '#');

/**
 * The one sentence of a stage: what is happening, what is asked, what went wrong. A screen reader hears it when it changes, a
 * failure at once, and not again because a minute has passed.
 */
export function Sentence({ tone = 'plain', children, icon, app, second, tag, share, time, work = true }: SentenceProps) {
  const words = [tone, tag, children, second].join('\n');
  const [said, setSaid] = useState({ words, quiet: false });
  if (said.words !== words) setSaid({ words, quiet: without(said.words) === without(words) });
  const live = said.quiet ? 'off' : tone === 'failed' ? 'assertive' : 'polite';
  return (
    <p className="wl-sentence" data-tone={tone} role="status" aria-live={live}>
      {tag && <><Tag tone={tone === 'turn' ? 'turn' : tone === 'caution' ? 'caution' : 'plain'}>{tag}</Tag> </>}
      {tone === 'working' && icon ? <WorkingRing icon={icon} work={work} share={share} /> : app ? <AppIcon id={app} state={tone === 'failed' ? 'failed' : undefined} /> : icon && <Icon name={icon} />}
      <span className="wl-sentence__words">{children}{second && <> <span className="wl-sentence__second">{second}</span></>}</span>
      {time && <> <span className="wl-sentence__time" role="timer" aria-live="off">{time}</span></>}
    </p>
  );
}
