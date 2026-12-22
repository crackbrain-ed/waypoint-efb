  var field = function (name) {
    var found = document.getElementsByName(name);
    if (found.length === 1 && typeof found[0].value === 'string') return found[0].value;
    // The page takes the hour and the minute in its address, and shows them in one field: "19 Dec 2026 - 16:05".
    if (found.length === 0 && (name === 'deph' || name === 'depm')) {
      var date = document.getElementsByName('date');
      var m = date.length === 1 && String(date[0].value).match(/^\s*\d{1,2} ?[A-Za-z]{3} ?\d{2,4}(?: -)? (\d{2}):(\d{2})\s*$/);
      if (m) return name === 'deph' ? m[1] : m[2];
    }
    return null;
  };
  var buttons = function () {
    return Array.prototype.filter.call(document.querySelectorAll('button, input[type=submit], #options-generate'), function (b) {
      var words = b.tagName === 'INPUT' ? b.value : b.textContent;
      return String(words).replace(/\s+/g, ' ').trim().toLowerCase() === 'generate flight';
    });
  };
  var airframes = function () {
    var found = document.getElementsByName('type');
    if (found.length !== 1 || found[0].tagName !== 'SELECT') return [];
    var out = [];
    for (var i = 0; i < found[0].options.length && out.length < 100; i++) {
      var option = found[0].options[i];
      var value = String(option.value);
      if (value === '' || /^[A-Za-z0-9]{2,4}$/.test(value)) continue;
      out.push({ value: value.slice(0, 41), text: String(option.text).trim().slice(0, 60) });
    }
    return out;
  };
  var usable = function (b) {
    var style = window.getComputedStyle(b);
    return !b.disabled && b.getClientRects().length > 0 && style.visibility !== 'hidden';
  };
  if (command.do === 'press') {
    if (performance.timeOrigin !== command.origin) return { pressed: false };
    for (var name in command.values) if (field(name) !== command.values[name]) return { pressed: false };
    var one = buttons().filter(usable);
    if (one.length !== 1) return { pressed: false };
    one[0].click();
    return { pressed: true };
  }
  var fields = {};
  command.fields.forEach(function (name) { fields[name] = field(name); });
  return {
    ready: document.readyState !== 'loading',
    signIn: signIn(),
    buttons: buttons().filter(usable).length,
    origin: performance.timeOrigin,
    robot: robot(),
    fields: fields,
    airframes: airframes()
  };
