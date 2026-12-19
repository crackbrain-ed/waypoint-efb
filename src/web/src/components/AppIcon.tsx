import { groupIcon, tools } from '../tools.ts';
import { Icon } from './Icon.tsx';

// The design's own outline drawings, read as text: drawn inline they take the text's colour, which an <img> would not.
const files = import.meta.glob('../../../../design-system/app-icons/*.svg', { query: '?raw', import: 'default', eager: true }) as Record<string, string>;
const drawings = new Map(Object.entries(files).map(([path, svg]) =>
  [path.slice(path.lastIndexOf('/') + 1, -'.svg'.length), svg.slice(svg.indexOf('>') + 1, svg.lastIndexOf('</svg>'))]));

export const hasDrawing = (id: string) => drawings.has(id);

/** The outline icon of a tool, a service or an app: its own drawing, else the drawn icon, else its group's. */
export function AppIcon({ id, group }: { id: string; group?: string }) {
  const own = drawings.get(id);
  if (own !== undefined) return <svg className="wp-icon" viewBox="0 0 24 24" aria-hidden="true" data-app={id} dangerouslySetInnerHTML={{ __html: own }} />;
  return <Icon name={tools.find((t) => t.id === id)?.icon ?? (group && group !== 'own' ? groupIcon(group) : 'app')} />;
}
