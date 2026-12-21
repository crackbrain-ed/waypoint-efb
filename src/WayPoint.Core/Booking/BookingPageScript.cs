using System.Text.Json;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Booking;

/// <summary>What one look at a vAMSYS page said. Texts are for comparison and for the ask only, never logged or stored.</summary>
public sealed record BookingLook(bool Ready, double Origin, string Path, bool SignIn,
    bool AdditionalBooking, bool ListRead, IReadOnlyList<string> Departures, int Matches, bool More,
    string? From, string? To, string? Aircraft, int AircraftOptions, string? Callsign,
    string? Time, string? TimeKind, IReadOnlyList<string> Zones, string? Network, bool NetworkOffered,
    bool ReadyToDispatch, int Buttons, IReadOnlyList<string> Messages, bool Robot = false, bool PageSizeOffered = false,
    string PageMark = "")
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static BookingLook Checking(Uri address) => new(true, 0, address.AbsolutePath, false, false, false, [], 0, false, null, null, null, 0,
        null, null, null, [], null, false, false, 0, [], Robot: true);

    /// <summary>vAMSYS's "Virtual Airline Changed" page: the airline was switched elsewhere. Nothing is pressed on it.</summary>
    public bool Changed { get; init; }
}

/// <summary>
/// The only script wayPoint runs on vAMSYS. It finds things by role and label, reads the fields named in its label table,
/// and clicks through one helper that knows a closed list. No cookie, password or other text is read; of a robot check's
/// answer only whether there is one.
/// </summary>
public static class BookingPageScript
{
    private const int Short = 60, Long = 200, Most = 50;

    // The words of the real pages, as seen on 19 December 2026. The one place to change when they change.
    public const string Source = """
        function (command) {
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
            next: ['Next', 'Next page'],
            passengers: ['Passengers'],
            level: ['Flight level', 'Cruise level', 'Level'],
            alternate: ['Alternate']
          };
          var HARMLESS = ['No alternate selected'];
          var NEVER = /cancel|rebook|jumpseat|pirep|claim|\b(un)?star\b|\bregister\b/i;

        """ + PageSigns.Robot + PageSigns.SignIn + PageSigns.Pilot + PageSigns.Changed + """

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
          // "From Example Field": the list's own words for where its flights leave. Two different ones say nothing.
          var listName = function () {
            var says = function (el) { var m = tidy(el.textContent).match(/^From (\S.{1,59})$/); return m ? m[1] : null; };
            var names = all(document, 'h1, h2, h3, h4, h5, h6, p, span, div').filter(function (el) {
              return el.children.length < 3 && !el.closest('table, nav, label, a, button, dialog, [role=dialog]') && says(el) && seen(el);
            }).filter(function (el, i, found) { return !found.some(function (f) { return f !== el && el.contains(f); }); })
              .map(says).filter(function (n, i, a) { return a.indexOf(n) === i; });
            return names.length === 1 ? names[0] : null;
          };
          // The booking page's two airports: the one code beside each label, or neither.
          var bookedRoute = function () {
            if (!/^\/phoenix\/flight-center\/booking(\/[A-Za-z0-9-]{1,32})?\/?$/.test(location.pathname)) return null;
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
          // The airline choice page: one card per airline of the pilot's, its values in its attributes. The pick is the one
          // login button of a card that names the card's own id. The star, the wide rows beside it and the partnerships'
          // Register links are never counted or pressed. Whole or nothing: one card wayPoint can't read and none are.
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
              found.push({ id: id, name: name, prefix: prefix, pilot: user, button: picks[0] });
            }
            return { cards: found };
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

          if (command.do !== 'look' && command.do !== 'list' && command.do !== 'aircraftList') {
            if (performance.timeOrigin !== command.origin || location.pathname !== command.path) return { done: false };
            // The airline the pilot picked: the one card with that id, only while its name and code are as they were shown.
            if (command.do === 'pick') {
              var held = airlineCards();
              var hits = held && held.cards ? held.cards.filter(function (c) { return c.id === command.id; }) : [];
              if (hits.length !== 1 || hits[0].name !== command.name || hits[0].prefix !== command.prefix) return { done: false };
              return { done: click(hits[0].button, true) };
            }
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
            if (command.do === 'openAircraft') {
              var opened = now.fields.aircraft;
              if (!opened || opened.tagName === 'SELECT') return { done: !!opened };
              if (isCombo(opened)) return { done: open(opened) };
              opened.focus();
              return { done: click(opened, true) };
            }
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
          if (command.do === 'list' || command.do === 'aircraftList') {
            var short = function (t) { return t === null ? null : String(t).slice(0, 60); };
            // The pilot's airlines, on the choice page only. Nothing is pressed here.
            var airlines = command.do === 'list' ? airlineCards() : null;
            if (airlines && airlines.cards) airlines = { cards: airlines.cards.map(function (c) { return { id: c.id, name: c.name, prefix: c.prefix, pilot: c.pilot }; }) };
            var figure = function (names) { return short(valueOf(field(document, names))); };
            var size = pageSizeField();
            var isOpen = command.do === 'list' && bookingOpen(), route = command.do === 'list' ? bookedRoute() : null;
            var shown = command.do === 'list' ? list.list.slice(0, 200) : [];
            var fleet = command.do === 'aircraftList' ? fleetOptions(r.fields.aircraft) : [];
            return {
              ready: document.readyState !== 'loading', origin: performance.timeOrigin, path: location.pathname,
              signIn: signIn(), robot: robot(), listRead: list.read,
              more: nextControl() !== null, pageSize: !!size && size.box.value !== size.value, mark: pageMark(list.list),
              rows: shown.map(function (x) {
                return { to: short(x.to), from: short(x.from), flight: short(x.flight), operator: short(x.operator), types: short(x.types),
                  departs: short(x.departs), arrives: short(x.arrives), duration: short(x.duration), days: short(x.days), zones: x.zones };
              }),
              from: short(r.from || listFrom()), passengers: figure(LABELS.passengers), level: figure(LABELS.level),
              alternate: figure(LABELS.alternate), aircraft: fleet.slice(0, 301).map(function (t) { return t.slice(0, 60); }),
              airlines: airlines, changed: airlineChanged(), pilot: command.do === 'list' ? pilot() : null,
              open: isOpen, listName: isOpen ? short(listName()) : null, bookedFrom: route && route[0], bookedTo: route && route[1]
            };
          }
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
            readyToDispatch: r.ready, buttons: r.buttons, messages: r.messages, robot: robot(), changed: airlineChanged()
          };
        }
        """;

