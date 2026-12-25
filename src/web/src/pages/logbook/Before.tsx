// A part of the Logbook that has no new page yet: today's, under the new tabs. It has its own styles, so it stands beside the new ones.
import { useState, type ReactNode } from 'react';
import type { Book, InsightsCalls } from '../../book.ts';
import './before.css';

export function Before({ today, calls, tabs, panel, label }: { today: Book['today']; calls: () => Partial<InsightsCalls>; tabs: ReactNode; panel: string; label: string }) {
  // One set for as long as it stands: its first read gets the view that is here.
  const [own] = useState(calls);
  return (
    <div className="wl-page-logbook__before">
      <div className="wl-root wl-page-logbook__before-tabs">{tabs}</div>
      <div className="wl-page-logbook__before-part" id={panel} role="tabpanel" aria-labelledby={label}>{today(own)}</div>
    </div>
  );
}
