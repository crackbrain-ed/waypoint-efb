// Writes the app-icon block of icons.js from app-icons/*.svg.
// Run it after adding or changing a drawing: node tools/app-icons.mjs
// Each drawing becomes a symbol #app-<file name>, drawn like any icon:
//   <svg class="wp-icon" aria-hidden="true"><use href="#app-vpilot"/></svg>
import { readFileSync, writeFileSync, readdirSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dir = join(root, "app-icons");
const files = readdirSync(dir).filter((f) => f.endsWith(".svg")).sort();
const lines = files.map((f) => {
  const src = readFileSync(join(dir, f), "utf8").replace(/\r?\n\s*/g, "");
  const inner = src.replace(/^[\s\S]*?<svg[^>]*>/, "").replace(/<\/svg>\s*$/, "").trim().replace(/[\\']/g, "\\$&");
  return `    "${f.replace(/\.svg$/, "")}": '${inner}'`;
});
const block = "  /* BEGIN app icons (written by tools/app-icons.mjs) */\n  var APPS = {\n" + lines.join(",\n") + "\n  };\n  /* END app icons */";
const file = join(root, "icons.js");
const raw = readFileSync(file, "utf8");
const crlf = raw.includes("\r\n");
const js = raw.replace(/\r\n/g, "\n");
const re = /  \/\* BEGIN app icons[\s\S]*?\/\* END app icons \*\//;
if (!re.test(js)) throw new Error("icons.js has no app-icon block");
const out = js.replace(re, block);
writeFileSync(file, crlf ? out.replace(/\n/g, "\r\n") : out);
console.log(`${files.length} app icons written`);
