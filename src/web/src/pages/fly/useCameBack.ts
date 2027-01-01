// The pilot books at the airline and comes back: the core is told once for each return, and it alone decides whether anything is looked at.
import { useEffect, useRef } from 'react';
import { awaitsReturn } from '../../stage/asks.ts';
import type { PageProps } from '../registry.ts';

export function useCameBack(told: PageProps['told'], place: PageProps['place'], actions: PageProps['actions']): void {
  // Only the PC's own page: the airline's page was opened there, and the sim's tablet would ask before the look.
  const flight = !__TABLET__ && place === 'pc' ? awaitsReturn(told) : null, away = useRef(false);
  useEffect(() => {
    if (!flight) return undefined;
    // The airline's page may have taken the front before this began to listen.
    away.current = document.visibilityState === 'hidden' || !document.hasFocus();
    const left = () => { away.current = true; };
    const back = () => {
      if (document.visibilityState === 'hidden') return left();
      if (!away.current) return undefined;
      away.current = false;
      return void actions.press('dis.back', { flight });
    };
    window.addEventListener('blur', left);
    window.addEventListener('focus', back);
    document.addEventListener('visibilitychange', back);
    return () => { window.removeEventListener('blur', left); window.removeEventListener('focus', back); document.removeEventListener('visibilitychange', back); };
  }, [flight, actions]);
}
