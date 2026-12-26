import { createContext, useEffect, useState } from 'react';

/** No icon where the title says it all, as "Copied" does. */
export interface ToastText { title: string; body: string; icon?: string }

/** Shows a toast over whatever page is open. */
export const ToastContext = createContext<(next: ToastText) => void>(() => {});

/** One toast at a time, for 4 s: the newest wins. Not `timed`: what draws it counts by itself and says when it is over. */
export function useToast(timed = true) {
  const [toast, setToast] = useState<ToastText | null>(null), hide = () => setToast(null);
  useEffect(() => {
    if (!toast || !timed) return;
    const timer = setTimeout(hide, 4000);
    return () => clearTimeout(timer);
  }, [toast, timed]);
  // Its own object each time, so that the same words again stay for their whole time.
  return { toast, show: (next: ToastText) => setToast({ ...next }), hide };
}
