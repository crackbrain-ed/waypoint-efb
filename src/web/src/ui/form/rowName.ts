import { createContext, useContext } from 'react';

/** The ids of a row's label and of the sentences under it, for the control in the row. */
export const RowName = createContext<{ label: string; notes: string } | null>(null);

/** How a control is called: by its own label, or by the row it stands in. */
export function useName(label: string | undefined) {
  const row = useContext(RowName);
  return { 'aria-label': label, 'aria-labelledby': label === undefined ? row?.label : undefined, 'aria-describedby': row?.notes };
}
