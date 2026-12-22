import { useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';

export interface Choice { value: string; label: string }

/** A long list: a search field over it. `filter` gives the choices that match the text, in their order. */
export interface Search { label: string; none: string; filter: (text: string) => Choice[] }

/**
 * The design's select: a button and a listbox, one open at a time (usePopups). The options exist only while it is open.
 * Arrow keys, Home and End move; Enter picks and is not passed on, so it never presses Start as well.
 *
 * With `search` the focus is in the field: Up and Down go round the matches and `last`, which is never filtered, and
 * Home, End and Space belong to the text. The highlight is held by value, so a list that changes under it never makes
 * Enter pick something else.
 */
export function Select({ id, labelId, choices, value, placeholder, describedBy, onPick, search, last, disabled, fill }: {
  id: string; labelId: string; choices: Choice[]; value: string | null; placeholder: string; describedBy?: string;
  onPick: (value: string) => void; search?: Search; last?: Choice; disabled?: boolean;
  /** As wide as its field, a long name cut. */
  fill?: boolean;
}) {
  const popups = usePopup();
  const menu = `${id}-pop`;
  const open = popups.open === menu;
  const button = useRef<HTMLButtonElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const [text, setText] = useState('');
  const [lit, setLit] = useState<string | null>(null);
  const [wasOpen, setWasOpen] = useState(false);
  const all = last ? [...choices, last] : choices;
  const shown = all.find((c) => c.value === value);

  const matches = search ? search.filter(text) : choices;
  const options = last ? [...matches, last] : matches;
  /** What is highlighted among `among`: what was, while it is still there, else the first match. */
  const held = (wanted: string | null, among: Choice[]) =>
    (wanted !== null && (wanted === last?.value || among.some((c) => c.value === wanted)) ? wanted : among[0]?.value ?? null);
  // Set while rendering: opening highlights the chosen option, or the first, and the search starts empty.
  if (open !== wasOpen) {
    setWasOpen(open);
    if (open) {
      setText('');
      setLit(value !== null && all.some((c) => c.value === value) ? value : choices[0]?.value ?? last?.value ?? null);
    }
  } else if (open && held(lit, matches) !== lit) setLit(held(lit, matches));
  const at = options.findIndex((c) => c.value === lit);
  const optionId = (i: number) => (last && i === matches.length ? `${id}-o-last` : `${id}-o${i}`);
  const active = open && at >= 0 ? optionId(at) : undefined;

  useEffect(() => {
    if (open && search) input.current?.focus();
  }, [open]);
  useEffect(() => {
    if (active) button.current?.ownerDocument.getElementById(active)?.scrollIntoView?.({ block: 'nearest' });
  }, [active]);

  const pick = (choice: Choice) => {
    onPick(choice.value);
    popups.close();
    button.current?.focus();
  };
  const keys = (event: KeyboardEvent) => {
    if (!open) {
      if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
        event.preventDefault();
        popups.toggle(menu);
      }
      return;
    }
    const end = options.length - 1;
    const move = (to: number) => { event.preventDefault(); setLit(options[Math.min(end, Math.max(0, to))]?.value ?? null); };
    // With a search the ends join up, and with nothing highlighted either arrow goes to the last entry.
    const round = (step: number) => move(at < 0 ? end : (at + step + options.length) % options.length);
    if (event.key === 'ArrowDown') { if (search) round(1); else move(at + 1); }
    else if (event.key === 'ArrowUp') { if (search) round(-1); else move(at - 1); }
    else if (event.key === 'Home' && !search) move(0);
    else if (event.key === 'End' && !search) move(end);
    else if (event.key === 'Tab' && search) {
      // From the button, so the focus goes on from where the list hangs.
      button.current?.focus();
      popups.close();
    } else if (event.key === 'Enter') {
      event.preventDefault();
      event.stopPropagation();
      if (options[at]) pick(options[at]);
    }
  };
  const type = (next: string) => {
    setText(next);
    // "Another aircraft" lit would make Enter pick it instead of what was just searched for.
    const found = search!.filter(next);
    setLit(lit === last?.value ? found[0]?.value ?? null : held(lit, found));
  };

  const option = (choice: Choice, i: number) => (
    <button type="button" className="wp-menu__item" role="option" id={optionId(i)} key={choice.value} tabIndex={-1}
      aria-selected={choice.value === value} data-highlighted={i === at ? '' : undefined} onClick={() => pick(choice)}>
      <Icon name="check" className="wp-menu__check" />{choice.label}
    </button>
  );

  return (
    <div className={fill ? 'wp-anchor wp-anchor--fill' : 'wp-anchor'}>
      <button type="button" className="wp-select" id={id} ref={button} aria-haspopup="listbox" aria-expanded={open} aria-controls={menu}
        aria-labelledby={`${labelId} ${id}-v`} aria-describedby={describedBy} disabled={disabled} aria-activedescendant={search ? undefined : active}
        onClick={() => popups.toggle(menu)} onKeyDown={keys}>
        <span className={shown ? 'wp-select__value' : 'wp-select__value wp-select__placeholder'} id={`${id}-v`}>{shown?.label ?? placeholder}</span>
        <Icon name="chevron-down" className="wp-select__chevron" />
      </button>
      {search ? (
        <div className="wp-menu" id={menu} hidden={!open}>
          {open && (
            <>
              <input className="wp-input" ref={input} type="text" role="combobox" aria-label={search.label} aria-expanded="true"
                aria-controls={`${id}-list`} aria-autocomplete="list" aria-activedescendant={active} autoComplete="off" spellCheck={false}
                value={text} onChange={(e) => type(e.target.value)} onKeyDown={keys} />
              {matches.length === 0 && <p className="wp-flow-pick__extra-hint" role="status">{search.none}</p>}
              <div role="listbox" id={`${id}-list`} aria-labelledby={labelId}>
                <div role="group" aria-labelledby={labelId}>{matches.map(option)}</div>
                {last && (
                  <>
                    <div className="wp-menu__separator" role="presentation" />
                    {option(last, matches.length)}
                  </>
                )}
              </div>
            </>
          )}
        </div>
      ) : (
        <div className="wp-menu" role="listbox" id={menu} aria-labelledby={labelId} hidden={!open}>
          {open && options.map(option)}
        </div>
      )}
    </div>
  );
}
