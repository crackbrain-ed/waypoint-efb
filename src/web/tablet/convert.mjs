// The page's styles, written for today's browsers, in the words the tablet's browser of 2017 knows.
// What a style can't say there goes to the helper in the page (helper.js): it sets an attribute, and the selector asks for that.
// What can't be converted fails the build with its rule. Its form for the tablet is then written by hand in tablet.css.
import postcss from 'postcss';

const words = (s) => new Set(s.trim().split(/\s+/));

// What that browser knows, of what the page uses. Everything else is an error.
const PROPERTIES = words(`
  align-content align-items align-self animation animation-delay animation-duration animation-fill-mode animation-name background background-color background-image background-position
  background-repeat background-size border border-bottom border-bottom-color border-bottom-left-radius border-bottom-right-radius border-bottom-style border-bottom-width border-collapse border-color
  border-left border-left-color border-left-style border-left-width border-radius border-right border-right-color border-right-style border-right-width border-spacing border-style border-top
  border-top-color border-top-left-radius border-top-right-radius border-top-style border-top-width border-width bottom box-shadow box-sizing clip color color-scheme content counter-increment
  counter-reset cursor direction display fill fill-opacity filter flex flex-basis flex-direction flex-flow flex-grow flex-shrink flex-wrap font font-family font-size font-style font-variant-caps
  font-variant-numeric font-weight grid-area grid-auto-columns grid-auto-flow grid-auto-rows grid-column grid-column-end grid-column-gap grid-column-start grid-row grid-row-end grid-row-gap
  grid-row-start grid-template grid-template-areas grid-template-columns grid-template-rows height isolation justify-content justify-items justify-self left letter-spacing line-height list-style margin
  margin-bottom margin-left margin-right margin-top max-height max-width min-height min-width object-fit object-position opacity order outline outline-color outline-offset outline-style
  outline-width overflow overflow-wrap overflow-x overflow-y padding padding-bottom padding-left padding-right padding-top paint-order pointer-events position resize right src stroke stroke-dasharray
  stroke-dashoffset stroke-linecap stroke-linejoin stroke-opacity stroke-width table-layout text-align text-anchor text-decoration text-indent text-overflow text-transform top transform
  transform-box transform-origin transition transition-delay transition-duration transition-property unicode-range vector-effect vertical-align visibility white-space width will-change word-break z-index zoom`);
// Known there with -webkit- in front. The plain name stays beside it.
const PREFIXED = words('appearance backdrop-filter clip-path mask mask-image mask-position mask-repeat mask-size text-decoration-color text-decoration-line text-decoration-style text-size-adjust user-select');
// Not known there, and no layout depends on them: the colour of a slider, where a line breaks best, the distance of an underline.
const LOST = words('accent-color -moz-text-size-adjust overscroll-behavior text-decoration-thickness text-underline-offset text-wrap');
const FUNCTIONS = words(`attr blur brightness calc circle cubic-bezier ellipse format grayscale hsl hsla inset linear-gradient local matrix minmax polygon radial-gradient repeat rgb rgba rotate saturate
  scale scaleX scaleY steps translate translate3d translateX translateY translateZ url var`);
const UNITS = words('% ch cm deg dpi em fr ms mm pt px rad rem s turn vh vmax vmin vw');
const PSEUDO = words(`active after before checked disabled empty enabled first-child first-of-type focus focus-within hover last-child last-of-type link not nth-child nth-last-child nth-of-type
  only-child only-of-type placeholder-shown root target visited`);
// Not known to it, or not surely: each gets a rule of its own, so that it can't take the others with it.
const ALONE = words('autofill backdrop file-selector-button marker modal open placeholder popover-open selection');
// What the reader prefers is not known there: such a rule never applies, so the tablet has no motion, and is dark until a theme is chosen.
const MEDIA = words('forced-colors height hover max-height max-width min-height min-width orientation pointer prefers-color-scheme prefers-contrast prefers-reduced-motion width');
const NO_VALUE = [[/^display$/, /\b(contents|flow-root|ruby|math)\b/], [/^(grid|--)/, /\b(subgrid|masonry)\b/], [/./, /\brevert-layer\b/], [/^(align|justify)-/, /\b(safe|unsafe|last)\b/]];

// Texts of selectors and values

const OPEN = '([', CLOSE = ')]';
function closing(s, from) {
  let depth = 0, quote = '';
  for (let i = from; i < s.length; i++) {
    const c = s[i];
    if (quote) {
      if (c === '\\') i++;
      else if (c === quote) quote = '';
    } else if (c === '"' || c === "'") quote = c;
    else if (OPEN.includes(c)) depth++;
    else if (CLOSE.includes(c) && --depth === 0) return i;
  }
  throw new Error(`no end of the bracket in ${s}`);
}
/** Cuts at a separator that stands outside of brackets and quotes. */
function split(s, separator = /,/) {
  const parts = [''];
  for (let i = 0; i < s.length; i++) {
    const c = s[i], end = OPEN.includes(c) ? closing(s, i) : c === '"' || c === "'" ? s.indexOf(c, i + 1) : i;
    if (end === i && separator.test(c)) { parts.push(''); continue; }
    parts[parts.length - 1] += s.slice(i, end + 1);
    i = end;
  }
  return parts.map((p) => p.trim()).filter(Boolean);
}
const pieces = (value) => split(value, /\s/);
/** One way to write a selector; what stands in quotes is left as it is. */
const tight = (selector) => selector.trim().replace(/"[^"]*"|'[^']*'|[^"']+/g, (part) => (/^["']/.test(part) ? part
  : part.replace(/\s+/g, ' ').replace(/ ?([>+~,]) ?(?=[^=])/g, '$1').replace(/([([]) /g, '$1').replace(/ ([)\]])/g, '$1')));

