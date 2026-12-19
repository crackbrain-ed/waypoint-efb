import { useLayoutEffect, useRef, type RefObject } from 'react';

const ms = (token: string) => {
  const v = getComputedStyle(document.documentElement).getPropertyValue(token).trim();
  return (v.endsWith('ms') ? parseFloat(v) : parseFloat(v) * 1000) || 0;
};

interface Was { key: string; rows: Map<string, { top: number; open: boolean; fill: string }> }

/**
 * The steps of the ticket move to their new place, what opens fades in there, and a colour that changes crosses over.
 * Only a change of `key` moves; with reduced motion the tokens are zero, and nothing does.
 */
export function useRunMotion(box: RefObject<HTMLElement | null>, key: string) {
  const was = useRef<Was | null>(null);
  useLayoutEffect(() => {
    const root = box.current;
    if (!root || typeof root.animate !== 'function') return;
    const items = [...root.querySelectorAll<HTMLElement>('[data-row]')];
    const base = root.getBoundingClientRect().top;
    const rows: Was['rows'] = new Map(items.map((e) => [e.dataset.row!,
      { top: e.getBoundingClientRect().top - base, open: 'open' in e.dataset, fill: getComputedStyle(e).backgroundColor }]));
    const before = was.current;
    was.current = { key, rows };
    if (!before || before.key === key) return;
    const [scene, short] = [ms('--duration-scene'), ms('--duration-base')];
    if (!scene || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const arrive = { duration: short, delay: short, easing: 'ease-out', fill: 'backwards' } as const;
    for (const e of items) {
      const [old, now] = [before.rows.get(e.dataset.row!), rows.get(e.dataset.row!)!];
      const moved = old ? old.top - now.top : 0;
      if (moved) e.animate([{ transform: `translateY(${moved}px)` }, { transform: 'none' }], { duration: scene, easing: 'ease-in-out' });
      if (!old) e.animate([{ opacity: 0 }, { opacity: 1 }], arrive);
      else if (old.fill !== now.fill) e.animate([{ backgroundColor: old.fill }, { backgroundColor: now.fill }], { duration: short, easing: 'ease-out' });
      if (now.open && old && !old.open) e.querySelector('.fx-step__open')?.animate([{ opacity: 0 }, { opacity: 1 }], arrive);
    }
  });
}
