/* gallery.js: the gallery's Appearance and Density switches, the live
   contrast table and the icon list. Gallery only. */
(function () {
  var root = document.documentElement;
  var $ = function (s, el) { return (el || document).querySelector(s); };
  var $$ = function (s, el) { return Array.prototype.slice.call((el || document).querySelectorAll(s)); };

  /* ---------- appearance and density ---------- */
  function setPressed(attr, value) {
    $$("[" + attr + "]").forEach(function (b) { b.setAttribute("aria-pressed", String(b.getAttribute(attr) === value)); });
  }
  function applyTheme(t) {
    if (t === "dark" || t === "light") root.setAttribute("data-theme", t); else root.removeAttribute("data-theme");
    setPressed("data-g-theme", t === "dark" || t === "light" ? t : "system");
    try { localStorage.setItem("wp-gallery-theme", t); } catch (e) {}
    renderMeasured();
  }
  function applyDensity(d) {
    if (d === "touch" || d === "compact") root.setAttribute("data-density", d); else root.removeAttribute("data-density");
    setPressed("data-g-density", d === "touch" || d === "compact" ? d : "auto");
    try { localStorage.setItem("wp-gallery-density", d); } catch (e) {}
  }
  $$("[data-g-theme]").forEach(function (b) { b.addEventListener("click", function () { applyTheme(b.getAttribute("data-g-theme")); }); });
  $$("[data-g-density]").forEach(function (b) { b.addEventListener("click", function () { applyDensity(b.getAttribute("data-g-density")); }); });
  setPressed("data-g-theme", root.getAttribute("data-theme") || "system");
  setPressed("data-g-density", root.getAttribute("data-density") || "auto");
  matchMedia("(prefers-color-scheme: light)").addEventListener("change", renderMeasured);

  /* ---------- colour measurement ---------- */
  var probe = document.createElement("span");
  probe.style.display = "none";
  document.body.appendChild(probe);
  function rgbOf(token) {
    probe.style.color = "";
    probe.style.color = "var(--color-" + token + ")";
    var m = getComputedStyle(probe).color.match(/[\d.]+/g);
    return m ? m.slice(0, 3).map(Number) : [0, 0, 0];
  }
  function hexOf(rgb) { return "#" + rgb.map(function (v) { return Math.round(v).toString(16).padStart(2, "0"); }).join("").toUpperCase(); }
  function lum(rgb) {
    var c = rgb.map(function (v) { v /= 255; return v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); });
    return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
  }
  function ratio(a, b) { var x = lum(rgbOf(a)), y = lum(rgbOf(b)); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); }

  /* [token, chip text token or null, [[fg, bg, min], ...]] */
  var groups = [
    ["Surfaces", [
      ["bg-app", "text", [["text", "bg-app", 4.5], ["text-muted", "bg-app", 4.5]]],
      ["bg-sunken", "text", [["text-faint", "bg-sunken", 4.5], ["border-control", "bg-sunken", 3]]],
      ["surface-card", "text", [["text", "surface-card", 4.5], ["text-muted", "surface-card", 4.5]]],
      ["surface-raised", "text", [["text", "surface-raised", 4.5], ["text-muted", "surface-raised", 4.5]]],
      ["surface-hover", "text", [["text-muted", "surface-hover", 4.5], ["text-faint", "surface-hover", 4.5]]],
      ["surface-pressed", "text", [["text", "surface-pressed", 4.5]]],
      ["surface-overlay", "text", [["text", "surface-overlay", 4.5], ["text-muted", "surface-overlay", 4.5]]],
      ["surface-disabled", "text-disabled", []],
      ["surface-inverse", "text-inverse", [["text-inverse", "surface-inverse", 4.5]]],
      ["highlight-bg", "text", [["text-muted", "highlight-bg", 4.5]]],
      ["skeleton", null, []],
      ["track", null, [["text-muted", "track", 3]]]
    ]],
    ["Text", [
      ["text", null, [["text", "surface-card", 4.5], ["text", "bg-app", 4.5]]],
      ["text-muted", null, [["text-muted", "surface-card", 4.5], ["text-muted", "bg-app", 4.5]]],
      ["text-faint", null, [["text-faint", "surface-card", 4.5], ["text-faint", "bg-app", 4.5]]],
      ["text-disabled", null, [["text-disabled", "surface-card", 0]]],
      ["text-inverse", null, [["text-inverse", "surface-inverse", 4.5]]],
      ["text-on-accent", null, [["text-on-accent", "accent", 4.5]]],
      ["text-on-danger", null, [["text-on-danger", "danger-solid", 4.5]]]
    ]],
    ["Borders and focus", [
      ["border-subtle", null, [["border-subtle", "surface-card", 0]]],
      ["border", null, [["border", "surface-card", 0]]],
      ["border-control", null, [["border-control", "surface-card", 3], ["border-control", "bg-app", 3]]],
      ["border-strong", null, [["border-strong", "surface-card", 3]]],
      ["focus-ring", null, [["focus-ring", "surface-card", 3], ["focus-ring", "bg-app", 3]]]
    ]],
    ["Accent (interaction only)", [
      ["accent", "text-on-accent", [["text-on-accent", "accent", 4.5], ["accent", "surface-card", 3]]],
      ["accent-hover", "text-on-accent", [["text-on-accent", "accent-hover", 4.5]]],
      ["accent-pressed", "text-on-accent", [["text-on-accent", "accent-pressed", 4.5]]],
      ["accent-text", null, [["accent-text", "surface-card", 4.5], ["accent-text", "bg-app", 4.5]]],
      ["accent-subtle", "accent-text", [["accent-text", "accent-subtle", 4.5]]],
      ["accent-border", null, []]
    ]],
    ["Danger (failed, errors, destructive)", [
      ["danger-fg", null, [["danger-fg", "surface-card", 4.5], ["danger-fg", "danger-bg", 4.5]]],
      ["danger-bg", "danger-fg", [["text", "danger-bg", 4.5]]],
      ["danger-border", null, []],
      ["danger-solid", "text-on-danger", [["text-on-danger", "danger-solid", 4.5]]],
      ["danger-solid-hover", "text-on-danger", [["text-on-danger", "danger-solid-hover", 4.5]]]
    ]]
  ];

  function ratioLine(fg, bg, min) {
    var r = ratio(fg, bg);
    var div = document.createElement("div");
    div.className = "g-ratio";
    if (min && r < min) div.setAttribute("data-fail", "");
    div.innerHTML = "<span>" + fg + " on " + bg + "</span><b>" + r.toFixed(2) + ":1" + (min ? (r >= min ? "" : " fail") : "") + "</b>";
    return div;
  }

  function renderSwatches() {
    var host = $("#g-swatches");
    host.innerHTML = "";
    groups.forEach(function (g) {
      var h = document.createElement("div"); h.className = "g-sub"; h.textContent = g[0]; host.appendChild(h);
      var grid = document.createElement("div"); grid.className = "g-swatches"; host.appendChild(grid);
      g[1].forEach(function (s) {
        var card = document.createElement("div"); card.className = "g-swatch";
        var chip = document.createElement("div"); chip.className = "g-chip";
        chip.style.background = "var(--color-" + s[0] + ")";
        if (s[1]) { chip.style.color = "var(--color-" + s[1] + ")"; chip.textContent = "Aa 8,400"; }
        var body = document.createElement("div"); body.className = "g-swatch-body";
        body.innerHTML = '<span class="g-swatch-name">--color-' + s[0] + '</span><span class="g-swatch-hex">' + hexOf(rgbOf(s[0])) + "</span>";
        s[2].forEach(function (p) { body.appendChild(ratioLine(p[0], p[1], p[2])); });
        card.appendChild(chip); card.appendChild(body); grid.appendChild(card);
      });
    });
  }

  var statuses = [
    ["ok", "Ok", "i-ok"], ["needs-you", "Needs you", "i-needs-you"], ["mismatch", "Doesn't match", "i-mismatch"],
    ["not-connected", "Not connected", "i-plug"], ["running", "Running", "i-running"], ["info", "Info", "i-info"]
  ];
  function renderStatus() {
    var tb = $("#g-status-table tbody");
    tb.innerHTML = "";
    statuses.forEach(function (s) {
      var k = "status-" + s[0] + "-";
      var cell = function (t) { return '<td class="g-mono"><span class="g-mini" style="background: var(--color-' + t + ')"></span>' + hexOf(rgbOf(t)) + "</td>"; };
      var rc = function (a, b, min) { var r = ratio(a, b); return '<td class="g-mono"' + (r < min ? ' style="color: var(--color-danger-fg)"' : "") + ">" + r.toFixed(2) + ":1</td>"; };
      var tr = document.createElement("tr");
      tr.innerHTML = '<td class="g-mono">' + s[0] + "</td>" +
        '<td><span class="wp-badge" data-tone="' + s[0] + '"><svg class="wp-icon" aria-hidden="true"><use href="#' + s[2] + '"/></svg>' + s[1] + "</span></td>" +
        cell(k + "fg") + cell(k + "bg") + cell(k + "border") +
        rc(k + "fg", k + "bg", 4.5) + rc(k + "fg", "surface-card", 4.5) + rc("text", k + "bg", 4.5);
      tb.appendChild(tr);
    });
  }

  function renderType() {
    var roles = [["figure", "19:40Z · 8,400"], ["display", "Sofia to Frankfurt"], ["display-sm", "15,598 kg payload"], ["title", "Get ready"], ["title-sm", "Payload"], ["body-lg", "Continue: start boarding"], ["body", "Any2GSX boards and loads exactly these figures."], ["label", "162 of 180 · 84 kg each"], ["caption", "SimBrief · 4 min ago"]];
    var host = $("#g-type"); host.innerHTML = "";
    var cs = getComputedStyle(root);
    roles.forEach(function (r) {
      var size = cs.getPropertyValue("--type-" + r[0] + "-size").trim(), lead = cs.getPropertyValue("--type-" + r[0] + "-leading").trim();
      var row = document.createElement("div"); row.className = "g-type-row";
      var mono = r[0] === "figure" || r[0] === "display-sm";
      row.innerHTML = "<code>--type-" + r[0] + "<br>" + size + " / " + lead + "</code>" +
        '<span style="font-size: var(--type-' + r[0] + '-size); line-height: var(--type-' + r[0] + "-leading)" + (mono ? "; font-family: var(--font-mono); font-variant-numeric: tabular-nums" : "") + '; font-weight: var(--weight-' + (/title|display|figure/.test(r[0]) ? "semibold" : "regular") + ')">' + r[1] + "</span>";
      host.appendChild(row);
    });
  }

  function renderScales() {
    var cs = getComputedStyle(root);
    var host = $("#g-space"); host.innerHTML = "";
    ["0-5", "1", "2", "3", "4", "5", "6", "8", "10", "12"].forEach(function (k) {
      var v = cs.getPropertyValue("--space-" + k).trim();
      var row = document.createElement("div"); row.className = "g-space-row";
      row.innerHTML = "<span>--space-" + k + " · " + v + '</span><span class="g-space-bar" style="width: var(--space-' + k + ')"></span>';
      host.appendChild(row);
    });
    var list = function (id, names) {
      var ul = $(id); ul.innerHTML = "";
      names.forEach(function (n) { var li = document.createElement("li"); li.innerHTML = "<b>" + n + "</b> " + cs.getPropertyValue(n).trim(); ul.appendChild(li); });
    };
    list("#g-motion-list", ["--duration-fast", "--duration-base", "--ease-out", "--ease-in-out", "--control-h-sm", "--control-h-md", "--control-h-lg", "--hit-min", "--hit-main"]);
    list("#g-z-list", ["--z-base", "--z-raised", "--z-sticky", "--z-action-bar", "--z-banner", "--z-backdrop", "--z-dialog", "--z-popover", "--z-toast", "--z-tooltip"]);
  }

  function renderMeasured() { renderSwatches(); renderStatus(); renderType(); renderScales(); }
  renderMeasured();
  $$("[data-g-density]").forEach(function (b) { b.addEventListener("click", renderScales); });

  $("#g-motion-btn").addEventListener("click", function () { $("#g-motion-dot").toggleAttribute("data-moved"); });

  /* ---------- dialog ---------- */
  var dlg = $("#g-dialog");
  $("#g-open-dialog").addEventListener("click", function () { dlg.showModal(); });
  $$("[data-g-close]", dlg).forEach(function (b) { b.addEventListener("click", function () { dlg.close(); }); });

  /* ---------- menu, select, popover ---------- */
  var openTrigger = null;
  function closePopup() {
    if (!openTrigger) return;
    $("#" + openTrigger.getAttribute("data-g-toggle")).hidden = true;
    openTrigger.setAttribute("aria-expanded", "false");
    openTrigger = null;
  }
  $$("[data-g-toggle]").forEach(function (t) {
    t.addEventListener("click", function (e) {
      e.stopPropagation();
      var was = openTrigger === t;
      closePopup();
      if (was) return;
      var pop = $("#" + t.getAttribute("data-g-toggle"));
      pop.hidden = false; t.setAttribute("aria-expanded", "true"); openTrigger = t;
      var first = pop.querySelector(".wp-menu__item");
      if (first) first.focus();
    });
  });
  document.addEventListener("click", function (e) {
    if (!openTrigger) return;
    var pop = $("#" + openTrigger.getAttribute("data-g-toggle"));
    if (pop.contains(e.target) && !e.target.closest(".wp-menu__item")) return;
    var t = openTrigger; closePopup(); t.focus();
  });
  document.addEventListener("keydown", function (e) {
    if (e.key === "Escape" && openTrigger) { var t = openTrigger; closePopup(); t.focus(); }
  });

  /* ---------- tooltip ---------- */
  $$("[data-g-tooltip]").forEach(function (t) {
    var tip = $("#" + t.getAttribute("data-g-tooltip"));
    var show = function () { tip.hidden = false; }, hide = function () { tip.hidden = true; };
    t.addEventListener("mouseenter", show); t.addEventListener("focus", show);
    t.addEventListener("mouseleave", hide); t.addEventListener("blur", hide);
    t.addEventListener("keydown", function (e) { if (e.key === "Escape") hide(); });
  });

  /* ---------- switch, checkbox, radio, tabs ---------- */
  $$('[role="switch"], [role="checkbox"]').forEach(function (b) {
    b.addEventListener("click", function () { if (!b.disabled) b.setAttribute("aria-checked", String(b.getAttribute("aria-checked") !== "true")); });
  });
  $$('[role="radio"]').forEach(function (b) {
    b.addEventListener("click", function () {
      if (b.disabled) return;
      $$('[role="radio"]', b.closest('[role="radiogroup"]')).forEach(function (r) { r.setAttribute("aria-checked", String(r === b)); r.tabIndex = r === b ? 0 : -1; });
    });
  });
  $$('[role="tab"]').forEach(function (tab) {
    tab.addEventListener("click", function () {
      $$('[role="tab"]', tab.parentNode).forEach(function (t) {
        var on = t === tab; t.setAttribute("aria-selected", String(on)); t.tabIndex = on ? 0 : -1;
        var p = t.getAttribute("aria-controls"); if (p) $("#" + p).hidden = !on;
      });
    });
  });
  /* ---------- shell frames follow the gallery's appearance and density ---------- */
  function syncFrames() {
    var q = [];
    var t = root.getAttribute("data-theme"); if (t) q.push("theme=" + encodeURIComponent(t));
    var d = root.getAttribute("data-density"); if (d) q.push("density=" + encodeURIComponent(d));
    $$("[data-g-frame]").forEach(function (f) {
      var src = "screens/_template.html?frame=" + encodeURIComponent(f.getAttribute("data-g-frame")) + (q.length ? "&" + q.join("&") : "");
      if (f.getAttribute("src") !== src) f.setAttribute("src", src);
    });
    /* round 12: any screen, data-g-src="screens/13-fly.html?frame=1" */
    $$("[data-g-src]").forEach(function (f) {
      var base = encodeURI(f.getAttribute("data-g-src"));
      if (!/^screens\/[\w-]+\.html(\?[\w=&-]*)?$/.test(base)) return; // only a page of this design system
      var src = base + (q.length ? (base.indexOf("?") < 0 ? "?" : "&") + q.join("&") : "");
      if (f.getAttribute("src") !== src) f.setAttribute("src", src);
    });
  }
  syncFrames();
  $$("[data-g-theme], [data-g-density]").forEach(function (b) { b.addEventListener("click", syncFrames); });

  /* ---------- icon list ---------- */
  (window.wpIcons || []).forEach(function (n) {
    var li = document.createElement("li");
    li.innerHTML = '<svg class="wp-icon" aria-hidden="true"><use href="#' + n + '"/></svg>' + n;
    $("#g-icons").appendChild(li);
  });
  (window.wpAppIcons || []).forEach(function (n) {
    var li = document.createElement("li");
    li.innerHTML = '<svg class="wp-icon" aria-hidden="true"><use href="#' + n + '"/></svg>' + n;
    $("#g-app-icons").appendChild(li);
  });

  /* ---------- segmented control ---------- */
  $$(".wp-segmented").forEach(function (g) {
    $$(".wp-segmented__item", g).forEach(function (b) {
      b.addEventListener("click", function (e) {
        e.stopImmediatePropagation();
        if (b.disabled) return;
        $$(".wp-segmented__item", g).forEach(function (o) { o.setAttribute("aria-checked", String(o === b)); o.tabIndex = o === b ? 0 : -1; });
      });
    });
  });
})();
