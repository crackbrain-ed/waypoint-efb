const see = (...colour: number[]) => `rgba(${colour.join(', ')})`;
/**
 * The quiet fills and rules that stand on the ground itself. Over a picture the ground is lighter in one place and darker in another, and a plain grey would
 * vanish there: they are see-through, and on the plain ground each gives the colour of its token (stage/behind.test.ts holds them to it). With commas, as a
 * tablet's browser of 2017 reads them. The ring is solid: how much of a picture may show is worked out for the rings of the line (EDGE in stage/behind.ts), so every
 * other mark that is drawn on the ground itself takes their colour there.
 */
export const SOFT: Record<'dark' | 'light', Record<string, string>> = {
  dark: { '--wl-behind-fill': see(193, 217, 251, 0.225), '--wl-behind-rule': see(191, 213, 249, 0.15), '--wl-behind-grid': see(193, 217, 251, 0.225), '--wl-behind-band': see(148, 255, 179, 0.177), '--wl-behind-ring': 'var(--wl-color-ring)' },
  light: { '--wl-behind-fill': see(6, 45, 85, 0.135), '--wl-behind-rule': see(3, 30, 63, 0.2), '--wl-behind-grid': see(3, 30, 63, 0.2), '--wl-behind-band': see(0, 85, 43, 0.204), '--wl-behind-ring': 'var(--wl-color-ring)' },
};
/** A box has a ground of its own: in it they are the plain ones. */
export const IN_A_BOX: Record<string, string> = { '--wl-behind-fill': 'initial', '--wl-behind-rule': 'initial', '--wl-behind-grid': 'initial', '--wl-behind-band': 'initial', '--wl-behind-ring': 'initial' };
