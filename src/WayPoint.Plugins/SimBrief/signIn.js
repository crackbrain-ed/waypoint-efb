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
  return {
    ready: document.readyState !== 'loading',
    signIn: signIn(),
    buttons: buttons().filter(usable).length,
    robot: robot(),
    airframes: airframes()
  };
