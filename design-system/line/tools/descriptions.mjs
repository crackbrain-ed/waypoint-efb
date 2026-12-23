// Writes the words of descriptions.json into the head of every component file and into COMPONENTS.md.
// usage: node tools/descriptions.mjs [--check]
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { typeStyles } from "./type.mjs";

const line = path.join(path.dirname(fileURLToPath(import.meta.url)), ".."), at = (f) => path.join(line, f);
const D = JSON.parse(fs.readFileSync(at("descriptions.json"), "utf8")), onlyCheck = process.argv.includes("--check");
const kebab = (n) => n.replace(/[A-Z]/g, (c, i) => (i ? "-" : "") + c.toLowerCase());
const files = fs.readdirSync(at("components")).map((f) => f.slice(0, -4)), names = Object.keys(D.components), bad = [];
for (const f of files) if (!names.some((n) => kebab(n) === f)) bad.push(f + ": no description");
for (const n of names) {
  const c = D.components[n];
  if (!files.includes(kebab(n))) { bad.push(n + ": no component file"); continue; }
  for (const k of ["what", "use", "states", "where"]) if (!c[k] || /\*\/|[<>\u2013\u2014!]/.test(c[k])) bad.push(n + ": " + k + " is missing or holds a sign it may not");
  put("components/" + kebab(n) + ".css", (old) => "/* " + n + ": " + c.what + "\n   " + c.use + "\n   States: " + c.states + ".\n   Where: " + c.where + ". */\n" + old.replace(/^\s*\/\*[\s\S]*?\*\/\s*/, ""));
}
const T = typeStyles(), min = JSON.parse(fs.readFileSync(at("theme-rules.json"), "utf8")).minText, say = (t) => t.replace("{min}", min);
for (const n of new Set([...Object.keys(T), ...Object.keys(D.type.styles)])) if (!T[n] || !D.type.styles[n]) bad.push(n + ": the text styles of tokens.css and descriptions.json differ");
const size = (s) => s.size + "/" + s.high;
const typeText = () => D.type.about.map(say).join("\n\n") + "\n\n| Style | Typeface | Weight | Size/line on a PC | On a phone | Use | Example |\n|---|---|---|---|---|---|---|\n" + Object.entries(D.type.styles).filter(([n]) => T[n]).map(([n, s]) => "| " + [n, T[n].face, T[n].pc.weight, size(T[n].pc), size(T[n].phone), s.use, s.example].join(" | ") + " |").join("\n") + "\n\n" + D.type.set.map((s) => "- **" + s[0] + ":** " + s[1] + " Example: " + s[2] + ".").join("\n") + "\n\nNot:\n\n" + D.type.not.map((t) => "- " + say(t)).join("\n");
put("COMPONENTS.md", () => "# The components of Line\n\nWritten by `tools/descriptions.mjs` from `descriptions.json`; change the words there.\n\n" + D.about.join("\n\n") + "\n\n## Screens\n\n" + Object.values(D.screens).map((s) => "**" + s.name + "**: " + s.sees + " " + s.does).join("\n\n") + "\n\n## Typography\n\n" + typeText() + "\n\n## Components\n\n" + names.map((n) => { const c = D.components[n]; return "### " + n + "\n\n" + c.what + " " + c.use + "\n\nStates: " + c.states + ". Where: " + c.where + "."; }).join("\n\n") + "\n");
function put(f, make) {
  const old = fs.existsSync(at(f)) ? fs.readFileSync(at(f), "utf8") : "", now = make(old);
  if (old === now) return;
  if (onlyCheck) bad.push(f + ": not the words of descriptions.json"); else fs.writeFileSync(at(f), now);
}
for (const b of bad) console.log(b);
console.log(names.length + " descriptions, " + files.length + " files, " + bad.length + " wrong");
process.exit(bad.length ? 1 : 0);
