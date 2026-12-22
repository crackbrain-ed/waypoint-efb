// What the responsive check measures in the page. The function runs in the page, so it uses nothing from outside it.
/** Measures the page as it is drawn now. */
export function measure(phoneWidth) {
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
  // Sideways scrollers the design draws on purpose: the profile strip, the wallpaper thumbnails, the tabs of the logbook and of Settings on a phone.
  const sideways = '.wp-profile, .wp-wall__thumbs, .wp-chart__scroll, .ix-tabs, .wp-settings__nav';
  // A sheet or dialog that is open is the only layer the pilot can reach.
  const layers = [...document.querySelectorAll('dialog[open], [role="dialog"], [aria-modal="true"]')].filter(shown);
  const scope = layers.at(-1) ?? document.body;

  const de = document.documentElement;
  if (de.scrollWidth > de.clientWidth + 1) out.push(`page scrolls sideways: ${de.scrollWidth} > ${de.clientWidth}`);
  for (const el of document.querySelectorAll('.wp-card, .wp-sheet, .wp-dialog, .wp-panel, .wp-app__main, [role="dialog"], dialog[open]')) {
    if (!shown(el)) continue;
    if (el.scrollWidth > el.clientWidth + 1) out.push(`${label(el)} scrolls sideways: ${el.scrollWidth} > ${el.clientWidth}`);
  }
  for (const el of scope.querySelectorAll('*')) {
    if (el.closest('svg') && el.tagName.toLowerCase() !== 'svg') continue;
    if (el.closest(sideways) || !shown(el)) continue;
    const r = el.getBoundingClientRect();
    const c = clipper(el);
    const box = c ? c.getBoundingClientRect() : { left: 0, right: W };
    const inner = c ? { left: box.left + c.clientLeft, right: box.left + c.clientLeft + c.clientWidth } : box;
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
    const range = document.createRange();
    range.selectNodeContents(el);
    const over = range.getBoundingClientRect().right - el.getBoundingClientRect().right;
    if (over > 1) out.push(`${label(el)} runs out of its box by ${Math.round(over)} px`);
  }
  const controls = [...scope.querySelectorAll('button, a[href], input:not([type="hidden"]), select, textarea, [role="switch"], [role="tab"], [role="button"]')]
    .filter((el) => shown(el) && !el.disabled && seen(el));
  const rects = controls.map(seen);
  for (let i = 0; i < controls.length; i++) {
    for (let j = i + 1; j < controls.length; j++) {
      const a = controls[i], b = controls[j];
      if (a.contains(b) || b.contains(a)) continue;
      // The strip with Dispatch stands solid over what scrolls under it.
      if (!!a.closest('.fx-strip') !== !!b.closest('.fx-strip')) continue;
      // An open menu lies over the steps under it.
      if (!!a.closest('.ol-step__ask .wp-menu, .ol-ask .wp-menu') !== !!b.closest('.ol-step__ask .wp-menu, .ol-ask .wp-menu')) continue;
      const x = Math.min(rects[i].right, rects[j].right) - Math.max(rects[i].left, rects[j].left);
      const y = Math.min(rects[i].bottom, rects[j].bottom) - Math.max(rects[i].top, rects[j].top);
      if (x > 2 && y > 2) out.push(`${label(a)} overlaps ${label(b)}`);
    }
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
      // A switch keeps its small track and a tick its small box; the ::before is the finger's target.
      if (el.matches('.wp-switch, .wp-checkbox') && parseFloat(getComputedStyle(el, '::before').height) >= 43.5) return;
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
  for (const ticks of scope.querySelectorAll('.ol-open__ticks')) {
    const t = ticks.getBoundingClientRect();
    if (!drawn(ticks) || t.width < 2) { out.push('the minute ticks are not drawn'); continue; }
    const leg = ticks.closest('.ol-open') ?? scope;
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
