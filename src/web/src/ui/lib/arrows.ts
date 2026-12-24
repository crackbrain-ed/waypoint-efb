import type { KeyboardEvent } from 'react';

/** An arrow, Home or End on one of a row of things moves the focus along the row, past the end to the start. Gives where it went. */
export function along(e: KeyboardEvent<HTMLElement>, all: string): HTMLElement | undefined {
  const back = ['ArrowLeft', 'ArrowUp', 'End'].includes(e.key);
  if (!back && !['ArrowRight', 'ArrowDown', 'Home'].includes(e.key)) return;
  const here = e.target as HTMLElement, row = [...e.currentTarget.querySelectorAll<HTMLElement>(all)].filter((one) => !one.matches(':disabled'));
  if (!row.includes(here)) return;
  e.preventDefault();
  if (back) row.reverse();
  // From here on in that direction; Home and End begin at the end of the row.
  const further = e.key.startsWith('Arrow') && row.find((one) => here.compareDocumentPosition(one) & (back ? 2 : 4));
  const to = further || row[0];
  to?.focus();
  return to;
}
