import { useEffect, useState } from 'react';

/** The time now, once a second: the clock of a locked page, which has no snapshot to read it from. */
export function useSecond(): string {
  const [now, setNow] = useState(() => new Date().toISOString());
  useEffect(() => {
    const tick = window.setInterval(() => setNow(new Date().toISOString()), 1000);
    return () => window.clearInterval(tick);
  }, []);
  return now;
}
