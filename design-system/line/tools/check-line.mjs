// The guard: every rule of README.md that a machine can see. The build's lineRules.test.ts takes these over.
// The rules stand in rules.mjs, their lists in theme-rules.json, the offences it is tried on in planted.mjs.
// usage: node tools/check-line.mjs
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { fine, planted } from "./planted.mjs";
import { check } from "./rules.mjs";
import { typeStyles } from "./type.mjs";

const line = path.join(path.dirname(fileURLToPath(import.meta.url)), ".."), read = (f) => fs.readFileSync(path.join(line, f), "utf8");
const rules = JSON.parse(read("theme-rules.json")), files = {};
for (const f of ["line.css", "tokens.css", "fonts.css", "base.css", ...["components", "pages"].flatMap((d) => fs.readdirSync(path.join(line, d)).map((f) => d + "/" + f))]) files[f] = read(f);
const bad = check(files, rules);

/* the self-test: one offence that is not caught fails the check, and so does one false alarm */
const missed = [];
const plant = (css, file, bare) => {
  const text = file === "line.css" || bare ? css : "@layer wl-components { " + css + " }";
  return check({ ...files, [file]: files[file] + "\n" + text }, rules).filter((b) => !bad.includes(b));
};
for (const [css, want, file = "components/button.css", bare] of planted) if (!plant(css, file, bare).some((b) => b.startsWith(file) && b.includes(want))) missed.push("the guard misses: " + css);
for (const css of fine) for (const b of plant(css, "components/button.css")) missed.push("the guard is too strict: " + css + " " + b);

/* the folder: no address of the net and no long dash; the fonts' own papers and the tools are left out */
const walk = (d) => fs.readdirSync(path.join(line, d), { withFileTypes: true }).flatMap((e) => (!e.isDirectory() ? [d + e.name] : /^(fonts|tools)$/.test(e.name) ? [] : walk(d + e.name + "/")));
for (const f of walk("")) {
  const text = read(f);
  if (/[\u2013\u2014]/.test(text)) bad.push(f + ": a long dash");
  if (/(?:https?:|["'(])\/\/[\w-]+\./i.test(text.replace(/http:\/\/www\.w3\.org\/\d+\/\w+/g, ""))) bad.push(f + ": an address of the net");
}
for (const [n, s] of Object.entries(typeStyles())) {
  for (const at of [s.pc, s.phone]) if (at.size < rules.minText) bad.push(n + ": smaller than " + rules.minText + " px");
  if (!s.usedBy.length) bad.push(n + ": a text style nobody uses");
}
for (const f of fs.readdirSync(path.join(line, "icons"))) if (rules.bannedIcons.includes(f.replace(".svg", ""))) bad.push("icons/" + f + ": this icon is not in the system");
const size = Object.values(files).reduce((n, t) => n + t.length, 0);
if (size > rules.maxStyleKB * 1024) bad.push("the style files are larger than " + rules.maxStyleKB + " KB");
for (const b of [...missed, ...bad]) console.log(b);
console.log(`${Object.keys(files).length - 1} files, ${(size / 1024).toFixed(0)} KB of ${rules.maxStyleKB} KB, ${bad.length} offences; the guard catches ${planted.length + fine.length - missed.length} of ${planted.length + fine.length} planted`);
process.exit(bad.length || missed.length ? 1 : 0);
