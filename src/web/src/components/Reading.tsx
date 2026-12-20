import type { ReactNode } from 'react';
import { readingWords, type ReadingId } from '../reading.ts';

/** The ring of the reading sign. Never alone: the words stand beside it. */
export const Ring = () => <span className="wp-reading__ring" aria-hidden="true" />;

/** A polite status line that takes the ring while wayPoint `reads`: the line stays, so what came of the read is told too. */
export function Status({ reads, className, as: Tag = 'p', children }: { reads?: boolean; className?: string; as?: 'p' | 'span'; children: ReactNode }) {
  return <Tag className={[className, reads && 'wp-reading'].filter(Boolean).join(' ') || undefined} role="status">{reads && <Ring />}<span>{children}</span></Tag>;
}

/** The reading sign: a small ring with words, only while a read runs. `inside` a button or a status line it is the ring and the words alone. */
export function Reading({ id, of, inside }: { id: ReadingId; of?: string | null; inside?: boolean }) {
  const words = readingWords(id, of);
  return inside ? <><Ring />{words}</> : <Status reads>{words}</Status>;
}
