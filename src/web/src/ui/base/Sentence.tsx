import { useState, type ReactNode } from 'react';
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
  /** What kind of state it is, for who can't see its sign: "Waits", "Failed". */
  state?: string;
  /** What stands under the words, in line with them. */
  under?: ReactNode;
  /** While at work: how much is done, from 0 to 1, and how long it has taken, as "40 s". */
  share?: number;
  time?: string | null;
  /** False: the ring of a working sentence stands, as when the page has lost the core. */
  work?: boolean;
}

/** The same words but for how far or how long: "in about 5 min" and "in about 4 min". Any other figure is something new. */
const without = (words: string) => words.replace(/\d[\d,.:]*(?= (h|min|s|NM)\b)/g, '#');

/** The seconds of a countdown keep the room of two figures: what stands after them stays where it is from 10 to 9. */
const counted = (words: string) => words.split(/(\b\d+)(?= s\.)/).map((part, i) => (i % 2 ? <span className="wl-sentence__count" key={i}>{part}</span> : part));

/**
 * The one sentence of a stage: what is happening, what is asked, what went wrong. A screen reader hears it when it changes, a
 * failure at once, and not again because a minute has passed. It is spoken from two hidden parts whose way of speaking never
 * changes, so new words are never written into a part that is still silent or still only polite.
 */
export function Sentence({ tone = 'plain', children, icon, app, second, tag, state, under, share, time, work = true }: SentenceProps) {
  const words = [tag ?? state, children, second].filter(Boolean).join(' '), failed = tone === 'failed', about = `${tone} ${without(words)}`;
  const [said, setSaid] = useState({ about, words });
  if (said.about !== about) setSaid({ about, words });
  return (
    <p className="wl-sentence" data-tone={tone} data-align="left" data-under={under ? true : undefined}>
      <span className="wl-said" role="status" aria-live="polite">{failed ? '' : said.words}</span>
      <span className="wl-said" role="alert" aria-live="assertive">{failed ? said.words : ''}</span>
      {tag && <><Tag tone={tone === 'turn' ? 'turn' : tone === 'caution' ? 'caution' : 'plain'}>{tag}</Tag> </>}
      {(icon || app) && <span className="wl-sentence__sign">{tone === 'working' && icon ? <WorkingRing icon={icon} app={app} work={work} share={share} /> : app ? <AppIcon id={app} state={tone === 'failed' ? 'failed' : undefined} /> : <Icon name={icon!} />}</span>}
      <span className="wl-sentence__words">{icon === 'timer' ? counted(children) : children}{second && <> <span className="wl-sentence__second">{second}</span></>}{under}</span>
      {time && <> <span className="wl-sentence__time">{time}</span></>}
    </p>
  );
}
