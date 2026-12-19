// Rewrites every nav rail in the screens and the gallery to the four
// places of round 12 (Fly, Flows, Logbook, Settings) and puts the
// wayPoint mark in its tile. The place that was current stays current:
// Home and Flight -> Fly; Flows and Connections -> Flows; Logbook and
// Insights -> Logbook; Settings -> Settings.
// Usage: node tools/nav-rail.mjs  (from design-system/)
import { readFileSync, writeFileSync, readdirSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const PLACES = [
  ["Fly", "i-flight", "13-fly.html?frame=1"],
  ["Flows", "i-flows", "14-flows.html?frame=1"],
  ["Logbook", "i-logbook", "15-logbook.html?frame=1"],
  ["Settings", "i-settings", "16-settings.html?frame=1"],
];
const MAP = { Home: "Fly", Flight: "Fly", Fly: "Fly", Flows: "Flows", Connections: "Flows", Logbook: "Logbook", Insights: "Logbook", Settings: "Settings" };

function list(indent, current, prefix) {
  const li = PLACES.map(([name, icon, href]) =>
    `${indent}  <li><a class="wp-nav-rail__item" href="${prefix}${href}"${name === current ? ' aria-current="page"' : ""}><svg class="wp-icon" aria-hidden="true"><use href="#${icon}"/></svg>${name}</a></li>`);
  return `<ul class="wp-nav-rail__list">\n${li.join("\n")}\n${indent}</ul>`;
}

function rewrite(file, prefix) {
  const raw = readFileSync(file, "utf8");
  const crlf = raw.includes("\r\n");
  let s = raw.replace(/\r\n/g, "\n");
  let n = 0;
  s = s.replace(/([ \t]*)<ul class="wp-nav-rail__list">([\s\S]*?)<\/ul>/g, (m, indent, body) => {
    const cur = /<a[^>]*aria-current="page"[^>]*>[\s\S]*?<\/svg>\s*([A-Za-z]+)/.exec(body);
    n++;
    return indent + list(indent, cur ? MAP[cur[1]] || "" : "", prefix);
  });
  s = s.replace(/(<span class="wp-nav-rail__mark"[^>]*>)<svg class="wp-icon[^"]*" aria-hidden="true"><use href="#i-waypoint"\/><\/svg>/g,
    '$1<svg class="wp-mark" aria-hidden="true"><use href="#wp-mark"/></svg>');
  writeFileSync(file, crlf ? s.replace(/\n/g, "\r\n") : s);
  return n;
}

const screens = join(root, "screens");
for (const f of readdirSync(screens).filter((f) => f.endsWith(".html"))) console.log(f, rewrite(join(screens, f), ""));
console.log("gallery.html", rewrite(join(root, "gallery.html"), "screens/"));
