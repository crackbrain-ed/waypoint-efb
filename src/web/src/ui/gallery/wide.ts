// Whether something of a page is drawn past its right edge.
/** What may go on past the edge of the page, where it is cut off: the drawn weather, and the line of the flight. Every other drawing counts. */
const GOES_ON = '.wl-conditions, svg.wl-line';
/** What cuts off its own content, as a list that scrolls or a word that ends in dots: past it nothing is seen. */
const cuts = (e: Element) => getComputedStyle(e).overflowX !== 'visible';

/** How far each box and each piece of text of the page is drawn past its right edge, in pixels: a text can run on where its box ends. */
export function past(main: Element): number {
  const edge = main.getBoundingClientRect().right, texts = document.createTreeWalker(main, NodeFilter.SHOW_TEXT), range = document.createRange(), ends: number[] = [];
  const add = (from: Element, right: number) => {
    if (right <= edge || from.closest(GOES_ON)) return;
    for (let e: Element | null = from; e && e !== main; e = e.parentElement) if (cuts(e)) right = Math.min(right, e.getBoundingClientRect().right);
    ends.push(right - edge);
  };
  for (const e of main.querySelectorAll('*')) { const box = e.getBoundingClientRect(); if (box.width && box.height && !e.matches(GOES_ON)) add(e.parentElement!, box.right); }
  for (let text = texts.nextNode(); text; text = texts.nextNode()) if (text.textContent!.trim()) {
    range.selectNodeContents(text);
    for (const box of range.getClientRects()) if (box.width) add(text.parentElement!, box.right);
  }
  return Math.max(0, ...ends);
}
