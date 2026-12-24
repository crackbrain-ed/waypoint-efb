// The rules of README.md that a machine can see, as one function over the texts of the style files. check-line.mjs runs it.
import { compounds, list, parse, px, stopped, tokens } from "./css.mjs";

const NAMED = "aliceblue|antiquewhite|aqua|aquamarine|azure|beige|bisque|black|blanchedalmond|blue|blueviolet|brown|burlywood|cadetblue|chartreuse|chocolate|coral|cornflowerblue|cornsilk|crimson|cyan|dark(?:blue|cyan|goldenrod|gray|grey|green|khaki|magenta|olivegreen|orange|orchid|red|salmon|seagreen|slateblue|slategray|slategrey|turquoise|violet)|deeppink|deepskyblue|dimgray|dimgrey|dodgerblue|firebrick|floralwhite|forestgreen|fuchsia|gainsboro|ghostwhite|gold|goldenrod|gray|grey|green|greenyellow|honeydew|hotpink|indianred|indigo|ivory|khaki|lavender|lavenderblush|lawngreen|lemonchiffon|light(?:blue|coral|cyan|goldenrodyellow|gray|grey|green|pink|salmon|seagreen|skyblue|slategray|slategrey|steelblue|yellow)|lime|limegreen|linen|magenta|maroon|medium(?:aquamarine|blue|orchid|purple|seagreen|slateblue|springgreen|turquoise|violetred)|midnightblue|mintcream|mistyrose|moccasin|navajowhite|navy|oldlace|olive|olivedrab|orange|orangered|orchid|palegoldenrod|palegreen|paleturquoise|palevioletred|papayawhip|peachpuff|peru|pink|plum|powderblue|purple|rebeccapurple|red|rosybrown|royalblue|saddlebrown|salmon|sandybrown|seagreen|seashell|sienna|silver|skyblue|slateblue|slategray|slategrey|snow|springgreen|steelblue|tan|teal|thistle|tomato|turquoise|violet|wheat|white|whitesmoke|yellow|yellowgreen|canvas|canvastext|linktext|buttonface|buttontext|highlight|highlighttext";
const RAW_COLOUR = new RegExp("#[0-9a-f]{3,8}\\b|(?<![\\w-])(?:(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color|color-mix|light-dark|device-cmyk)\\(|(?:" + NAMED + ")(?![\\w-]))", "gi");
const FAILED = /\[data-(state|tone)="(failed|refused|wrong)"\]|__(error|fault)/;

