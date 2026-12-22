/*
 * wayPoint EFB skylines: stylized city silhouettes for city cards.
 *
 * Injects one hidden inline <svg> of <symbol>s (like icons.js), so a city
 * card draws its skyline with:
 *   <svg class="wp-skyline" viewBox="0 0 400 120"
 *        preserveAspectRatio="xMaxYMax slice" aria-hidden="true"
 *        focusable="false"><use href="#sky-sofia"/></svg>
 * Ids: #sky-sofia, #sky-frankfurt, #sky-cologne, #sky-athens and
 * #sky-airfield (any other airport). window.wpSkylines lists them.
 *
 * Why symbols and not inline partials: every shape is painted with an
 * inline style that reads a semantic token (fill: var(--color-skyline-*)).
 * A <use> clone inherits custom properties from where it is used, so the
 * same symbol paints Dark or Light, even side by side in one page. The sky
 * itself is not drawn here: .wp-skyline paints it as a CSS gradient behind
 * the SVG, and the card masks the art so it fades into the card.
 *
 * Layers, back to front: disc (moon or sun) · far (hills, mountains) ·
 * mass (the city's blocks) · landmark (two or three recognisable shapes)
 * · accent (a few strokes: window lights, cables, ripples). Landmarks sit
 * in the right two thirds: cards crop from the left (xMaxYMax slice).
 * 400 x 120 user units. No network, no build step.
 */
