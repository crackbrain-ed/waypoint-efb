  if (document.readyState !== 'complete') return { ready: false };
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
    ready: true, path: location.pathname, signIn: !!document.querySelector('input[type=password]'), robot: robot,
    cards: cards, more: !!next(), mark: Object.keys(seen).join(','),
    lines: detail ? lines(document.querySelector('main') || document.body) : []
  };
