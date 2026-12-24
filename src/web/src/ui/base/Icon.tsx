/** The names in the sprite, which design-system/line/icons.js tells the page. */
declare global { interface Window { wlIcons?: string[]; wlAppIcons?: string[] } }

const SIZES = { 18: 'wl-icon wl-icon--s', 22: 'wl-icon', 30: 'wl-icon wl-icon--l' };

/** What a sign is drawn from; a name the sprite does not have gives the plain sign. The tablet's browser reads only the old xlink:href. */
export function Drawing({ prefix, name, known }: { prefix: 'wl-i-' | 'wl-app-'; name: string; known: string[] | undefined }) {
  const at = `#${known && !known.includes(name) ? 'wl-i-app' : prefix + name}`;
  return <use href={at} xlinkHref={at} />;
}

/** One sign. It is there to find the word beside it; without a word it needs a `label`. */
export function Icon({ name, size = 22, label }: { name: string; size?: keyof typeof SIZES; label?: string }) {
  return (
    <svg className={SIZES[size]} viewBox="0 0 24 24" role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true}>
      <Drawing prefix="wl-i-" name={name} known={window.wlIcons} />
    </svg>
  );
}
