  // The form's own names for its fields, read on the real page on 19 Dec 2026. A field is found by its name; by a label only
  // where no field has the name.
  var named = {
    callsign: 'callsign',
    type: 'aircraft',
    departure: 'departure',
    destination: 'arrival',
    alternate: 'alternate',
    level: 'altitude',
    offBlock: 'off_block_time',
    route: 'route',
    equipment: 'equipment',
    transponder: 'transponder',
    speed: 'speed',
    eet: 'enroute_time',
    endurance: 'fuel_time'
  };
  // The labels are the way back if the names change.
  var table = {
    callsign: ['callsign'],
    type: ['aircraft type (icao)', 'aircraft type', 'aircraft'],
    departure: ['departure', 'departure airport'],
    destination: ['arrival', 'destination', 'arrival airport'],
    alternate: ['alternate', 'alternate airport'],
    level: ['altitude (ft)', 'altitude', 'cruising level', 'level'],
    offBlock: ['off block utc (hhmm)', 'off block', 'off blocks', 'off block time', 'departure time'],
    route: ['route'],
    equipment: ['equipment (icao/faa)', 'equipment', 'aircraft equipment'],
    transponder: ['transponder', 'surveillance'],
    speed: ['airspeed (knots)', 'cruise speed', 'cruising speed', 'true airspeed', 'speed'],
    eet: ['enroute time (hhmm)', 'eet', 'enroute time', 'time enroute', 'estimated enroute time'],
    endurance: ['fuel endurance (hhmm)', 'endurance', 'fuel endurance', 'fuel on board'],
    pob: ['persons on board', 'pob'],
    remarks: ['remarks', 'other information']
  };
  // Nothing is pressed without these. The others are compared where the page has them: the real one has no field for persons on
  // board, and splits item 18 over many.
  var core = { callsign: true, type: true, departure: true, destination: true, alternate: true, level: true, offBlock: true, route: true };
  var button = 'file plan (fpl)';
  var words = function (text) {
    return String(text || '').replace(/\s+/g, ' ').replace(/^\s*\*\s*/, '').replace(/\s*[*:]\s*$/, '').trim().toLowerCase();
  };
  var controls = 'input, textarea, select';
  var field = function (id) {
    var names = table[id];
    var own = Array.prototype.filter.call(document.querySelectorAll(controls), function (el) {
      return el.name === named[id] && el.type !== 'hidden';
    });
    if (own.length > 0) return own.length === 1 ? own[0].value : null;
    var found = [];
    var take = function (el) { if (el && el.matches(controls) && found.indexOf(el) < 0) found.push(el); };
    Array.prototype.forEach.call(document.querySelectorAll('label'), function (l) {
      if (names.indexOf(words(l.textContent)) >= 0) take(l.control);
    });
    Array.prototype.forEach.call(document.querySelectorAll('[aria-label]'), function (el) {
      if (names.indexOf(words(el.getAttribute('aria-label'))) >= 0) take(el);
    });
    return found.length === 1 && typeof found[0].value === 'string' ? found[0].value : null;
  };
  var visible = function (el) {
    return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden';
  };
  var buttons = function () {
    return Array.prototype.filter.call(document.querySelectorAll('button, input[type=submit], input[type=button]'), function (b) {
      return words(b.tagName === 'INPUT' ? b.value : b.textContent) === button && visible(b);
    });
  };
  var usable = function () {
    return buttons().filter(function (b) { return !b.disabled && b.getAttribute('aria-disabled') !== 'true'; });
  };
  var errors = function () {
    return Array.prototype.filter.call(document.querySelectorAll('[role=alert], [aria-invalid=true]'), function (el) {
      return visible(el) && (el.getAttribute('aria-invalid') === 'true' || words(el.textContent) !== '');
    }).length;
  };
  var read = function () {
    var values = {};
    for (var name in table) values[name] = field(name);
    return values;
  };
  if (command.do === 'press') {
    if (performance.timeOrigin !== command.origin) return { pressed: false };
    var now = read();
    for (var name in core) if (typeof command.values[name] !== 'string' || now[name] !== command.values[name]) return { pressed: false };
    for (var more in command.values) if (now[more] !== command.values[more]) return { pressed: false };
    var one = usable();
    if (errors() !== 0 || buttons().length !== 1 || one.length !== 1) return { pressed: false };
    one[0].click();
    return { pressed: true };
  }
  return {
    ready: document.readyState !== 'loading',
    signIn: signIn(),
    robot: robot(),
    origin: performance.timeOrigin,
    errors: errors(),
    buttons: buttons().length,
    usable: usable().length,
    fields: read()
  };