/** Every offence as "file: words". files: name to text, with tokens.css and line.css; rules: theme-rules.json. */
export function check(files, rules) {
  const out = [], T = tokens(files["tokens.css"]), phone = { ...T.pc, ...T.phone }, known = new Set(), used = new Set(), read = {};
  for (const f in files) if (f !== "line.css") {
    read[f] = parse(files[f]);
    for (const r of read[f].rules) for (const [p] of r.decls) if (p.startsWith("--")) known.add(p);
  }
  for (const f in read) one(f, read[f], files[f]);
  entry(files["line.css"]);
  for (const v of rules.values) if (!used.has(v)) out.push("theme-rules.json: nobody uses the allowed value " + v.value + " of " + v.in.join(", "));
  return out;

  function entry(text) {
    const css = text.replace(/\/\*[\s\S]*?\*\//g, ""), say = (w) => out.push("line.css: " + w);
    if (/\/\/|url\(/.test(css)) say("an address of the net");
    const said = [...css.matchAll(/@import\s+"([^"]*)";/g)].map((m) => m[1]);
    if (css.replace(/@import\s+"[\w/-]+\.css";|@layer [\w, -]+;/g, "").trim()) say("something other than layers and imports");
    for (const f in read) if (!said.includes(f)) say(f + " is not imported");
    for (const f of said) if (!read[f]) say(f + " does not exist");
  }

  function one(file, { rules: all, loose }, text) {
    const kind = file === "tokens.css" ? "tokens" : file === "fonts.css" ? "fonts" : file === "base.css" ? "base" : file.startsWith("pages/") ? "page" : "component";
    const base = file.replace(/^.*\/|\.css$/g, ""), name = kind === "page" ? "page-" + base : base, own = ".wl-" + name, say = (w) => out.push(file + ": " + w);
    if (rules.bannedNames.includes(base)) say("this name is not in the system");
    if (/https?:/.test(text)) say("an address of the net");
    for (const l of loose) say("a loose statement " + l);
    const flex = new Set();
    for (const r of all) if (r.decls.some(([p, v]) => p === "display" && /flex/.test(v))) for (const s of list(r.sel)) flex.add(s);
    for (const r of all) {
      const { at, sel, decls } = r, frames = at.find((a) => a.startsWith("@keyframes")), face = sel === "@font-face";
      if (!at.some((a) => /^@layer wl-/.test(a))) say("outside a Line layer: " + sel);
      for (const a of at) {
        if (!/^@(layer|media|keyframes)\b/.test(a)) say("an at-rule Line does not use " + a);
        if (/^@media/.test(a)) for (const [, w] of a.matchAll(/(-?[\d.]+[a-z]+)/g)) if (!rules.widths.values.includes(w)) say("raw size or time " + w + " in " + a);
      }
      if (frames && !frames.startsWith("@keyframes wl-" + name)) say("keyframes " + frames);
      if (frames) for (const [p] of decls) if (!/^(transform|opacity)$/.test(p) && !(rules.drawsOnce.includes(name) && /^stroke-dash(array|offset)$/.test(p))) say("TR3 moves " + p);
      if (!frames && !face && kind !== "tokens") for (const s of list(sel)) selector(s, decls);
      decls.forEach(([p, v], i) => declaration(r, p, v, decls, i));
    }
    if (kind === "component") press();

    function selector(s, decls) {
      if (kind !== "base") {
        const at = s.replace(/^\[data-wl-(motion|theme)="[a-z]+"\]\s+/, "");
        if (!at.startsWith(own) || /[\w-]/.test(at.slice(own.length).replace(/^(__|--)[\w-]+/, "")[0] || "")) say("selector " + s);
        for (const c of s.matchAll(/\.([\w-]+)/g)) if (c[1] !== own.slice(1) && !c[1].startsWith(own.slice(1) + "__") && !c[1].startsWith(own.slice(1) + "--")) say("another component's class " + c[0]);
        if (/#[\w-]/.test(s)) say("an id " + s);
        if (compounds(s).flat().some((c) => /^[a-z*]/i.test(c))) say("an element " + s);
      }
      const has = [...s.matchAll(/:has\(([^)]*)\)?/g)];
      if (has.length > 1 || has.some((h) => !/^(>\s*)?(\.[\w-]+|\[[^\]]+\]|:[\w-]+)$/.test(h[1].trim())) || /:not\([^)]*:has/.test(s)) say("TR5 " + s);
      if (/:hover/.test(s)) for (const [p] of decls) if (!/^(color|background|background-color|border(-color)?|box-shadow)$/.test(p)) say("TR4 hover changes " + p);
    }

    function declaration(r, p, v, decls, i) {
      const { sel } = r, bare = v.replace(/"[^"]*"|'[^']*'/g, '""').replace(/var\(\s*--[\w-]+/g, "var(");
      if (/!\s*important/i.test(v)) say("!important");
      if (/\/\/[\w-]/.test(v)) say("an address of the net");
      if (/url\(/.test(v) && !(kind === "fonts" && /^url\("fonts\/[\w-]+\.ttf"\)/.test(v))) say("a file from a style " + v.slice(0, 40));
      if (/subgrid/.test(v)) say("TR1 subgrid");
      if (/^(-webkit-)?backdrop-filter$|^filter$|^text-shadow$/.test(p) || /conic-gradient/.test(v)) say("TH5 glass, blur, glow or a ring: " + p);
      if (p === "text-transform" && v !== "none") say("capitals");
      if (/^font-variant/.test(p) && /caps|unicase/.test(v)) say("capitals");
      if (p === "font-style" && v !== "normal") say("italics");
      if (/^text-decoration/.test(p) && v !== "none") say("an underline");
      if (p === "content" && /[^\d"'\s]/.test(v) && v !== "none") say("words in a style " + v);
      for (const [, t] of v.matchAll(/var\(\s*(--[\w-]+)/g)) {
        if (t.startsWith("--wl-raw-") && kind !== "tokens") say("raw palette " + t);
        else if (!known.has(t) && !rules.given.some((g) => (g.endsWith("*") ? t.startsWith(g.slice(0, -1)) : t === g))) say("unknown token " + t);
      }
      if (/^--wl-face-/.test(p) || (p === "--wl-face" && v !== '"B612", "Segoe UI", sans-serif') || /monospace|\bmono\b|consolas|courier/i.test(v)) say("a second typeface " + p + ": " + v);
      if (kind === "tokens" || kind === "fonts") return;
      if (p.startsWith("--") && !p.startsWith("--wl-" + name + "-") && !rules.foreign.names.some((n) => p.startsWith(n))) say("a token of its own " + p);
      for (const m of bare.matchAll(RAW_COLOUR)) say("raw colour " + m[0]);
      for (const [n, unit] of bare.matchAll(/(?<![\w#.])[-+]?\d*\.?\d+(%|[a-z]+)/gi)) {
        if (rules.units.some((u) => u.unit === unit)) continue;
        const ok = rules.values.find((a) => a.value === n && (a.in.includes("*") || a.in.includes(name)));
        if (ok) used.add(ok); else say("raw size or time " + n + " in " + p);
      }
      if (/(^|[^\w-])(min|max|clamp)\(/.test(v) && decls[i - 1]?.[0] !== p) say("TR2 " + p + ": " + v);
      if (p === "z-index" && !/^var\(--wl-layer-/.test(v)) say("z-index " + v);
      if (/^border(-\w+)*-radius$/.test(p) && !/^(0|var\(--wl-(radius|size)-[\w-]+\)|var\(--wl-radius-m\) var\(--wl-radius-m\) 0 0)$/.test(v)) say("radius " + v);
      if (/radius/.test(p) && /radius-round/.test(v) && !rules.round.includes(name)) say("TH6 round");
      if ((p === "font" && !/^(inherit|var\(--wl-type-[\w-]+\))$/.test(v)) || p === "font-size" || p === "font-family" || (p === "font-weight" && v !== "var(--wl-weight-strong)") || (p === "line-height" && name !== "digits") || (p === "letter-spacing" && !/^(normal|var\(--wl-spacing-[\w-]+\))$/.test(v))) say("a text style without a name: " + p + ": " + v);
      if (/gradient\(/.test(v) && !rules.gradient.includes(name)) say("TH2 gradient");
      if (/^background/.test(p) && /--wl-color-accent(-strong)?\)/.test(v) && !rules.accentGround.includes(name)) say("TH11 accent as a ground");
      if (kind === "component" && /^(border|outline)(?!.*(radius|color|collapse|offset))/.test(p) && !/^(0|none)$/.test(v) && !rules.frame.includes(name)) say("TH13 a frame");
      if (/--wl-color-caution/.test(v) && !rules.caution.includes(name)) say("caution colour");
      if (/--wl-color-danger/.test(v) && !(rules.danger.includes(name) && list(sel).every((s) => FAILED.test(s)))) say("red outside failed: " + sel);
      if (p === "box-shadow" && v !== "none") {
        const parts = v.match(/(?:calc|var)?\((?:[^()]|\([^()]*\))*\)|[^\s()]+(?:\((?:[^()]|\([^()]*\))*\))?/g) || [], sizes = parts.filter((x) => !/--wl-color-/.test(x)).map((x) => px(x, T.pc));
        if (!rules.shadow.includes(name) || list(v).length > 1 || !/var\(--wl-color-shadow\)$/.test(v) || sizes.length !== 3 || !(sizes[2] <= rules.maxShadow)) say("TH5 a glow or a wide shadow: " + v);
      }
      if (/^animation/.test(p) && v !== "none") {
        if (/infinite/.test(v) && !rules.repeats.includes(name)) say("TR3 repeats");
        if (/infinite/.test(v) && !list(sel).every((s) => /\[data-(work|move)="on"\]/.test(s))) say("TR3 without its work mark: " + sel);
        for (const s of list(sel)) if (!stopped(all, r, s, "animation")) say("TR3 not stopped in still mode: " + s);
      }
      if (/^transition/.test(p) && v !== "none") {
        if (rules.weather.includes(name) && list(v).some((x) => !/^(transform|opacity)\b/.test(x))) say("TR3 moves " + v);
        if (/(^|[\s,])all\b/.test(v)) say("a transition of everything");
        const zero = list(v).every((x) => {
          const t = [...x.matchAll(/var\((--wl-motion-[\w-]+)\)|(?<![\w-])[\d.]+m?s\b/g)].filter((m) => m[1] !== "--wl-motion-ease");
          return t.length && t.every((m) => /^0m?s$/.test(T.still[m[1]] || ""));
        });
        if (!zero) for (const s of list(sel)) if (!stopped(all, r, s, "transition")) say("still mode does not stop the transition of " + s);
      }
      if ((p === "flex-wrap" && v !== "nowrap") || (p === "flex-flow" && /wrap/.test(v) && !/nowrap/.test(v))) say("TR6 a row that wraps is a grid");
      if (/^(row-|column-)?gap$/.test(p) && list(sel).some((s) => flex.has(s)) && !decls.some(([a, b]) => a === "display" && /grid/.test(b)) && (p !== "gap" || /\s/.test(v.replace(/\([^)]*\)/g, "")))) say("TR6 flex gap");
    }

    /* what is pressed is 44 px high, and as wide where its word may be short */
    function press() {
      for (const c of rules.press) {
        if (c.name !== base && !c.name.startsWith(base + "__") && !c.name.startsWith(base + "--")) continue;
        const mine = all.filter((r) => list(r.sel).some((s) => compounds(s).at(-1).includes(".wl-" + c.name) && !/::/.test(s)));
        const plain = c.name.replace(/--.*/, ""), under = all.filter((r) => list(r.sel).includes(".wl-" + plain));
        for (const side of c.wide ? ["height", "width"] : ["height"]) {
          const set = (mine.some((r) => r.decls.some(([p]) => p === "min-" + side || p === side)) ? mine : under).flatMap((r) => r.decls.filter(([p]) => p === "min-" + side || p === side).map(([, v]) => ({ v, small: list(r.sel).every((s) => rules.reach.some((x) => s.includes(x.name))) })));
          if (!set.length) say(".wl-" + c.name + " has no " + side + " to press");
          for (const { v, small } of set) {
            const short = [T.pc, phone].map((t) => px(v, t)).find((n, k) => n < px("var(--wl-size-hit)", [T.pc, phone][k]));
            if (short !== undefined && !small) say(".wl-" + c.name + " is " + short + " px in " + side);
          }
        }
      }
    }
  }
}
