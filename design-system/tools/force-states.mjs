#!/usr/bin/env node
/* force-states.mjs: writes gallery-states.css for the gallery's States chapter.
 *
 * A state grid has to show hover, pressed and focus without a pointer. This
 * tool copies every rule in components.css whose selector uses :hover,
 * :active or :focus-visible and rewrites the pseudo-class to a class:
 *   :hover -> .g-hover    :active -> .g-pressed    :focus-visible -> .g-focus
 * so a sample with that class looks exactly like the real state. The copies
 * stay in @layer components, after the originals. Gallery only: no screen
 * loads the file. Run it again after changing a state rule:
 *   node tools/force-states.mjs
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const css = readFileSync(join(root, "components.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const PSEUDO = /:(hover|active|focus-visible)/;
const out = [];

// split a block into its top-level statements: "prelude { body }"
function walk(text) {
  let i = 0;
  while (i < text.length) {
    const open = text.indexOf("{", i);
    if (open < 0) break;
    let depth = 1, j = open + 1;
    while (j < text.length && depth) { if (text[j] === "{") depth++; else if (text[j] === "}") depth--; j++; }
    const prelude = text.slice(i, open).trim().replace(/^[^@.:\[a-zA-Z*]+/, ""), body = text.slice(open + 1, j - 1);
    if (prelude.startsWith("@layer") || prelude.startsWith("@media")) walk(body);
    else if (!prelude.startsWith("@") && PSEUDO.test(prelude)) {
      const sel = prelude.split(/,(?![^(]*\))/).map((s) => s.trim()).filter((s) => PSEUDO.test(s))
        .map((s) => s.replace(/:hover/g, ".g-hover").replace(/:active/g, ".g-pressed").replace(/:focus-visible/g, ".g-focus"));
      out.push(`  ${sel.join(",\n  ")} { ${body.trim().replace(/\s+/g, " ")} }`);
    }
    i = j;
  }
}
walk(css);
writeFileSync(join(root, "gallery-states.css"),
  `/* gallery-states.css: written by tools/force-states.mjs from components.css. Do not edit by hand.\n   Gallery only: forces hover, pressed and focus on a sample with .g-hover, .g-pressed, .g-focus. */\n@layer components {\n${out.join("\n")}\n}\n`);
console.log(`gallery-states.css: ${out.length} rules`);
