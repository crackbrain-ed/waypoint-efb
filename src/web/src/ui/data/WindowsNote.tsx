export interface WindowsNoteProps {
  /** The app's name, as Windows writes it. */
  app: string;
  title: string;
  body: string;
  when: string;
  buttons: readonly string[];
  /** For a screen reader, in one sentence: the picture's buttons can't be pressed. */
  label: string;
}

/** How a notification looks in Windows, as a picture. Windows draws the real one. */
export function WindowsNote({ app, title, body, when, buttons, label }: WindowsNoteProps) {
  return (
    <span className="wl-windows-note" role="img" aria-label={label}>
      <span className="wl-windows-note__head"><span>{app}</span><span>{when}</span></span>
      <span className="wl-windows-note__title">{title}</span>
      <span>{body}</span>
      {buttons.map((one) => <span className="wl-windows-note__button" key={one}>{one}</span>)}
    </span>
  );
}
