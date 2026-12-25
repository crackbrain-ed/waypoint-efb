/** What the first screen asks, before a flight is chosen. The words, with a name in them, are text and nothing else. */
export function Greeting({ children, second, wire }: { children: string; second?: string; wire?: string }) {
  return <p className="wl-greeting" data-align="left" role="status"><span data-v={wire}>{children}</span>{second && <> <span className="wl-greeting__second">{second}</span></>}</p>;
}