/** A selector as its compounds, each with what stands before it: '', ' ', '>', '+' or '~'. */
function compounds(selector) {
  const out = [];
  let by = '', text = '';
  const put = () => { if (text) { out.push([by, text]); by = ' '; text = ''; } };
  for (let i = 0; i < selector.length; i++) {
    const c = selector[i];
    if (OPEN.includes(c)) { const end = closing(selector, i); text += selector.slice(i, end + 1); i = end; }
    else if (c === ' ') put();
    else if ('>+~'.includes(c)) { put(); by = c; }
    else text += c;
  }
  put();
  return out;
}
const joined = (list) => list.map(([by, text]) => by + text).join('');
/** The parts of a compound: `a`, `.b`, `[c]`, `:not(...)`, `::before`. */
function simples(compound) {
  const out = [];
  for (let i = 0; i < compound.length;) {
    let end = i + 1;
    if (compound[i] === '[') end = closing(compound, i) + 1;
    else {
      if (compound[i] === ':' && compound[end] === ':') end++;
      while (end < compound.length && !/[.#:[]/.test(compound[end])) end = compound[end] === '(' ? closing(compound, end) + 1 : end + 1;
    }
    out.push(compound.slice(i, end));
    i = end;
  }
  return out;
}
const isElement = (part) => /^::|^:(before|after|first-line|first-letter)$/.test(part);
/** Puts something at the end of a selector, but before a ::before. */
function onLast(selector, what) {
  const steps = compounds(selector), last = steps.pop(), parts = simples(last[1]), at = parts.findIndex(isElement);
  parts.splice(at < 0 ? parts.length : at, 0, what);
  return joined([...steps, [last[0], parts.join('')]]);
}
/** The weight of a selector, as today's browsers count it. */
function weight(selector) {
  const sum = [0, 0, 0], add = (w) => w.forEach((n, i) => { sum[i] += n; });
  const heaviest = (list) => list.map(weight).sort((a, b) => b[0] - a[0] || b[1] - a[1] || b[2] - a[2])[0];
  for (const [, compound] of compounds(selector)) {
    for (const part of simples(compound)) {
      const f = /^:(is|matches|not|has|where)\((.*)\)$/s.exec(part);
      if (f) { if (f[1] !== 'where') add(heaviest(split(f[2]))); }
      else if (part[0] === '#') add([1, 0, 0]);
      else if (isElement(part) || /^[a-z_]/i.test(part)) add([0, 0, 1]);
      else if (part !== '*') add([0, 1, 0]);
    }
  }
  return sum;
}
const TAG = /^(\*|[a-z][\w-]*)/i;
/** Two compounds as one, or null where nothing can be both. */
function merge(left, right) {
  const tag = TAG.exec(right)?.[0], own = TAG.exec(left)?.[0];
  if (!left || !tag) return left + right;
  if (tag === '*') return left + right.slice(1);
  if (own && own !== '*' && own !== tag) return null;
  return tag + left.slice(own?.length ?? 0) + right.slice(tag.length);
}
/** What of a compound the helper can look for at any time. */
const steady = (compound) => simples(compound).filter((p) => p[0] !== ':' && !/^\[data-m\d+\]$/.test(p)).join('') || '*';

// Lengths

const UNIT = { '': 'n', px: 'px', rem: 'rem', '%': 'pct', vw: 'vw', dvw: 'vw', svw: 'vw', lvw: 'vw', vh: 'vh', dvh: 'vh', svh: 'vh', lvh: 'vh' };
/** A length as { n, px, vw, vh, pct }, or an error where it depends on more. */
function length(text) {
  const list = text.match(/[\d.]+[a-z%]*|[-+*/()]|calc/gi) ?? [];
  if (list.join('') !== text.replace(/\s+/g, '')) throw new Error(`${text} can't be worked out`);
  let i = 0;
  const each = (a, f) => Object.fromEntries(Object.entries(a).map(([k, v]) => [k, f(v, k)]));
  const plain = (a) => !(a.px || a.vw || a.vh || a.pct);
  const one = () => {
    const t = list[i++];
    if (t === 'calc') return one();
    if (t === '(') { const v = sum(); i++; return v; }
    if (t === '-') return each(one(), (v) => -v);
    const [, n, name] = /^([\d.]+)([a-z%]*)$/i.exec(t) ?? [], unit = UNIT[name];
    if (!unit) throw new Error(`${text} depends on more than the size of the page`);
    return { n: 0, px: 0, vw: 0, vh: 0, pct: 0, ...(unit === 'rem' ? { px: n * 16 } : { [unit]: +n }) };
  };
  const product = () => {
    let v = one();
    while (list[i] === '*' || list[i] === '/') {
      const times = list[i++] === '*', w = one();
      if (!plain(w) && !(times && plain(v))) throw new Error(`${text} can't be worked out`);
      v = plain(w) ? each(v, (x) => (times ? x * w.n : x / w.n)) : each(w, (x) => x * v.n);
    }
    return v;
  };
  const sum = () => {
    let v = product();
    while (list[i] === '+' || list[i] === '-') { const sign = list[i++] === '+' ? 1 : -1, w = product(); v = each(v, (x, k) => x + sign * w[k]); }
    return v;
  };
  return sum();
}
/** Which argument of min(), max() or clamp() holds up to which width or height of the page: [[up to, argument], ..., [Infinity, argument]]. */
function choice(name, args) {
  const at = args.map(length);
  if (at.some((a) => a.pct)) throw new Error(`a percentage in ${name}() is of a box the build can't measure`);
  if (at.some((a) => a.vw) && at.some((a) => a.vh)) throw new Error(`${name}() depends on the width and the height at once`);
  const axis = at.some((a) => a.vh) ? 'vh' : 'vw';
  const held = (size) => {
    const v = at.map((a) => a.px + a.n + (a[axis] * size) / 100);
    if (name === 'clamp') return v[0] > Math.min(v[1], v[2]) ? 0 : v[1] <= v[2] ? 1 : 2;
    return v.indexOf(Math[name](...v));
  };
  // Where two of them are equal, the choice can change.
  const cuts = at.flatMap((a, i) => at.slice(i + 1).map((b) => ((b.px + b.n - a.px - a.n) * 100) / (a[axis] - b[axis])));
  const steps = [...new Set(cuts.filter((c) => c > 0 && c < 10000).map((c) => +c.toFixed(3))), Infinity].sort((a, b) => a - b);
  const list = steps.map((to, i) => { const from = steps[i - 1] ?? 0; return [to, held(to === Infinity ? from + 1000 : (from + to) / 2)]; });
  return { axis: axis === 'vh' ? 'height' : 'width', list: list.filter(([, arg], i) => arg !== list[i + 1]?.[1]) };
}
const SIZES = /(?<![\w-])(min|max|clamp)\(/;

/** `(400px < width <= 700px)` as `(min-width: ...) and (max-width: ...)`. */
const range = (params) => params.replace(/\(\s*(?:([\d.]+)px\s*(<=?)\s*)?(width|height)\s*(<=|>=|<|>)\s*([\d.]+)px\s*\)/g, (_, low, lowBy, of, by, n) => {
  const side = (sign, x) => `(${sign[0] === '<' ? 'max' : 'min'}-${of}: ${sign.length === 1 ? +x + (sign === '<' ? -0.02 : 0.02) : x}px)`;
  return (low ? `${side(lowBy.replace('<', '>'), low)} and ` : '') + side(by, n);
});

/**
 * Converts the styles. `own` is the tablet's style file (tablet.css): rules that come after all others, and in `@instead`
 * the tablet's form of rules that can't be converted. Gives the styles, and what the helper in the page has to know.
 */
export function convert(css, own = '') {
  const root = postcss.parse(css), extra = postcss.parse(own);
  const wrong = [];
  const place = (node) => {
    const around = [];
    for (let p = node.type === 'decl' ? node.parent : node; p && p.type !== 'root'; p = p.parent) around.unshift(p.type === 'rule' ? (p.written ?? p.selector).replace(/\s+/g, ' ') : `@${p.name} ${p.params}`);
    if (node.type === 'atrule' && node.first?.selector) around.push(node.first.written ?? node.first.selector);
    return `${around.join(' { ')}${node.type === 'decl' ? ` { ${node.prop}: ${node.value} }` : ''}`;
  };
  const no = (node, why) => { wrong.push(`${why}\n    ${place(node)}`); };
  // What failed is taken away, so that it is named once.
  const tried = (node, f) => { try { f(); } catch (e) { no(node, e.message); if (node.type === 'decl') node.remove(); } };
  const all = (walk) => { const list = []; root[walk]((n) => { list.push(n); }); return list; };
  const inFrames = (node) => { for (let p = node.parent; p; p = p.parent) if (p.type === 'atrule' && /keyframes$/.test(p.name)) return true; return false; };
  const copy = (rule, nodes) => { const made = rule.clone({ nodes: [] }); made.append(nodes); return made; };

  root.walkComments((c) => { c.remove(); });
  extra.walkComments((c) => { c.remove(); });

  // Rules in rules are written out.

  const unfold = (rule) => {
    let after = rule, inner = false;
    const put = (node) => { after.after(node); after = after.next(); };
    for (const node of [...rule.nodes]) {
      inner ||= node.type !== 'decl';
      if (!inner) continue;
      node.remove();
      if (node.type === 'decl') put(copy(rule, [node]));
      else if (node.type === 'atrule') { const nodes = [...node.nodes]; node.append(copy(rule, nodes)); put(node); }
      else {
        const parent = `:is(${rule.selector})`;
        node.selector = split(node.selector).map((s) => (s.includes('&') ? s.replaceAll('&', parent) : `${parent} ${s}`)).join(', ');
        put(node);
      }
    }
    if (!rule.nodes.length) rule.remove();
  };
  for (let nested; (nested = all('walkRules').find((r) => !inFrames(r) && r.nodes.some((n) => n.type !== 'decl')));) unfold(nested);

  // The tablet's own form of a rule.

  const key = (rule) => {
    const at = [];
    for (let p = rule.parent; p; p = p.parent) if (p.type === 'atrule' && /^(media|container)$/.test(p.name)) at.unshift(p.params.replace(/\s+/g, ''));
    return [...at, tight(rule.selector)].join('|');
  };
  extra.walkAtRules('instead', (block) => {
    block.walkRules((by) => {
      let found = false;
      for (const rule of all('walkRules')) {
        if (key(rule) !== key(by)) continue;
        const gone = rule.nodes.filter((d) => by.some((n) => n.prop === d.prop));
        if (!gone.length) continue;
        found = true;
        gone.forEach((d) => d.remove());
        by.each((n) => { if (n.value !== 'gone') rule.append(n.clone()); });
        if (!rule.nodes.length) rule.remove();
      }
      if (!found) no(by, 'tablet.css replaces what the page no longer has');
    });
    block.remove();
  });
  root.append(extra.nodes);

  // The tokens, as they can stand in the tablet: with the density "touch".

  const tokens = new Map();
  for (const d of all('walkDecls')) {
    if (!d.prop.startsWith('--') || inFrames(d) || /\[data-density="?compact"?\](?!\))/.test(d.parent.selector)) continue;
    const list = split(d.parent.selector);
    if (!tokens.has(d.prop)) tokens.set(d.prop, []);
    tokens.get(d.prop).push({ d, touch: list.some((s) => /^\[data-density="?touch"?\]$/.test(s)), top: list.every((s) => /^(:root|\[data-theme)\S*$/.test(s)) });
  }
  const valuesOf = (name) => {
    const set = tokens.get(name) ?? [];
    return [...new Set((set.some((t) => t.touch) ? set.filter((t) => t.touch || !t.top) : set).map((t) => t.d.value))];
  };
  /** A value without var(): every form it can have. */
  const plain = (value, depth = 0) => {
    const at = value.search(/var\(/);
    if (at < 0) return [value];
    if (depth > 20) throw new Error(`${value} leads to itself`);
    const end = closing(value, at + 3), [name, fallback] = split(value.slice(at + 4, end)), found = valuesOf(name);
    if (!found.length && fallback === undefined) throw new Error(`${name} is not set by a style`);
    const forms = new Set((found.length ? found : [fallback]).flatMap((v) => plain(`${value.slice(0, at)}(${v})${value.slice(end + 1)}`, depth + 1)));
    if (forms.size > 256) throw new Error(`${name} has too many forms`);
    return [...forms];
  };

  // min(), max(), clamp(): the page can have any size, so a choice that changes with it becomes a media query.

  const sized = (d) => {
    // The size of a box against its share of the box around it.
    const whole = /^(min|max)\((.*)\)$/s.exec(d.value.trim()), two = whole && closing(d.value.trim(), 3) === d.value.trim().length - 1 ? split(whole[2]) : [];
    const share = two.findIndex((a) => /^[\d.]+%$/.test(a)), other = two[1 - share];
    if (two.length === 2 && share >= 0 && /^(width|height)$/.test(d.prop) && !/%/.test(other) && !SIZES.test(other)) {
      const limit = `${whole[1] === 'min' ? 'max' : 'min'}-${d.prop}`;
      if (d.parent.some((n) => n.prop === limit)) throw new Error(`${whole[1]}() needs ${limit}, which the rule sets already`);
      d.cloneBefore({ prop: limit, value: other });
      d.value = two[share];
      return;
    }
    const found = [];
    let text = d.value;
    for (let m; (m = SIZES.exec(text));) {
      const from = m.index + m[1].length, to = closing(text, from), args = split(text.slice(from + 1, to));
      if (args.some((a) => SIZES.test(a))) throw new Error(`a function in ${m[1]}(): write one of them out`);
      const forms = plain(args.join(' , ')).map((form) => choice(m[1], split(form)));
      if (new Set(forms.map((f) => JSON.stringify(f))).size > 1) throw new Error(`${m[1]}() comes out differently by theme or by part of the page`);
      text = `${text.slice(0, m.index)}\u0001${found.length}\u0002${text.slice(to + 1)}`;
      found.push({ ...forms[0], args });
    }
    const moving = found.filter((f) => f.list.length > 1);
    if (new Set(moving.map((f) => f.axis)).size > 1) throw new Error('the value depends on the width and the height at once');
    const at = (size) => text.replace(/\u0001(\d+)\u0002/g, (_, n) => {
      const { args, list } = found[n], arg = args[list.find(([to]) => size <= to)[1]];
      return pieces(arg).length > 1 ? `calc(${arg})` : arg;
    });
    d.value = at(Infinity);
    const cuts = [...new Set(moving.flatMap((f) => f.list.map(([to]) => to)))].filter((c) => c !== Infinity).sort((a, b) => a - b);
    for (const cut of cuts) {
      const media = postcss.atRule({ name: 'media', params: `(max-${moving[0].axis}: ${cut}px)`, nodes: [] });
      media.append(copy(d.parent, [d.clone({ value: at(cut) })]));
      d.parent.after(media);
    }
  };
  for (const d of all('walkDecls')) if (SIZES.test(d.value)) tried(d, () => sized(d));

  // Colours

  // light-dark(): a variable for each pair, set where the page sets its scheme.
  const pairs = new Map(), schemes = all('walkDecls').filter((d) => d.prop === 'color-scheme');
  const pair = (args) => {
    if (!pairs.has(args)) {
      const [light, dark] = split(coloured(args));
      pairs.set(args, `--light-dark-${pairs.size}`);
      for (const d of schemes) d.cloneAfter({ prop: pairs.get(args), value: d.value === 'dark' ? dark : light });
    }
    return `var(${pairs.get(args)})`;
  };

  const asked = new Set();
  /** `--x-rgb` and `--x-part`: a colour as "r, g, b" and a percentage as a part of one, beside each place that sets `--x`. */
  const beside = (name) => {
    if (asked.has(name) || tokens.has(name)) return;
    asked.add(name);
    const [, from, kind] = /^(--.+)-(rgb|part)$/.exec(name);
    if (!tokens.has(from)) throw new Error(`${from} is not set by a style`);
    for (const { d } of tokens.get(from)) {
      const value = d.value.trim(), other = /^var\((--[\w-]+)\)$/.exec(value)?.[1], hex = /^#([\da-f]{3}|[\da-f]{6})$/i.exec(value)?.[1], part = /^([\d.]+)%$/.exec(value)?.[1];
      if (other) beside(`${other}-${kind}`);
      else if (kind === 'rgb' ? !hex : !part) throw new Error(`${from}: ${value} is not a plain ${kind === 'rgb' ? 'colour' : 'percentage'}`);
      const rgb = () => (hex.length === 3 ? [...hex].map((c) => c + c) : hex.match(/../g)).map((h) => parseInt(h, 16)).join(', ');
      d.cloneAfter({ prop: name, value: other ? `var(${other}-${kind})` : kind === 'rgb' ? rgb() : String(part / 100) });
    }
  };
  const replace = (value, name, f) => {
    for (let m; (m = new RegExp(`(?<![\\w-])${name}\\(`).exec(value));) {
      const to = closing(value, m.index + name.length);
      value = value.slice(0, m.index) + f(value.slice(m.index + name.length + 1, to)) + value.slice(to + 1);
    }
    return value;
  };
  const coloured = (value) => replace(value, 'color-mix', (args) => {
    const m = /^in srgb,\s*var\((--[\w-]+)\)\s+(?:var\((--[\w-]+)\)|([\d.]+)%),\s*transparent$/.exec(args.trim());
    if (!m) throw new Error('color-mix() can only make a colour of the page see-through: color-mix(in srgb, var(--x) 80%, transparent)');
    return `rgba(var(${m[1]}-rgb), ${m[2] ? `var(${m[2]}-part)` : m[3] / 100})`;
  }).replace(/(?<![\w-])rgba?\(([^,()]*)\)/g, (whole, args) => {
    const m = /^\s*([\d.]+)\s+([\d.]+)\s+([\d.]+)\s*(?:\/\s*([\d.]+)(%?)\s*)?$/.exec(args);
    if (!m) throw new Error(`${whole} is no plain colour`);
    return m[4] ? `rgba(${m[1]}, ${m[2]}, ${m[3]}, ${m[5] ? m[4] / 100 : +m[4]})` : `rgb(${m[1]}, ${m[2]}, ${m[3]})`;
  }).replace(/(?<=^|[\s,(])#([\da-f]{4}|[\da-f]{8})(?![\w-])/gi, (_, hex) => {
    const [r, g, b, a] = (hex.length === 4 ? [...hex].map((c) => c + c) : hex.match(/../g)).map((h) => parseInt(h, 16));
    return `rgba(${r}, ${g}, ${b}, ${+(a / 255).toFixed(3)})`;
  });

  // Declarations

  const subjects = (rule) => split(rule.selector).flatMap((s) => simples(compounds(tight(s)).at(-1)[1]).filter((p) => p[0] === '.' || TAG.test(p)));
  const autos = new Set(), still = [];
  for (const d of all('walkDecls')) if (/^margin/.test(d.prop) && /\bauto\b/.test(d.value)) subjects(d.parent).forEach((c) => autos.add(c));

  const SIDES = { inline: ['left', 'right'], block: ['top', 'bottom'] };
  const gap = (v) => (v === 'normal' ? '0' : v);
  // In an old flex box "start" and "end" do nothing; in a grid the flex words mean the same.
  const flexed = (v) => v.replace(/^(start|end)$/, 'flex-$1');
  const instead = (d, v) => {
    const [a, b = a, c = a, e = b] = pieces(v);
    let m;
    switch (d.prop) {
      case 'gap': case 'grid-gap': return { 'grid-row-gap': gap(a), 'grid-column-gap': gap(b) };
      case 'row-gap': case 'column-gap': return { [`grid-${d.prop}`]: gap(v) };
      case 'inset': return { top: a, right: b, bottom: c, left: e };
      case 'place-items': case 'place-self': return { [d.prop.replace('place', 'align')]: flexed(a), [d.prop.replace('place', 'justify')]: b };
      case 'place-content': return { 'align-content': flexed(a), 'justify-content': flexed(b) };
      case 'align-items': case 'align-self': case 'align-content': case 'justify-content': return { [d.prop]: flexed(v) };
      case 'overflow': case 'overflow-x': case 'overflow-y': return { [d.prop]: v.replace(/\bclip\b/g, 'hidden') };
      case 'overflow-wrap': return v === 'anywhere' ? { 'overflow-wrap': 'break-word', 'word-break': 'break-word' } : { 'overflow-wrap': v };
      case 'touch-action':
        // The helper asks for these as they are written here.
        if (v === 'none') { if (/:/.test(d.parent.selector)) no(d, 'what a finger moves itself needs a plain selector'); still.push(...split(d.parent.selector)); }
        return {};
      case 'scrollbar-width': {
        if (v === 'none') d.parent.after(copy(d.parent.clone({ selectors: d.parent.selectors.map((s) => `${s}::-webkit-scrollbar`) }), [postcss.decl({ prop: 'display', value: 'none' })]));
        return {};
      }
      case 'text-decoration': {
        const line = pieces(v).filter((p) => /^(none|underline|overline|line-through|inherit)$/.test(p)), style = pieces(v).find((p) => /^(solid|double|dotted|dashed|wavy)$/.test(p));
        const colour = pieces(v).find((p) => !line.includes(p) && p !== style && !/width|thickness|size|^[\d.]/.test(p));
        return { 'text-decoration': line.join(' '), ...(style && { 'text-decoration-style': style }), ...(colour && { 'text-decoration-color': colour }) };
      }
      default:
    }
    if (LOST.has(d.prop)) return {};
    if ((m = /^(?:(margin|padding)|inset)-(inline|block)(?:-(start|end))?$/.exec(d.prop))) {
      const [start, end] = SIDES[m[2]].map((s) => (m[1] ? `${m[1]}-${s}` : s));
      return m[3] ? { [m[3] === 'start' ? start : end]: v } : { [start]: a, [end]: b };
    }
    if ((m = /^border-(inline|block)(?:-(start|end))?(-(?:color|width|style))?$/.exec(d.prop))) {
      const [start, end] = SIDES[m[1]].map((s) => `border-${s}${m[3] ?? ''}`);
      return m[2] ? { [m[2] === 'start' ? start : end]: v } : { [start]: m[3] ? a : v, [end]: m[3] ? b : v };
    }
    if (/^(min-|max-)?(inline|block)-size$/.test(d.prop)) return { [d.prop.replace('inline-size', 'width').replace('block-size', 'height')]: v };
    return { [d.prop]: v };
  };
  for (const d of all('walkDecls')) {
    if (d.parent.type === 'atrule') continue;
    tried(d, () => {
      const v = coloured(replace(replace(d.value, 'light-dark', pair), 'env', (args) => (/^\s*safe-area-/.test(args) ? '0px' : split(args)[1] ?? '0px')).replace(/(\d)[dsl]v([hw])\b/g, '$1v$2'));
      const to = instead(d, v), alone = Object.keys(to).join() === d.prop;
      for (const [prop, value] of Object.entries(to)) {
        if (prop === 'position' && value === 'sticky' || /(width|height)$/.test(prop) && value === 'fit-content') d.cloneBefore({ prop, value: `-webkit-${value}` });
        if (!alone) d.cloneBefore({ prop, value });
      }
      if (alone) d.value = to[d.prop]; else d.remove();
    });
  }
  for (const d of all('walkDecls')) {
    for (const [, name] of d.value.matchAll(/var\((--[\w-]+-(?:rgb|part))\)/g)) tried(d, () => beside(name));
  }
  // For the helper: a margin that is "auto" must stay so. Two properties the page has no other use for carry the word to it.
  for (const rule of all('walkRules')) {
    if (inFrames(rule) || !subjects(rule).some((c) => autos.has(c))) continue;
    const at = {};
    rule.each((d) => {
      if (d.prop === 'margin') { const [t, r = t, b = t, l = r] = pieces(d.value); Object.assign(at, { top: t, right: r, bottom: b, left: l }); }
      else if (/^margin-/.test(d.prop)) at[d.prop.slice(7)] = d.value;
    });
    for (const [carrier, both] of [['counter-increment', SIDES.inline], ['counter-reset', SIDES.block]]) {
      const set = both.filter((s) => s in at);
      if (set.length) rule.append({ prop: carrier, value: set.filter((s) => at[s] === 'auto').map((s) => `auto-${s}`).join(' ') || 'none' });
    }
  }

  // Selectors

  const NOT = ':!('; // A :not() that is done.
  const ready = (selector) => selector.replaceAll(NOT, ':not(');
  const marks = [], markOf = new Map();
  const mark = (selector, conditions) => {
    const id = ready(JSON.stringify([selector, conditions]));
    if (!markOf.has(id)) { markOf.set(id, `data-m${marks.length}`); marks.push([markOf.get(id), ...JSON.parse(id)]); }
    return `[${markOf.get(id)}]`;
  };
  /** The selectors that together match what one did, without :is(), :where(), :has() and lists in :not(). */
  const written = (selector) => {
    for (let i = 0; i < selector.length; i++) {
      if (selector[i] === '[') { i = closing(selector, i); continue; }
      const m = selector[i] === ':' && /^:(is|matches|where|not|has)\(/.exec(selector.slice(i));
      if (!m) { if (selector[i] === '(') i = closing(selector, i); continue; }
      const from = i + m[0].length - 1, to = closing(selector, from), args = split(selector.slice(from + 1, to)).flatMap(written);
      const before = selector.slice(0, i), after = selector.slice(to + 1), open = !before || /[\s>+~]$/.test(before);
      const base = open ? '' : compounds(before).at(-1)[1], lead = before.slice(0, before.length - base.length);
      if (m[1] === 'not') {
        const each = args.map((arg) => {
          const steps = compounds(arg), last = steps.pop();
          return steps.length ? mark(joined([...steps, [last[0], merge(steady(base), last[1])]]), null) : arg;
        });
        return written(`${before}${each.map((x) => `${NOT}${x})`).join('')}${after}`);
      }
      if (m[1] === 'has') {
        const conditions = args.map((arg) => {
          if (/\[data-m\d+\]/.test(arg) && /:has\(/.test(selector.slice(from, to))) throw new Error(':has() in :has() is not allowed, by any browser');
          if (/:(hover|active|focus-within)/.test(arg)) throw new Error('the helper is not told of :hover, :active and :focus-within in :has()');
          if (compounds(arg).some(([, c]) => simples(c).some(isElement))) throw new Error('an element made by a style can\'t stand in :has()');
          return compounds(arg).map(([by, text]) => [by || ' ', text]);
        });
        return written(before + mark(steady(base), conditions) + after);
      }
      return args.flatMap((arg) => {
        const steps = compounds(arg), last = steps.pop(), both = merge(base, last[1]);
        if (steps.length && lead) throw new Error(`:${m[1]}(${arg}) stands inside a longer selector: write it out`);
        return both === null ? [] : written(`${lead}${joined([...steps, [last[0], both]])}${after}`);
      });
    }
    return [selector];
  };

  const layers = [];
  for (const a of all('walkAtRules')) {
    if (a.name !== 'layer') continue;
    if (a.parent.type !== 'root' || !a.params || a.params.includes('.')) no(a, 'a layer has a name and stands in no other rule');
    layers.push(...split(a.params).filter((n) => !layers.includes(n)));
  }
  const layerOf = (rule) => { for (let p = rule.parent; p; p = p.parent) if (p.type === 'atrule' && p.name === 'layer') return layers.indexOf(p.params.trim()); return layers.length; };

  // The nearest container decides, not the page: the helper measures it and marks what stands in it.
  const containers = new Map(), within = new Map(), boxes = new Map();
  for (const d of all('walkDecls')) {
    if (!/^container/.test(d.prop)) continue;
    const name = d.prop === 'container' && /^([\w-]+)\s*\/\s*inline-size$/.exec(d.value.trim())?.[1];
    if (!name || d.parent.parent.name === 'media') { no(d, 'a container is written "container: name / inline-size", outside of @media'); continue; }
    containers.set(name, [...(containers.get(name) ?? []), ...split(d.parent.selector).flatMap((s) => written(tight(s)))]);
    d.remove();
  }
  for (const a of all('walkAtRules')) {
    if (a.name !== 'container') continue;
    const [, name, rest = ''] = /^([\w-]+)\s+(.+)$/.exec(range(a.params)) ?? [];
    const limits = rest.split(/\s+and\s+/).map((p) => /^\(\s*(min|max)-width:\s*([\d.]+)px\s*\)$/.exec(p));
    if (!containers.has(name) || limits.some((l) => !l)) { no(a, 'a container is asked for like this only: @container name (max-width: 700px)'); continue; }
    const of = (side) => limits.filter((l) => l[1] === side).map((l) => +l[2]);
    const id = JSON.stringify([ready(containers.get(name).join(',')), Math.max(0, ...of('min')), Math.min(1e6, ...of('max'))]);
    if (!boxes.has(id)) boxes.set(id, [`data-c${boxes.size}`, new Set()]);
    a.walkRules((rule) => { within.set(rule, boxes.get(id)); });
    a.replaceWith(a.nodes);
  }

  const rules = all('walkRules').filter((r) => !inFrames(r)), lists = new Map();
  for (const rule of rules) {
    lists.set(rule, []);
    tried(rule, () => {
      for (const one of split(rule.selector)) {
        const today = tight(one).replace(/:focus-visible/g, ':focus');
        for (const s of written(today)) {
          let now = ready(s);
          if (within.has(rule)) {
            const [name, inside] = within.get(rule);
            inside.add(joined(compounds(now).map(([by, c]) => [by, steady(c)])));
            now = onLast(now, `[${name}]`);
          }
          lists.get(rule).push({ now, was: weight(today), is: weight(now) });
        }
      }
    });
  }
  // The order of the layers and today's weights are kept by weight alone: a selector that got lighter is filled up, and one
  // that got heavier lifts the others of its layer.
  const lifts = layers.concat('').map((_, l) => [0, 1, 2].map((i) => Math.max(0, ...rules.filter((r) => layerOf(r) === l).flatMap((r) => lists.get(r).map((s) => s.is[i] - s.was[i])))));
  // What a layer has to weigh more than the ones before it; an empty one needs nothing.
  const ids = lifts.map((_, l) => { const list = rules.filter((r) => layerOf(r) === l).flatMap((r) => lists.get(r)); return list.length && 1 + lifts[l][0] + Math.max(...list.map((s) => s.was[0])); });
  const total = (list) => list.reduce((a, b) => a + b, 0);
  /** True for a selector that must stand alone. */
  const strange = (rule, selector) => compounds(selector).flatMap(([, c]) => simples(c)).filter((part) => {
    const [, name, arg = ''] = /^::?([\w-]+)(?:\((.*)\))?$/s.exec(part) ?? [];
    if (!name) return false;
    if (name === 'not') return strange(rule, arg);
    if (ALONE.has(name) || /^-(webkit|moz)-/.test(name)) return true;
    if (!PSEUDO.has(name) || /\bof\b/.test(arg)) no(rule, `${part} has no conversion`);
    return false;
  }).length > 0;
  const settle = (rule, list, ranks, lift) => {
    rule.written = rule.selector;
    const fill = ({ was, is }) => ['#_', '._', '_'].map((x, i) => `:not(${x})`.repeat(was[i] + lift[i] - is[i] + (i ? 0 : total(ranks)))).join('');
    const each = list.map((s) => [onLast(s.now, fill(s)), strange(rule, s.now)]);
    each.filter(([, alone]) => alone).forEach(([selector]) => rule.cloneBefore({ selector }));
    const others = new Set(each.filter(([, alone]) => !alone).map(([s]) => s));
    if (others.size) rule.selector = [...others].join(','); else rule.remove();
  };
  for (const rule of rules) {
    const layer = layerOf(rule), list = lists.get(rule), heavy = rule.nodes.filter((d) => d.important);
    // With !important the first layer wins.
    if (heavy.length) { const first = copy(rule, heavy); rule.before(first); settle(first, list, ids.slice(layer + 1), lifts[layer]); }
    if (rule.nodes.length) settle(rule, list, ids.slice(0, layer), lifts[layer]); else rule.remove();
  }

  // What is left, against what the browser knows

  for (const a of all('walkAtRules')) {
    if (a.name === 'media') {
      a.params = range(a.params);
      if (/[<>]|\bor\b/.test(a.params)) no(a, 'this @media has no conversion');
      else for (const [, name] of a.params.matchAll(/\(\s*([\w-]+)/g)) if (!MEDIA.has(name)) no(a, `@media (${name}) has no conversion`);
    } else if (!/^(layer|font-face|charset|(-webkit-)?keyframes)$/.test(a.name)) no(a, `@${a.name} has no conversion`);
  }
  for (const d of all('walkDecls')) {
    if (PREFIXED.has(d.prop) && !d.parent.some((n) => n.prop === `-webkit-${d.prop}`)) d.cloneBefore({ prop: `-webkit-${d.prop}` });
    if (!d.prop.startsWith('--') && !PROPERTIES.has(d.prop) && !PREFIXED.has(d.prop.replace(/^-webkit-/, ''))) no(d, `${d.prop} has no conversion`);
    const bare = d.value.replace(/"[^"]*"|'[^']*'|url\([^)]*\)/g, '');
    if (NO_VALUE.some(([prop, value]) => prop.test(d.prop) && value.test(bare))) no(d, 'this value has no conversion');
    for (const [, name] of bare.matchAll(/([a-z][\w-]*)\(/gi)) if (!FUNCTIONS.has(name)) no(d, `${name}() has no conversion`);
    for (const m of bare.matchAll(/(?<![\w-])rgba?(?=\()/g)) {
      const from = m.index + m[0].length, args = split(bare.slice(from + 1, closing(bare, from)));
      if (args.length < 3 && !/^var\(--[\w-]+-rgb\)$/.test(args[0])) no(d, 'this colour has no conversion');
    }
    for (const [, unit] of bare.replace(/--[\w-]+|#[\da-f]+/gi, '').matchAll(/(?<![\w.-])[\d.]+([a-z%]+)/gi)) if (!UNITS.has(unit)) no(d, `the unit ${unit} has no conversion`);
  }
  if (wrong.length) {
    throw new Error(`The tablet's browser can't show these rules of the page. Write them another way, or write the tablet's form in tablet/tablet.css:\n${[...new Set(wrong)].map((w) => `  - ${w}`).join('\n')}`);
  }

  for (let layer; (layer = all('walkAtRules').find((a) => a.name === 'layer'));) if (layer.nodes) layer.replaceWith(layer.nodes); else layer.remove();
  root.walk((n) => { n.raws = n.type === 'decl' ? { before: '', between: ':' } : { before: '\n', between: '', after: '', afterName: ' ', semicolon: false }; });
  const styles = root.toString().trim();
  const names = [...`${styles}${JSON.stringify(marks)}`.matchAll(/\[([a-z][\w-]*)(?=[\]=~^$*|])/g)].map((m) => m[1]).filter((n) => !/^data-[mc]\d+$/.test(n));
  return {
    css: styles,
    page: {
      // [attribute, which elements] or [attribute, which elements, [[the whole as a selector, its steps], ...]]
      marks: marks.map(([name, base, conditions]) => (conditions ? [name, base, conditions.map((steps) => [base + joined(steps), steps])] : [name, base])),
      // [attribute, which elements, the containers, from, to]
      boxes: [...boxes].map(([id, [name, inside]]) => [name, [...inside].join(','), ...JSON.parse(id)]),
      // Percentages the page may set itself.
      parts: [...asked].filter((n) => n.endsWith('-part')).map((n) => n.slice(0, -5)),
      // What a finger moves itself.
      still: still.join(','),
      // A change of these can change the styles.
      attributes: [...new Set([...names, 'class', 'disabled', 'hidden', 'href', 'open'])].sort(),
      fields: /:(focus|checked|placeholder-shown)/.test(JSON.stringify(marks)),
    },
  };
}
