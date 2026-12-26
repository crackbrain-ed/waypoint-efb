import { useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { Icon } from '../base/Icon.tsx';
import { TitleOver } from '../form/RowGroup.tsx';
import { along } from '../lib/arrows.ts';
import { usePhone } from '../lib/phone.ts';

export interface Section { id: string; name: string; icon: string; /** What stands in it. */ rows: ReactNode }
export interface SectionsProps {
  /** The sections in their groups. A gap parts the groups. */
  groups: readonly (readonly Section[])[];
  /** The id of the one shown. */
  value: string;
  /** On a phone, which has no room for both: the section is shown, not the list. */
  open: boolean;
  onPick: (id: string) => void;
  /** The press's id, for the wiring. */
  press: string;
  /** What a screen reader calls the list. */
  label: string;
  /** The way back to the list on a phone. */
  back: { name: string; press: string; onPress: () => void };
  /** Said of all of them: it stands over the rows of the one shown. */
  over?: ReactNode;
}

/** The sections of a page as a list, and the one chosen beside it under its name. The name and the list stay while the rows scroll. */
export function Sections({ groups, value, open, onPick, press, label, back, over }: SectionsProps) {
  const id = useId(), place = useRef<HTMLDivElement>(null), phone = usePhone(), [aim, setAim] = useState<{ on: 'title' | 'entry' } | null>(null);
  // After a press the focus is at the name of what opened, and after the way back at the entry it was opened by.
  useLayoutEffect(() => {
    if (aim) (aim.on === 'title' ? document.getElementById(id + value) : place.current!.querySelector<HTMLElement>(`.wl-sections__entry[value="${value}"]`))?.focus();
  }, [aim]);
  const list = groups.map((group) => (
    <ul className="wl-sections__group" key={group[0].id}>
      {group.map((one) => (
        <li key={one.id}>
          <button type="button" className="wl-sections__entry" value={one.id} data-press={press} aria-current={one.id === value && !phone ? true : undefined} onClick={() => { onPick(one.id); setAim({ on: 'title' }); }}>
            <Icon name={one.icon} />
            {one.name}
            <span className="wl-sections__on"><Icon name="chevron-right" /></span>
          </button>
        </li>
      ))}
    </ul>
  ));
  return (
    <div className="wl-sections" data-open={open || undefined} ref={place}>
      <nav className="wl-sections__list" aria-label={label} onKeyDown={(e) => { along(e, '.wl-sections__entry'); }}>
        {list}
      </nav>
      {/* All of them stay: what was typed in one is still there when it is opened again. */}
      {groups.flat().map((one) => (
        <section className="wl-sections__one" key={one.id} hidden={one.id !== value} aria-labelledby={id + one.id}>
          <div className="wl-sections__head">
            {one.id === value && <button type="button" className="wl-sections__back" data-press={back.press} aria-label={back.name} onClick={() => { back.onPress(); setAim({ on: 'entry' }); }}><Icon name="chevron-left" /></button>}
            <h2 className="wl-sections__title" id={id + one.id} tabIndex={-1}>{one.name}</h2>
          </div>
          <div className="wl-sections__rows">
            <div className="wl-sections__inner">
              {one.id === value && over}
              <TitleOver.Provider value>{one.rows}</TitleOver.Provider>
            </div>
          </div>
        </section>
      ))}
    </div>
  );
}
