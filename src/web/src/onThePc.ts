// Only in the tablet's version: what opens on the PC's screen. A window there can cover the sim, so the page asks before
// the press goes out (answer.ts), and a link is a press that names its page to the program.

/** The routes that make wayPoint open a window on the PC, or bring one forward. The program marks the same ones (`OpensWindow`); a test compares them. */
export const WINDOW_ROUTES = [
  '/api/pc/open',
  '/api/flights',
  '/api/flights/{id}/plan/open',
  '/api/flights/{id}/plan/browser',
  '/api/flights/{id}/booking/retry',
  '/api/flights/{id}/booking/again',
  '/api/flights/{id}/booking/fly',
  '/api/flights/{id}/booking/back',
  '/api/flights/{id}/filing/open',
  '/api/flights/{id}/filing/again',
  '/api/flights/{id}/network/track',
  '/api/flights/{id}/pegasus/open',
  '/api/flights/{id}/end-question/send',
  '/api/airline/open',
  '/api/airline/show',
  '/api/airline/choose',
  '/api/airline/notices',
  '/api/airline/switch',
  '/api/airline/jumpseat',
  '/api/found/look',
  '/api/found/back',
  '/api/found/fly',
  '/api/found/go-on',
  '/api/found/sign-in',
  '/api/sessions/{site}/sign-in',
  '/api/apps/browse',
  '/api/backup/folder',
  '/api/plugins/{id}/settings',
  '/api/tablet/folder',
  '/api/reset',
];

/** The presses on those routes that open nothing: a free flight or a plan already made, "It did not go through", a reset without a copy, a setting of a plugin. */
function opensNothing(url: string, body: unknown): boolean {
  const sent = (body ?? {}) as { scenario?: string; planId?: string; notThrough?: boolean; copy?: boolean; key?: string };
  return url === '/api/flights' ? sent.scenario === 'justFly' || !!sent.planId
    : url === '/api/airline/jumpseat' ? sent.notThrough === true
      : url === '/api/reset' ? sent.copy !== true
        : url.startsWith('/api/plugins/') && sent.key !== 'open';
}

export const opensWindow = (url: string, body: unknown) =>
  WINDOW_ROUTES.some((route) => new RegExp(`^${route.replace(/\{[^}]+\}/g, '[^/]+')}$`).test(url)) && !opensNothing(url, body);

let question: (() => Promise<boolean>) | null = null;
/** The page's question (pages/around/Dialogs.tsx), while it is there to be asked. Gives what takes it away. */
export function askWith(show: () => Promise<boolean>): () => void {
  question = show;
  return () => { if (question === show) question = null; };
}
/** Whether the pilot pressed Open on the PC. Never without the question: a locked page has none. */
export const mayOpen = async () => !!question && question();

/** The code of a press that was answered with Not now: nothing was sent, and there is nothing to say. */
export const NOT_NOW = 'not-now';

/** A page the program knows by name (`PcLinks`), with an id for one of a flight or an event. */
export type PcPage = [name: string, id?: string];
