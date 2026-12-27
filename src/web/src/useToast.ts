import { createContext, useState } from 'react';

/** No icon where the title says it all, as "Copied" does. `lasting`: a text to read, as Toast says it. */
export interface ToastText { title: string; body: string; icon?: string; lasting?: boolean }

/** Shows a toast over whatever page is open. */
export const ToastContext = createContext<(next: ToastText) => void>(() => {});

/** One toast at a time: the newest wins. What draws it counts its time by itself and says when it is over. */
export function useToast() {
  const [toast, setToast] = useState<ToastText | null>(null), hide = () => setToast(null);
  // Its own object each time, so that the same words again stay for their whole time.
  return { toast, show: (next: ToastText) => setToast({ ...next }), hide };
}
