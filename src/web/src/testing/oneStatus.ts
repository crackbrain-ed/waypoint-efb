// One status, said once (1.0.11, N2 and N2b): a check mark is the word "done", so no check, ok icon or tick stands beside
// a word that says the same: "Done", "Saved", "Found", "Signed in", "Running" and the like. Shared by the page's tests
// (jsdom) and the responsive check (Edge, every view of scripts/views.mjs), so it runs in the page and uses nothing from
// outside it.

/** Every check, ok icon or tick that has a visible word beside it that says the same, named for a failure message. `line`: on the new pages. */
export function doneTwice(root: ParentNode = document, line = false): string[] {
  const out: string[] = [];
  const names = line
    ? { marks: 'use, .wl-steps-under__step[data-state="done"] > .wl-steps-under__tick', checks: ['#wl-i-check', '#wl-i-ok'], unread: '.wl-said', icon: 'svg.wl-icon', row: '.wl-value, .wl-row, .wl-sentence, .wl-banner', step: '.wl-steps-under__tick, .wl-step-list__mark' }
    : { marks: 'use, svg.wp-tick', checks: ['#i-check', '#i-ok'], unread: '.wp-visually-hidden', icon: 'svg.wp-icon', row: '.wp-vital', step: '.fx-chain__mark, .ol-chip__mark, .wp-ask-queue__close, .wp-stage__marker, .wp-steps__mark, .wp-step__label' };
  const done = /\bDone\b/;
  const same = new RegExp('\\b(Done|Saved|Found|Signed in|Ready|Running|Started|Loaded|Connected|Filed|Booked|Dispatched|Copied|Tracking|Plan read|To come'
    + '|Nothing to grant|The same|(ID|Key) saved|(is|are|[Aa]lready) (saved|running))\\b');
  // What the eye reads in a row: hidden words for a screen reader, presses and the rows of a nested list are not in it.
  const words = (el: Element): string => {
    let text = '';
    for (const n of Array.from(el.childNodes)) {
      if (n.nodeType === 3) text += n.textContent;
      else if (n.nodeType === 1 && !(n as Element).matches(`${names.unread}, button, a, [role="button"], li, [role="listitem"]`)) text += ` ${words(n as Element)} `;
    }
    return text;
  };
  for (const drawn of Array.from(root.querySelectorAll(names.marks))) {
    if (drawn.matches('use')) {
      const href = drawn.getAttribute('href') ?? drawn.getAttribute('xlink:href') ?? '';
      if (!names.checks.includes(href)) continue;
    }
    // A press named Done with a check is a press, and a tick box or a chosen option is a choice: neither is a status. A
    // press that opens something ("Dispatched") says a state.
    const press = drawn.closest('button, a, [role="button"], [role="option"], [role="checkbox"], [role="radio"]');
    if (press && !press.hasAttribute('aria-expanded')) continue;
    // An icon is its own small svg; a mark drawn in a picture is the use itself.
    const mark = drawn.parentElement?.matches(names.icon) ? drawn.parentElement : drawn;
    let row = press ?? mark.parentElement?.closest(`li, tr, [role="row"], g, ${names.row}`) ?? mark.parentElement;
    // Outside a list the words stand beside the mark's own box: the nearest element that has any.
    while (row?.parentElement && row !== root && !words(row).trim()) row = row.parentElement;
    if (!row) continue;
    // Steps (Dispatch's, first run's) and the closed asks (N2) keep the mark, in the place of the step's number or marker, and beside it
    // what says more, such as "Booked" or "Seen by wayPoint". Only "Done" says it twice there.
    const step = mark.closest(names.step);
    if ((step ? done : same).test(words(row))) {
      const cls = typeof row.className === 'string' ? row.className : (row.getAttribute('class') ?? '');
      out.push(`${row.tagName.toLowerCase()}${cls ? `.${cls.trim().split(/\s+/)[0]}` : ''} holds a check and its word: ${words(row).trim().replace(/\s+/g, ' ').slice(0, 60)}`);
    }
  }
  return out;
}
