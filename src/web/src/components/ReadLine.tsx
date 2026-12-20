import type { ReactNode } from 'react';
import { readWords } from '../flyModel.ts';
import type { ReadingId } from '../reading.ts';
import { readingWords } from '../reading.ts';
import { Status } from './Reading.tsx';

/**
 * When a service was last read, and the press that reads it again. While it reads, the reading sign stands in the button's
 * place; too early, the core's sentence does until the time comes (`useWait`).
 */
export function ReadLine({ who, readAt, now, read, reads, of, wait, name, again, words = 'Read again', children }: {
  who?: string; readAt?: string | null; now: string;
  /** What stands for the time where it is not `readAt`. */
  read?: { words: string; old: boolean } | null;
  reads?: ReadingId | false | null; of?: string | null; wait?: string | null;
  /** What the button reads, where the line alone does not say it. */
  name?: string; again?: (() => void) | null; words?: string; children?: ReactNode;
}) {
  const last = read ?? (readAt ? readWords(readAt, now) : null);
  return (
    <p className="wp-read-line">
      {who && <span className="wp-read-line__who">{who}:</span>}
      {last && <span data-old={last.old || undefined}>{last.words}</span>}
      {reads ? <Status reads as="span">{readingWords(reads, of)}</Status>
        : wait ? <span className="wp-read-line__wait" role="status">{wait}</span>
          : again && <button type="button" className="wp-read-line__again" aria-label={name && `${words}: ${name}`} onClick={again}>{words}</button>}
      {children}
    </p>
  );
}
