  // Notices the airline wants read before its site goes on, as seen on 1 January 2027: the sentence, on any page, or the list the site sends
  // the pilot to instead of the page asked for. They are the pilot's to read: nothing is pressed or followed while they stand.
  var must = (function () {
    var plain = function (text) { return String(text || '').replace(/\s+/g, ' ').trim().toLowerCase(); };
    var says = function (el) { return plain(el.textContent).indexOf('you have some unread must read notices') >= 0; };
    var shown = function (el) { return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden'; };
    var some = function (list, test) { return Array.prototype.some.call(list, test); };
    // Judged at the innermost element that holds the sentence: one that is hidden says nothing.
    var said = !!document.body && says(document.body) && some(document.body.querySelectorAll('*'), function (el) { return says(el) && !some(el.children, says) && shown(el); });
    var listed = /^\/phoenix\/notams\/?$/.test(location.pathname) && (said || !signIn());
    if (!said && !listed) return undefined;
    var rows = Array.prototype.filter.call(document.querySelectorAll('tr.notam-must-read'), shown).length;
    // With a next page there may be more of them.
    var more = some(document.querySelectorAll('a, button'), function (el) {
      return (/\bnext\b/.test(el.getAttribute('rel') || '') || /^next( page)?$/.test(plain(el.getAttribute('aria-label') || el.textContent))) && !el.disabled && shown(el);
    });
    return { said: said, listed: listed, unread: rows && !more ? rows : null, marked: rows > 0 };
  })();
  // Only a pilot who is signed in gets to see the sentence, whatever fields stand beside it.
  if (must && must.said) signIn = function () { return false; };
  if (must && command && command.do && ['look', 'list', 'aircraftList'].indexOf(command.do) < 0) return { done: false, notices: true };

  var LABELS = {
    open: ['Additional Booking'],
    view: ['View Booking'],
    aircraft: ['Aircraft'],
    from: ['From', 'Departure', 'Departure airport'],
    to: ['To', 'Arrival', 'Arrival airport']
  };
  var tidy = function (text) { return String(text || '').replace(/\s+/g, ' ').trim(); };
  var same = function (text, names) {
    var t = tidy(text).toLowerCase();
    return names.some(function (n) { return n.toLowerCase() === t; });
  };
  var all = function (root, selector) { return Array.prototype.slice.call(root.querySelectorAll(selector)); };
  var seen = function (el) {
    return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden';
  };
  var labelText = function (label) {
    var copy = label.cloneNode(true);
    all(copy, 'select, input, textarea, output').forEach(function (c) { c.remove(); });
    return copy.textContent;
  };
  var byIds = function (ids) {
    return String(ids || '').split(/\s+/).map(function (id) {
      var el = id && document.getElementById(id);
      return el ? el.textContent : '';
    }).join(' ');
  };
  var nameOf = function (el) {
    if (el.getAttribute('aria-labelledby')) return tidy(byIds(el.getAttribute('aria-labelledby')));
    if (el.getAttribute('aria-label')) return tidy(el.getAttribute('aria-label'));
    if (el.labels && el.labels.length) return tidy(labelText(el.labels[0]));
    if (el.tagName === 'INPUT') return el.type === 'submit' || el.type === 'button' ? tidy(el.value) : '';
    if (el.tagName === 'DD') {
      var before = el.previousElementSibling;
      return before && before.tagName === 'DT' ? tidy(before.textContent) : '';
    }
    var role = el.getAttribute('role');
    if (el.tagName === 'BUTTON' || el.tagName === 'A' || role === 'button' || role === 'link' || role === 'option') return tidy(el.textContent);
    return '';
  };
  var combo = function (names) {
    var found = all(document, 'button[role=combobox]').filter(function (b) {
      return same(nameOf(b), names) && !b.closest('dialog, [role=dialog]');
    });
    if (found.length > 1) found = found.filter(seen);
    return found.length === 1 ? found[0] : null;
  };
  var isCombo = function (el) { return el.tagName === 'BUTTON' && el.getAttribute('role') === 'combobox'; };
  var FIELDS = 'input:not([type=hidden]):not([type=password]):not([type=submit]):not([type=button]), select, textarea, output, dd, [aria-label], [aria-labelledby]';
  var field = function (root, names) {
    var found = all(root, FIELDS).filter(function (el) {
      return el.tagName !== 'BUTTON' && el.tagName !== 'A' && same(nameOf(el), names);
    });
    // The form's own field counts before the summaries that repeat it.
    if (found.length > 1) {
      var typed = found.filter(function (el) { return /^(INPUT|SELECT|TEXTAREA)$/.test(el.tagName) && !el.closest('dialog, [role=dialog]'); });
      if (typed.length === 1) return typed[0];
    }
    return found.length === 1 ? found[0] : null;
  };
  var valueOf = function (el) {
    if (!el) return null;
    if (isCombo(el)) return el.querySelector('[data-value]') ? tidy(el.textContent) : '';
    if (el.tagName === 'SELECT') return el.selectedIndex < 0 ? '' : tidy(el.options[el.selectedIndex].textContent);
    if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') return tidy(el.value);
    if (el.getAttribute('role') === 'listbox') {
      var picked = all(el, '[role=option][aria-selected=true]');
      return picked.length === 1 ? tidy(picked[0].textContent) : '';
    }
    return tidy(el.textContent);
  };
  var code = function (text) {
    if (text === null) return null;
    // "XEXB / XHB": the list's own way.
    var first = text.match(/^([A-Z][A-Z0-9]{3}) \/ /);
    if (first) return first[1];
    var found = text.match(/\b[A-Z]{4}\b/g);
    return found && found.length === 1 ? found[0] : text;
  };
  var headed = function (text, names) {
    var t = tidy(text).toLowerCase();
    return names.some(function (n) { n = n.toLowerCase(); return t === n || t.indexOf(n + ' (') === 0; });
  };
  var bookingOpen = function () {
    var link = function (names, path) {
      return all(document, 'a[href]').some(function (a) {
        return a.host === location.host && a.pathname.replace(/\/$/, '') === path && same(a.textContent, names);
      });
    };
    return link(LABELS.view, '/phoenix/flight-center/booking') || link(LABELS.open, '/phoenix/flight-center/routes');
  };
  var says = function (words) {
    return all(document, 'body *').some(function (el) {
      return el.children.length === 0 && same(el.textContent, words) && seen(el);
    });
  };
  var formCodes = function () {
    var found = [];
    all(document, 'p').forEach(function (p) {
      var m = seen(p) && tidy(p.textContent).match(/(?:^|· )([A-Z][A-Z0-9]{3}) → ([A-Z][A-Z0-9]{3})(?: ·|$)/);
      if (m && !found.some(function (f) { return f[0] === m[1] && f[1] === m[2]; })) found.push([m[1], m[2]]);
    });
    return found.length === 1 ? found[0] : null;
  };
  var onlyCode = function (text) { return text !== null && /^[A-Z][A-Z0-9]{3}$/.test(code(text)) ? code(text) : null; };
  // The list was read: a table with a To column, or a row that says where it goes.
  var listRead = function () {
    var headedList = all(document, 'table, [role=table], [role=grid]').some(function (table) {
      return all(table, 'th, [role=columnheader]').some(function (h) { return same(h.textContent, LABELS.to); });
    });
    return headedList || all(document, 'tr, [role=row]').some(function (row) {
      var table = row.closest('table, [role=table], [role=grid]');
      var cells = all(row, 'td, [role=cell], [role=gridcell]');
      var headedCell = !!table && all(table, 'th, [role=columnheader]').some(function (h, i) { return !!cells[i] && headed(h.textContent, LABELS.to); });
      return (headedCell || field(row, LABELS.to) !== null) && seen(row);
    });
  };
  var cut = function (t) { return t === null ? null : t.slice(0, 60); };
  var codes = formCodes(), picker = combo(LABELS.aircraft);
  return {
    ready: document.readyState !== 'loading',
    path: location.pathname,
    signIn: signIn(),
    notices: must,
    robot: robot(),
    additionalBooking: says(LABELS.open) || bookingOpen(),
    listRead: listRead(),
    from: cut(codes ? codes[0] : onlyCode(valueOf(field(document, LABELS.from)))),
    aircraft: cut(valueOf(picker || field(document, LABELS.aircraft)))
  };
