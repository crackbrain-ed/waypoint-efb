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

  // The jumpseat. It clicks the "Jumpseat" button of the route list, the box's airport picker, the one option that begins with the
  // asked code and the one Submit, and nothing else. That option alone also gets the mouse going down and up before its click: the
  // list takes an airport then. The code comes as data and is compared as a whole.
  // The words of the real page, as seen on 20 December 2026. The one place to change when they change.
  var BUTTON = 'Jumpseat', TITLE = 'Jumpseat to Airport', NETWORK = 'You can jumpseat to any airport in the network.';
  var FIELD = 'Select Destination Airport', HELP = 'Search by airport code or name', SUBMIT = 'Submit', CANCEL = 'Cancel', CLOSE = 'Close';
  var SEARCH = /^start typing to search/i;
  var ROUTES = '/phoenix/flight-center/routes', BOOKING = '/phoenix/flight-center/booking';
  var COST = /\b(costs?|charged?|charges|fees?|prices?|balance|limit(ed|s)?|remaining|per day|points)\b|[$\u20ac\u00a3%]/i;
  var NEVER = /cancel|rebook|pirep|claim|book|create|delete/i;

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
  var all = function (root, selector) { return Array.prototype.slice.call(root.querySelectorAll(selector)); };
  var seen = function (el) { return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden'; };
  var enabled = function (el) { return !el.disabled && el.getAttribute('aria-disabled') !== 'true' && seen(el); };
  var drawn = function (text) {
    var range = document.createRange();
    range.selectNodeContents(text);
    return range.getClientRects().length > 0 && window.getComputedStyle(text.parentElement).visibility !== 'hidden';
  };
  // The text that shows, line by line: only what stands in one run of words is one line.
  var lines = function (root, skip) {
    var out = [], now = '';
    var end = function () {
      var t = tidy(now).replace(/\s*\*$/, '');
      if (t) out.push(t);
      now = '';
    };
    var walk = function (n) {
      if (n.nodeType === 3) { if (tidy(n.nodeValue) && !drawn(n)) return; now += n.nodeValue; return; }
      if (n.nodeType !== 1 || skip.indexOf(n) >= 0 || /^(SCRIPT|STYLE|TEMPLATE|SELECT)$/.test(n.tagName)) return;
      var alone = n.tagName === 'BR' || !/^(inline|contents)$/.test(window.getComputedStyle(n).display);
      if (alone) end();
      n.childNodes.forEach(walk);
      if (alone) end();
    };
    walk(root);
    end();
    return out;
  };
  var nameOf = function (el) { return tidy(lines(el, []).join(' ')) || (el.tagName === 'INPUT' ? tidy(el.value) : ''); };
  var pathOf = function (a) { return a.pathname.replace(/\/$/, ''); };

  var boxes = all(document, 'dialog, [role=dialog]').filter(function (d) { return lines(d, []).indexOf(TITLE) >= 0; });
  var box = boxes.length === 1 ? boxes[0] : null;
  var jumpButtons = function () {
    return all(document, 'button, [role=button]').filter(function (b) {
      return enabled(b) && !b.closest('dialog, [role=dialog]') && nameOf(b) === BUTTON;
    });
  };
  var booking = function () { return all(document, 'a[href]').some(function (a) { return pathOf(a) === BOOKING; }); };
  var pickers = box ? all(box, '[role=combobox]').filter(seen) : [];
  var picker = pickers.length === 1 ? pickers[0] : null;
  var list = picker && picker.getAttribute('aria-controls') ? document.getElementById(picker.getAttribute('aria-controls')) : null;
  var search = (function () {
    var found = all(document, 'input').filter(function (i) { return seen(i) && SEARCH.test(i.getAttribute('placeholder') || ''); });
    return picker && found.length === 1 ? found[0] : null;
  })();
  var options = picker ? all(list || document, '[role=option]').filter(seen) : [];
  var first = function (text) { return tidy(text).split(' ')[0]; };
  var matching = function () { return options.filter(function (o) { return first(o.textContent) === command.icao; }); };

  // "Current Location: XEXB - Sampleville". A sum or a word of cost in the line is more than that.
  var place = function (line) {
    if (line.slice(-NETWORK.length) === NETWORK) line = tidy(line.slice(0, -NETWORK.length)).replace(/\.$/, '');
    var m = line.match(/^Current Location: ([A-Z][A-Z0-9]{3})(?: [-\u2013] ([^:;!?]{1,80}))?$/);
    return m && !COST.test(m[2] || '') ? m[1] : null;
  };
  // Everything the box shows, against what it is known to hold.
  var judge = function () {
    var none = { known: false, at: null, submits: [] };
    if (!box) return none;
    // The open list holds the airports' names; closed, nothing of it may show.
    var open = picker && picker.getAttribute('aria-expanded') === 'true';
    var aside = (open ? [picker, list, search] : [picker]).filter(function (e) { return e; });
    var inPicker = function (el) { return aside.some(function (a) { return a.contains(el); }); };
    var shown = lines(box, aside);
    // The label and what it names may stand on two lines.
    var label = shown.findIndex(function (t) { return /^Current Location:?$/.test(t); });
    if (label >= 0 && label + 1 < shown.length) shown.splice(label, 2, 'Current Location: ' + shown[label + 1]);
    var places = shown.map(place).filter(function (p) { return p; });
    var known = places.length === 1 && !!picker && !COST.test(nameOf(picker)) && [TITLE, FIELD, SUBMIT].every(function (t) { return shown.indexOf(t) >= 0; })
      && shown.every(function (t) { return [TITLE, NETWORK, FIELD, HELP, SUBMIT, CANCEL, CLOSE].indexOf(t) >= 0 || place(t); });
    all(box, 'input, textarea, select, iframe, [contenteditable=true], [role=checkbox], [role=switch], [role=radio], [role=textbox], [role=spinbutton], [role=slider]')
      .forEach(function (el) {
        if (inPicker(el) || !seen(el) || el.type === 'hidden' || (el.tagName === 'INPUT' && /^(submit|button)$/.test(el.type))) return;
        var r = el.getBoundingClientRect();
        // The select behind the picker, which nobody sees.
        if (el.tagName === 'SELECT' && picker && picker.parentElement.contains(el)
          && (r.width <= 4 || r.height <= 4 || window.getComputedStyle(el).opacity === '0')) return;
        known = false;
      });
    var submits = [];
    all(box, 'button, a, input[type=submit], input[type=button], [role=button], [role=link]').forEach(function (b) {
      if (inPicker(b) || !seen(b)) return;
      var name = nameOf(b), label = tidy(b.getAttribute('aria-label') || b.getAttribute('title'));
      if (name === SUBMIT) submits.push(b);
      else if (name === '' ? label && !/^close$/i.test(label) && !(picker && picker.parentElement.contains(b)) : name !== CANCEL && name !== CLOSE) known = false;
    });
    return { known: known && submits.length === 1, at: places.length === 1 ? places[0] : null, submits: submits.filter(enabled) };
  };
  var chosen = function () { return picker ? first(nameOf(picker)) : ''; };
  var same = function () { return !!command.pilot && pilot() === command.pilot; };
  // All that must hold at the moment of the press: the airline and the airport too, as the pilot saw them on Fly.
  var fits = function () {
    var j = judge();
    return same() && j.at === command.from && j.known && picker.getAttribute('aria-expanded') !== 'true' && j.submits.length === 1 && j.at !== command.icao && chosen() === command.icao && !booking() && !signIn() && !robot()
      ? j.submits[0] : null;
  };
  var messages = function () {
    // A refusal comes as a red notice or an alert of the page's own.
    return all(document, '[role=alert], .fi-no-notification.fi-color-danger').filter(seen)
      .map(function (el) { return tidy(el.textContent.replace(/[\p{Cc}\p{Cf}]/gu, ' ')); })
      .filter(function (t) { return t && !/^Successfully jumpseated\b/.test(t); })
      .slice(0, 3).map(function (t) { return t.slice(0, 200); });
  };
  var arrived = function () {
    var texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    while (texts.nextNode()) {
      var m = tidy(texts.currentNode.nodeValue).match(/^Successfully jumpseated to (\S{1,10}) [-\u2013]/);
      if (m && drawn(texts.currentNode)) return m[1];
    }
    return null;
  };
  var menu = function () {
    var codes = all(document, 'a[href]').filter(function (a) { return pathOf(a) === ROUTES; })
      .map(function (a) { var m = tidy(a.textContent).match(/^Flights From (\S{1,10})$/); return m ? m[1] : null; })
      .filter(function (c, i, a) { return c && a.indexOf(c) === i; });
    return codes.length === 1 ? codes[0] : null;
  };

  // Every click goes through here.
  var click = function (el) {
    if (!el || NEVER.test(nameOf(el)) || NEVER.test(el.textContent || '') || NEVER.test(el.value || '')) return false;
    el.click();
    return true;
  };
  // The mouse on the one wanted option, just before its click, and on nothing else: the list takes an airport as the mouse goes down.
  var mouse = function (el) {
    if (!el || NEVER.test(nameOf(el)) || NEVER.test(el.textContent || '') || NEVER.test(el.value || '')) return false;
    ['mousedown', 'mouseup'].forEach(function (type) { el.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true })); });
    return true;
  };

  if (command.do !== 'look') {
    if (performance.timeOrigin !== command.origin || location.host !== command.host || location.pathname !== command.path) return { done: false };
    if (command.do === 'box') {
      var buttons = jumpButtons();
      return { done: buttons.length === 1 && boxes.length === 0 && !booking() && click(buttons[0]) };
    }
    if (command.do === 'open') {
      if (!picker || !judge().known) return { done: false };
      // The airports are loaded at the first touch of the list, which a click made by a script is not.
      picker.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      picker.focus();
      picker.dispatchEvent(new FocusEvent('focusin', { bubbles: true }));
      return { done: picker.getAttribute('aria-expanded') === 'true' || click(picker) };
    }
    if (command.do === 'search') {
      if (!search) return { done: false };
      search.focus();
      // A window without focus fires none, and the list does not search before its field heard one.
      search.dispatchEvent(new FocusEvent('focus'));
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(search, command.icao);
      search.dispatchEvent(new Event('input', { bubbles: true }));
      search.dispatchEvent(new Event('change', { bubbles: true }));
      search.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true }));
      return { done: true };
    }
    if (command.do === 'choose') {
      var found = matching();
      return { done: found.length === 1 && mouse(found[0]) && click(found[0]) };
    }
    if (command.do === 'check') return { done: !!fits() };
    if (command.do === 'press') {
      var why = { same: same(), at: judge().at };
      return { done: click(fits()), same: why.same, at: why.at };
    }
    return { done: false };
  }

  var j = judge();
  var cut = function (t) { return t ? t.slice(0, 10) : null; };
  var hash = 0, text = options.map(function (o) { return tidy(o.textContent); }).join('|');
  for (var i = 0; i < text.length; i++) hash = (hash * 31 + text.charCodeAt(i)) | 0;
  return {
    ready: document.readyState !== 'loading', origin: performance.timeOrigin, host: location.host, path: location.pathname,
    signIn: signIn(), robot: robot(), booking: booking(), buttons: jumpButtons().length, box: boxes.length > 0,
    known: j.known && j.submits.length === 1, at: cut(j.at), chosen: cut(chosen()), search: !!search,
    loading: !!box && lines(box, []).concat(list ? lines(list, []) : []).some(function (t) { return /^(loading|searching)\b/i.test(t); }),
    options: options.length, matches: matching().length, mark: options.length + ':' + hash,
    messages: messages(), arrived: cut(arrived()), menu: cut(menu()), same: same(), changed: airlineChanged(),
    notices: must
  };
