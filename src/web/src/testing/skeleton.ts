// The element and class structure of a region, to set the page beside its design frame. Text, ids and what is
// inside a drawing from the shared sprites are not structure.
import { readFileSync } from 'node:fs';
import { JSDOM } from 'jsdom';
import { notDesigned, type NotDesigned } from './notDesigned.ts';

export interface Tree { tag: string; children: Tree[] }

const frames = new Map<string, Document>();

/** The .wp-app of frame `id` ("05 f2") in design-system/screens. */
export function frame(id: string): Element {
  const [file, label] = id.split(' ');
  const names: Record<string, string> = {
    '01': '01-onboarding', '04': '04-prepare', '05': '05-in-flight', '06': '06-crash-resume', '11': '11-debrief', '12': '12-insights',
    '13': '13-fly', '14': '14-flows', '15': '15-logbook', '16': '16-settings', '17': '17-flight', '18': '18-insights',
  };
  let doc = frames.get(file);
  if (!doc) {
    const html = readFileSync(new URL(`../../../../design-system/screens/${names[file]}.html`, import.meta.url), 'utf8');
    frames.set(file, doc = new JSDOM(html).window.document);
  }
  const app = doc.getElementById(label)?.closest('section.frame')?.querySelector('.wp-app, .wp-wizard');
  if (!app) throw new Error(`no frame ${id}`);
  return app;
}

// Drawn a different number of times as the data has it.
const counted = '.wp-profile__star, .wp-profile__tick, .wp-profile__hour';
// Lists whose rows are alike: one of each shape is enough.
const repeated = '.wp-measure__rows, .wp-also, .wp-status-list, .wp-limits, .wp-briefing__online > ul';

export function tree(element: Element): Tree {
  const tag = [element.localName, ...[...element.classList].sort()].join('.');
  if (element.matches('svg.wp-icon, svg.wp-skyline')) return { tag, children: [] };
  let children = [...element.children].filter((child) => !child.matches(counted)).map(tree);
  if (element.matches(repeated)) {
    const seen = new Set<string>();
    children = children.filter((child) => {
      const shape = JSON.stringify(child);
      return !seen.has(shape) && !!seen.add(shape);
    });
  }
  return { tag, children };
}

export const print = (node: Tree, depth = 0): string =>
  [`${'  '.repeat(depth)}${node.tag}`, ...node.children.map((child) => print(child, depth + 1))].join('\n');

const holds = (entry: NotDesigned, id: string) => entry.frames.includes(id);

function take(root: Element, selector: string, entry: NotDesigned): number {
  const found = [...root.querySelectorAll(selector)];
  if (root.matches(selector)) found.push(root);
  for (const element of found) {
    if (entry.dropClass) element.classList.remove(entry.dropClass);
    else if (entry.unwrap) element.replaceWith(...element.children);
    else element.remove();
  }
  return found.length;
}

/** A region the page and the frame find by different selectors. */
export type Regions = [page: string, design: string];

/**
 * The region of the page and of frame `id` with the listed differences taken out of both. `used` collects the
 * entries that matched something.
 */
export function compare(app: Element, id: string, region: string | Regions, used: Set<NotDesigned>): [page: string, design: string] {
  const selectors = typeof region === 'string' ? [region, region] : region;
  const copies = [app, frame(id)].map((source, i) => {
    const selector = selectors[i];
    const found = source.matches(selector) ? source : source.querySelector(selector);
    return found?.cloneNode(true) as Element | undefined;
  });
  const [page, design] = copies;
  // A selector that finds nothing in the frame would pin nothing at all.
  if (!design) throw new Error(`frame ${id} has no ${selectors[1]}`);
  if (!page) return [`no ${selectors[0]}`, selectors[1]];
  // Selectors are matched with the region's own ancestors gone, so they name classes inside it.
  for (const entry of notDesigned) {
    if (!holds(entry, id)) continue;
    let matched = 0;
    if (entry.kind === 'added') matched = take(page, entry.selector, entry);
    else if (entry.kind === 'data') matched = take(page, entry.selector, entry) + take(design, entry.selector, entry);
    else {
      matched = take(design, entry.selector, entry);
      // What stands in its place has to be there, or the page has just lost the part.
      if (matched && entry.page && !take(page, entry.page, entry)) return [`no ${entry.page}`, `${entry.page} for ${entry.selector}`];
    }
    if (matched) used.add(entry);
  }
  return [print(tree(page)), print(tree(design))];
}
