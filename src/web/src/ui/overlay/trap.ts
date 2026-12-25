// The focus stays in what lies over the page, and nothing beside it can be reached.

const CAN = ['a[href]', 'button', 'input', 'select', 'textarea', '[tabindex]'].join();

/** What Tab reaches in a box, in its order. */
export const stops = (box: HTMLElement): HTMLElement[] => [...box.querySelectorAll<HTMLElement>(CAN)].filter((e) => e.tabIndex >= 0 && !e.matches(':disabled') && !e.closest('[hidden], [inert]'));

/** Tab goes round in the box, also from a place outside of it. */
export function goRound(box: HTMLElement, e: KeyboardEvent) {
  const all = stops(box), at = all.indexOf(document.activeElement as HTMLElement), end = e.shiftKey ? 0 : all.length - 1;
  if (at >= 0 && at !== end) return;
  e.preventDefault();
  (all[e.shiftKey ? all.length - 1 : 0] ?? box).focus();
}

/** Takes everything beside the box out of reach, but for its own scrim and the messages. Gives what puts it back. */
export function aside(box: HTMLElement): () => void {
  const root = document.body, out: Element[] = [];
  for (let at: HTMLElement = box; at !== root && at.parentElement; at = at.parentElement) {
    for (const other of [...at.parentElement.children]) {
      if (other === at || other.hasAttribute('inert') || other.matches('.wl-scrim') || other.firstElementChild?.hasAttribute('data-message')) continue;
      other.setAttribute('inert', '');
      out.push(other);
    }
  }
  return () => out.forEach((e) => e.removeAttribute('inert'));
}
