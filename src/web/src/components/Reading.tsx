import type { ReactNode } from 'react';
import { readingWords, type ReadingId } from '../reading.ts';
import { Icon } from './Icon.tsx';

/** The ring of the reading sign. Never alone: the words stand beside it. */
export const Ring = () => <span className="wp-reading__ring" aria-hidden="true" />;

/**
 * A polite status line that takes the ring while wayPoint `reads`, in place of its `icon`. Where it stays mounted before and after
 * the read, what came of the read is told too. One whose words `tick` is not read out.
 */
export function Status({ reads, icon, ticks, className, as: Tag = 'p', children }: {
  reads?: boolean; icon?: string | null; ticks?: boolean; className?: string; as?: 'p' | 'span'; children: ReactNode;
}) {
  return (
    <Tag className={[className, reads && 'wp-reading'].filter(Boolean).join(' ') || undefined} role="status" aria-live={ticks ? 'off' : undefined}>
      {reads ? <><Ring /><span>{children}</span></> : <>{icon && <Icon name={icon} />}{children}</>}
    </Tag>
  );
}

/** The reading sign: a small ring with words, only while a read runs. `inside` a button or a status line it is the ring and the words alone. */
export function Reading({ id, of, inside }: { id: ReadingId; of?: string | null; inside?: boolean }) {
  const words = readingWords(id, of);
  return inside ? <><Ring />{words}</> : <Status reads>{words}</Status>;
}
