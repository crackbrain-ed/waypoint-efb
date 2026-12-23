  var words = function (text) {
    return String(text || '').replace(/\s+/g, ' ').replace(/^\s*\*\s*/, '').replace(/\s*[*:]\s*$/, '').trim().toLowerCase();
  };
  var visible = function (el) {
    return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden';
  };
  var button = 'file plan (fpl)';
  var buttons = function () {
    return Array.prototype.filter.call(document.querySelectorAll('button, input[type=submit], input[type=button]'), function (b) {
      return words(b.tagName === 'INPUT' ? b.value : b.textContent) === button && visible(b);
    });
  };
  return {
    ready: document.readyState !== 'loading',
    signIn: signIn(),
    robot: robot(),
    buttons: buttons().length
  };
