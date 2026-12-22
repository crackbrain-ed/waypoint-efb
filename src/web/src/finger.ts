// What the page does for a finger in the MSFS tablet. Only in the tablet's version.

/** Boxes nothing is typed in. */
const PRESSED = /^(button|checkbox|color|file|hidden|image|radio|range|reset|submit)$/;
const isField = (el: Element | null): el is HTMLInputElement => !!el?.closest
  && (el.matches('input, textarea') ? !PRESSED.test((el as HTMLInputElement).type) : !!el.closest('[contenteditable]:not([contenteditable="false"])'));

/**
 * Tells the small app around the page when the pilot types, so that the letters go here and not to the aircraft: `field`
 * and `nofield`, and never anything else. To anyone: the words carry nothing, and the sim's own address is not known here.
 */
export function tellFields(win: Window & typeof globalThis) {
  if (win.parent === win) return;
  // First of all, before any field is drawn: a page loaded anew with a field open left the letters held, and its word at pagehide
  // reaches the frame's owner without a sender, who then doesn't take it.
  win.parent.postMessage('nofield', '*');
  const doc = win.document;
  let field: HTMLInputElement | null = null, said = false;
  const say = (now: boolean) => {
    if (now === said) return;
    said = now;
    win.parent.postMessage(now ? 'field' : 'nofield', '*');
  };
  // A field that is taken away or turned off with the focus in it gives no event.
  const changes = new win.MutationObserver(() => {
    if (doc.activeElement === field) say(!field!.disabled);
    else enter(null);
  });
  const enter = (el: Element | null) => {
    field = isField(el) ? el : null;
    if (field) changes.observe(doc, { childList: true, subtree: true, attributes: true, attributeFilter: ['disabled'] });
    else changes.disconnect();
    say(!!field && !field.disabled);
  };
  doc.addEventListener('focusin', (e) => enter(e.target as Element), true);
  // From one field straight to the next nothing is said.
  doc.addEventListener('focusout', (e) => enter(e.relatedTarget as Element | null), true);
  win.addEventListener('pagehide', () => enter(null));
}

/** Whether the box around these words cuts them off. */
function isCut(el: Element): boolean {
  for (let box: Element | null = el; box; box = box.parentElement) {
    if (getComputedStyle(box).overflowX !== 'visible') return box.scrollWidth > box.clientWidth;
  }
  return false;
}

/** The words a mouse gets by resting on what was pressed; null where they are in sight, or where the press is a button's own. */
export function titleAt(target: Element): string | null {
  const drawn = [...target.children].find((c) => c.tagName === 'title');
  if (drawn) return drawn.textContent;
  const el = target.closest('[title]');
  if (!el || el.matches('button')) return null;
  const words = el.getAttribute('title')!;
  if (words === el.textContent && !isCut(el)) return null;
  return words.charAt(0).toUpperCase() + words.slice(1);
}
