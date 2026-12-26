// The start picture, before the first paint: whether it is drawn, stands still or stays away. src/startPicture.ts ends it.
(function () {
  var root = document.documentElement, key = 'wl-started', seen = null;
  try { seen = sessionStorage.getItem(key); } catch (e) { /* Nothing is kept here: the picture comes each time. */ }
  // The program's own window has a splash of its own.
  if (seen || navigator.userAgent === 'wayPoint-window') root.setAttribute('data-start', 'off');
  else if (/[?&]motion=still(&|$)/.test(location.search) || innerWidth < 700) root.setAttribute('data-start', 'mark');
  setTimeout(function () { root.setAttribute('data-start-waits', ''); }, 400);
  setTimeout(function () { if (!root.hasAttribute('data-start-page')) root.setAttribute('data-start', 'late'); }, 5000);
  document.addEventListener('start-ended', function () {
    try { sessionStorage.setItem(key, '1'); } catch (e) { /* As above. */ }
  });
}());
