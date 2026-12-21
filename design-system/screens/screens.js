/*
 * wayPoint EFB screens: the small shared behaviour of the static frames.
 * Plain script, no framework, no network. Load it in <head>, before the
 * stylesheets, so ?theme and ?density apply before the first paint:
 *   <script src="screens.js"></script>
 * Screen authors write markup only. Everything below is declarative.
 *
 * URL
 *   ?theme=light|dark       forces the appearance (default: System)
 *   ?density=touch|compact  forces the density
 *   ?frame=n                shows only frame n (the nth section.frame),
 *                           full screen, without its label. Without it
 *                           every frame stacks, one viewport each.
 *
 * Tips (round 14)
 *   .wp-tip > .wp-tip__trigger[aria-controls] + .wp-tip__body (a popover)
 *   Opens like any popup (click, tap, Enter, Space) and also when a mouse
 *   rests on it for --delay-tip; leaving closes a tip the mouse opened. A
 *   click on a tip the mouse opened keeps it open.
 *   ?tips=off, or switching off [data-tips-switch] (Settings, Look, Show
 *   tips), sets data-tips="off" on the root: every .wp-tip and .wp-hint
 *   hides. The switch shows the current value on load.
 *
 * Links between screens
 *   a[href="13-fly.html?frame=1"]  a plain link; theme and density in
 *                                   the current URL are carried over.
 *   [data-goto="05-in-flight.html?frame=2"]  the same on a button.
 *   a[href="#"]                     does nothing (no jump to the top).
 *
 * Popups that do not block the page (term popovers, InfoPopovers, menus)
 *   trigger: aria-controls="{popup id}" aria-expanded="false"
 *            (and aria-haspopup="menu" for a menu)
 *   popup:   .wp-popover | .wp-menu | .wp-tooltip, with hidden
 *   A click, tap, Enter or Space toggles it. One is open at a time. Esc or
 *   a click outside closes it and returns focus to the trigger. Choosing a
 *   .wp-menu__item closes its menu. A .wp-popover (a tip too) opens in the
 *   browser's top layer, placed from its trigger, as on the page.
 *
 * Disclosures (anything else a button shows and hides in place)
 *   trigger: aria-controls="{region id}" aria-expanded; region: hidden.
 *   Toggles only on its trigger. <details class="wp-disclosure"> needs
 *   nothing (native).
 *
 * Sheets and dialogs (modal)
 *   trigger: data-opens="{id}"  (a button; also allowed on a container
 *            such as a card, where a tap anywhere opens it: keep a
 *            real button with the same data-opens inside for keyboards)
 *   target:  .wp-sheet | .wp-dialog | .wp-app__side (the tablet tool
 *            rack), with hidden until open (not on .wp-app__side)
 *   close:   data-closes="{id}" on any button, or data-closes="" for the
 *            nearest open sheet, dialog, popup, toast or callout.
 *   Opening: removes hidden, sets data-open, adds a .wp-dialog-backdrop
 *   before it (one you wrote with data-closes="{id}" is reused), makes the
 *   rest of the .wp-app inert (the action bar's primary then draws as a
 *   secondary), moves focus to the target's [autofocus], its title or its
 *   first control, and keeps Tab inside. Esc, Close or the scrim closes
 *   it and returns focus to the trigger.
 *   Drawn open in a static frame: give the target data-open (no hidden)
 *   and write the backdrop; screens.js then treats it as open.
 *
 * Choices
 *   [role="tab"] in [role="tablist"]: selects, shows its aria-controls
 *     panel, hides the others. Arrow keys move.
 *   [role="radio"] in [role="radiogroup"]: one checked (aria-checked).
 *     Works for .wp-radio, .wp-segmented__item and picked cards
 *     (.wp-card or .wp-city-card with role="radio"). Arrow keys move.
 *   .wp-segmented__item[aria-pressed]: one pressed per .wp-segmented.
 *   [role="checkbox"], [role="switch"]: toggles aria-checked.
 *   .wp-choice: a click on the row's text works the control inside.
 *   Disabled controls (disabled, aria-disabled="true") do nothing.
 *
 * Appearance
 *   [data-theme-set="light|dark|system"]: sets the page's appearance on
 *   click (the wizard's Appearance control on the Done step). On load the
 *   control shows the active appearance: with ?theme=dark the Dark radio
 *   (or pressed item) is the checked one.
 *
 * Copy
 *   [data-copy="text"] on a button: copies the text to the clipboard and
 *   shows a short "Copied" toast in the screen's .wp-toast-viewport (one
 *   is made if the screen has none). data-copy="#id" copies that
 *   element's text instead. The toast goes by itself after a few seconds
 *   or with its Dismiss button. ("Copy position", 06 frame 2; the
 *   Callsign and Type an ask hands over, 09.)
 *
 * Swap (an ask wayPoint cannot see, 04)
 *   [data-swaps="{id} {id}"] on a button: a press hides the button and
 *   shows the named elements; focus moves to the first of them. The ask
 *   primary "Open {tool}" turns into "Done" this way after it was pressed
 *   once, with "Open {tool}" kept beside it as a plain button.
 *
 * From and To by ICAO (the Start screen, 08)
 *   input[data-icao-for="{box id}"]: as the pilot types, the box shows
 *   only its child whose data-icao equals the code ("EDDF": the city card
 *   with name and skyline), [data-icao=""] while fewer than four letters
 *   are typed, or [data-icao="?"] for a code it does not know (then the
 *   input gets aria-invalid). The letters are shown upper case.
 *   data-icao-gate="{button id}" on the inputs (From and To): that
 *   button stays aria-disabled until every input naming it resolves
 *   (data-icao-optional on an input lets it stay empty: Just fly).
 *   [data-icao-text="{input id}"] shows the resolved code in a line
 *   ("for LBSF to EDDF"), or its data-icao-empty words until then.
 *   Runs once on load, so a frame drawn with a value shows its card.
 *
 * Picking a flow (08)
 *   Nothing new: each card's choose button is a [role="radio"] in the
 *   cards' [role="radiogroup"]; CSS makes the checked card the featured
 *   one (From, To, the primary Start) and the others compact.
 *
 * The profile strip (.wp-profile, flight screens)
 *   svg.wp-profile__svg[data-points="minute,feet,kg;..."][data-t0][data-t1]
 *   (minutes count from 19:00Z in the example evening). Moving the mouse
 *   over the chart, a tap or click on it, or Left and Right while it has
 *   focus shows the time, the height and the planned fuel at that point
 *   (g.wp-profile__probe). A tap on a marker ([data-probe="words"]) shows
 *   plan against actual instead. Esc, or leaving the chart, hides it.
 *   The caps and "How measured" (button.wp-vital__main) are ordinary
 *   popovers: aria-controls and aria-expanded, as above.
 */
