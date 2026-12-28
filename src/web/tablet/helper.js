// What a style can't say in the tablet's browser (2017). Plain ES5, loaded between the filler and the page's script.
// It works when the page changes, at most once in a frame, and never by the clock. It sends nothing to anyone.
(function (window) {
  'use strict';
  var document = window.document, html = document.documentElement;
  // From the build (convert.mjs): what the styles ask for.
  var page = /*PAGE*/{ marks: [], boxes: [], parts: [], still: '', attributes: ['class', 'href'], fields: false };
  var each = function (list, f) { Array.prototype.forEach.call(list, f); };
  var find = function (selector) { return document.querySelectorAll(selector); };
  var px = function (text) { return parseFloat(text) || 0; };

  // Attributes for the selectors

  function put(name, now) {
    each(find('[' + name + ']'), function (el) { if (now.indexOf(el) < 0) el.removeAttribute(name); });
    now.forEach(function (el) { if (!el.hasAttribute(name)) el.setAttribute(name, ''); });
  }
  /** From an element that stands at the last step of a condition back to those the condition is true for. */
  function back(el, steps, i, base, found) {
    var by = steps[i][0], next = by === ' ' || by === '>' ? 'parentElement' : 'previousElementSibling', far = by === ' ' || by === '~';
    for (el = el[next]; el; el = far ? el[next] : null) {
      if (!el.matches(i ? steps[i - 1][1] : base)) continue;
      if (i) back(el, steps, i - 1, base, found);
      else if (found.indexOf(el) < 0) found.push(el);
    }
  }
  function marks() {
    page.marks.forEach(function (mark) {
      var found = [];
      if (!mark[2]) found = Array.prototype.slice.call(find(mark[1]));
      else mark[2].forEach(function (way) { each(find(way[0]), function (el) { back(el, way[1], way[1].length - 1, mark[1], found); }); });
      put(mark[0], found);
    });
    page.parts.forEach(function (name) {
      each(find('[style*="' + name + '"]'), function (el) {
        var part = String(px(el.style.getPropertyValue(name)) / 100);
        if (el.style.getPropertyValue(name + '-part') !== part) el.style.setProperty(name + '-part', part);
      });
    });
  }
  /** What stands in a container of this width. All are measured before anything is written. */
  function boxes() {
    var seen = [], widths = [];
    page.boxes.map(function (box) {
      return Array.prototype.filter.call(find(box[1]), function (el) {
        var around = el.parentElement && el.parentElement.closest(box[2]);
        if (!around) return false;
        var i = seen.indexOf(around);
        if (i < 0) { i = seen.push(around) - 1; var s = window.getComputedStyle(around); widths.push(around.clientWidth - px(s.paddingLeft) - px(s.paddingRight)); }
        return widths[i] >= box[3] && widths[i] <= box[4];
      });
    }).forEach(function (now, i) { put(page.boxes[i][0], now); });
  }

  // Gaps in flex boxes: margins between what stands in them

  var OTHER = { Left: 'Right', Right: 'Left', Top: 'Bottom', Bottom: 'Top' };
  var noGap = false, wrapped = [];
  function knowsGap() {
    var box = document.createElement('div');
    box.style.cssText = 'position:absolute;visibility:hidden;display:flex;flex-direction:column;grid-row-gap:9px';
    box.innerHTML = '<i></i><i></i>';
    document.body.appendChild(box);
    var known = box.offsetHeight === 9;
    document.body.removeChild(box);
    return known;
  }
  function out(style) { return style.display === 'none' || style.position === 'absolute' || style.position === 'fixed'; }
  function drawn(el, which) {
    var s = window.getComputedStyle(el, which);
    return !!s.content && s.content !== 'none' && s.content !== 'normal' && !out(s);
  }
  /** What stands in a flex box, in its order: { el, style }; { text }, its first and last node, for bare text; { put } for what a style puts in. */
  function items(box) {
    var list = [];
    if (drawn(box, '::before')) list.push({ put: 'Before' });
    for (var n = box.firstChild; n; n = n.nextSibling) {
      if (n.nodeType === 3) {
        var last = list[list.length - 1];
        if (/\S/.test(n.nodeValue)) { if (last && last.text) last.text[1] = n; else list.push({ text: [n, n] }); }
        continue;
      }
      if (n.nodeType !== 1) continue;
      var style = window.getComputedStyle(n);
      if (!out(style)) list.push({ el: n, style: style, order: +style.order || 0 });
    }
    if (drawn(box, '::after')) list.push({ put: 'After' });
    if (list.some(function (item) { return item.order; })) {
      list = list.map(function (item, i) { return { item: item, order: item.order || 0, i: i }; })
        .sort(function (a, b) { return a.order - b.order || a.i - b.i; }).map(function (x) { return x.item; });
    }
    return list;
  }
  function auto(item, side) { return (item.style.counterIncrement + ' ' + item.style.counterReset).indexOf('auto-' + side.toLowerCase()) >= 0; }
  function own(item, side) { return item.el ? px(item.style['margin' + side]) : 0; }
  function place(item) {
    if (item.el) return item.el.getBoundingClientRect();
    var range = document.createRange();
    range.setStartBefore(item.text[0]);
    range.setEndAfter(item.text[1]);
    return range.getBoundingClientRect();
  }
  function margin(item, side, value) {
    if (!item.el) return;
    var el = item.el, sides = el.getAttribute('data-gap') || '';
    if (sides.indexOf(side) < 0) el.setAttribute('data-gap', sides + side + ' ');
    el.style['margin' + side] = value + 'px';
  }
  function gaps() {
    each(find('[data-gap]'), function (el) {
      el.getAttribute('data-gap').trim().split(' ').forEach(function (side) { el.style['margin' + side] = ''; });
      el.removeAttribute('data-gap');
    });
    ['data-gap-before', 'data-gap-after'].forEach(function (name) { each(find('[' + name + ']'), function (el) { el.removeAttribute(name); }); });
    var work = [];
    wrapped = [];
    each(document.body.getElementsByTagName('*'), function (el) {
      if (!el.firstChild || !el.style || el.ownerSVGElement !== undefined) return;
      var s = window.getComputedStyle(el);
      if (s.display !== 'flex' && s.display !== 'inline-flex') return;
      var row = px(s.gridRowGap), col = px(s.gridColumnGap);
      if (!row && !col) return;
      var across = s.flexDirection.indexOf('row') === 0, turned = /reverse/.test(s.flexDirection), by = across ? col : row;
      var side = across ? (turned ? 'Right' : 'Left') : turned ? 'Bottom' : 'Top', list = items(el);
      for (var i = 1; i < list.length; i++) {
        var at = list[i], before = list[i - 1];
        if (at.el && !auto(at, side)) { at.lead = own(at, side); if (by) work.push([at, side, at.lead + by]); }
        else if (by && before.el && !auto(before, OTHER[side])) work.push([before, OTHER[side], own(before, OTHER[side]) + by]);
        // Neither can have a margin of the helper's: tablet.css gives it to what the style put in.
        else if (by && (before.put || at.put)) { el.setAttribute('data-gap-' + (before.put || at.put).toLowerCase(), ''); el.style.setProperty('--gap-text', by + 'px'); }
      }
      if (across && s.flexWrap === 'wrap' && list.length > 1) {
        wrapped.push({ el: el, list: list.filter(function (item) { return item.el || item.text; }), row: row, col: col, turned: turned, side: side, at: 1, begun: 0 });
      }
    });
    work.forEach(function (w) { margin(w[0], w[1], w[2]); });
    lines(wrapped);
  }
  /**
   * Lines of a flex box that wraps. All stand as if in one line, so the first line breaks where it should. Then line by
   * line: what begins the next one loses its gap to the side and gets the one above.
   * Bare text can't have a margin: where it begins a line, the gap above it is missing.
   */
  function begins(box, i) {
    var a = box.list[i - 1], b = box.list[i], from = place(a), to = place(b);
    if (b.lead === undefined) return to.top >= from.bottom - 0.5;
    var lead = b.lead + (box.begun === i ? 0 : box.col), end = a.end;
    return box.turned ? to.right + lead > from.left - end + 0.5 : to.left - lead < from.right + end - 0.5;
  }
  function lines(open) {
    open.forEach(function (box) { box.list.forEach(function (item) { item.top = own(item, 'Top'); item.end = own(item, OTHER[box.side]); }); });
    for (var round = 0; open.length && round < 40; round++) {
      var found = open.map(function (box) {
        // A box in a box waits for the outer one.
        if (open.some(function (o) { return o !== box && o.el.contains(box.el); })) return 'waits';
        if (box.begun && !begins(box, box.begun)) return 'back';
        for (var i = box.at; i < box.list.length; i++) if (begins(box, i)) return i;
        return 'done';
      });
      open = open.filter(function (box, n) {
        var i = found[n], item = box.list[box.begun];
        if (i === 'waits') return true;
        if (i === 'done') return false;
        if (i === 'back') {
          // Without its gap it fits the line before: it keeps the room, on its other side.
          margin(item, OTHER[box.side], item.end + box.col);
          var next = box.list[box.begun + 1];
          if (next && next.lead !== undefined) { margin(next, box.side, next.lead); next.lead -= box.col; }
          box.begun = 0;
          return true;
        }
        if (!box.lower) { box.lower = true; if (box.row) box.list.slice(i).forEach(function (it) { margin(it, 'Top', it.top + box.row); }); }
        if (box.list[i].lead !== undefined) margin(box.list[i], box.side, box.list[i].lead);
        box.begun = i;
        box.at = i + 1;
        return true;
      });
    }
  }

  // That browser sets the content of a button in the middle, as high as it is; a grid and a flex box are as high as the button.
  // One that draws the button as a grid makes a column of its own only as wide as the content: there it gets the button's width too.

  function fills() {
    var boxes = Array.prototype.filter.call(find('button > wl-in'), function (el) { el.style.minHeight = el.style.minWidth = ''; return /grid|flex/.test(window.getComputedStyle(el).display); });
    boxes.map(function (el) {
      var s = window.getComputedStyle(el.parentNode), wide = el.parentNode.clientWidth - px(s.paddingLeft) - px(s.paddingRight);
      return [el.parentNode.clientHeight - px(s.paddingTop) - px(s.paddingBottom), wide - el.offsetWidth > 1 ? wide + 'px' : ''];
    }).forEach(function (room, i) { boxes[i].style.minHeight = room[0] + 'px'; boxes[i].style.minWidth = room[1]; });
  }

  // Icons: the older name of the link

  var XLINK = 'http://www.w3.org/1999/xlink';
  function icons() {
    each(document.getElementsByTagName('use'), function (use) {
      var to = use.getAttribute('href');
      if (to && use.getAttributeNS(XLINK, 'href') !== to) use.setAttributeNS(XLINK, 'xlink:href', to);
    });
  }

  // When

  var asked = false, watcher;
  var helper = window.tabletHelper = { passes: 0, longest: 0 };
  function pass() {
    var from = window.performance.now();
    asked = false;
    if (document.body) { icons(); marks(); boxes(); if (noGap) gaps(); fills(); }
    // What the pass itself changed is no news.
    watcher.takeRecords();
    helper.passes++;
    helper.last = window.performance.now() - from;
    helper.longest = Math.max(helper.longest, helper.last);
  }
  function ask() { if (!asked) { asked = true; window.requestAnimationFrame(pass); } }
  watcher = new window.MutationObserver(function (list) {
    if (list.some(function (m) { return m.type !== 'characterData' || m.target.parentNode && m.target.parentNode.closest('button') || wrapped.some(function (box) { return box.el.contains(m.target); }); })) ask();
  });
  function start() {
    noGap = !knowsGap();
    watcher.observe(html, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: page.attributes });
    if (page.parts.length) new window.MutationObserver(ask).observe(html, { attributes: true, attributeFilter: ['style'] });
    ask();
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
  window.addEventListener('resize', ask);
  // Letters of another width break the lines elsewhere.
  window.addEventListener('load', ask);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(ask);
  // A weight that a later screen is the first to use.
  if (document.fonts && document.fonts.addEventListener) document.fonts.addEventListener('loadingdone', ask);
  if (page.fields) ['focusin', 'focusout', 'input', 'change'].forEach(function (type) { document.addEventListener(type, ask, true); });

  // A finger: it scrolls the list it drags, and what it lets go of is not pressed. The page itself stands still.

  var FAR = 8, drag = null, moved = false;
  function list(el, axis) {
    for (; el && el !== document.body && el.nodeType === 1; el = el.parentNode) {
      var room = axis === 'X' ? el.scrollWidth - el.clientWidth : el.scrollHeight - el.clientHeight;
      if (room > 1 && /auto|scroll/.test(window.getComputedStyle(el)['overflow' + axis])) return el;
    }
    return null;
  }
  function moves(el) { return el.closest('input, textarea, select, [contenteditable], [role=slider]' + (page.still && ', ' + page.still)); }
  document.addEventListener('mousedown', function (e) {
    moved = false;
    drag = e.button || !e.target.closest || moves(e.target) ? null : { on: e.target, x: e.clientX, y: e.clientY };
  }, true);
  document.addEventListener('mousemove', function (e) {
    if (!drag) return;
    if (!e.buttons) { drag = null; return; }
    var x = drag.x - e.clientX, y = drag.y - e.clientY;
    if (!moved) {
      if (Math.max(Math.abs(x), Math.abs(y)) < FAR) return;
      moved = true;
      drag.axis = Math.abs(x) > Math.abs(y) ? 'X' : 'Y';
      drag.list = list(drag.on, drag.axis);
    }
    if (drag.list) drag.list[drag.axis === 'X' ? 'scrollLeft' : 'scrollTop'] += drag.axis === 'X' ? x : y;
    drag.x = e.clientX; drag.y = e.clientY;
    e.preventDefault();
  }, true);
  document.addEventListener('mouseup', function () {
    drag = null;
    // The click comes with this event or not at all.
    if (moved) window.setTimeout(function () { moved = false; }, 0);
  }, true);
  document.addEventListener('click', function (e) { if (moved) { moved = false; e.stopPropagation(); e.preventDefault(); } }, true);
  ['selectstart', 'dragstart'].forEach(function (type) { document.addEventListener(type, function (e) { if (drag) e.preventDefault(); }, true); });
  document.addEventListener('scroll', function (e) {
    if (e.target !== document && e.target !== html && e.target !== document.body) return;
    [html, document.body].forEach(function (el) { if (el.scrollTop) el.scrollTop = 0; if (el.scrollLeft) el.scrollLeft = 0; });
  }, true);
}(window));
