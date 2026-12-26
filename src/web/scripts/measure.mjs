// What the responsive check measures in the page. The function runs in the page, so it uses nothing from outside it.
/** What the rules read by its class names, on the pages of today and on the new ones. */
export const NAMES = {
  today: {
    // Sideways scrollers the design draws on purpose: the profile strip, the wallpaper thumbnails, the tabs of the logbook and of Settings on a phone.
    sideways: '.wp-profile, .wp-wall__thumbs, .wp-chart__scroll, .ix-tabs, .wp-settings__nav',
    boxes: '.wp-card, .wp-sheet, .wp-dialog, .wp-panel, .wp-app__main, [role="dialog"], dialog[open]',
    // Each lies over what is under it: the strip with Dispatch stands solid over what scrolls, and an open menu over the steps.
    over: ['.fx-strip', '.ol-step__ask .wp-menu, .ol-ask .wp-menu'],
    // A switch keeps its small track and a tick its small box; the ::before is the finger's target.
    reach: ['.wp-switch, .wp-checkbox', '::before'],
    ticks: '.ol-open__ticks', leg: '.ol-open',
  },
  line: {
    // The tabs of the Logbook.
    sideways: '.wl-tabs',
    boxes: 'main, .wl-app-shell, .wl-app-shell__head, .wl-app-shell__top, .wl-app-shell__foot, .wl-app-shell__below, .wl-popover, .wl-bottom-sheet, .wl-dialog, .wl-row-group, .wl-row, .wl-select-box__list, .wl-more-list, .wl-lock-card, [role="dialog"]',
    // The buttons of a dialog stand solid over what scrolls under them; a list, a sheet and a dialog over the page.
    over: ['.wl-popover', '.wl-bottom-sheet', '.wl-dialog', '.wl-dialog__actions'],
    // Words for a screen reader alone, which nobody sees.
    unread: '.wl-said',
    // The clouds, the rain and the city: drawings without a press, which go on past the edge and are cut off there, as the line itself does. Its words do not.
    drawings: '.wl-conditions, .wl-city-backdrop',
    // Two stops of the line can be closer than a finger is wide: then one button makes room above the line, each keeps a third of its 44 by 44 px for itself,
    // and the list each of them opens has a full press for the others. The list of the small steps under them lies under the stops, and keeps 44 by 44 px.
    stops: '.wl-line__press', steps: '.wl-steps-under__all',
    // Whose event it is, in the foot: it gives way whole to the event's name, and the page of the events says it.
    gives: '.wl-event-line__word',
    // A small choice beside a name, and a row of a list that is a press; the ::after is the finger's target.
    reach: ['.wl-choice--small .wl-choice__option, .wl-more-list__press', '::after'],
    line: '.wl-app-shell__line .wl-line',
  },
};
/** Measures the page as it is drawn now. */
export function measure(phoneWidth, names) {
  const W = document.documentElement.clientWidth;
  const out = [];
  const label = (el) => {
    const cls = typeof el.className === 'string' && el.className.trim() ? '.' + el.className.trim().split(/\s+/)[0] : '';
    const text = (el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32);
    return `${el.tagName.toLowerCase()}${cls}${text ? ` "${text}"` : ''}`;
  };
  const shown = (el) => {
    const r = el.getBoundingClientRect();
    // Text squeezed into a column of no width still counts: its letters are drawn one per line.
    if (r.width < 1 && r.height < 1) return false;
    // What a closed "Where do I find it?" holds has a place, and is not drawn.
    if (el.closest('details:not([open])') && !el.closest('summary')) return false;
    for (let e = el; e; e = e.parentElement) {
      const cs = getComputedStyle(e);
      if (cs.visibility === 'hidden' || cs.display === 'none' || cs.opacity === '0' || e.inert || e.getAttribute('aria-hidden') === 'true') return false;
    }
    return true;
  };
  // The nearest ancestor that clips or scrolls, and the part of an element that is not scrolled away inside its ancestors.
  const clips = (p) => getComputedStyle(p).overflowX !== 'visible' || getComputedStyle(p).overflowY !== 'visible';
  const clipper = (el) => {
    for (let p = el.parentElement; p && p !== document.documentElement; p = p.parentElement) if (clips(p)) return p;
    return null;
  };
  const seen = (el) => {
    let { left, right, top, bottom } = el.getBoundingClientRect();
    for (let p = el.parentElement; p && p !== document.documentElement; p = p.parentElement) {
      if (!clips(p)) continue;
      const c = p.getBoundingClientRect();
      left = Math.max(left, c.left); right = Math.min(right, c.right); top = Math.max(top, c.top); bottom = Math.min(bottom, c.bottom);
    }
    top = Math.max(top, 0); bottom = Math.min(bottom, innerHeight);
    return right - left > 1 && bottom - top > 1 ? { left, right, top, bottom, height: el.getBoundingClientRect().height } : null;
  };
  const { sideways } = names;
  // A sheet or dialog that is open is the only layer the pilot can reach.
  const layers = [...document.querySelectorAll('dialog[open], [role="dialog"], [aria-modal="true"]')].filter(shown);
  const scope = layers.at(-1) ?? document.body;

  const de = document.documentElement;
  if (de.scrollWidth > de.clientWidth + 1) out.push(`page scrolls sideways: ${de.scrollWidth} > ${de.clientWidth}`);
  for (const el of document.querySelectorAll(names.boxes)) {
    if (!shown(el)) continue;
    if (el.scrollWidth <= el.clientWidth + 1) continue;
    if (names.drawings && getComputedStyle(el).overflowX === 'hidden') {
      const { right } = el.getBoundingClientRect();
      if (![...el.querySelectorAll('*')].some((e) => !e.closest(names.drawings) && (!e.ownerSVGElement || e.tagName === 'text') && shown(e) && e.getBoundingClientRect().right > right + 1)) continue;
    }
    out.push(`${label(el)} scrolls sideways: ${el.scrollWidth} > ${el.clientWidth}`);
  }
  for (const el of scope.querySelectorAll('*')) {
    if (el.closest('svg') && el.tagName.toLowerCase() !== 'svg') continue;
    if (el.closest(sideways) || !shown(el)) continue;
    const r = el.getBoundingClientRect();
    const c = clipper(el);
    const box = c ? c.getBoundingClientRect() : { left: 0, right: W };
    const inner = c ? { left: box.left + c.clientLeft, right: box.left + c.clientLeft + c.clientWidth } : box;
    // A word that goes whole where it has no room, by design: it stands under the one row that is seen. A part of it seen is cut off.
    if (names.gives && el.matches(names.gives) && c && r.top >= box.bottom - 1) continue;
    if (r.right > inner.right + 1 || r.left < inner.left - 1) {
      // Drawn on purpose outside its box but hidden there (a visually hidden heading) is not cut off.
      if (r.width <= 1 || r.height <= 1 || inner.right - inner.left <= 2 || getComputedStyle(el).position === 'fixed') continue;
      out.push(`${label(el)} is cut off at the side: ${Math.round(r.left)}..${Math.round(r.right)} in ${Math.round(inner.left)}..${Math.round(inner.right)}`);
    }
  }
  // Words kept on one line that run out of their own box, over the next one: a state under a tile, a line in a panel.
  for (const el of scope.querySelectorAll('*')) {
    if (el.closest('svg') || el.closest(sideways) || !shown(el)) continue;
    const cs = getComputedStyle(el);
    if (cs.whiteSpace !== 'nowrap' || cs.display === 'inline' || cs.overflowX !== 'visible' || el.clientWidth < 2) continue;
    if (![...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim())) continue;
    // Inside a box that clips, the words are cut, not drawn over their neighbour.
    if (el.parentElement && getComputedStyle(el.parentElement).overflowX !== 'visible') continue;
    const range = document.createRange(), ends = [];
    range.selectNodeContents(el);
    if (names.unread) {
      const all = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
      for (let n = all.nextNode(); n; n = all.nextNode()) if (n.textContent.trim() && !n.parentElement.closest(names.unread)) { range.selectNodeContents(n); ends.push(range.getBoundingClientRect().right); }
    } else ends.push(range.getBoundingClientRect().right);
    const over = Math.max(0, ...ends) - el.getBoundingClientRect().right;
    if (over > 1) out.push(`${label(el)} runs out of its box by ${Math.round(over)} px`);
  }
  const controls = [...scope.querySelectorAll('button, a[href], input:not([type="hidden"]), select, textarea, [role="switch"], [role="tab"], [role="button"]')]
    .filter((el) => shown(el) && !el.disabled && seen(el));
  const rects = controls.map(seen);
  for (let i = 0; i < controls.length; i++) {
    for (let j = i + 1; j < controls.length; j++) {
      const a = controls[i], b = controls[j];
      if (a.contains(b) || b.contains(a)) continue;
      if (names.over.some((one) => !!a.closest(one) !== !!b.closest(one))) continue;
      if (names.stops && [a, b].some((e) => e.matches(names.stops)) && [a, b].every((e) => e.matches(`${names.stops}, ${names.steps}`))) continue;
      const x = Math.min(rects[i].right, rects[j].right) - Math.max(rects[i].left, rects[j].left);
      const y = Math.min(rects[i].bottom, rects[j].bottom) - Math.max(rects[i].top, rects[j].top);
      if (x > 2 && y > 2) out.push(`${label(a)} overlaps ${label(b)}`);
    }
  }
  // Every 4 px of a press: whether another of them lies over it there. What is scrolled under the places or out of the window is no press now: it counts for nobody.
  const under = (el) => {
    const { left, top, width, height } = el.getBoundingClientRect(), steps = (size) => [...Array(Math.max(1, Math.round(size / 4))).keys()].map((n, _, all) => ((n + 0.5) / all.length) * size);
    return steps(height).map((y) => steps(width).map((x) => { const on = document.elementFromPoint(left + x, top + y)?.closest(`${names.stops}, ${names.steps}`); return !!on && on !== el; }));
  };
  for (const stop of names.stops ? controls.filter((el) => el.matches(names.stops)) : []) {
    const all = under(stop).flat(), lost = all.filter(Boolean).length / all.length, beside = (stop.dataset.crowd ?? '').split(' ');
    // Those over it lead to it: the list each opens has a press for it. test:tablet-finger presses them.
    const others = controls.filter((el) => el !== stop && el.matches(names.stops) && el.getBoundingClientRect().left < stop.getBoundingClientRect().right - 2 && el.getBoundingClientRect().right > stop.getBoundingClientRect().left + 2 && el.getBoundingClientRect().top < stop.getBoundingClientRect().bottom - 2 && el.getBoundingClientRect().bottom > stop.getBoundingClientRect().top + 2);
    if (lost > 0.1 && !(others.length && others.every((el) => beside.includes(el.dataset.stop) && el.dataset.crowd === stop.dataset.crowd))) out.push(`${label(stop)} has ${Math.round((1 - lost) * 100)} % of its button for itself, and no other way in`);
    if (lost > 2 / 3) out.push(`${label(stop)} has ${Math.round((1 - lost) * 100)} % of its button for itself, less than a third`);
  }
  // The list of the small steps keeps a place of 44 by 44 px that no stop lies over.
  for (const all of names.steps ? controls.filter((el) => el.matches(names.steps)) : []) {
    const rows = under(all);
    if (!rows.some((row, y) => row.some((_, x) => rows.length >= y + 11 && row.length >= x + 11 && rows.slice(y, y + 11).every((one) => !one.slice(x, x + 11).some(Boolean))))) out.push(`${label(all)} has no 44 by 44 px that no stop lies over`);
  }
  if (W <= phoneWidth) {
    controls.forEach((el, i) => {
      const r = rects[i];
      // A link inside a sentence is part of the text; a control on its own is a target.
      if (el.tagName === 'A' && getComputedStyle(el).display === 'inline') return;
      // A button drawn as a link inside a sentence is part of the text too (a browser draws a button inline-block).
      if (el.tagName === 'BUTTON' && getComputedStyle(el).display.startsWith('inline')
        && [...el.parentElement.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim())) return;
      if (el.matches('input[type="checkbox"], input[type="radio"]') && el.closest('label')) return;
      // A dot on the events map whose airport has its own button in the list beside it is a second way to the same.
      if (el.matches('.wp-events__spot') && [...document.querySelectorAll('.wp-event-airport')]
        .some((b) => b.firstChild.textContent === el.querySelector('.wp-map__code').textContent)) return;
      if (el.matches(names.reach[0]) && parseFloat(getComputedStyle(el, names.reach[1]).height) >= 43.5) return;
      if (r.height < 43.5) out.push(`${label(el)} is ${Math.round(r.height)} px high, under 44 on a phone`);
    });
  }
  // The minute ticks to off blocks (1.0.12): drawn at every width, and no words or values over them. They sit in a line
  // hidden from screen readers, so `shown` does not see them; only what is drawn counts here.
  const drawn = (el) => {
    for (let e = el; e; e = e.parentElement) {
      const cs = getComputedStyle(e);
      if (cs.display === 'none' || cs.visibility === 'hidden' || cs.opacity === '0') return false;
    }
    return true;
  };
  for (const ticks of names.ticks ? scope.querySelectorAll(names.ticks) : []) {
    const t = ticks.getBoundingClientRect();
    if (!drawn(ticks) || t.width < 2) { out.push('the minute ticks are not drawn'); continue; }
    const leg = ticks.closest(names.leg) ?? scope;
    const words = document.createTreeWalker(leg, NodeFilter.SHOW_TEXT);
    for (let n = words.nextNode(); n; n = words.nextNode()) {
      if (!n.textContent.trim() || !n.parentElement || !drawn(n.parentElement) || n.parentElement.closest('svg')) continue;
      const range = document.createRange();
      range.selectNodeContents(n);
      for (const r of range.getClientRects()) {
        const x = Math.min(r.right, t.right) - Math.max(r.left, t.left);
        const y = Math.min(r.bottom, t.bottom) - Math.max(r.top, t.top);
        if (x > 0.5 && y > 0.5) { out.push(`the minute ticks run over "${n.textContent.trim().slice(0, 32)}"`); break; }
      }
    }
  }
  // The new pages have no minute ticks. What they have in that place is the line of the flight: drawn at every width, and none of its words over another
  // one, or over the words above and below the line.
  for (const line of names.line ? document.querySelectorAll(names.line) : []) {
    const at = line.getBoundingClientRect();
    if (at.width < 2 || at.height < 2 || ![...line.querySelectorAll('path')].some((p) => drawn(p) && p.getTotalLength() > 2)) { out.push('the line is not drawn'); continue; }
    const words = [...line.querySelectorAll('text')].filter((t) => t.textContent.trim() && drawn(t)).map((t) => [t.textContent.trim(), t.getBoundingClientRect()]);
    // A name and its time stand in one box of letters each, which touch by a pixel or two.
    const cover = (a, b) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 4;
    words.forEach(([text, a], i) => { for (const [other, b] of words.slice(i + 1)) if (cover(a, b)) out.push(`on the line "${text.slice(0, 32)}" and "${other.slice(0, 32)}" cover each other`); });
  }
  const walker = document.createTreeWalker(scope, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n; n = walker.nextNode()) {
    const words = n.textContent.trim().split(/\s+/).filter(Boolean);
    if (words.length < 4 || !n.parentElement || !shown(n.parentElement) || n.parentElement.closest('svg')) continue;
    const range = document.createRange();
    range.selectNodeContents(n);
    const tops = new Set([...range.getClientRects()].filter((r) => r.width > 0).map((r) => Math.round(r.top)));
    if (tops.size >= 3 && tops.size >= words.length * 0.75) {
      out.push(`"${words.slice(0, 5).join(' ')}…" wraps one word per line (${tops.size} lines for ${words.length} words)`);
    }
  }
  return [...new Set(out)];
}

/**
 * The page measured, with what floats over a page that scrolls: a control that comes clear of it at the end of the page is not covered. `main` is what scrolls.
 */
export async function measured(page, phoneWidth, look, main) {
  const now = () => page.evaluate(`(${measure})(${phoneWidth}, ${JSON.stringify(NAMES[look])})`), found = await now(), over = (p) => p.includes(' overlaps ');
  if (!found.some(over)) return found;
  const at = await page.evaluate(`(() => { const m = document.querySelector('${main}'), was = m.scrollTop; m.scrollTop = m.scrollHeight; return was; })()`), end = await now();
  await page.evaluate(`document.querySelector('${main}').scrollTop = ${at}`);
  return [...found.filter((p) => !over(p)), ...end.filter(over)];
}
