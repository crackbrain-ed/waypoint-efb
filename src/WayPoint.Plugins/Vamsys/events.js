  if (document.readyState !== 'complete') return { ready: false };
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

  var lines = function (el) {
    return ((el && (el.innerText || el.textContent)) || '').split(/\n+/).map(function (s) { return s.trim().slice(0, 200); })
      .filter(function (s) { return s.length > 0; }).slice(0, 400);
  };
  var idOf = function (a) {
    var m = /^\/phoenix\/events\/([A-Za-z0-9-]+)\/?$/.exec(a.pathname || '');
    return m && a.host === location.host ? m[1] : null;
  };
  var ids = function (el) {
    var seen = {};
    Array.prototype.forEach.call(el.querySelectorAll('a[href]'), function (a) { var id = idOf(a); if (id) seen[id] = true; });
    return Object.keys(seen).length;
  };
  var next = function () {
    var all = Array.prototype.slice.call(document.querySelectorAll('a, button'));
    return all.filter(function (b) {
      if (b.disabled || b.getAttribute('aria-disabled') === 'true') return false;
      var click = b.getAttribute('wire:click') || '';
      var words = (b.getAttribute('aria-label') || b.textContent || '').trim();
      return b.getAttribute('rel') === 'next' || /nextPage/.test(click) || /^(next|next page|›|»|next ›|next »)$/i.test(words);
    })[0] || null;
  };
  if (command && command.do === 'next') {
    var button = next();
    if (button) button.click();
    return { done: !!button };
  }
  var cards = [], seen = {};
  if (/^\/phoenix\/events\/?$/.test(location.pathname)) {
    Array.prototype.forEach.call(document.querySelectorAll('a[href]'), function (a) {
      var id = idOf(a);
      if (!id || seen[id] || cards.length >= 100) return;
      seen[id] = true;
      var card = a;
      while (card.parentElement && card.parentElement !== document.body && ids(card.parentElement) === 1) card = card.parentElement;
      cards.push({ id: id, href: a.pathname, name: (a.textContent || '').trim().slice(0, 200), lines: lines(card).slice(0, 40) });
    });
  }
  var robot = !!document.querySelector('iframe[src*="challenges"], iframe[src*="captcha"], .cf-turnstile, #challenge-form, .g-recaptcha');
  var detail = /^\/phoenix\/events\/[A-Za-z0-9-]+\/?$/.test(location.pathname);
  return {
    ready: true, path: location.pathname, signIn: !!document.querySelector('input[type=password]') && !(must && must.said), robot: robot, notices: must,
    cards: cards, more: !!next(), mark: Object.keys(seen).join(','),
    lines: detail ? lines(document.querySelector('main') || document.body) : []
  };
