  // The one press of a switch to another of the pilot's airlines, on the choice page. It has no look and no other press.
  var NEVER = /cancel|rebook|jumpseat|pirep|claim|\b(un)?star\b|\bregister\b/i;
  var tidy = function (text) { return String(text || '').replace(/\s+/g, ' ').trim(); };
  var all = function (root, selector) { return Array.prototype.slice.call(root.querySelectorAll(selector)); };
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
  var username = function (name) { return /^[A-Za-z]+[0-9]+$/.test(name) && name.length <= 20; };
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
  // Every click goes through here.
  var click = function (el, allowed) {
    if (!el || !allowed) return false;
    if (NEVER.test(nameOf(el)) || NEVER.test(el.textContent || '') || NEVER.test(el.value || '')) return false;
    el.click();
    return true;
  };

  if (command.do !== 'pick' || performance.timeOrigin !== command.origin || location.pathname !== command.path) return { done: false };
  // The airline the pilot picked: the one card with that id, only while its name and code are as they were shown.
  var held = airlineCards();
  var hits = held && held.cards ? held.cards.filter(function (c) { return c.id === command.id; }) : [];
  if (hits.length !== 1 || hits[0].name !== command.name || hits[0].prefix !== command.prefix) return { done: false };
  return { done: click(hits[0].button, true) };