    /// <summary>A look that asks for no flight: for whether the pilot is signed in.</summary>
    public static string LookOnly { get; } = JsonSerializer.Serialize(new { @do = "look", from = "", to = "", reg = "", network = "" });

    public static string Look(BookingValues v) =>
        JsonSerializer.Serialize(new { @do = "look", from = v.From, to = v.To, reg = v.Registration, network = v.Network, row = Row(v) });

    private static object? Row(BookingValues v) => v.Row is { } row ? Row(row) : null;

    // The script compares clock times, and a list without a zone keeps the site's own words.
    private static object Row(Lists.RowKey row) => new { callsign = row.Callsign, time = Lists.ListText.Time(row.Departs) ?? row.Departs };

    /// <summary>A look for the airline's flight list, and one for the form's aircraft.</summary>
    public static string LookList { get; } = JsonSerializer.Serialize(new { @do = "list" });
    public static string LookFleet { get; } = JsonSerializer.Serialize(new { @do = "aircraftList" });

    /// <summary>One of the list reader's acts: the page size, the next page or the aircraft list.</summary>
    public static string Turn(string what, double origin, string path) => JsonSerializer.Serialize(new { @do = what, origin, path });

    /// <summary>The Dispatch link of one row of the list.</summary>
    public static string Open(Lists.RowKey row, string? from, double origin, string path) => JsonSerializer.Serialize(new
    {
        @do = "dispatch", origin, path, from = from ?? "", to = row.To, row = Row(row),
    });

    /// <summary>An act: it does nothing once the document or the path is another one.</summary>
    public static string Act(string what, BookingValues v, BookingLook seen, string? value = null) =>
        JsonSerializer.Serialize(new { @do = what, origin = seen.Origin, path = seen.Path, from = v.From, to = v.To, reg = v.Registration, value, row = Row(v) });

