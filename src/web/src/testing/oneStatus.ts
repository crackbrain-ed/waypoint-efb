// One status, said once (1.0.11, N2): a check mark is the word "done", so no check or ok mark stands beside the word
// "Done". Shared by the page's tests (jsdom) and the responsive check (Edge, every view of scripts/views.mjs), so it runs
// in the page and uses nothing from outside it.

/** Every check or ok mark that has the visible word "Done" beside it, named for a failure message. */
export function doneTwice(root: ParentNode = document): string[] {
  const out: string[] = [];
  // What the eye reads in a row: hidden words for a screen reader, presses and the rows of a nested list are not in it.
  const words = (el: Element): string => {
    let text = '';
    for (const n of Array.from(el.childNodes)) {
      if (n.nodeType === 3) text += n.textContent;
      else if (n.nodeType === 1 && !(n as Element).matches('.wp-visually-hidden, button, a, [role="button"], li, [role="listitem"]')) text += ` ${words(n as Element)} `;
    }
    return text;
  };
  for (const use of Array.from(root.querySelectorAll('use'))) {
    const href = use.getAttribute('href') ?? use.getAttribute('xlink:href') ?? '';
    if (href !== '#i-check' && href !== '#i-ok') continue;
    // A press named Done with a check is a press, not a status.
    if (use.closest('button, a, [role="button"]')) continue;
    // An icon is its own small svg; a mark drawn in a picture is the use itself.
    const mark = use.parentElement?.matches('svg.wp-icon') ? use.parentElement : use;
    const row = mark.parentElement?.closest('li, tr, [role="row"], g') ?? mark.parentElement;
    if (!row) continue;
    if (/\bDone\b/.test(words(row))) {
      const cls = typeof row.className === 'string' ? row.className : (row.getAttribute('class') ?? '');
      out.push(`${row.tagName.toLowerCase()}${cls ? `.${cls.trim().split(/\s+/)[0]}` : ''} holds a check and "Done": ${words(row).trim().replace(/\s+/g, ' ').slice(0, 60)}`);
    }
  }
  return out;
}