(function () {
  "use strict";

  function fill(layer, d, op) {
    return '<path data-look="fill:var(--color-skyline-' + layer + ')' + (op ? ";opacity:" + op : "") + '" d="' + d + '"/>';
  }
  function line(layer, d, w, op) {
    return '<path data-look="fill:none;stroke:var(--color-skyline-' + layer + ");stroke-width:" + (w || 1.5) +
      ";stroke-linecap:round;stroke-linejoin:round" + (op ? ";opacity:" + op : "") + '" d="' + d + '"/>';
  }
  function disc(cx, cy, r) {
    return '<circle data-look="fill:var(--color-skyline-disc)" cx="' + cx + '" cy="' + cy + '" r="' + r + '"/>';
  }
  /* blocks: [x, top, width] or [x, top, width, roof] where roof is the
     height of a gable ("old town" houses). One path, ground at 120. */
  function blocks(list) {
    var d = "";
    for (var i = 0; i < list.length; i++) {
      var b = list[i], x = b[0], t = b[1], w = b[2], g = b[3] || 0;
      d += "M" + x + " 120V" + t + (g ? "L" + (x + w / 2) + " " + (t - g) + "L" + (x + w) + " " + t : "H" + (x + w)) + "V120Z";
    }
    return d;
  }
  /* window lights: [x, y] pairs, short dashes */
  function lights(list, len) {
    var d = "";
    for (var i = 0; i < list.length; i++) d += "M" + list[i][0] + " " + list[i][1] + "h" + (len || 2.5);
    return d;
  }

  var S = {};

  /* Sofia: Vitosha behind the city, Alexander Nevsky cathedral (domes and
     bell tower), low blocks, a moon over the mountain. */
  S.sofia =
    disc(338, 26, 9) +
    fill("far", "M0 96C30 93 52 90 80 88C110 86 132 80 160 70C190 58 214 44 238 36C252 31 266 29 280 32C300 36 322 50 346 62C366 72 384 79 400 82V120H0Z") +
    fill("far", "M0 100C40 98 70 92 104 90C130 89 150 94 176 96C210 98 240 92 270 92C320 92 360 96 400 98V120H0Z", 0.7) +
    fill("mass", blocks([[0, 104, 18], [18, 98, 16], [36, 101, 22], [60, 94, 14], [76, 100, 20], [98, 96, 18], [118, 102, 24], [144, 97, 16], [162, 103, 20], [184, 99, 14], [306, 99, 18], [326, 95, 14], [342, 101, 22], [366, 97, 16], [384, 102, 16]])) +
    fill("landmark",
      /* bell tower */
      "M206 120V70H220V120ZM207 70A6 6 0 0 1 219 70ZM212.25 64V56H213.75V64Z" +
      /* nave, side wings */
      "M222 120V96H300V120ZM230 96V88H292V96Z" +
      /* side domes on drums */
      "M234 88V82H246V88ZM233.5 82A6.5 6.5 0 0 1 246.5 82ZM276 88V82H288V88ZM275.5 82A6.5 6.5 0 0 1 288.5 82Z" +
      /* main drum, dome, lantern */
      "M249 88V72H273V88ZM248 72A13 13 0 0 1 274 72ZM258 59.5V54H264V59.5ZM257.5 54A3.5 3.5 0 0 1 264.5 54ZM260.25 50.5V44H261.75V50.5Z") +
    line("accent", "M258 47h6M209.5 59h5.5") +
    line("accent", lights([[24, 104], [42, 107], [66, 100], [82, 106], [104, 101], [124, 108], [148, 103], [168, 108], [312, 105], [330, 101], [348, 107], [370, 103]]), 1.5, 0.85) +
    line("accent", lights([[238, 102], [248, 102], [258, 102], [268, 102], [278, 102]], 3), 1.5, 0.7);

  /* Frankfurt: the bank towers (Commerzbank with its mast, Main Tower,
     Messeturm's pencil top, the twin slabs of the central bank) over low
     hills and mid-rise blocks. */
  S.frankfurt =
    disc(372, 22, 8) +
    fill("far", "M0 98C50 92 96 90 140 93C190 96 230 88 280 89C330 90 370 94 400 92V120H0Z") +
    fill("mass", blocks([[0, 102, 20], [20, 96, 18], [40, 100, 16], [58, 92, 14], [74, 98, 22], [98, 94, 16], [116, 101, 18], [136, 90, 14], [152, 97, 16], [170, 92, 12], [182, 99, 20], [204, 95, 12], [218, 100, 14], [240, 96, 12], [282, 94, 14], [300, 99, 12], [322, 92, 14], [338, 100, 12], [384, 97, 16]])) +
    fill("landmark",
      /* small towers */
      "M150 120V62H164V120ZM176 120V54H190V120ZM196 120V66H206V120Z" +
      /* Main Tower: rounded top, mast */
      "M212 120V36A8 8 0 0 1 228 36V120ZM219.25 30V14H220.75V30Z" +
      /* Commerzbank: stepped crown, mast */
      "M236 120V28H240V24H252V28H256V120ZM245.25 24V6H246.75V24Z" +
      /* Westend */
      "M264 120V48H278V44H284V120Z" +
      /* Messeturm: pencil top */
      "M298 120V40H316V120ZM298 40L307 22L316 40Z" +
      /* Skyper, Trianon */
      "M324 120V58H336V120Z" +
      /* central bank twin slabs */
      "M348 120V46L358 42V120ZM360 120V40L372 46V120Z") +
    line("accent", lights([[154, 72], [154, 84], [180, 64], [180, 78], [216, 48], [216, 62], [216, 76], [240, 40], [240, 56], [240, 70], [268, 60], [268, 76], [302, 52], [302, 66], [302, 80], [327, 70], [351, 58], [363, 56], [363, 72]], 3), 1.5, 0.85) +
    line("accent", lights([[26, 104], [62, 100], [104, 102], [140, 98], [186, 104], [286, 101], [326, 99], [390, 104]]), 1.5, 0.7);

  /* Cologne: the cathedral's twin spires, the arches of the Hohenzollern
     bridge over the Rhine, Great St. Martin, gabled old-town houses. */
  S.cologne =
    disc(46, 24, 8) +
    fill("far", "M0 100C60 96 110 94 170 96C230 98 300 92 400 95V120H0Z") +
    /* the river under the bridge, in the far colour, with ripples */
    fill("mass", blocks([[0, 100, 14, 6], [14, 98, 12, 6], [26, 102, 14, 5], [196, 100, 12, 6], [222, 96, 12, 7], [234, 101, 10, 5], [338, 99, 12, 6], [350, 96, 14, 7], [364, 101, 12, 5], [376, 98, 12, 6], [388, 102, 12, 5]])) +
    line("landmark", "M40 104H198M40 104Q66 78 92 104M92 104Q118 78 144 104M144 104Q170 78 196 104", 2.5) +
    line("landmark", "M53 104V93M66 104V87M79 104V93M105 104V93M118 104V87M131 104V93M157 104V93M170 104V87M183 104V93", 1.25, 0.8) +
    fill("landmark",
      /* Great St. Martin: square tower, four turrets */
      "M210 120V64H226V120ZM209 64L211 56L213 64ZM223 64L225 56L227 64ZM214 64L218 52L222 64Z" +
      /* nave and choir, crossing spire */
      "M276 120V80L282 74H336L342 80V120ZM332 74L335 56L338 74Z" +
      /* west towers and spires */
      "M260 120V42H278V120ZM260 42L269 8L278 42ZM286 120V42H304V120ZM286 42L295 8L304 42Z") +
    line("accent", "M269 56V66M295 56V66M269 78V86M295 78V86", 1.5, 0.8) +
    line("accent", "M56 110h8M98 113h10M140 110h8M176 113h8", 1.25, 0.6) +
    line("accent", lights([[4, 106], [18, 104], [200, 106], [226, 102], [342, 105], [356, 102], [380, 104]]), 1.5, 0.8);

  /* Athens: the Acropolis rock with the Parthenon on top, Lycabettus
     behind, the long ridge of Hymettus, low white blocks. */
  S.athens =
    disc(358, 24, 10) +
    fill("far", "M0 92C40 86 70 74 90 58C100 50 106 44 112 44C118 44 124 50 134 60C150 74 170 80 200 82C250 84 330 76 400 80V120H0Z") +
    line("accent", "M110 44V39M108.5 40.5h3", 1.25, 0.8) +
    fill("mass", blocks([[0, 104, 16], [16, 100, 14], [32, 103, 18], [52, 98, 12], [66, 102, 16], [84, 99, 14], [100, 103, 18], [120, 100, 14], [136, 104, 16], [154, 101, 14], [170, 105, 16], [360, 102, 14], [376, 99, 12], [388, 104, 12]])) +
    fill("landmark",
      /* the rock */
      "M186 120C196 112 204 104 214 96C222 90 226 80 236 74C242 71 250 70 258 70H334C344 70 352 72 358 78C366 86 372 98 382 106C388 110 394 114 400 116V120Z" +
      /* Parthenon: steps, columns (sky shows between them), entablature, pediment */
      "M252 70V64H330V70Z" +
      "M256 64V54H260V64ZM265 64V54H269V64ZM274 64V54H278V64ZM283 64V54H287V64ZM292 64V54H296V64ZM301 64V54H305V64ZM310 64V54H314V64ZM319 64V54H323V64Z" +
      "M254 54V49H328V54ZM254 49L291 39L328 49Z" +
      /* Erechtheion */
      "M338 70V60H352V70ZM337 60H353L345 56Z") +
    line("accent", lights([[6, 108], [36, 107], [56, 103], [88, 104], [124, 105], [158, 106], [364, 107], [380, 104]]), 1.5, 0.8) +
    line("accent", "M228 86h3M242 80h3M350 84h3M366 94h3", 1.5, 0.7);

  /* Any other airport: control tower, a hangar, the terminal, a windsock
     and a row of runway lights. */
  S.airfield =
    disc(300, 24, 8) +
    fill("far", "M0 94C40 88 90 86 140 90C200 94 250 84 310 84C350 84 380 88 400 90V120H0Z") +
    fill("mass", "M0 120V102H40V98H150V102H186V120Z") +
    fill("landmark",
      /* hangar */
      "M200 120V98Q244 70 288 98V120Z" +
      /* tower: shaft, cab, roof, mast */
      "M324 120V60H336V120ZM316 58L320 44H340L344 58ZM318 44V41H342V44ZM329.25 41V30H330.75V41Z") +
    line("accent", "M216 108h56M222 102h44", 1.25, 0.5) +
    line("accent", "M322 51h16", 1.5, 0.9) +
    line("landmark", "M380 112V88", 1.5) +
    line("accent", "M380 89L394 92L380 95", 1.5, 0.9) +
    line("accent", lights([[44, 103], [56, 103], [68, 103], [80, 103], [92, 103], [104, 103], [116, 103], [128, 103], [140, 103]], 6), 1.5, 0.7) +
    line("accent", "M8 116h.01M36 116h.01M64 116h.01M92 116h.01M120 116h.01M148 116h.01M176 116h.01", 2.5, 0.9);

  var names = Object.keys(S);
  var svg = '<svg xmlns="http://www.w3.org/2000/svg" width="0" height="0" aria-hidden="true" focusable="false" data-wp-skylines>';
  for (var k = 0; k < names.length; k++) {
    svg += '<symbol id="sky-' + names[k] + '" viewBox="0 0 400 120">' + S[names[k]] + "</symbol>";
  }
  svg += "</svg>";

  function inject() {
    if (document.querySelector("svg[data-wp-skylines]")) return;
    document.body.insertAdjacentHTML("afterbegin", svg);
    /* By script, not in the markup: a page that allows no inline style (the tablet's) refuses it there. */
    document.body.firstElementChild.style.cssText = "position:absolute;width:0;height:0;overflow:hidden";
    var looks = document.body.firstElementChild.querySelectorAll("[data-look]");
    for (var i = 0; i < looks.length; i++) {
      looks[i].style.cssText = looks[i].getAttribute("data-look");
      looks[i].removeAttribute("data-look");
    }
  }
  if (document.body) inject();
  else document.addEventListener("DOMContentLoaded", inject);

  window.wpSkylines = names.map(function (n) { return "sky-" + n; });
})();
