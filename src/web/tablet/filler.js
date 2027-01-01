// What the tablet's browser (2017) lacks and the page uses. Plain ES5, loaded before the page's script.
// Each function is added only where the browser has none, and answers as today's browsers do.
(function (window) {
  'use strict';
  var document = window.document;

  function put(on, name, value) { Object.defineProperty(on, name, { value: value, configurable: true, writable: true }); }
  function add(on, name, value) { if (!on[name]) put(on, name, value); }
  function called(f) { if (typeof f !== 'function') throw new TypeError(String(f) + ' is not a function'); return f; }
  function list(value) { if (value === null || value === undefined) throw new TypeError('Not a list'); return Object(value); }
  function whole(n) { return Math.trunc(n) || 0; }

  if (typeof globalThis === 'undefined') put(window, 'globalThis', window);

  // Objects and lists

  add(Object, 'fromEntries', function (entries) {
    var made = {};
    Array.from(list(entries)).forEach(function (e) {
      if (Object(e) !== e) throw new TypeError('Not an entry');
      Object.defineProperty(made, e[0], { value: e[1], configurable: true, enumerable: true, writable: true });
    });
    return made;
  });
  add(Object, 'hasOwn', function (o, key) { return Object.prototype.hasOwnProperty.call(o, key); });

  function flat(from, depth, into) {
    for (var i = 0; i < from.length; i++) {
      if (!(i in from)) continue;
      if (depth > 0 && Array.isArray(from[i])) flat(from[i], depth - 1, into);
      else into.push(from[i]);
    }
    return into;
  }
  function lastIndex(on, f, self) {
    called(f);
    for (var i = on.length - 1; i >= 0; i--) if (f.call(self, on[i], i, on)) return i;
    return -1;
  }
  add(Array.prototype, 'flat', function (depth) { return flat(list(this), depth === undefined ? 1 : whole(depth), []); });
  add(Array.prototype, 'flatMap', function (f, self) { return flat(Array.prototype.map.call(this, called(f), self), 1, []); });
  add(Array.prototype, 'at', function (i) { var a = list(this); i = whole(i); return a[i < 0 ? a.length + i : i]; });
  add(Array.prototype, 'findLast', function (f, self) { var a = list(this), i = lastIndex(a, f, self); return i < 0 ? undefined : a[i]; });
  add(Array.prototype, 'findLastIndex', function (f, self) { return lastIndex(list(this), f, self); });
  add(Array.prototype, 'toSorted', function (order) { if (order !== undefined) called(order); return Array.from(list(this)).sort(order); });
  add(Array.prototype, 'toReversed', function () { return Array.from(list(this)).reverse(); });

  // Texts

  function text(value) { list(value); return String(value); }
  function everywhere(pattern) { if (pattern.flags.indexOf('g') < 0) throw new TypeError('The expression needs the g flag'); return pattern; }
  add(String.prototype, 'at', function (i) { var s = text(this); i = whole(i); return s[i < 0 ? s.length + i : i]; });
  add(String.prototype, 'replaceAll', function (from, to) {
    return text(this).replace(from instanceof RegExp ? everywhere(from) : new RegExp(String(from).replace(/[\\^$.*+?()[\]{}|]/g, '\\$&'), 'g'), to);
  });
  add(String.prototype, 'matchAll', function (pattern) {
    var s = text(this), found = [], m;
    var each = pattern instanceof RegExp ? new RegExp(everywhere(pattern).source, pattern.flags) : new RegExp(pattern, 'g');
    if (pattern instanceof RegExp) each.lastIndex = pattern.lastIndex;
    while ((m = each.exec(s))) {
      found.push(m);
      if (m[0] === '') each.lastIndex += each.unicode && s.codePointAt(each.lastIndex) > 0xffff ? 2 : 1;
    }
    return found[Symbol.iterator]();
  });
  add(String.prototype, 'trimStart', function () { return text(this).replace(/^\s+/, ''); });
  add(String.prototype, 'trimEnd', function () { return text(this).replace(/\s+$/, ''); });

  // Promises

  add(Promise, 'allSettled', function (all) {
    return new Promise(function (done) {
      done(Promise.all(Array.from(list(all)).map(function (p) {
        return Promise.resolve(p).then(function (v) { return { status: 'fulfilled', value: v }; }, function (e) { return { status: 'rejected', reason: e }; });
      })));
    });
  });
  add(Promise.prototype, 'finally', function (f) {
    if (typeof f !== 'function') return this.then(f, f);
    return this.then(
      function (v) { return Promise.resolve(f()).then(function () { return v; }); },
      function (e) { return Promise.resolve(f()).then(function () { throw e; }); }
    );
  });
  add(window, 'queueMicrotask', function (f) {
    called(f);
    Promise.resolve().then(function () { f(); }).catch(function (e) { window.setTimeout(function () { throw e; }, 0); });
  });

  // Elements

  add(window.Element.prototype, 'toggleAttribute', function (name, on) {
    if (on === undefined) on = !this.hasAttribute(name);
    if (!on) this.removeAttribute(name);
    else if (!this.hasAttribute(name)) this.setAttribute(name, '');
    return !!on;
  });
  add(window.Element.prototype, 'scrollTo', function (x, y) {
    var to = Object(x) === x ? x : arguments.length ? { left: x, top: y } : {};
    if (to.left !== undefined) this.scrollLeft = +to.left || 0;
    if (to.top !== undefined) this.scrollTop = +to.top || 0;
  });
  function none() { return []; }
  add(window.Element.prototype, 'getAnimations', none);
  add(window.Document.prototype, 'getAnimations', none);
  if (window.matchMedia) {
    // That engine has no window.MediaQueryList: its prototype is reached by one of its lists.
    var lists = Object.getPrototypeOf(window.matchMedia('all'));
    add(lists, 'addEventListener', function (_, told) { this.addListener(told); });
    add(lists, 'removeEventListener', function (_, told) { this.removeListener(told); });
  }
  if (!window.CSS) put(window, 'CSS', {});
  add(window.CSS, 'escape', function (value) {
    var s = String(value);
    return s.replace(/[^]/g, function (c, i) {
      var code = c.charCodeAt(0);
      if (code === 0) return '\ufffd';
      if (code < 32 || code === 127 || (/\d/.test(c) && (i === 0 || (i === 1 && s[0] === '-')))) return '\\' + code.toString(16) + ' ';
      return code >= 128 || (/[\w-]/.test(c) && s !== '-') ? c : '\\' + c;
    });
  });

  // Pointer events, made from the mouse's

  if (!('onpointerdown' in window)) {
    // What its mouse says of the buttons that are down can't be relied on: they are counted here, one bit for each.
    var down = 0;
    Object.defineProperty(window.MouseEvent.prototype, 'buttons', { get: function () { return down; }, configurable: true, enumerable: true });
    var count = function (what, e) {
      var bit = [1, 4, 2][e.button] || 0;
      if (what === 'down') down |= bit;
      else if (what === 'up') down &= ~bit;
      // The page is never told of a button let go outside it: what leaves the page counts as let go.
      else if (what === 'out' && !e.relatedTarget) down = 0;
    };
    ['down', 'move', 'up', 'over', 'out'].forEach(function (what) {
      document.addEventListener('mouse' + what, function (e) {
        count(what, e);
        var made = new window.MouseEvent('pointer' + what, {
          bubbles: true, cancelable: true, view: window, clientX: e.clientX, clientY: e.clientY, screenX: e.screenX, screenY: e.screenY,
          buttons: e.buttons, relatedTarget: e.relatedTarget,
          ctrlKey: e.ctrlKey, shiftKey: e.shiftKey, altKey: e.altKey, metaKey: e.metaKey
        });
        // MouseEvent makes 0 of -1, so it is put on after.
        put(made, 'button', what === 'down' || what === 'up' ? e.button : -1);
        put(made, 'pointerId', 1);
        put(made, 'pointerType', 'mouse');
        put(made, 'isPrimary', true);
        e.target.dispatchEvent(made);
      }, true);
    });
  }
  add(window.Element.prototype, 'setPointerCapture', function () {});
  add(window.Element.prototype, 'releasePointerCapture', function () {});
  add(window.Element.prototype, 'hasPointerCapture', function () { return false; });

  // Dates: a time with seven decimals, or without seconds

  var Old = window.Date;
  var stamp = /^(\d{4})-(\d\d)-(\d\d)(?:T(\d\d):(\d\d)(?::(\d\d)(?:\.(\d+))?)?(?:(Z)|([+-])(\d\d):?(\d\d))?)?$/;
  function read(value) {
    var m = stamp.exec(String(value));
    if (!m) return Old.parse(value);
    var hour = +(m[4] || 0), minute = +(m[5] || 0), second = +(m[6] || 0), ms = +((m[7] || '') + '000').slice(0, 3);
    if (m[2] < 1 || m[2] > 12 || m[3] < 1 || m[3] > 31 || minute > 59 || second > 59 || hour > 24 || (hour === 24 && minute + second + ms > 0) || m[10] > 23 || m[11] > 59) return NaN;
    var at = new Old(0);
    if (m[4] && !m[8] && !m[9]) {
      at.setFullYear(+m[1], m[2] - 1, +m[3]);
      return at.setHours(hour, minute, second, ms);
    }
    at.setUTCFullYear(+m[1], m[2] - 1, +m[3]);
    return at.setUTCHours(hour, minute, second, ms) - (m[9] ? (m[9] === '-' ? -1 : 1) * (m[10] * 60 + +m[11]) * 60000 : 0);
  }
  if (isNaN(Old.parse('2026-01-10T10:00:00.1234567+00:00')) || isNaN(Old.parse('2026-01-10T10:00Z'))) {
    var New = function Date(value) {
      if (!(this instanceof New)) return Old();
      if (arguments.length === 0) return new Old();
      if (arguments.length === 1) return new Old(value instanceof Old ? value.getTime() : typeof value === 'string' ? read(value) : value);
      return new (Function.prototype.bind.apply(Old, [null].concat(Array.prototype.slice.call(arguments))))();
    };
    New.prototype = Old.prototype;
    New.prototype.constructor = New;
    put(New, 'now', Old.now);
    put(New, 'UTC', Old.UTC);
    put(New, 'parse', read);
    put(window, 'Date', New);
  }

  // Intl: only what the page asks for. Anything else throws, so that it is seen and never a wrong time.

  if (!window.Intl || !window.Intl.DateTimeFormat) {
    var LOCAL = 'local';
    var known = { year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' };
    var notHere = function (what) { throw new RangeError('Not in the tablet\'s Intl: ' + what); };
    var Format = function DateTimeFormat(locale, options) {
      if (!(this instanceof Format)) return new Format(locale, options);
      var o = {};
      Object.keys(options || {}).forEach(function (k) {
        if (options[k] === undefined) return;
        if (k !== 'timeZone' && options[k] !== known[k]) notHere(k + ' ' + options[k]);
        o[k] = options[k];
      });
      if (locale !== undefined && locale !== 'en-US') notHere(locale);
      if (o.timeZone === undefined) o.timeZone = LOCAL;
      if (o.timeZone !== LOCAL && o.timeZone !== 'UTC') notHere(o.timeZone);
      if (!!o.hour !== !!o.minute || !!o.hour !== !!o.hourCycle) notHere('a part of a time');
      if (!o.year && !o.month && !o.day && !o.hour) o.year = o.month = o.day = 'numeric';
      if ((o.year || o.month || o.day) && !(o.year && o.month && o.day)) notHere('a part of a date');
      put(this, 'asked', o);
    };
    var two = function (n) { return (n < 10 ? '0' : '') + n; };
    put(Format.prototype, 'formatToParts', function (when) {
      var at = when === undefined ? new Old() : new Old(+when), o = this.asked, get = o.timeZone === 'UTC' ? 'getUTC' : 'get', parts = [];
      if (isNaN(at)) throw new RangeError('Invalid time value');
      var part = function (type, value) { parts.push({ type: type, value: String(value) }); };
      if (o.year) {
        part('month', at[get + 'Month']() + 1); part('literal', '/');
        part('day', at[get + 'Date']()); part('literal', '/');
        part('year', at[get + 'FullYear']());
      }
      if (o.year && o.hour) part('literal', ', ');
      if (o.hour) { part('hour', two(at[get + 'Hours']())); part('literal', ':'); part('minute', two(at[get + 'Minutes']())); }
      return parts;
    });
    put(Format.prototype, 'format', function (when) { return this.formatToParts(when).map(function (p) { return p.value; }).join(''); });
    put(Format.prototype, 'resolvedOptions', function () { return Object.assign({ locale: 'en-US' }, this.asked); });
    if (!window.Intl) put(window, 'Intl', {});
    put(window.Intl, 'DateTimeFormat', Format);
  }
  if ((1234.5).toLocaleString('en-US') !== '1,234.5') {
    put(Number.prototype, 'toLocaleString', function (locale, options) {
      if ((locale !== undefined && locale !== 'en-US' && locale !== 'en-GB') || options !== undefined) throw new RangeError('Not in the tablet\'s numbers: ' + locale);
      var n = Number(this), size = Math.abs(n), sign = n < 0 || 1 / n < 0 ? '-' : '';
      if (isNaN(n)) return 'NaN';
      if (size === Infinity) return sign + '\u221e';
      // At most three decimals.
      if (size < 1e12) size = size < 0.0001 ? 0 : Math.round(+(size + 'e3')) / 1000;
      var parts = String(size).split('.');
      parts[0] = parts[0].replace(/\B(?=(\d{3})+$)/g, ',');
      return sign + parts.join('.');
    });
  }
}(window));
