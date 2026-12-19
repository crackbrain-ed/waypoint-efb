import { createContext, useRef, useState } from 'react';
import type { ToastText } from './components/Toast.tsx';

/** Shows a toast over whatever page is open. */
export const ToastContext = createContext<(next: ToastText) => void>(() => {});

/** One toast at a time, for 4 s: the newest wins. */
export function useToast() {
  const [toast, setToast] = useState<ToastText | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const hide = () => {
    clearTimeout(timer.current);
    setToast(null);
  };
  const show = (next: ToastText) => {
    setToast(next);
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setToast(null), 4000);
  };
  return { toast, show, hide };
}
