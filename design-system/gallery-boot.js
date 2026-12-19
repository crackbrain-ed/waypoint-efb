/* gallery-boot.js: applies the stored or URL theme and density before
   the gallery paints. Gallery only; screens use screens/screens.js. */
  /* Apply the stored appearance before first paint (no flash). */
  (function () {
    try {
      var t = localStorage.getItem("wp-gallery-theme");
      if (t === "dark" || t === "light") document.documentElement.setAttribute("data-theme", t);
      var d = localStorage.getItem("wp-gallery-density");
      if (d === "touch" || d === "compact") document.documentElement.setAttribute("data-density", d);
    } catch (e) {}
    /* ?theme=light|dark and ?density=touch|compact override the stored choice */
    var q = new URLSearchParams(location.search);
    if (/^(light|dark)$/.test(q.get("theme") || "")) document.documentElement.setAttribute("data-theme", q.get("theme"));
    if (/^(touch|compact)$/.test(q.get("density") || "")) document.documentElement.setAttribute("data-density", q.get("density"));
  })();
