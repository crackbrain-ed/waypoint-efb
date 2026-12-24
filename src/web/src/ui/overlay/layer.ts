// The library's one way into the browser's top layer: over every other layer of the page, also over the dialogs of today, and
// clipped by nothing. What is shown last lies on top. A browser without it (the tablet's) draws the same by the order in the page.

interface OnTop extends HTMLElement { showPopover(): void; hidePopover(): void }
const canShow = (box: HTMLElement): box is OnTop => typeof (box as Partial<OnTop>).showPopover === 'function';

/** The messages. They stay over what is opened after them. */
const messages = new Set<OnTop>();

/** Shows the box over everything. Gives what takes it out again. */
export function onTop(box: HTMLElement, message = false): () => void {
  if (__TABLET__ || !canShow(box)) return () => {};
  box.setAttribute('popover', 'manual');
  try { box.showPopover(); } catch (_) {
    // Refused: it is drawn in the page.
    box.removeAttribute('popover');
    return () => {};
  }
  if (message) messages.add(box);
  else messages.forEach((one) => { one.hidePopover(); one.showPopover(); });
  return () => {
    messages.delete(box);
    try { box.hidePopover(); } catch (_) { /* it is out of the page already */ }
    box.removeAttribute('popover');
  };
}
