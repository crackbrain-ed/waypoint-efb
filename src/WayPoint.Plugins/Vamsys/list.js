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

  // The words of the real pages, as seen on 19 December 2026. The one place to change when they change.
  var LABELS = {
    dispatch: ['Dispatch'],
    open: ['Additional Booking'],
    view: ['View Booking'],
    aircraft: ['Aircraft'],
    from: ['From', 'Departure', 'Departure airport'],
    to: ['To', 'Arrival', 'Arrival airport'],
    flight: ['CS', 'Callsign', 'Flight'],
    operator: ['Operator', 'Airline'],
    types: ['Aircraft types', 'Aircraft type', 'Types'],
    departs: ['ETD', 'Departure time', 'Departs', 'STD'],
    arrives: ['ETA', 'Arrival time', 'Arrives', 'STA'],
    duration: ['ETE', 'Duration', 'Flight time', 'Block time'],
    days: ['Opr', 'Days', 'Operates'],
    pageSize: ['Per page', 'Show', 'Rows per page', 'Page size'],
    next: ['Next', 'Next page'],
    passengers: ['Passengers'],
    level: ['Flight level', 'Cruise level', 'Level'],
    alternate: ['Alternate']
  };
  var NEVER = /cancel|rebook|jumpseat|pirep|claim|\b(un)?star\b|\bregister\b/i;

  // The pilot's username at the airline the page is open for; null when it can't be read for sure. Every airline of the site has
  // the same addresses, so nothing else tells them apart. It stands in the header twice, for wide and for narrow windows, one of
  // them always hidden. The pilot's own name beside it is never read. As seen on 20 December 2026.
  var pilot = function () {
    var pairs = Array.prototype.map.call(document.querySelectorAll('header.app-header button.nav-link'), function (b) {
      return Array.prototype.map.call(b.querySelectorAll('span.text-xs'), function (s) { return String(s.textContent || '').trim().split(/\s+/)[0]; });
    }).filter(function (words) { return words.length === 2; });
    var name = pairs.length === 1 && pairs[0][0] === pairs[0][1] ? pairs[0][0] : '';
    return username(name) ? name : null;
  };
  var username = function (name) { return /^[A-Za-z]+[0-9]+$/.test(name) && name.length <= 20; };
  // The "Virtual Airline Changed" page: the airline was switched in another window. Known on any address by its title or a heading
  // that holds its words, in any case and with more around them ("Virtual Airline Changed | vAMSYS"), or else by the sentence of
  // its body; never a sign-in. As seen on 20 December 2026.
  var airlineChanged = function () {
    if (signIn()) return false;
    var plainText = function (text) { return String(text || '').replace(/\s+/g, ' ').trim().toLowerCase(); };
    var says = function (text) {
      var t = plainText(text);
      return t.indexOf('virtual airline changed') >= 0 || t.indexOf('you have changed virtual airlines') >= 0;
    };
    if (says(document.title)) return true;
    if (Array.prototype.some.call(document.querySelectorAll('h1, h2, h3, h4, h5, h6, [role=heading]'), function (h) { return says(h.textContent); })) return true;
    return !!document.body && plainText(document.body.textContent).indexOf('as a result of changing your virtual airline') >= 0;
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
  var enabled = function (el) { return !el.disabled && el.getAttribute('aria-disabled') !== 'true' && seen(el); };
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
  // A button keeps its other words ("Creating booking…") in it, unseen: only what shows is its name.
  var shownText = function (el) {
    var text = '';
    el.childNodes.forEach(function (n) {
      if (n.nodeType === 3) { if (window.getComputedStyle(el).visibility !== 'hidden') text += n.nodeValue; }
      else if (n.nodeType === 1 && window.getComputedStyle(n).display !== 'none') text += ' ' + shownText(n);
    });
    return text;
  };
  var controls = function (root, names) {
    return all(root, 'button, a, input[type=submit], input[type=button], [role=button], [role=link]')
      .filter(function (el) { return enabled(el) && (same(nameOf(el), names) || same(shownText(el), names)); });
  };
  // The site's own drop-down: a button with the role combobox, its options beside it. Those in a closed dialog are others.
  var combo = function (names) {
    var found = all(document, 'button[role=combobox]').filter(function (b) {
      return same(nameOf(b), names) && !b.closest('dialog, [role=dialog]');
    });
    if (found.length > 1) found = found.filter(seen);
    return found.length === 1 ? found[0] : null;
  };
  var optionsOf = function (box) {
    var list = box.getAttribute('aria-controls') && document.getElementById(box.getAttribute('aria-controls'));
    return list ? all(list, '[role=option]') : [];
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

  // A heading is one of the names, or one of them with its zone in brackets behind it.
  var headed = function (text, names) {
    var t = tidy(text).toLowerCase();
    return names.some(function (n) { n = n.toLowerCase(); return t === n || t.indexOf(n + ' (') === 0; });
  };
  var TIME = /\b([01]?\d|2[0-3]):[0-5]\d\b/;
  var timeOf = function (text) { var m = String(text || '').match(TIME); return m ? m[0] : null; };
  var zoneWords = function (text) {
    var found = String(text || '').match(/(?<![A-Za-z])(?:UTC|GMT|Zulu|Z)(?![A-Za-z])(?:\s*[+-]\s*\d{1,2}(?::?\d{2})?)?/gi) || [];
    return found.slice(0, 6).map(tidy);
  };
  // The list names its airport without a code; the menu's link to the list has it: "Flights From XEXA".
  var listFrom = function () {
    var codes = all(document, 'a[href]').filter(function (a) { return a.pathname === location.pathname; })
      .map(function (a) { var m = tidy(a.textContent).match(/^Flights From ([A-Z][A-Z0-9]{3})$/); return m ? m[1].toUpperCase() : null; })
      .filter(function (c, i, a) { return c && a.indexOf(c) === i; });
    return codes.length === 1 ? codes[0] : null;
  };
  // The menu has these two links only while a booking is open; in a folded menu they don't show.
  var bookingOpen = function () {
    var link = function (names, path) {
      return all(document, 'a[href]').some(function (a) {
        return a.host === location.host && a.pathname.replace(/\/$/, '') === path && same(a.textContent, names);
      });
    };
    return link(LABELS.view, '/phoenix/flight-center/booking') || link(LABELS.open, '/phoenix/flight-center/routes');
  };
  // "From Example Field": the list's own words for where its flights leave. Two different ones say nothing.
  var listName = function () {
    var says = function (el) { var m = tidy(el.textContent).match(/^From (\S.{1,59})$/); return m ? m[1] : null; };
    var names = all(document, 'h1, h2, h3, h4, h5, h6, p, span, div').filter(function (el) {
      return el.children.length < 3 && !el.closest('table, nav, label, a, button, dialog, [role=dialog]') && says(el) && seen(el);
    }).filter(function (el, i, found) { return !found.some(function (f) { return f !== el && el.contains(f); }); })
      .map(says).filter(function (n, i, a) { return a.indexOf(n) === i; });
    return names.length === 1 ? names[0] : null;
  };
  var onBooking = function () { return /^\/phoenix\/flight-center\/booking(\/[A-Za-z0-9-]{1,32})?\/?$/.test(location.pathname); };
  // The id of the plan the booking page links to: the one all such links agree on, or none. The links are read, never followed.
  var bookedPlan = function () {
    if (!onBooking()) return null;
    var found = [];
    all(document, 'a[href]').forEach(function (a) {
      var m = (a.pathname || '').match(/^\/options\/([0-9]{4,20})\/?$/) || (a.search || '').match(/[?&]requestId=([0-9]{4,20})(?:&|$)/);
      if (m && found.indexOf(m[1]) < 0) found.push(m[1]);
    });
    return found.length === 1 ? found[0] : null;
  };
  // The booking page's two airports: the one code beside each label, or neither.
  var bookedRoute = function () {
    if (!onBooking()) return null;
    var leaves = all(document, 'body *').filter(function (el) { return el.children.length === 0 && seen(el); });
    var side = function (names, others) {
      var found = [];
      leaves.filter(function (l) { return same(l.textContent, names); }).forEach(function (label) {
        var boxes = [label.nextElementSibling, label.parentElement, label.parentElement && label.parentElement.parentElement];
        for (var i = 0; i < boxes.length; i++) {
          var inside = leaves.filter(function (l) { return boxes[i] && boxes[i].contains(l); });
          if (inside.some(function (l) { return same(l.textContent, others); })) return;
          var codes = inside.filter(function (l) { return !same(l.textContent, names); }).map(function (l) {
            var m = tidy(l.textContent).match(/^([A-Z][A-Z0-9]{3})( \/ [A-Z0-9]{3})?$/);
            return m ? m[1] : null;
          }).filter(function (c) { return c; });
          if (codes.length) { found = found.concat(codes); return; }
        }
      });
      found = found.filter(function (c, i, a) { return a.indexOf(c) === i; });
      return found.length === 1 ? found[0] : null;
    };
    var from = side(LABELS.from, LABELS.to), to = side(LABELS.to, LABELS.from);
    return from && to && from !== to ? [from, to] : null;
  };
  // The zone of the ETD column stands only at its filter: "ETD From (UTC)".
  var listZones = function () {
    return all(document, 'label, legend').filter(function (l) { return /^ETD /i.test(tidy(l.textContent)); })
      .map(function (l) { return tidy(l.textContent); }).join(' | ');
  };
  var rows = function () {
    var found = [], headedList = false, here = listFrom(), etdZones = listZones();
    all(document, 'table, [role=table], [role=grid]').forEach(function (table) {
      // Without a From column the list departs from where the airline has the pilot.
      if (all(table, 'th, [role=columnheader]').some(function (h) { return same(h.textContent, LABELS.to); })) headedList = true;
    });
    all(document, 'tr, [role=row]').forEach(function (row) {
      var table = row.closest('table, [role=table], [role=grid]');
      var cells = all(row, 'td, [role=cell], [role=gridcell]');
      var at = {}, heads = {};
      if (table && cells.length) {
        all(table, 'th, [role=columnheader]').forEach(function (h, i) {
          if (!cells[i]) return;
          ['from', 'to', 'flight', 'operator', 'types', 'departs', 'arrives', 'duration', 'days'].forEach(function (n) {
            if (at[n] === undefined && headed(h.textContent, LABELS[n])) { at[n] = tidy(cells[i].textContent); heads[n] = h.textContent; }
          });
        });
      }
      var from = at.from !== undefined ? at.from : valueOf(field(row, LABELS.from));
      var to = at.to !== undefined ? at.to : valueOf(field(row, LABELS.to));
      if (to === null || !seen(row)) return;
      found.push({ row: row, from: from === null ? here : code(from), to: code(to), flight: at.flight || null,
        operator: at.operator || null, types: at.types || null, departs: at.departs || null, arrives: at.arrives || null,
        duration: at.duration || null, days: at.days || null, zones: zoneWords((heads.departs || '') + ' | ' + (at.departs || '')
          + (/^ETD/i.test(tidy(heads.departs)) ? ' | ' + etdZones : '')) });
    });
    return { list: found, read: headedList || found.length > 0 };
  };
  var matching = function () {
    var wanted = command.row;
    return rows().list.filter(function (r) {
      if (r.to !== command.to || (r.from !== null && command.from && r.from !== command.from)) return false;
      // A row without a From column is matched only on what a chosen row says of itself.
      if (!wanted) return r.from !== null;
      return (!wanted.callsign || r.flight === wanted.callsign) && (wanted.time ? timeOf(r.departs) === wanted.time : timeOf(r.departs) === null);
    });
  };
  var nextControl = function () {
    var found = all(document, '[rel~=next]').filter(enabled);
    if (!found.length) found = controls(document, LABELS.next);
    return found.length === 1 ? found[0] : null;
  };
  var pageSizeField = function () {
    // There are two, one for a narrow window: the one that shows.
    var boxes = all(document, 'select').filter(function (b) { return seen(b) && same(nameOf(b), LABELS.pageSize); });
    if (boxes.length !== 1) return null;
    var box = boxes[0];
    var fifty = all(box, 'option').filter(function (o) { return tidy(o.textContent) === '50'; });
    return fifty.length === 1 ? { box: box, value: fifty[0].value } : null;
  };
  var pageMark = function (list) {
    var text = list.map(function (x) { return [x.from, x.to, x.flight, x.departs].join(' '); }).join('|');
    var hash = 0;
    for (var i = 0; i < text.length; i++) hash = (hash * 31 + text.charCodeAt(i)) | 0;
    return list.length + ':' + hash;
  };
  var fleetOptions = function (el) {
    if (!el) return [];
    var options = el.tagName === 'SELECT' ? Array.prototype.slice.call(el.options)
      : isCombo(el) ? optionsOf(el) : all(document, '[role=option]').filter(seen);
    return options.map(function (o) { return tidy(o.textContent); }).filter(function (t) { return t; });
  };

  // "FB1 · XEXA → XEXB · 1,000 kg payload": the form's only codes, there once an aircraft is chosen.
  var formCodes = function () {
    var found = [];
    all(document, 'p').forEach(function (p) {
      var m = seen(p) && tidy(p.textContent).match(/(?:^|· )([A-Z][A-Z0-9]{3}) → ([A-Z][A-Z0-9]{3})(?: ·|$)/);
      if (m && !found.some(function (f) { return f[0] === m[1] && f[1] === m[2]; })) found.push([m[1], m[2]]);
    });
    return found.length === 1 ? found[0] : null;
  };
  var onlyCode = function (text) { return text !== null && /^[A-Z][A-Z0-9]{3}$/.test(code(text)) ? code(text) : null; };
  var aircraftField = function () { return combo(LABELS.aircraft) || field(document, LABELS.aircraft); };
  // The airline choice page: one card per airline of the pilot's, its values in its attributes. It has one login button that
  // names the card's own id; the star, the wide rows beside it and the partnerships' Register links are never counted, and
  // nothing is pressed here. Whole or nothing: one card wayPoint can't read and none are.
  // A card's name and code as wayPoint keeps them: no control or format character (a zero-width space, a soft hyphen),
  // spaces made one, at most sixty characters. Read and compared the same way, so the pick finds what was shown.
  var plain = function (text) { return tidy(tidy(text).replace(/[\p{Cc}\p{Cf}]/gu, '')).slice(0, 60).trim(); };
  var airlineCards = function () {
    if (location.pathname.replace(/\/$/, '') !== '/select') return null;
    var cards = all(document, 'div.card[data-airline-id]');
    if (!cards.length) return { why: 'noCards' };
    if (cards.length > 50) return { why: 'badCard' };
    var found = [], ids = {}, users = {};
    for (var i = 0; i < cards.length; i++) {
      var card = cards[i], id = card.getAttribute('data-airline-id') || '';
      var name = plain(card.getAttribute('data-airline-name')), prefix = plain(card.getAttribute('data-airline-prefix'));
      var user = tidy(card.getAttribute('data-pilot-username'));
      if (!/^[A-Za-z0-9-]{1,32}$/.test(id) || ids[id] === true || users[user] === true || !name || !prefix || !username(user)) return { why: 'badCard' };
      ids[id] = true;
      // One username per airline: the same one twice can't tell which airline is current.
      users[user] = true;
      var logins = all(card, 'button').filter(function (b) { return /^\s*login\(/.test(b.getAttribute('wire:click') || ''); });
      var named = logins.filter(function (b) {
        var m = (b.getAttribute('wire:click') || '').match(/^\s*login\(\s*['"]?([A-Za-z0-9-]{1,32})['"]?\s*[,)]/);
        return !!m && m[1] === id;
      });
      var picks = named.filter(function (b) { return !b.hasAttribute('data-star-action') && !b.closest('a'); });
      if (named.length !== logins.length || picks.length !== 1) return { why: 'noPick' };
      found.push({ id: id, name: name, prefix: prefix, pilot: user });
    }
    return { cards: found };
  };

  // Every click goes through here.
  var click = function (el, allowed) {
    if (!el || !allowed) return false;
    if (NEVER.test(nameOf(el)) || NEVER.test(el.textContent || '') || NEVER.test(el.value || '')) return false;
    el.click();
    return true;
  };
  var fill = function (el, value) {
    var proto = el.tagName === 'SELECT' ? HTMLSelectElement.prototype : HTMLInputElement.prototype;
    Object.getOwnPropertyDescriptor(proto, 'value').set.call(el, value);
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  };
  // The aircraft are loaded at the first touch of the list, which a click made by a script is not.
  var open = function (box) {
    box.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
    box.focus();
    box.dispatchEvent(new FocusEvent('focusin', { bubbles: true }));
    return box.getAttribute('aria-expanded') === 'true' || click(box, true);
  };

  if (command.do !== 'list' && command.do !== 'aircraftList') {
    if (performance.timeOrigin !== command.origin || location.pathname !== command.path) return { done: false };
    if (command.do === 'dispatch') {
      var rowsFound = matching();
      if (rowsFound.length !== 1) return { done: false };
      var buttons = controls(rowsFound[0].row, LABELS.dispatch);
      return { done: buttons.length === 1 && click(buttons[0], true) };
    }
    if (command.do === 'pageSize') {
      var size = pageSizeField();
      if (!size) return { done: false };
      fill(size.box, size.value);
      return { done: true };
    }
    if (command.do === 'next') {
      var on = nextControl();
      return { done: !!on && click(on, true) };
    }
    if (command.do === 'openAircraft') {
      var opened = aircraftField();
      if (!opened || opened.tagName === 'SELECT') return { done: !!opened };
      if (isCombo(opened)) return { done: open(opened) };
      opened.focus();
      return { done: click(opened, true) };
    }
    return { done: false };
  }

  var list = rows(), codes = formCodes();
  var short = function (t) { return t === null ? null : String(t).slice(0, 60); };
  // The pilot's airlines, on the choice page only. Nothing is pressed here.
  var airlines = command.do === 'list' ? airlineCards() : null;
  var figure = function (names) { return short(valueOf(field(document, names))); };
  var size = pageSizeField();
  var isOpen = command.do === 'list' && bookingOpen(), route = command.do === 'list' ? bookedRoute() : null;
  var shown = command.do === 'list' ? list.list.slice(0, 200) : [];
  var fleet = command.do === 'aircraftList' ? fleetOptions(aircraftField()) : [];
  return {
    ready: document.readyState !== 'loading', origin: performance.timeOrigin, path: location.pathname,
    signIn: signIn(), robot: robot(), listRead: list.read,
    more: nextControl() !== null, pageSize: !!size && size.box.value !== size.value, mark: pageMark(list.list),
    rows: shown.map(function (x) {
      return { to: short(x.to), from: short(x.from), flight: short(x.flight), operator: short(x.operator), types: short(x.types),
        departs: short(x.departs), arrives: short(x.arrives), duration: short(x.duration), days: short(x.days), zones: x.zones };
    }),
    from: short((codes ? codes[0] : onlyCode(valueOf(field(document, LABELS.from)))) || listFrom()), passengers: figure(LABELS.passengers), level: figure(LABELS.level),
    alternate: figure(LABELS.alternate), aircraft: fleet.slice(0, 301).map(function (t) { return t.slice(0, 60); }),
    airlines: airlines, changed: airlineChanged(), notices: must, pilot: command.do === 'list' ? pilot() : null,
    open: isOpen, listName: isOpen ? short(listName()) : null, bookedFrom: route && route[0], bookedTo: route && route[1],
    bookedPlan: command.do === 'list' ? bookedPlan() : null
  };
