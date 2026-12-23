// A small reader of the style files, for the checks. It knows only what Line uses: layers, media, keyframes, font faces, rules.

/** The rules of a style file: { at: ["@layer wl-components", ...], sel, decls: [[name, value], ...], order }, and what stands loose. */
export function parse(text) {
  const css = text.replace(/\/\*[\s\S]*?\*\//g, ""), rules = [], loose = [];
  let i = 0;
  const until = () => {
    let quote = "", round = 0;
    const from = i;
    for (; i < css.length; i++) {
      const c = css[i];
      if (quote) { if (c === quote && css[i - 1] !== "\\") quote = ""; }
      else if (c === '"' || c === "'") quote = c;
      else if (c === "(") round++;
      else if (c === ")") round--;
      else if (!round && /[{};]/.test(c)) break;
    }
    return css.slice(from, i).trim();
  };
  const block = (at, own) => {
    const decls = [];
    for (;;) {
      const head = until(), c = css[i++];
      if (c === "{") {
        if (/^@font-face/.test(head)) block(at, "@font-face");
        else if (head[0] === "@") block([...at, head], null);
        else block(at, head);
        continue;
      }
      if (head) {
        const m = /^([\w-]+)\s*:\s*([\s\S]*)$/.exec(head);
        if (own && m) decls.push([m[1].startsWith("--") ? m[1] : m[1].toLowerCase(), m[2].replace(/\s+/g, " ").trim()]);
        else loose.push(head);
      }
      if (c !== ";") break;
    }
    if (own) rules.push({ at, sel: own.replace(/\s+/g, " "), decls, order: rules.length });
  };
  while (i < css.length) block([], null);
  return { rules, loose };
}

/** "a, b" as ["a", "b"], commas inside brackets left alone. */
export function list(text) {
  const out = [""];
  let round = 0;
  for (const c of text) {
    if (c === "(") round++;
    if (c === ")") round--;
    if (c === "," && !round) out.push(""); else out[out.length - 1] += c;
  }
  return out.map((s) => s.trim()).filter(Boolean);
}

/** The simple parts of one compound: classes, attributes, states, elements. */
const simples = (c) => c.match(/::?[\w-]+(\((?:[^()]|\([^()]*\))*\))?|\.[\w-]+|#[\w-]+|\[[^\]]*\]|[a-z][\w-]*|\*/gi) || [];
/** A selector as its compounds, each a list of simple parts. */
export function compounds(sel) {
  const out = [""];
  let depth = 0;
  for (const c of sel) {
    if (/[([]/.test(c)) depth++;
    if (/[)\]]/.test(c)) depth--;
    if (!depth && /[\s>+~]/.test(c)) { if (out.at(-1)) out.push(""); } else out[out.length - 1] += c;
  }
  return out.filter(Boolean).map(simples);
}

/** How much a selector weighs, as one number. */
export function weight(sel) {
  let n = 0;
  for (const s of compounds(sel).flat()) {
    const inner = /^:(is|not|has|where)\(([\s\S]*)\)$/.exec(s);
    if (inner) n += inner[1] === "where" ? 0 : Math.max(...list(inner[2]).map(weight));
    else if (s[0] === "#") n += 1e4;
    else if (s.startsWith("::") || /^[a-z]/i.test(s)) n += 1;
    else if (s !== "*") n += 100;
  }
  return n;
}

export const STILL = '[data-wl-motion="still"]';
const holds = (want, have) => want.every((w) => have.includes(w) || (/^\[[\w-]+\]$/.test(w) && have.some((h) => h.startsWith(w.slice(0, -1) + "="))));
/** True when the still selector meets everything the other selector meets. */
function meets(still, sel) {
  const S = compounds(still).map((c) => c.filter((s) => s !== STILL)).filter((c) => c.length), C = compounds(sel);
  if (!S.length || !holds(S.at(-1), C.at(-1))) return false;
  let j = C.length - 2;
  for (let i = S.length - 2; i >= 0; i--) {
    while (j >= 0 && !holds(S[i], C[j])) j--;
    if (j-- < 0) return false;
  }
  return true;
}
/** True when a still rule sets the property to none and wins over this rule: by weight, or at the same weight by standing later. */
export const stopped = (rules, rule, sel, prop) => rules.some((r) => r.decls.some(([p, v]) => p === prop && v === "none")
  && r.at.every((a) => rule.at.includes(a))
  && list(r.sel).some((s) => s.includes(STILL) && meets(s, sel) && (weight(s) > weight(sel) || (weight(s) === weight(sel) && r.order > rule.order))));

/** The tokens of tokens.css by block: PC, Light, still, phone. */
export function tokens(text) {
  const t = { pc: {}, light: {}, still: {}, phone: {} };
  for (const r of parse(text).rules) {
    const phone = r.at.some((a) => /max-width: 700px/.test(a)), media = r.at.some((a) => a.startsWith("@media"));
    const to = phone ? t.phone : media ? null : r.sel.includes("light") ? t.light : r.sel.includes(STILL) ? t.still : t.pc;
    if (to) for (const [p, v] of r.decls) to[p] = v;
  }
  return t;
}

/** A value in px, through tokens and calc(); NaN when it has another unit. */
export function px(value, set) {
  let v = value;
  for (let n = 0; n < 9 && /var\(/.test(v); n++) v = v.replace(/var\((--[\w-]+)(?:,[^()]*)?\)/g, (m, k) => set[k] ?? "?");
  v = v.replace(/calc/g, "").replace(/(\d)px\b/g, "$1");
  return /^[\d\s.+\-*/()]+$/.test(v) ? Number(Function("return (" + v + ")")()) : NaN;
}
