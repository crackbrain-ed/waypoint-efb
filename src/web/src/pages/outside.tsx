// The ways out of wayPoint: a link that the browser of the PC or the phone follows, and in the tablet a press that has the PC open the page.
import { useContext, type ReactNode } from 'react';
import { ToastContext } from '../useToast.ts';
import type { FormLink } from '../stage/form.ts';
import type { Ofp } from '../stage/ways.ts';
import { Button } from '../ui/base/Button.tsx';
import type { Actions } from '../wire/actions.ts';
import type { ArgsOf, SentId } from '../wire/presses/index.ts';

/** Has the PC open it, which asks first, and says how it went. Not now says nothing, and neither does a link the browser follows by itself. */
export function useOutside(actions: Actions) {
  const show = useContext(ToastContext);
  return async <Id extends SentId>(id: Id, ...args: ArgsOf<Id>): Promise<void> => {
    const went = await actions.press(id, ...args);
    if (went.end === 'done') show({ title: "Opened on your PC's screen.", body: '' });
    else if (went.end === 'refused') show({ title: went.says, body: went.fix ?? '', icon: 'needs-you' });
  };
}

/** The plan as its maker prints it. */
export function OfpLink({ ofp: { href, flight }, actions }: { ofp: Ofp; actions: Actions }) {
  const outside = useOutside(actions);
  return <OutLink className="wl-button wl-button--link" href={href} press="out.ofp" onOpen={() => void outside('out.ofp', { flight })}>Open the OFP</OutLink>;
}

/** A link of a line of words: an address of the web, which the browser follows by itself, or a press. The tablet has only presses. */
export const LineLink = ({ link: l, beside, onPress }: { link: FormLink; beside?: boolean; onPress: (link: FormLink) => void }): ReactNode => (l.href && !__TABLET__
  ? !l.disabled && <a className={`wl-button wl-button--link${beside ? ' wl-button--beside' : ''}`} href={l.href} target="_blank" rel="noopener noreferrer" aria-label={l.name} data-press={l.press}>{l.text}</a>
  : <Button kind="link" beside={beside} press={l.press} name={l.name} disabled={l.disabled} onPress={() => onPress(l)}>{l.text}</Button>);

/** `onGo`: it was pressed, whichever of the two it is. Only an address of the web is a link: anything else would run in the page. */
export function OutLink({ href, press, className, onGo, onOpen, children }: { href: string; press: SentId; className: string; onGo?: () => void; onOpen: () => void; children: ReactNode }) {
  if (__TABLET__) return <button type="button" className={className} data-press={press} onClick={() => { onGo?.(); onOpen(); }}>{children}</button>;
  return /^https:\/\//i.test(href) ? <a className={className} href={href} target="_blank" rel="noreferrer" data-press={press} onClick={onGo}>{children}</a> : null;
}
