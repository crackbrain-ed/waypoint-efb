/**
 * The quiet fills and rules that stand on the ground itself. Over a picture the ground is lighter in one place and darker in another, and a plain grey would
 * vanish there: they are see-through, and on the plain ground each gives the colour of its token (stage/behind.test.ts holds them to it). With commas, as a
 * tablet's browser of 2017 reads them.
 */
export const SOFT: Record<'dark' | 'light', Record<string, string>> = {
  dark: { '--wl-behind-fill': 'rgba(193, 217, 251, 0.225)', '--wl-behind-rule': 'rgba(191, 213, 249, 0.15)', '--wl-behind-grid': 'rgba(193, 217, 251, 0.225)', '--wl-behind-band': 'rgba(148, 255, 179, 0.177)' },
  light: { '--wl-behind-fill': 'rgba(6, 45, 85, 0.135)', '--wl-behind-rule': 'rgba(3, 30, 63, 0.2)', '--wl-behind-grid': 'rgba(3, 30, 63, 0.2)', '--wl-behind-band': 'rgba(0, 85, 43, 0.204)' },
};
/** A box has a ground of its own: in it they are the plain ones. */
export const IN_A_BOX: Record<string, string> = { '--wl-behind-fill': 'initial', '--wl-behind-rule': 'initial', '--wl-behind-grid': 'initial', '--wl-behind-band': 'initial' };