(function () {
  "use strict";
  var root = document.documentElement;
  var query = new URLSearchParams(location.search);
  var theme = query.get("theme");
  var density = query.get("density");
  var frame = query.get("frame");
  if (theme === "light" || theme === "dark") root.setAttribute("data-theme", theme);
  if (density === "touch" || density === "compact") root.setAttribute("data-density", density);
  if (frame) root.setAttribute("data-frame", frame);
  if (query.get("tips") === "off") root.setAttribute("data-tips", "off");

  var MODAL = ".wp-sheet, .wp-dialog, .wp-app__side";
  var POPUP = ".wp-popover, .wp-menu, .wp-tooltip";
  var FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), summary, [tabindex]:not([tabindex="-1"])';
  var stack = []; /* open modals, last on top: { el, trigger, backdrop, inerted } */

  function $$(sel, ctx) { return Array.prototype.slice.call((ctx || document).querySelectorAll(sel)); }
  function byId(id) { return id ? document.getElementById(id) : null; }
  function isDisabled(el) { return el.disabled || el.getAttribute("aria-disabled") === "true" || el.hasAttribute("data-disabled"); }
  function visible(el) { return !!(el.offsetWidth || el.offsetHeight || el.getClientRects().length); }

  /* ---------------------------------------------------------------- frames */
  function showFrame() {
    if (!frame) return;
    $$(".frame").forEach(function (el, i) { el.hidden = String(i + 1) !== frame; });
  }

  /* ----------------------------------------------------------------- links */
  function carry(href) {
    if (!/\.html(\?|#|$)/.test(href) || /^[a-z]+:/i.test(href)) return href;
    var parts = href.split("#"), base = parts[0], hash = parts[1] ? "#" + parts[1] : "";
    var q = base.indexOf("?") >= 0 ? new URLSearchParams(base.slice(base.indexOf("?") + 1)) : new URLSearchParams();
    var path = base.indexOf("?") >= 0 ? base.slice(0, base.indexOf("?")) : base;
    if (theme && !q.has("theme")) q.set("theme", theme);
    if (density && !q.has("density")) q.set("density", density);
    var qs = q.toString();
    return path + (qs ? "?" + qs : "") + hash;
  }

  /* ---------------------------------------------------------------- popups */
  function popupOf(trigger) { return byId(trigger.getAttribute("aria-controls")); }
  function isPopup(el) { return el && el.matches(POPUP); }
  function setPopup(trigger, open) {
    var p = popupOf(trigger);
    if (!p) return;
    p.hidden = !open;
    trigger.setAttribute("aria-expanded", String(open));
    if (p.matches(".wp-popover")) onTop(p, trigger, open);
  }

  /* A .wp-popover opens in the browser's top layer, over every layer and
   * clipped by nothing, as the page does it (web/src/topLayer.ts, the same
   * rules): under the trigger, left edges in line ([data-align="end"]:
   * right edges), above when there is no room below ([data-side="top"]:
   * above first), never nearer than 8 px to the window's edge. A scroll
   * that moves the trigger, or a new window width, closes it. A browser
   * without showPopover keeps the drawing in the anchor. */
  var EDGE = 8, GAP = 4, shownOnTop = null;
  function placeOnTop(p, trigger) {
    var vw = document.documentElement.clientWidth || innerWidth, vh = document.documentElement.clientHeight || innerHeight;
    var s = p.style;
    s.position = "fixed"; s.right = "auto"; s.bottom = "auto"; s.left = "0px"; s.top = "0px";
    s.maxWidth = ""; s.maxHeight = ""; s.overflow = "";
    var r = p.getBoundingClientRect();
    if (r.width > vw - 2 * EDGE) { s.maxWidth = (vw - 2 * EDGE) + "px"; r = p.getBoundingClientRect(); }
    if (r.height > vh - 2 * EDGE) { s.maxHeight = (vh - 2 * EDGE) + "px"; s.overflow = "auto"; r = p.getBoundingClientRect(); }
    var t = trigger.getBoundingClientRect();
    var left = p.getAttribute("data-align") === "end" ? t.right - r.width : t.left;
    left = Math.max(EDGE, Math.min(left, vw - EDGE - r.width));
    var below = t.bottom + GAP, above = t.top - GAP - r.height;
    var fitsBelow = below + r.height <= vh - EDGE, fitsAbove = above >= EDGE, top;
    if (p.getAttribute("data-side") === "top") top = fitsAbove || (!fitsBelow && t.top > vh - t.bottom) ? above : below;
    else top = fitsBelow || (!fitsAbove && vh - t.bottom >= t.top) ? below : above;
    top = Math.max(EDGE, Math.min(top, vh - EDGE - r.height));
    s.left = Math.round(left) + "px"; s.top = Math.round(top) + "px";
  }
  function onTop(p, trigger, open) {
    if (typeof p.showPopover !== "function") return;
    if (!open) {
      if (shownOnTop && shownOnTop.p === p) shownOnTop = null;
      try { p.hidePopover(); } catch (e) { /* not in the top layer */ }
      p.removeAttribute("popover");
      ["position", "left", "top", "right", "bottom", "max-width", "max-height", "overflow"].forEach(function (k) { p.style.removeProperty(k); });
      return;
    }
    p.setAttribute("popover", "manual");
    try { p.showPopover(); } catch (e) { p.removeAttribute("popover"); return; }
    shownOnTop = { p: p, trigger: trigger };
    shownWide = innerWidth;
    placeOnTop(p, trigger);
  }
  document.addEventListener("scroll", function (e) {
    if (!shownOnTop) return;
    var t = e.target;
    if (t !== document && t.nodeType === 1 && (shownOnTop.p.contains(t) || !t.contains(shownOnTop.trigger))) return;
    setPopup(shownOnTop.trigger, false);
  }, { capture: true, passive: true });
  /* only a new width closes it; a new height alone (a phone's address bar, the soft keyboard) places it again */
  var shownWide = innerWidth;
  addEventListener("resize", function () {
    if (!shownOnTop) return;
    if (innerWidth !== shownWide) setPopup(shownOnTop.trigger, false); else placeOnTop(shownOnTop.p, shownOnTop.trigger);
  });
  function closePopups(except) {
    $$('[aria-controls][aria-expanded="true"]').forEach(function (t) {
      if (t === except) return;
      var p = popupOf(t);
      if (isPopup(p) && !(except && p.contains(except))) setPopup(t, false);
    });
  }

  /* ---------------------------------------------------------------- modals */
  function titleOf(el) { return el.querySelector(".wp-sheet__title, .wp-dialog__title, .wp-app__sheet-title, h1, h2"); }
  function openModal(el, trigger, quiet) {
    if (!el || stack.some(function (m) { return m.el === el; })) return;
    var app = el.closest(".wp-app") || el.parentNode;
    el.hidden = false;
    el.setAttribute("data-open", "");
    if (el.classList.contains("wp-app__side")) {
      var t = titleOf(el);
      el.setAttribute("role", "dialog");
      el.setAttribute("aria-modal", "true");
      if (t && t.id) el.setAttribute("aria-labelledby", t.id);
    }
    var backdrop = null;
    if (!el.classList.contains("wp-app__side")) {
      backdrop = document.querySelector('.wp-dialog-backdrop[data-closes="' + el.id + '"]');
      if (!backdrop) {
        backdrop = document.createElement("div");
        backdrop.className = "wp-dialog-backdrop";
        backdrop.setAttribute("data-closes", el.id);
        backdrop.setAttribute("data-wp-made", "");
        el.parentNode.insertBefore(backdrop, el);
      }
      backdrop.hidden = false;
    }
    var inerted = [];
    Array.prototype.forEach.call(app.children, function (c) {
      if (c === el || c === backdrop || c.matches(".wp-app__scrim, .wp-dialog-backdrop, .wp-toast-viewport") || c.hasAttribute("inert")) return;
      if (c.contains(el)) return;
      c.setAttribute("inert", "");
      inerted.push(c);
    });
    if (trigger && trigger.hasAttribute("aria-expanded")) trigger.setAttribute("aria-expanded", "true");
    stack.push({ el: el, trigger: trigger, backdrop: backdrop, inerted: inerted, drawn: !!quiet });
    if (quiet) return;
    var first = el.querySelector("[autofocus]") || titleOf(el) || el.querySelector(FOCUSABLE);
    if (first) {
      if (!first.matches(FOCUSABLE) && !first.hasAttribute("tabindex")) first.setAttribute("tabindex", "-1");
      first.focus({ preventScroll: true });
    }
  }
  function closeModal(el) {
    var i = -1;
    stack.forEach(function (m, k) { if (m.el === el) i = k; });
    if (i < 0) {
      /* drawn open in markup but never registered */
      el.removeAttribute("data-open");
      if (!el.classList.contains("wp-app__side")) el.hidden = true;
      return;
    }
    var m = stack.splice(i, 1)[0];
    el.removeAttribute("data-open");
    if (el.classList.contains("wp-app__side")) {
      el.removeAttribute("role");
      el.removeAttribute("aria-modal");
    } else {
      el.hidden = true;
    }
    if (m.backdrop) {
      if (m.backdrop.hasAttribute("data-wp-made")) m.backdrop.remove();
      else m.backdrop.hidden = true;
    }
    m.inerted.forEach(function (c) { c.removeAttribute("inert"); });
    var t = m.trigger;
    if (t) {
      if (t.hasAttribute("aria-expanded")) t.setAttribute("aria-expanded", "false");
      if (!t.matches(FOCUSABLE)) t = t.querySelector('[data-opens="' + el.id + '"]') || t;
      if (t.focus) t.focus({ preventScroll: true });
    }
  }
  /* The modal Esc and Tab act on: the last one opened, unless it was only
     drawn open in the markup and focus is elsewhere (stacked frames). */
  function top() {
    var m = stack.length ? stack[stack.length - 1] : null;
    if (m && m.drawn && !m.el.contains(document.activeElement)) return null;
    return m;
  }

  /* --------------------------------------------------------------- choices */
  function pickRadio(r) {
    var group = r.closest('[role="radiogroup"]') || r.parentNode;
    $$('[role="radio"]', group).forEach(function (o) {
      if (o.closest('[role="radiogroup"]') !== r.closest('[role="radiogroup"]')) return;
      var on = o === r;
      o.setAttribute("aria-checked", String(on));
      o.tabIndex = on ? 0 : -1;
    });
  }
  function pickTab(tab) {
    var list = tab.closest('[role="tablist"]');
    $$('[role="tab"]', list).forEach(function (t) {
      var on = t === tab;
      t.setAttribute("aria-selected", String(on));
      t.tabIndex = on ? 0 : -1;
      var p = byId(t.getAttribute("aria-controls"));
      if (p) p.hidden = !on;
    });
  }
  function setTheme(v) {
    if (v === "light" || v === "dark") root.setAttribute("data-theme", v);
    else root.removeAttribute("data-theme");
    showTheme();
  }
  /* every Appearance control shows the active appearance */
  function showTheme() {
    var cur = root.getAttribute("data-theme") || "system";
    $$("[data-theme-set]").forEach(function (el) {
      var on = el.getAttribute("data-theme-set") === cur;
      if (el.getAttribute("role") === "radio") { el.setAttribute("aria-checked", String(on)); el.tabIndex = on ? 0 : -1; }
      else if (el.hasAttribute("aria-pressed")) el.setAttribute("aria-pressed", String(on));
    });
  }

  /* ------------------------------------------------------------------ ICAO */
  function resolveIcao(input) {
    var box = byId(input.getAttribute("data-icao-for"));
    if (!box) return;
    var v = input.value.replace(/[^a-z]/gi, "").toUpperCase().slice(0, 4);
    if (input.value !== v) input.value = v;
    var cards = $$("[data-icao]", box);
    var match = cards.some(function (c) { return c.getAttribute("data-icao") === v && v !== ""; });
    var want = v.length < 4 ? "" : (match ? v : "?");
    cards.forEach(function (c) { c.hidden = c.getAttribute("data-icao") !== want; });
    if (want === "?") input.setAttribute("aria-invalid", "true");
    else input.removeAttribute("aria-invalid");
    input.toggleAttribute("data-icao-ok", match || (v === "" && input.hasAttribute("data-icao-optional")));
    $$('[data-icao-text="' + input.id + '"]').forEach(function (t) {
      t.textContent = match ? v : t.getAttribute("data-icao-empty") || "";
    });
    var gateId = input.getAttribute("data-icao-gate");
    var gate = byId(gateId);
    if (gate) {
      var all = $$('[data-icao-gate="' + gateId + '"]').every(function (i) { return i.hasAttribute("data-icao-ok"); });
      if (all) gate.removeAttribute("aria-disabled");
      else gate.setAttribute("aria-disabled", "true");
    }
  }
  document.addEventListener("input", function (e) {
    if (e.target.matches && e.target.matches("[data-icao-for]")) resolveIcao(e.target);
  });

  /* ------------------------------------------------------------------ copy */
  function legacyCopy(text) {
    var ta = document.createElement("textarea");
    ta.value = text;
    ta.setAttribute("readonly", "");
    ta.className = "wp-visually-hidden";
    document.body.appendChild(ta);
    ta.select();
    try { document.execCommand("copy"); } catch (err) { /* nothing more to try */ }
    document.body.removeChild(ta);
  }
  function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(text).catch(function () { legacyCopy(text); });
    } else {
      legacyCopy(text);
    }
  }
  function copiedToast(from, text) {
    var app = from.closest(".wp-app, .wp-wizard") || document.body;
    var vp = null;
    Array.prototype.forEach.call(app.children, function (c) { if (c.classList.contains("wp-toast-viewport")) vp = c; });
    if (!vp) {
      vp = document.createElement("div");
      vp.className = "wp-toast-viewport";
      app.appendChild(vp);
    }
    var old = vp.querySelector("[data-wp-copied]");
    if (old) vp.removeChild(old);
    var toast = document.createElement("div");
    toast.className = "wp-toast";
    toast.setAttribute("data-tone", "ok");
    toast.setAttribute("role", "status");
    toast.setAttribute("data-wp-copied", "");
    toast.innerHTML = '<span class="wp-toast__icon"><svg class="wp-icon" aria-hidden="true"><use href="#i-ok"/></svg></span>' +
      '<div class="wp-toast__content"><p class="wp-toast__title">Copied</p><p class="wp-toast__body"></p></div>' +
      '<button type="button" class="wp-button wp-button--icon wp-button--ghost wp-button--sm wp-toast__close" data-closes="" aria-label="Dismiss"><svg class="wp-icon" aria-hidden="true"><use href="#i-x"/></svg></button>';
    toast.querySelector(".wp-toast__body").textContent = text;
    vp.appendChild(toast);
    setTimeout(function () { toast.hidden = true; }, 4000);
  }


  /* --------------------------------------------------------- profile strip */
  /* geometry shared with tools/profile-strip.mjs: time runs from 3 % to
     97 % of the width, the ground is at 81 % of the height, FL380 at 26 %;
     the lowest 5,000 ft take a fifth of the plot, the rest is linear */
  var PX0 = 3, PX1 = 97, PGROUND = 81, PTOP = 26, PCEIL = 38000, PLOW = 5000, PLOWSHARE = 0.2;
  function profileData(svg) {
    if (svg._wp) return svg._wp;
    var pts = (svg.getAttribute("data-points") || "").split(";").filter(Boolean).map(function (p) {
      var a = p.split(",");
      return { t: +a[0], alt: +a[1], fuel: a[2] === "" || a[2] == null ? null : +a[2] };
    });
    svg._wp = { t0: +svg.getAttribute("data-t0"), t1: +svg.getAttribute("data-t1"), pts: pts };
    return svg._wp;
  }
  function zulu(min) {
    var r = Math.round(min), h = 19 + Math.floor(r / 60), mm = ((r % 60) + 60) % 60;
    return (h < 10 ? "0" : "") + h + ":" + (mm < 10 ? "0" : "") + mm + "Z";
  }
  function thousands(n) { return String(Math.round(n)).replace(/\B(?=(\d{3})+(?!\d))/g, ","); }
  function probe(svg, t, words) {
    var g = svg.querySelector(".wp-profile__probe");
    var d = profileData(svg);
    if (!g) return;
    if (t == null || !d.pts.length) { g.setAttribute("hidden", ""); svg._wpT = null; return; }
    t = Math.max(d.pts[0].t, Math.min(d.pts[d.pts.length - 1].t, t));
    var a = d.pts[0], b = d.pts[d.pts.length - 1];
    for (var i = 1; i < d.pts.length; i++) if (t <= d.pts[i].t) { a = d.pts[i - 1]; b = d.pts[i]; break; }
    var k = b.t === a.t ? 0 : (t - a.t) / (b.t - a.t);
    var alt = a.alt + (b.alt - a.alt) * k;
    var fuel = a.fuel == null || b.fuel == null ? null : a.fuel + (b.fuel - a.fuel) * k;
    var x = PX0 + (t - d.t0) / (d.t1 - d.t0) * (PX1 - PX0);
    var y = PGROUND - (alt <= PLOW ? alt / PLOW * PLOWSHARE : PLOWSHARE + (alt - PLOW) / (PCEIL - PLOW) * (1 - PLOWSHARE)) * (PGROUND - PTOP);
    var line = g.querySelector(".wp-profile__probe-line"), dot = g.querySelector(".wp-profile__probe-dot"), text = g.querySelector(".wp-profile__probe-text");
    var box = g.querySelector(".wp-profile__probe-box");
    if (!box) {
      box = document.createElementNS("http://www.w3.org/2000/svg", "rect");
      box.setAttribute("class", "wp-profile__probe-box");
      box.setAttribute("rx", "6");
      g.insertBefore(box, text);
    }
    line.setAttribute("x1", x + "%"); line.setAttribute("x2", x + "%");
    dot.setAttribute("cx", x + "%"); dot.setAttribute("cy", y + "%");
    var level = alt >= 10000 ? "FL" + Math.round(alt / 100) : alt < 50 ? "on the ground" : thousands(Math.round(alt / 100) * 100) + " ft";
    text.textContent = words || zulu(t) + " · " + level + (fuel == null ? "" : " · " + thousands(Math.round(fuel / 10) * 10) + " kg plan");
    var right = x > 62;
    text.setAttribute("x", (right ? x - 1.4 : x + 1.4) + "%");
    text.setAttribute("y", "62%");
    text.setAttribute("text-anchor", right ? "end" : "start");
    g.removeAttribute("hidden");
    var bb = text.getBBox();
    box.setAttribute("x", bb.x - 8); box.setAttribute("y", bb.y - 4);
    box.setAttribute("width", bb.width + 16); box.setAttribute("height", bb.height + 8);
    svg._wpT = t;
  }
  function probeTime(svg, clientX) {
    var r = svg.getBoundingClientRect(), d = profileData(svg);
    var pct = (clientX - r.left) / r.width * 100;
    return d.t0 + (pct - PX0) / (PX1 - PX0) * (d.t1 - d.t0);
  }
  document.addEventListener("pointermove", function (e) {
    if (e.pointerType !== "mouse" || !e.target.closest) return;
    var svg = e.target.closest(".wp-profile__svg");
    if (svg && !svg._wpPinned) probe(svg, probeTime(svg, e.clientX));
  });
  document.addEventListener("pointerout", function (e) {
    if (e.pointerType !== "mouse" || !e.target.closest) return;
    var svg = e.target.closest(".wp-profile__svg");
    if (svg && !svg._wpPinned && !(e.relatedTarget && svg.contains(e.relatedTarget))) probe(svg, null);
  });

  /* ----------------------------------------------------------------- click */
  document.addEventListener("click", function (e) {
    var t = e.target;

    /* the profile strip: a tap pins the probe; a marker shows its words */
    var chart = t.closest(".wp-profile__svg");
    if (chart) {
      var mark = t.closest("[data-probe]");
      chart._wpPinned = true;
      probe(chart, probeTime(chart, e.clientX), mark ? mark.getAttribute("data-probe") : null);
      return;
    }
    $$(".wp-profile__svg").forEach(function (c) { if (c._wpPinned) { c._wpPinned = false; probe(c, null); } });

    /* the scrim behind the tablet tool rack */
    if (t.closest(".wp-app__scrim")) {
      var side = t.closest(".wp-app").querySelector(".wp-app__side[data-open]");
      if (side) closeModal(side);
      return;
    }

    var closer = t.closest("[data-closes]");
    if (closer) {
      e.preventDefault();
      var id = closer.getAttribute("data-closes");
      var target = id ? byId(id) : closer.closest("[data-open], " + MODAL + ", " + POPUP + ", .wp-toast, .wp-callout");
      if (!target) return;
      if (target.matches(MODAL)) closeModal(target);
      else if (isPopup(target)) { var tr = document.querySelector('[aria-controls="' + target.id + '"]'); if (tr) setPopup(tr, false); else target.hidden = true; }
      else target.hidden = true;
      return;
    }

    var opener = t.closest("[data-opens]");
    if (opener && !isDisabled(opener)) {
      e.preventDefault();
      closePopups();
      openModal(byId(opener.getAttribute("data-opens")), opener);
      return;
    }

    var copy = t.closest("[data-copy]");
    if (copy && !isDisabled(copy)) {
      e.preventDefault();
      var what = copy.getAttribute("data-copy");
      var src = what.charAt(0) === "#" ? byId(what.slice(1)) : null;
      var text = src ? src.textContent.replace(/\s+/g, " ").trim() : what;
      copyText(text);
      copiedToast(copy, text);
      return;
    }

    var swap = t.closest("[data-swaps]");
    if (swap && !isDisabled(swap)) {
      e.preventDefault();
      var shown = swap.getAttribute("data-swaps").split(/\s+/).map(byId).filter(Boolean);
      shown.forEach(function (el) { el.hidden = false; });
      swap.hidden = true;
      if (shown[0] && shown[0].focus) shown[0].focus({ preventScroll: true });
      return;
    }

    var goto = t.closest("[data-goto]");
    if (goto && !isDisabled(goto)) {
      e.preventDefault();
      // Only a page of this design system, or a place in this one.
      var to = encodeURI(goto.getAttribute("data-goto"));
      if (/^((screens\/)?[\w-]+\.html(\?[\w=&-]*)?)?(#[\w-]*)?$/.test(to)) location.href = carry(to);
      return;
    }

    var themeSet = t.closest("[data-theme-set]");
    if (themeSet && !isDisabled(themeSet)) setTheme(themeSet.getAttribute("data-theme-set"));

    var tab = t.closest('[role="tab"]');
    if (tab && !isDisabled(tab)) { pickTab(tab); return; }

    var radio = t.closest('[role="radio"]');
    if (radio && !isDisabled(radio)) { pickRadio(radio); return; }

    var pressed = t.closest(".wp-segmented__item[aria-pressed]");
    if (pressed && !isDisabled(pressed)) {
      $$(".wp-segmented__item[aria-pressed]", pressed.closest(".wp-segmented")).forEach(function (o) { o.setAttribute("aria-pressed", String(o === pressed)); });
      return;
    }

    var check = t.closest('[role="checkbox"], [role="switch"]');
    if (check && !isDisabled(check)) {
      check.setAttribute("aria-checked", String(check.getAttribute("aria-checked") !== "true"));
      if (check.hasAttribute("data-tips-switch")) showTips(check.getAttribute("aria-checked") === "true");
      return;
    }

    var choice = t.closest(".wp-choice");
    if (choice && !choice.hasAttribute("data-disabled")) {
      var control = choice.querySelector('[role="checkbox"], [role="switch"], [role="radio"]');
      if (control && !t.closest("a, button, input, select")) { control.click(); return; }
    }

    var item = t.closest(".wp-menu__item");
    if (item) {
      var menu = item.closest(".wp-menu");
      var mt = menu && document.querySelector('[aria-controls="' + menu.id + '"]');
      if (mt) { setPopup(mt, false); mt.focus(); }
      if (item.matches('a[href="#"]')) e.preventDefault();
      return;
    }

    var trigger = t.closest("[aria-controls][aria-expanded]");
    if (trigger && !isDisabled(trigger)) {
      var region = popupOf(trigger);
      if (region) {
        e.preventDefault();
        var open = trigger.getAttribute("aria-expanded") !== "true";
        if (isPopup(region)) closePopups(trigger);
        setPopup(trigger, open);
        return;
      }
    }

    /* a click outside any open popup closes it */
    if (!t.closest(POPUP)) closePopups();

    var link = t.closest("a[href]");
    if (link) {
      var href = link.getAttribute("href");
      if (href === "#") { e.preventDefault(); return; }
      var carried = carry(href);
      if (carried !== href) { e.preventDefault(); location.href = carried; }
    }
  });

  /* -------------------------------------------------------------- keyboard */
  document.addEventListener("keydown", function (e) {
    if (e.key === "Escape") {
      var pinned = $$(".wp-profile__svg").filter(function (c) { return c._wpPinned; })[0];
      if (pinned) { pinned._wpPinned = false; probe(pinned, null); return; }
      var openTrigger = document.querySelector('[aria-controls][aria-expanded="true"]');
      if (openTrigger && isPopup(popupOf(openTrigger))) {
        setPopup(openTrigger, false);
        openTrigger.focus();
        return;
      }
      var m = top();
      if (m) { e.preventDefault(); closeModal(m.el); }
      return;
    }
    if (e.key === "Tab") {
      var mt = top();
      if (!mt || !visible(mt.el)) return;
      var f = $$(FOCUSABLE, mt.el).filter(visible);
      if (!f.length) return;
      var first = f[0], last = f[f.length - 1];
      if (!mt.el.contains(document.activeElement)) { e.preventDefault(); first.focus(); }
      else if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
      else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
      return;
    }
    var arrows = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };
    var pchart = e.target.closest && e.target.closest(".wp-profile__svg");
    if (pchart && (e.key === "ArrowRight" || e.key === "ArrowLeft")) {
      e.preventDefault();
      var pd = profileData(pchart);
      var from = pchart._wpT == null ? (pd.pts.length ? pd.pts[0].t : pd.t0) : pchart._wpT + (e.key === "ArrowRight" ? 5 : -5);
      pchart._wpPinned = true;
      probe(pchart, from);
      return;
    }
    if (arrows[e.key]) {
      var cur = e.target.closest('[role="tab"], [role="radio"]');
      if (!cur) return;
      var isTab = cur.getAttribute("role") === "tab";
      var group = cur.closest(isTab ? '[role="tablist"]' : '[role="radiogroup"]');
      if (!group) return;
      var items = $$(isTab ? '[role="tab"]' : '[role="radio"]', group).filter(function (o) { return !isDisabled(o); });
      var next = items[(items.indexOf(cur) + arrows[e.key] + items.length) % items.length];
      e.preventDefault();
      next.focus();
      if (isTab) pickTab(next); else { pickRadio(next); if (next.hasAttribute("data-theme-set")) setTheme(next.getAttribute("data-theme-set")); }
    }
  });

  /* ------------------------------------------------------------------ tips */
  function showTips(on) {
    if (on) root.removeAttribute("data-tips"); else root.setAttribute("data-tips", "off");
    $$("[data-tips-switch]").forEach(function (s) { s.setAttribute("aria-checked", String(on)); });
    if (!on) closePopups();
  }
  var tipTimer = 0;
  function tipDelay() { return parseInt(getComputedStyle(root).getPropertyValue("--delay-tip"), 10) || 500; }
  if (window.matchMedia && matchMedia("(hover: hover) and (pointer: fine)").matches) {
    document.addEventListener("mouseover", function (e) {
      var tip = e.target.closest && e.target.closest(".wp-tip");
      if (!tip || tip.contains(e.relatedTarget)) return;
      var tr = tip.querySelector(".wp-tip__trigger");
      if (!tr || tr.getAttribute("aria-expanded") === "true") return;
      clearTimeout(tipTimer);
      tipTimer = setTimeout(function () { closePopups(tr); setPopup(tr, true); tr.setAttribute("data-hover-open", ""); }, tipDelay());
    });
    document.addEventListener("mouseout", function (e) {
      var tip = e.target.closest && e.target.closest(".wp-tip");
      if (!tip || tip.contains(e.relatedTarget)) return;
      clearTimeout(tipTimer);
      var tr = tip.querySelector(".wp-tip__trigger[data-hover-open]");
      if (tr) { tr.removeAttribute("data-hover-open"); setPopup(tr, false); }
    });
  }
  /* a click on a tip the mouse opened pins it instead of closing it */
  document.addEventListener("click", function (e) {
    var tr = e.target.closest && e.target.closest(".wp-tip__trigger[data-hover-open]");
    if (tr) { tr.removeAttribute("data-hover-open"); e.stopPropagation(); }
  }, true);

  /* --------------------------------------------------------- motion (round 15)
   * Countdown: .wp-countdown[data-state="running"] counts its
   * .wp-countdown__value down once a second and keeps --remaining in step
   * (the still arc under reduced motion); at zero data-state="done".
   * Stop in it sets data-state="stopped". Changed: [data-changed] goes after
   * hold + fade; its was line then reads its data-after text. */
  function msVar(name, fallback) {
    var v = getComputedStyle(root).getPropertyValue(name).trim();
    return v ? parseFloat(v) * (v.indexOf("ms") > -1 ? 1 : 1000) : fallback;
  }
  function runCountdown(el) {
    var val = el.querySelector(".wp-countdown__value");
    var total = parseInt(val.textContent, 10) || 10, left = total;
    el.style.setProperty("--countdown", total + "s");
    var t = setInterval(function () {
      if (el.getAttribute("data-state") !== "running") { clearInterval(t); return; }
      left -= 1;
      el.style.setProperty("--remaining", String(Math.max(left, 0) / total));
      if (left > 0) { val.textContent = String(left); return; }
      clearInterval(t);
      el.setAttribute("data-state", "done");
      var done = el.getAttribute("data-done");
      if (done) val.textContent = done;
    }, 1000);
  }
  document.addEventListener("click", function (e) {
    var stop = e.target.closest && e.target.closest(".wp-countdown [data-stop]");
    if (stop) stop.closest(".wp-countdown").setAttribute("data-state", "stopped");
  });
  function settleChanged(el) {
    setTimeout(function () {
      el.removeAttribute("data-changed");
      var was = el.nextElementSibling;
      if (was && was.classList.contains("wp-changed__was") && was.hasAttribute("data-after")) was.textContent = was.getAttribute("data-after");
    }, msVar("--motion-changed-hold", 2000) + msVar("--motion-changed-fade", 600));
  }

  /* Panels over the wallpaper (round 15): the slider sets --panel-opacity on
   * its preview and on every app drawn with a wallpaper, live. */
  document.addEventListener("input", function (e) {
    var r = e.target.closest && e.target.closest("[data-panel-opacity]");
    if (!r) return;
    var v = r.value + "%";
    var out = r.parentNode.querySelector(".wp-range-field__value");
    if (out) out.textContent = v;
    $$(".wp-panel-preview, .wp-app:has(> .wp-app__wallpaper)").forEach(function (el) { el.style.setProperty("--panel-opacity", v); });
  });

  /* ------------------------------------------------------------------ init */
  function init() {
    $$(".wp-countdown[data-state=\"running\"]").forEach(runCountdown);
    $$(".wp-changed[data-changed]").forEach(settleChanged);
    showFrame();
    showTheme();
    $$("[data-tips-switch]").forEach(function (s) { s.setAttribute("aria-checked", String(root.getAttribute("data-tips") !== "off")); });
    $$("[data-icao-for]").forEach(resolveIcao);
    /* sheets and dialogs drawn open in the markup count as open */
    $$(".wp-sheet[data-open], .wp-dialog[data-open], .wp-app__side[data-open]").forEach(function (el) {
      if (!el.hidden) openModal(el, null, true);
    });
  }
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init);
  else init();
})();
