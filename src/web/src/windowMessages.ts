// What wayPoint's own window tells its page when the pilot presses a Windows notification: open the flight at its ask,
// or open a flight's debrief. Anything else is ignored.

export type WindowOpen = { open: 'flight' } | { open: 'debrief'; id: string };

/** The message, or null for one the page doesn't know. */
export function windowOpen(data: unknown): WindowOpen | null {
  if (typeof data !== 'object' || data === null) return null;
  const { open, id } = data as { open?: unknown; id?: unknown };
  if (open === 'flight') return { open: 'flight' };
  if (open === 'debrief' && typeof id === 'string' && id.length > 0) return { open: 'debrief', id };
  return null;
}

interface WebView { addEventListener(type: 'message', on: (e: { data: unknown }) => void): void; removeEventListener(type: 'message', on: (e: { data: unknown }) => void): void }

/** Listens while the page is in wayPoint's own window; elsewhere there is nothing to listen to. */
export function listenToWindow(then: (open: WindowOpen) => void): () => void {
  const view = (globalThis as { chrome?: { webview?: WebView } }).chrome?.webview;
  if (!view) return () => {};
  const on = (e: { data: unknown }) => {
    const told = windowOpen(e.data);
    if (told) then(told);
  };
  view.addEventListener('message', on);
  return () => view.removeEventListener('message', on);
}
