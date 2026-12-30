import { useLayoutEffect, useRef, type RefObject } from 'react';

/** Each row of one block takes as much room as the row of the same name beside it: where the words of one need a second line, the other has it free. */
export function levelRows(blocks: readonly Element[]): void {
  const rows = blocks.map((b) => new Map([...b.querySelectorAll<HTMLElement>('[data-row]')].map((r) => [r.dataset.row, r])));
  for (const block of rows) for (const row of block.values()) row.style.marginBottom = '';
  const highest = new Map<string | undefined, number>(), own = rows.map((block) => new Map([...block].map(([name, row]) => {
    highest.set(name, Math.max(highest.get(name) ?? 0, row.offsetHeight));
    return [name, row.offsetHeight];
  })));
  rows.forEach((block, i) => block.forEach((row, name) => { const less = highest.get(name)! - own[i].get(name)!; if (less) row.style.marginBottom = `${less}px`; }));
}

/** Keeps the rows of the blocks beside the first one level: with every drawing, another window, and once the letters are there. */
export function useLevelRows(): RefObject<HTMLElement | null> {
  const first = useRef<HTMLElement>(null), level = useRef(() => { const beside = first.current?.parentElement?.children; if (beside) levelRows([...beside].filter((e) => e.className === first.current!.className)); });
  useLayoutEffect(() => level.current());
  useLayoutEffect(() => {
    const again = level.current, letters = document.fonts;
    window.addEventListener('resize', again);
    letters?.addEventListener?.('loadingdone', again);
    return () => { window.removeEventListener('resize', again); letters?.removeEventListener?.('loadingdone', again); };
  }, []);
  return first;
}
