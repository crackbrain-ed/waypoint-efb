// What scripts/align.mjs measures in a drawn scene. The function runs in the page, so it uses nothing from outside it.

/**
 * A sentence for each part that stands off the shared lines of design-system/line/README.md, "Alignment". The parts carry `data-align`:
 * `left` and `right` end at the page's edges, `label`, `lead` and `note` share a baseline with those beside them, and what of them
 * stands at the left edge begins on it. Text is measured by its ink and not by its box.
 */
export function alignment(steps) {
  const wrong = [], root = getComputedStyle(document.documentElement), px = (name) => parseFloat(root.getPropertyValue(name)), W = innerWidth, phone = W <= 700;
  const main = document.querySelector('.wl-app-shell__main');
  if (!main) return ['there is no page'];
  const box = (e) => e.getBoundingClientRect(), pad = px('--wl-space-page'), left = box(main).left + pad, right = box(main).right - pad;
  const name = (e) => `${e.dataset?.align ?? ''} "${(e.textContent || e.getAttribute('aria-label') || e.getAttribute('class') || '').trim().replace(/\s+/g, ' ').slice(0, 40)}"`;
  const shown = (e) => {
    for (let p = e; p && p !== document.documentElement; p = p.parentElement) { const s = getComputedStyle(p); if (s.display === 'none' || s.visibility === 'hidden' || p.classList.contains('wl-said')) return false; }
    return true;
  };
  const pen = document.createElement('canvas').getContext('2d'), known = new Map();
  const letter = (font, c) => { const key = font + c; if (!known.has(key)) { pen.font = font.replace(/[\d.]+px/, '1000px'); known.set(key, pen.measureText(c)); } return known.get(key); };
  /** The drawn letters of a part, each with where its ink begins and ends, and its baseline. */
  const letters = (part) => {
    const out = [], walk = document.createTreeWalker(part, NodeFilter.SHOW_TEXT), range = document.createRange();
    for (let n = walk.nextNode(); n; n = walk.nextNode()) {
      if (!n.data.trim() || !shown(n.parentElement)) continue;
      const s = getComputedStyle(n.parentElement), font = `${s.fontWeight} ${s.fontSize} ${s.fontFamily}`;
      for (let i = 0; i < n.data.length; i++) {
        if (!n.data[i].trim()) continue;
        range.setStart(n, i);
        range.setEnd(n, i + 1);
        const r = range.getBoundingClientRect(), m = letter(font, n.data[i]), size = parseFloat(s.fontSize) / 1000, reel = n.parentElement.closest('.wl-digits__cell');
        // Of a reel only the figure in its window is seen.
        if (reel && Math.abs((r.top + r.bottom) / 2 - (box(reel).top + box(reel).bottom) / 2) > 2) continue;
        if (r.width > 0) out.push({ left: r.left - m.actualBoundingBoxLeft * size, right: r.left + m.actualBoundingBoxRight * size, base: r.bottom - (r.height * m.fontBoundingBoxDescent) / (m.fontBoundingBoxAscent + m.fontBoundingBoxDescent), top: r.top });
      }
    }
    return out;
  };
  /** Letters, drawings and the frames of boxes. */
  const inks = (part) => {
    const out = letters(part);
    for (const e of [part, ...part.querySelectorAll('*')]) {
      if (!shown(e)) continue;
      if (e.matches('.wl-icon')) {
        // The signs share one square, whatever is drawn in it.
        // The arrow after a name has air of its own at both sides.
        const r = box(e), air = e.parentElement.closest('[class*="__opens"]') || /__opens/.test(e.getAttribute('class')) ? 4 : 0;
        out.push({ left: r.left + air, right: r.right - air });
      } else if (e instanceof SVGGeometryElement && !e.closest('.wl-icon')) {
        const s = getComputedStyle(e), b = e.getBBox(), m = e.getScreenCTM(), more = s.stroke === 'none' || (b.height === 0 && s.strokeLinecap === 'butt') ? 0 : (parseFloat(s.strokeWidth) / 2) * m.a, turned = Math.abs(m.b) > 0.01;
        const r = turned ? box(e) : { left: b.x * m.a + m.e - more, right: (b.x + b.width) * m.a + m.e + more };
        if (r.right > r.left) out.push(r);
      } else if (e instanceof HTMLElement) {
        const s = getComputedStyle(e), r = box(e);
        if (r.width > 0 && (parseFloat(s.borderLeftWidth) > 0 || !/^(transparent|rgba\(.*, 0\))$/.test(s.backgroundColor))) out.push(r);
      }
    }
    return out;
  };
  const first = (part) => Math.min(...inks(part).map((i) => i.left)), last = (part) => Math.max(...inks(part).map((i) => i.right)), base = (part) => letters(part)[0]?.base;
  const off = (n) => Math.round(n * 10) / 10;
  // A small letter's own side is up to 2 px wide: the lines are the page's edges and the pixel beside them.
  const onLeft = (part, what = name(part)) => { const at = first(part) - left; if (Number.isFinite(at) && (at < -0.6 || at > 2.1)) wrong.push(`${what} begins ${off(at)} px off the left edge`); };
  const onRight = (part, what = name(part)) => { const at = last(part) - right; if (Number.isFinite(at) && (at > 0.6 || at < -2.1)) wrong.push(`${what} ends ${off(at)} px off the right edge`); };

  const parts = [...document.querySelectorAll('.wl-app-shell__main [data-align]')].filter(shown).filter((e) => box(e).width > 0 || box(e).height > 0), of = (kind) => parts.filter((e) => e.dataset.align === kind);
  for (const e of parts) if (!['left', 'right', 'label', 'lead', 'note'].includes(e.dataset.align)) wrong.push(`the mark ${e.dataset.align} is not known`);
  // The sign of a sentence stands in a place of its own at the edge, and a ring turns around that place.
  of('left').forEach((e) => {
    // Without a flight the header has only its end.
    if (e.matches('.wl-header')) { const at = Math.min(...[...e.children].filter((c) => !c.matches('.wl-header__end')).map(first)); if (Number.isFinite(at) && at < left + 200) return void (Math.abs(at - left - 0.75) > 1.4 && wrong.push(`the header begins ${off(at - left)} px off the left edge`)); return; }
    // Beside the figure of the Logbook a sentence stands on its line, and under it at the edge.
    const figure = e.closest('.wl-page-logbook__lead')?.querySelector('.wl-lead-value__figure');
    if (figure && box(e).left > left + 16) { if (Math.abs(base(figure) - base(e)) > 1) wrong.push(`${name(e)} stands ${off(base(e) - base(figure))} px off the line of its figure`); return; }
    const sign = e.querySelector(':scope > .wl-sentence__sign'); if (!sign || sign.previousElementSibling?.matches('.wl-tag')) onLeft(e); else if (Math.abs(box(sign).left - left) > 0.6) wrong.push(`the sign of ${name(e)} stands ${off(box(sign).left - left)} px off the left edge`); });
  // In a narrow window the side is a row of its own, and its rule is that of the presses.
  const side = document.querySelector('.wl-app-shell__side'), beside = side && getComputedStyle(side).gridColumnStart === '2';
  // A word as short as "Clear" stands in the middle of a press as broad as a finger: then the press ends on the edge, and not its last letter.
  const short = (e) => { const [link] = e.querySelectorAll('.wl-button--link'); return e === side && e.querySelectorAll('button, a').length === 1 && link && box(link).width < 44.6 && Math.abs(box(link).right - right) < 0.6; };
  of('right').filter((e) => (e !== side || beside) && !short(e)).forEach((e) => onRight(e));
  for (const kind of ['label', 'lead', 'note']) {
    const row = of(kind).map((e) => ({ e, at: base(e), x: first(e) })).filter((r) => r.at !== undefined);
    // What begins near the edge is meant to begin on it.
    for (const { e, x } of row) if (x < left + 16 && !e.closest('.wl-select-box, .wl-choice')) onLeft(e);
    for (const a of row) for (const b of row) if (a.x < b.x && Math.abs(a.at - b.at) > 1 && Math.abs(a.at - b.at) < 12) wrong.push(`${name(a.e)} and ${name(b.e)} are ${off(Math.abs(a.at - b.at))} px off one line`);
  }

  // The press at the right stands on the middle of the big word.
  const word = document.querySelector('.wl-lead-value--word .wl-lead-value__figure, .wl-where-to__route'), press = side?.querySelector('button, a');
  if (word && press && beside && !document.querySelector('.wl-greeting') && !side.classList.contains('wl-app-shell__side--atc')) {
    const s = getComputedStyle(word), cap = letter(`${s.fontWeight} ${s.fontSize} ${s.fontFamily}`, 'X').actualBoundingBoxAscent * parseFloat(s.fontSize) / 1000, middle = base(word) - cap / 2, r = box(press), at = (r.top + r.bottom) / 2;
    // A name so long that it breaks makes the press higher: it begins where a press of one line begins, and grows down.
    const breaks = r.height > 57 && Math.abs(r.top + 22 - middle) <= 1.5;
    if (Math.abs(at - middle) > 1.5 && !breaks) wrong.push(`the press "${press.textContent}" stands ${off(at - middle)} px off the middle of the big word`);
  }

  // The words of a sentence begin at one of two places.
  for (const words of document.querySelectorAll('.wl-sentence__words')) {
    const sign = words.previousElementSibling;
    if (!shown(words) || !sign?.matches('.wl-sentence__sign')) continue;
    // After the tag on a phone the words have a row of their own.
    if (box(words).top >= box(sign).bottom) continue;
    const at = box(words).left - box(sign).left;
    if (Math.abs(at - steps.sign) > 0.6) wrong.push(`the words after a sign begin ${off(at)} px after it, not ${steps.sign}`);
  }

  // The small values stand one step apart, or further where one is wider than its step.
  for (const grid of document.querySelectorAll('.wl-value-grid')) {
    // Steps that need more than the place has give way before a value is cut.
    if (!shown(grid) || grid.dataset.close || (!phone && Math.max(...[...grid.children].map((e) => box(e).right)) > box(grid).right - 1)) continue;
    const cells = [...grid.querySelectorAll('.wl-value-grid__item:not(.wl-value-grid__lead, .wl-value-grid__under)')].filter((e) => box(e).width > 0), xs = [...new Set(cells.map((e) => Math.round(box(e).left)))].sort((a, b) => a - b), step = phone ? 0 : steps.value;
    if (phone) { const third = (right - left - 2 * steps.gap) / 3 + steps.gap; for (const x of xs) { const n = (x - left) / third; if (Math.abs(n - Math.round(n)) * third > 1.5 && !cells.some((c) => box(c).width > third - steps.gap + 1) && !grid.matches('.wl-value-grid--two')) wrong.push(`a value stands ${off(x - left)} px in, on no third`); } }
    else for (let i = 1; i < xs.length; i++) { const by = xs[i] - xs[i - 1], wide = cells.some((c) => Math.round(box(c).left) === xs[i - 1] && box(c).width > step - steps.gap + 1); if (Math.abs(by - step) > 1.5 && !wide) wrong.push(`two values stand ${by} px apart, not ${step}`); }
  }

  // Lone links start at the left edge on a phone, and several in a row have the usual gap.
  if (phone) {
    const links = [...document.querySelectorAll('.wl-app-shell__top .wl-button--link, .wl-app-shell__below .wl-button--link, .wl-app-shell__between')].filter(shown), rows = new Map();
    for (const l of links) { const r = box(l), row = [...rows.keys()].find((y) => Math.abs(y - r.top) < 12) ?? r.top; rows.set(row, [...(rows.get(row) ?? []), l]); }
    for (const row of rows.values()) {
      row.sort((a, b) => first(a) - first(b));
      const beforeIt = [...document.querySelectorAll('.wl-app-shell__top :is(button, a), .wl-page-before__line > span')].filter((e) => !row.includes(e) && shown(e) && !row.some((l) => e.contains(l) || l.contains(e)) && box(e).top < box(row[0]).bottom - 12 && box(e).bottom > box(row[0]).top + 12 && box(e).right <= box(row[0]).left);
      if (!beforeIt.length) onLeft(row[0], `the link "${row[0].textContent}"`);
      for (let i = 1; i < row.length; i++) { const by = first(row[i]) - last(row[i - 1]); if (by < 7 || by > 34) wrong.push(`the links "${row[i - 1].textContent}" and "${row[i].textContent}" stand ${off(by)} px apart`); }
    }
  }

  // From one block to the next: a step of the space tokens.
  const top = document.querySelector('.wl-app-shell__top');
  if (top) {
    const blocks = ['.wl-app-shell__values', '.wl-app-shell__said', '.wl-app-shell__boxes'].map((s) => document.querySelector(s)).filter((e) => e && shown(e) && box(e).height > 0);
    for (let i = 1; i < blocks.length; i++) {
      const by = box(blocks[i]).top - Math.max(box(blocks[i - 1]).bottom, blocks[i].matches('.wl-app-shell__boxes') && beside ? box(side).bottom : -Infinity);
      if (!steps.space.some((s) => Math.abs(s - by) < 0.6)) wrong.push(`${blocks[i].className} stands ${off(by)} px under ${blocks[i - 1].className}, which is no step`);
    }
  }

  // The one airport in flight begins where the arrival's block begins before the flight.
  const blocks = [...document.querySelectorAll('.wl-weather-block')].filter(shown), one = blocks.length === 1 && !phone ? blocks[0] : null, starts = right - 2 * (px('--wl-size-axis') - pad);
  if (one && box(one).left > left + 1 && Math.abs(box(one).left - starts) > 1) wrong.push(`the airport begins at ${off(box(one).left)}, the arrival's block at ${off(starts)}`);

  // The pages that are read. What begins or ends near an edge of its column does it on the edge; what is drawn as a box does it with that.
  const page = document.querySelector('.wl-app-shell__page');
  if (page) {
    // What has places of its own: rows that slide, drawings, and what lies over the page.
    const OWN = '.wl-tabs, .wl-said, .wl-digits, .wl-popover, .wl-bottom-sheet, .wl-dialog, .wl-toast, .wl-chart, .wl-line';
    const COLUMNS = '.wl-page-logbook > *, .wl-page-insights__last > *, .wl-page-insights__beside > *, .wl-page-insights__notes > *, .wl-page-events__lists, .wl-page-events__globe, .wl-row-group, .wl-sections__list, .wl-sections__one, .wl-page-first__apps > *';
    // Words with a place at the right end of their row. The name under a picture begins with it, and ends where its words do.
    const ENDS = 'button, a, .wl-event-list__time, .wl-row__version, .wl-step-list__by';
    const asked = page.querySelector('.wl-page-first'), lists = page.querySelector('.wl-page-flows');
    const edges = (e) => { const c = e.closest(COLUMNS) ?? asked; return c ? box(c) : { left, right: lists ? Math.min(right, left + px('--wl-size-read')) : right }; };
    const drawn = (e) => { let found = null; for (let p = e; p && p !== page; p = p.parentElement) { const s = getComputedStyle(p), r = box(p); if (parseFloat(s.borderLeftWidth) > 0 || (!/^(transparent|rgba\(.*, 0\))$/.test(s.backgroundColor) && r.height > 3)) found = p; } return found; };
    const seen = new Set(), near = (part, l, r, ends) => {
      const at = edges(part), a = l - at.left, b = r - at.right;
      if ((a < -0.6 && a > -16) || (a > 2.3 && a < 16)) wrong.push(`${name(part)} begins ${off(a)} px off the edge of its column`);
      if (b > 0.6 || (ends && b < -2.1 && b > -16)) wrong.push(`${name(part)} ends ${off(b)} px off the edge of its column`);
    };
    // A sign after words ends where they do.
    const whole = (e) => { if (!seen.has(e)) { seen.add(e); const r = box(e); near(e, r.left, r.right, !e.matches('.wl-icon') || !(e.parentElement.textContent.trim() || e.closest('[class*="__opens"]'))); } };
    const texts = document.createTreeWalker(page, NodeFilter.SHOW_TEXT), range = document.createRange();
    // Words that go on right where others end do not begin there: their line begins with those before them.
    let ahead = null;
    for (let n = texts.nextNode(); n; n = texts.nextNode()) {
      const e = n.parentElement, words = n.data.trim();
      if (!words || e.closest(OWN) || !shown(e)) continue;
      const frame = drawn(e);
      if (frame) { whole(frame); continue; }
      const s = getComputedStyle(e), font = `${s.fontWeight} ${s.fontSize} ${s.fontFamily}`, size = parseFloat(s.fontSize) / 1000, a = letter(font, words[0]), z = letter(font, words.at(-1));
      range.selectNodeContents(n);
      const rows = [...range.getClientRects()].filter((r) => r.width > 1), at = edges(e);
      // Words that stand at the right end there; a line that breaks ends where it breaks.
      const goesOn = ahead && rows[0] && Math.abs(ahead.right - rows[0].left) < 0.6 && ahead.top < rows[0].bottom && ahead.bottom > rows[0].top, begins = goesOn ? ahead.begins : rows[0]?.left - a.actualBoundingBoxLeft * size;
      if (rows.length) ahead = { begins: rows.length > 1 ? rows.at(-1).left : begins, right: rows.at(-1).right, top: rows.at(-1).top, bottom: rows.at(-1).bottom };
      rows.forEach((r, i) => near(e, i ? r.left : begins, r.right - (z.width - z.actualBoundingBoxRight) * size, rows.length === 1 && r.left > (at.left + at.right) / 2 && Boolean(e.closest(ENDS)) && !e.closest('.wl-picture-choice__name')));
    }
    for (const e of page.querySelectorAll('.wl-icon, input, [role="switch"], .wl-step-list__mark')) if (!e.closest(`${OWN}, .wl-event-list__open`) && shown(e) && box(e).width > 1) whole(drawn(e) ?? e);

    // Flows is as wide as what is read, and the rows of a section as a row may be; the first start stands in the middle, and its first and last stop on its edges.
    if (lists) { const by = box(lists.querySelector('.wl-step-list__step') ?? lists).right - Math.min(right, left + px('--wl-size-read')); if (Math.abs(by) > 1) wrong.push(`the page ends ${off(by)} px off the width of what is read`); }
    const rows = [...page.querySelectorAll('.wl-sections__inner')].find((e) => box(e).width);
    if (rows) { const place = box(rows.parentElement), by = box(rows).right - Math.min(place.left + rows.parentElement.clientWidth - parseFloat(getComputedStyle(rows.parentElement).paddingRight), box(rows).left + px('--wl-size-row')); if (Math.abs(by) > 1) wrong.push(`the rows end ${off(by)} px off the width of a row`); }
    const stops = asked ? [...asked.querySelectorAll('.wl-line-node')] : [];
    if (stops.length) { onColumn(stops[0], first, box(asked).left, 'begins'); onColumn(stops.at(-1), last, box(asked).right, 'ends'); }
    // The small words of a chart: its first sign, the word of its band and the name of a row begin where the drawing does.
    for (const c of page.querySelectorAll('.wl-chart')) for (const e of c.querySelectorAll('.wl-trend-line__band, [data-row]')) onColumn(e, first, box(c).left, 'begins');
    for (const c of page.querySelectorAll('.wl-chart__key')) if (box(c).width) { const sign = c.querySelector('.wl-chart__swatch'); if (sign) onColumn(sign, first, box(c).left, 'begins'); }
  }
  // In a panel over the page: what begins near the words of its title begins under them.
  for (const panel of document.querySelectorAll('.wl-dialog, .wl-popover, .wl-bottom-sheet')) {
    const texts = document.createTreeWalker(panel, NodeFilter.SHOW_TEXT), range = document.createRange(); let edge = null;
    for (let n = texts.nextNode(); n; n = texts.nextNode()) {
      const e = n.parentElement; if (!n.data.trim() || !shown(e) || e.closest('.wl-chart, .wl-button, .wl-choice, .wl-text-field, .wl-select-box, input, textarea')) continue;
      range.selectNodeContents(n); const at = Math.min(...[...range.getClientRects()].map((r) => r.left)); edge ??= at;
      if (Math.abs(at - edge) > 2.3 && Math.abs(at - edge) < 16) wrong.push(`${name(e)} begins ${off(at - edge)} px off the words of its panel`);
    }
  }
  function onColumn(e, end, line, does) { const by = end(e) - line; if (Math.abs(by) > 2.1) wrong.push(`${name(e)} ${does} ${off(by)} px off the edge of its column`); }
  // Every press has the room of a finger, 44 px, and a button on a phone is 48 high. What reaches over its words, as at a small choice, counts.
  for (const e of document.querySelectorAll('.wl-app-shell__main :is(button, a[href], [role="radio"])')) {
    if (!shown(e) || !box(e).width || e.closest('.wl-app-shell__below')) continue;
    const over = getComputedStyle(e, '::after'), more = over.position === 'absolute' && over.content !== 'none', tall = Math.max(box(e).height, more ? parseFloat(over.height) || 0 : 0), broad = Math.max(box(e).width, more ? parseFloat(over.width) || 0 : 0);
    const least = phone && e.matches('.wl-button') ? 48 : 44;
    if (Math.min(broad, tall) < 43.4 || tall < least - 0.6) wrong.push(`the press "${(e.getAttribute('aria-label') || e.textContent).trim().slice(0, 40)}" is ${off(broad)} by ${off(tall)} px, and has to be ${least} high`);
  }
  // The flight's line and the main button are in the first screen. A flight that is over is a page that scrolls.
  const stage = document.querySelector('.wl-app-shell__stage');
  if (stage && stage.scrollTop === 0 && !stage.matches('[data-below]:not([data-before])')) for (const [what, e] of [['the line', document.querySelector('.wl-line-node circle, .wl-line__start')], ['the main button', document.querySelector('.wl-app-shell__top .wl-button:not(.wl-button--quiet, .wl-button--link)')]]) {
    // On a phone the reminder of a report, its button and Dispatch come before the line: with the whole form it begins under them, and what is pressed is in the first screen.
    if (what === 'the line' && phone && stage.matches('[data-before]') && stage.querySelector('.wl-app-shell__top [data-press="fly.reportSent"]') && side?.querySelector('[data-press="fly.dispatch"]')) continue;
    if (e && shown(e) && (box(e).bottom > box(stage).bottom || box(e).top < 0)) wrong.push(`${what} is off the first screen by ${off(box(e).bottom - box(stage).bottom)} px`);
  }

  // A part that is meant to stand on a line carries its mark.
  for (const [what, inside] of [['.wl-header', ''], ['.wl-header__end', ''], ['.wl-sentence', ''], ['.wl-greeting', ''], ['.wl-lead-value', ' [data-align]'], ['.wl-app-shell__boxes', ''], ['.wl-set-by', ''], ['.wl-page-before__line', ''], ['.wl-select-box__label', '']]) {
    for (const e of document.querySelectorAll(`.wl-app-shell__main ${what}`)) if (shown(e) && !e.closest('.wl-app-shell__below') && !(inside ? e.querySelector(inside) : e.matches('[data-align]'))) wrong.push(`${what} has no mark`);
  }
  return [...new Set(wrong)];
}
