// Reads the text styles from tokens.css, and which components use each one. The only reader; nothing types the values again.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const line = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");
export function typeStyles() {
  const css = fs.readFileSync(path.join(line, "tokens.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, ""), out = {};
  const phone = css.slice(css.indexOf("@media (max-width: 700px)"));
  const read = (text) => [...text.matchAll(/--wl-type-([\w-]+):\s*(\d+) ([\d.]+)px\/([\d.]+)px var\((--wl-face[\w-]*)\)/g)];
  for (const [, n, weight, size, high, face] of read(css.replace(phone, ""))) out[n] = { face: face === "--wl-face-code" ? "B612 Mono" : "B612", pc: { size: +size, high: +high, weight: +weight } };
  for (const n in out) { out[n].phone = out[n].pc; out[n].usedBy = []; }
  for (const [, n, weight, size, high] of read(phone)) out[n].phone = { size: +size, high: +high, weight: +weight };
  for (const f of ["base.css", ...fs.readdirSync(path.join(line, "components")).map((f) => "components/" + f), ...fs.readdirSync(path.join(line, "pages")).map((f) => "pages/" + f)]) {
    const text = fs.readFileSync(path.join(line, f), "utf8"), who = f === "base.css" ? "all other text" : path.basename(f, ".css").replace(/(^|-)(\w)/g, (m, d, c) => c.toUpperCase());
    for (const n in out) if (text.includes("var(--wl-type-" + n + ")")) out[n].usedBy.push(who);
  }
  return out;
}
