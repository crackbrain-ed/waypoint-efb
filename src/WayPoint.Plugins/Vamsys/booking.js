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

  // The airline's pages for a booking: the list of flights, a flight's form and the booking made. It finds things by role and label,
  // reads the fields named in its label table, and clicks through one helper that knows a closed list. No cookie, password or other
  // text is read; of a robot check's answer only whether there is one.
  // The words of the real pages, as seen on 19 December 2026. The one place to change when they change.
  var LABELS = {
    dispatch: ['Dispatch'],
    create: ['Create Booking'],
    ready: ['Ready to dispatch'],
    open: ['Additional Booking'],
    view: ['View Booking'],
    network: ['Network'],
    networks: ['VATSIM', 'Offline'],
    aircraft: ['Aircraft'],
    callsign: ['Callsign'],
    time: ['Departure time'],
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
    next: ['Next', 'Next page']
  };
  var HARMLESS = ['No alternate selected'];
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
  // that holds its words, in any case and with more around them, or else by the sentence of its body; never a sign-in.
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
  // The form shows Create Booking twice. Two that do the very same thing are one.
  var createButtons = function () {
    var found = controls(document, LABELS.create);
    var does = found.length ? found[0].getAttribute('wire:click') : null;
    return does && found.every(function (b) { return b.getAttribute('wire:click') === does; }) ? [found[0]] : found;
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
  var key = function (text) { return String(text || '').toUpperCase().replace(/-/g, ''); };
  var carries = function (text, reg) {
    var wanted = key(reg);
    return wanted.length > 0 && key(text).split(/[^A-Z0-9]+/).indexOf(wanted) >= 0;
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
  var aircraftOptions = function (el) {
    if (!el) return [];
    var options = el.tagName === 'SELECT' ? Array.prototype.slice.call(el.options)
      : isCombo(el) ? optionsOf(el) : all(document, '[role=option]').filter(seen);
    return options.filter(function (o) { return carries(o.textContent, command.reg); });
  };
  var networkOption = function (el, wanted) {
    if (!el) return null;
    var options = el.tagName === 'SELECT' ? Array.prototype.slice.call(el.options) : isCombo(el) ? optionsOf(el) : all(el, '[role=option]');
    var found = options.filter(function (o) { return same(o.textContent, [wanted]); });
    return found.length === 1 ? found[0] : null;
  };
  var zones = function (el) {
    if (!el) return [];
    var text = [nameOf(el), el.labels && el.labels.length ? labelText(el.labels[0]) : '',
      byIds(el.getAttribute('aria-describedby')), el.value || ''].join(' | ');
    var found = text.match(/(?<![A-Za-z])(?:UTC|GMT|Zulu|Z)(?![A-Za-z])(?:\s*[+-]\s*\d{1,2}(?::?\d{2})?)?/gi) || [];
    return found.slice(0, 6).map(tidy);
  };
  var timeField = function () {
    var names = LABELS.time;
    var found = all(document, 'input:not([type=hidden]):not([type=password])').filter(function (el) {
      var n = nameOf(el).toLowerCase();
      return names.some(function (w) { w = w.toLowerCase(); return n === w || n.indexOf(w + ' (') === 0; });
    });
    return found.length === 1 ? found[0] : null;
  };
  var says = function (words) {
    return all(document, 'body *').some(function (el) {
      return el.children.length === 0 && same(el.textContent, words) && seen(el);
    });
  };
  // The form's day stands in a field of its own, beside the clock.
  var dayField = function () {
    var found = all(document, 'input[type=date]').filter(function (el) {
      return /^departure date( \(|$)/i.test(tidy(el.getAttribute('aria-label'))) && !el.closest('dialog, [role=dialog]');
    });
    return found.length === 1 ? found[0] : null;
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
  // "Dispatch anyway?": a question after the press. It is the pilot's.
  var question = function () {
    return all(document, 'dialog[open], [role=dialog]').filter(function (d) { return seen(d) && controls(d, ['Dispatch anyway']).length > 0; })
      .map(function (d) {
        var copy = d.cloneNode(true);
        all(copy, 'button, script, template').forEach(function (b) { b.remove(); });
        return copy;
      });
  };
  var messages = function () {
    // A refusal after the press comes as a red notice, which is no alert.
    return all(document, '[role=alert], .fi-no-notification.fi-color-danger').filter(seen).concat(question())
      .map(function (el) { return tidy(el.textContent.replace(/[\p{Cc}\p{Cf}]/gu, ' ')); })
      .filter(function (t) { return t && HARMLESS.indexOf(t) < 0; })
      .slice(0, 3).map(function (t) { return t.slice(0, 200); });
  };
  var read = function () {
    var from = field(document, LABELS.from), to = field(document, LABELS.to);
    var picker = combo(LABELS.aircraft), aircraft = field(document, LABELS.aircraft);
    var time = timeField(), day = dayField(), network = combo(LABELS.network) || field(document, LABELS.network);
    var dated = !!time && !!day && time.type === 'time', codes = formCodes();
    var callsign = field(document, LABELS.callsign);
    return {
      from: codes ? codes[0] : onlyCode(valueOf(from)), to: codes ? codes[1] : onlyCode(valueOf(to)),
      aircraft: picker ? valueOf(picker) : valueOf(aircraft), callsign: valueOf(callsign),
      time: dated ? day.value + 'T' + time.value : valueOf(time), timeKind: !time ? null : dated ? 'datetime-local' : time.type,
      network: valueOf(network),
      ready: says(LABELS.ready), buttons: createButtons().length, messages: messages(),
      fields: { aircraft: picker || aircraft, time: time, day: dated ? day : null, network: network }
    };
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
  var choose = function (el, option) {
    if (!option || NEVER.test(option.textContent || '')) return false;
    if (el.tagName === 'SELECT') { fill(el, option.value); return true; }
    return click(option, true);
  };

  if (command.do !== 'look') {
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
    var now = read();
    if (command.do === 'search') {
      var box = now.fields.aircraft;
      if (!box) return { done: false };
      if (isCombo(box)) return { done: open(box) };
      if (box.tagName !== 'SELECT') { box.focus(); fill(box, command.reg); box.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true })); }
      return { done: true };
    }
    if (command.do === 'aircraft') {
      var options = aircraftOptions(now.fields.aircraft);
      return { done: options.length === 1 && choose(now.fields.aircraft, options[0]) };
    }
    if (command.do === 'network') {
      var net = now.fields.network;
      if (command.value !== 'VATSIM' && command.value !== 'Offline') return { done: false };
      return { done: !!net && choose(net, networkOption(net, command.value)) };
    }
    if (command.do === 'time') {
      if (!now.fields.time) return { done: false };
      if (now.fields.day) {
        var parts = String(command.value).split('T');
        if (parts.length !== 2) return { done: false };
        fill(now.fields.day, parts[0]);
        fill(now.fields.time, parts[1]);
        return { done: true };
      }
      fill(now.fields.time, command.value);
      return { done: true };
    }
    if (command.do === 'press') {
      // Every airline has this address. Another one's username stops the press; one that can't be read does not.
      var who = pilot(), airline = !command.pilot || who === null ? 'unread' : who === command.pilot ? 'same' : 'other';
      if (airline === 'other') return { done: false, airline: airline };
      var was = command.seen;
      var unchanged = ['from', 'to', 'aircraft', 'callsign', 'time', 'network'].every(function (n) {
        return (now[n] === null ? null : now[n].slice(0, 60)) === was[n];
      });
      var moment = now.fields.time;
      unchanged = unchanged && now.timeKind === was.timeKind
        && JSON.stringify(zones(moment)) === JSON.stringify(was.zones);
      if (!unchanged || !now.ready || now.messages.length || now.buttons !== 1 || says(LABELS.open) || bookingOpen()) return { done: false };
      return { done: click(createButtons()[0], true), airline: airline };
    }
    return { done: false };
  }

  var list = rows(), r = read();
  var cut = function (t) { return t === null ? null : t.slice(0, 60); };
  var departures = list.list.filter(function (x) { return x.from !== null; }).map(function (x) { return String(x.from).slice(0, 60); })
    .filter(function (v, i, a) { return a.indexOf(v) === i; }).slice(0, 50);
  return {
    ready: document.readyState !== 'loading', origin: performance.timeOrigin, path: location.pathname,
    signIn: signIn(),
    additionalBooking: says(LABELS.open) || bookingOpen(),
    listRead: list.read, departures: departures, matches: matching().length,
    more: nextControl() !== null, pageSizeOffered: (function (s) { return !!s && s.box.value !== s.value; })(pageSizeField()),
    pageMark: pageMark(list.list),
    from: cut(r.from), to: cut(r.to), aircraft: cut(r.aircraft), aircraftOptions: aircraftOptions(r.fields.aircraft).length,
    callsign: cut(r.callsign), time: cut(r.time),
    timeKind: r.timeKind, zones: zones(r.fields.time),
    network: cut(r.network), networkOffered: !!networkOption(r.fields.network, command.network),
    readyToDispatch: r.ready, buttons: r.buttons, messages: r.messages, robot: robot(), changed: airlineChanged(),
    notices: must
  };
