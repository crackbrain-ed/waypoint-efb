import { useEffect, useRef } from 'react';
import { along } from '../lib/arrows.ts';

export interface TabsProps {
  tabs: readonly { id: string; text: string }[];
  value: string;
  label: string;
  /** The id of the part of the page they change. That part is a `tabpanel`, named by `tabId(panel, value)`. */
  panel: string;
  press: string;
  onPick: (id: string) => void;
}

/** The id of a tab. */
export const tabId = (panel: string, id: string) => `${panel}-${id}`;

/** The places inside one page. The arrows go along them, Enter opens one. On a phone the row scrolls and the open one is in view. */
export function Tabs({ tabs, value, label, panel, press, onPick }: TabsProps) {
  const row = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const list = row.current!, tab = list.querySelector<HTMLElement>('[aria-selected="true"]');
    if (!tab) return;
    // Only the row moves, never the page: scrollIntoView would move both.
    const show = () => {
      const box = list.getBoundingClientRect(), at = tab.getBoundingClientRect();
      if (at.left < box.left) list.scrollLeft += at.left - box.left;
      else if (at.right > box.right) list.scrollLeft += at.right - box.right;
    };
    show();
    // Again when the typeface has come or the phone is turned.
    if (typeof ResizeObserver === 'undefined') return;
    const sizes = new ResizeObserver(show);
    [list, tab].forEach((one) => sizes.observe(one));
    return () => sizes.disconnect();
  }, [value]);
  const entry = tabs.find((t) => t.id === value) ?? tabs[0];
  return (
    <div className="wl-tabs" ref={row} role="tablist" aria-label={label} onKeyDown={(e) => { along(e, '[role="tab"]'); }}>
      {tabs.map((t) => (
        <button type="button" className="wl-tabs__tab" role="tab" key={t.id} id={tabId(panel, t.id)} aria-controls={panel} value={t.id} aria-selected={t.id === value} tabIndex={t === entry ? 0 : -1} data-press={press}
          onClick={() => { if (t.id !== value) onPick(t.id); }}>{t.text}</button>
      ))}
    </div>
  );
}