    /// <summary>The click: only while every compared field is as it was last looked at.</summary>
    /// <param name="pilot">The pilot's username at the airline the flight was picked from; null: not known, and not compared.</param>
    public static string Press(BookingValues v, BookingLook seen, string? pilot = null) => JsonSerializer.Serialize(new
    {
        @do = "press", origin = seen.Origin, path = seen.Path, from = v.From, to = v.To, reg = v.Registration, pilot,
        seen = new { from = seen.From, to = seen.To, aircraft = seen.Aircraft, callsign = seen.Callsign, time = seen.Time, network = seen.Network,
            timeKind = seen.TimeKind, zones = seen.Zones },
    });

    /// <summary>Strict: a wrong shape is null. Texts are cut and cleaned.</summary>
    public static BookingLook? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            var bad = false;
            bool Bool(string name)
            {
                if (r.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
                bad = true;
                return false;
            }
            int Count(string name)
            {
                if (r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n >= 0) return n;
                bad = true;
                return 0;
            }
            string? Text(string name, int longest = Short)
            {
                if (r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Null) return null;
                if (v.ValueKind == JsonValueKind.String) return Cut(v.GetString()!, longest);
                bad = true;
                return null;
            }
            List<string> Texts(string name, int longest, int most)
            {
                if (!r.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array
                    || v.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
                {
                    bad = true;
                    return [];
                }
                return v.EnumerateArray().Take(most).Select(e => Cut(e.GetString()!, longest)).ToList();
            }
            var origin = 0d;
            if (!r.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Number || !o.TryGetDouble(out origin)) return null;
            if (Text("path", 500) is not { } path) return null;
            var look = new BookingLook(Bool("ready"), origin, path, Bool("signIn"), Bool("additionalBooking"), Bool("listRead"),
                Texts("departures", Short, Most), Count("matches"), Bool("more"), Text("from"), Text("to"), Text("aircraft"),
                Count("aircraftOptions"), Text("callsign"), Text("time"), Text("timeKind"), Texts("zones", Short, 6), Text("network"),
                Bool("networkOffered"), Bool("readyToDispatch"), Count("buttons"),
                Texts("messages", Long, 3).Where(m => m.Length > 0 && m != "No alternate selected").ToList(), Bool("robot"),
                Bool("pageSizeOffered"), Text("pageMark") ?? "");
            // Optional: an older answer has none.
            return bad ? null : look with { Changed = r.TryGetProperty("changed", out var changed) && changed.ValueKind == JsonValueKind.True };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>Strict, as <see cref="Parse"/> is, for the two looks of the list reader.</summary>
    public static Lists.ListLook? ParseList(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            static string? Text(JsonElement of, string name)
            {
                var v = of.GetProperty(name);
                return v.ValueKind == JsonValueKind.Null ? null : Cut(v.GetString()!, Short);
            }
            var rows = r.GetProperty("rows").EnumerateArray().Select(x => new Lists.RawRow(
                Text(x, "to")!, Text(x, "from"), Text(x, "flight"), Text(x, "operator"), Text(x, "types"), Text(x, "departs"),
                Text(x, "arrives"), Text(x, "duration"), Text(x, "days"),
                x.GetProperty("zones").EnumerateArray().Take(6).Select(z => Cut(z.GetString()!, Short)).ToList())).ToList();
            var (cards, why) = Airlines(r);
            return new(r.GetProperty("ready").GetBoolean(), r.GetProperty("origin").GetDouble(), Cut(r.GetProperty("path").GetString()!, 500),
                r.GetProperty("signIn").GetBoolean(), r.GetProperty("robot").GetBoolean(), r.GetProperty("listRead").GetBoolean(),
                r.GetProperty("more").GetBoolean(), r.GetProperty("pageSize").GetBoolean(), Text(r, "mark") ?? "", rows,
                Text(r, "from"), Text(r, "passengers"), Text(r, "level"), Text(r, "alternate"),
                r.GetProperty("aircraft").EnumerateArray().Take(301).Select(a => Cut(a.GetString()!, Short)).ToList())
            {
                // Optional: an older answer has none of them.
                Airlines = cards, AirlinesWhy = why,
                Changed = r.TryGetProperty("changed", out var changed) && changed.ValueKind == JsonValueKind.True,
                Pilot = r.TryGetProperty("pilot", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null,
                BookingOpen = r.TryGetProperty("open", out var open) && open.ValueKind == JsonValueKind.True,
                ListName = r.TryGetProperty("listName", out var l) && l.ValueKind == JsonValueKind.String && Cut(l.GetString()!, Short).Trim() is { Length: > 0 } leaves
                    ? leaves : null,
                BookedFrom = Code(r, "bookedFrom"), BookedTo = Code(r, "bookedTo"),
            };
        }
        // A missing name or another kind of value: the shape is wrong.
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or NullReferenceException) { return null; }
    }

    /// <summary>Why the airlines can't be told: no card, a card without its values, a card without a known pick, or no choice page.</summary>
    public static readonly IReadOnlyList<string> AirlineWhys = ["noCards", "badCard", "noPick", "notShown"];

    /// <summary>At most this many airlines are read; more is a page wayPoint does not know.</summary>
    public const int MostAirlines = 50;

    /// <summary>
    /// The choice page's airlines: every card, or none and why. A card is taken only whole; the names are cut and cleaned. Absent
    /// away from the choice page, and in an older answer.
    /// </summary>
    private static (IReadOnlyList<Lists.AirlineCard>? Cards, string? Why) Airlines(JsonElement r)
    {
        if (!r.TryGetProperty("airlines", out var a) || a.ValueKind != JsonValueKind.Object) return (null, null);
        if (a.TryGetProperty("why", out var w))
            return (null, w.ValueKind == JsonValueKind.String && AirlineWhys.Contains(w.GetString()) ? w.GetString() : "badCard");
        if (!a.TryGetProperty("cards", out var c) || c.ValueKind != JsonValueKind.Array) return (null, "badCard");
        var items = c.EnumerateArray().ToList();
        if (items.Count == 0) return (null, "noCards");
        if (items.Count > MostAirlines) return (null, "badCard");
        List<Lists.AirlineCard> cards = [];
        foreach (var x in items)
        {
            if (x.ValueKind != JsonValueKind.Object) return (null, "badCard");
            string? Said(string name) => x.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var (id, name, prefix, pilot) = (Said("id"), Said("name") is { } n ? Cut(n, Short).Trim() : null, Said("prefix") is { } p ? Cut(p, Short).Trim() : null, Said("pilot"));
            if (id is null || !Lists.AirlineCard.IsId(id) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(prefix) || pilot is null || !Lists.AirlineCard.IsUsername(pilot))
                return (null, "badCard");
            cards.Add(new(id, name, prefix, pilot));
        }
        // The same id twice, or the same username at two airlines: which one is current can't be told.
        return cards.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == cards.Count
            && cards.Select(x => x.Pilot).Distinct(StringComparer.Ordinal).Count() == cards.Count ? (cards, null) : (null, "badCard");
    }

    /// <summary>The press on one airline's card: only the card with this id, and only while its name and code are these.</summary>
    public static string Pick(Lists.AirlineCard card, double origin, string path) =>
        JsonSerializer.Serialize(new { @do = "pick", origin, path, id = card.Id, name = card.Name, prefix = card.Prefix });

    /// <summary>An airport's code as it must be; any other text of the page is none.</summary>
    private static string? Code(JsonElement of, string name) =>
        of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } code
            && System.Text.RegularExpressions.Regex.IsMatch(code, @"^[A-Z][A-Z0-9]{3}\z") ? code : null;

    /// <summary>Whether an act was done.</summary>
    public static bool Done(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("done", out var d)
                && d.ValueKind == JsonValueKind.True;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>What a press said of the airline: "same", "other" or "unread"; null when it said nothing.</summary>
    public static string? Airline(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("airline", out var a)
                && a.ValueKind == JsonValueKind.String && a.GetString() is "same" or "other" or "unread" ? a.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string Cut(string value, int longest)
    {
        var clean = new string(value.Where(c => !char.IsControl(c)
            && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray());
        return clean.Length <= longest ? clean : clean[..longest];
    }
}
