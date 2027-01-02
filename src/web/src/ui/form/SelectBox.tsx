import { useContext, useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from 'react';
import { AppIcon } from '../base/AppIcon.tsx';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { usePhone } from '../lib/phone.ts';
import { useWidth } from '../lib/width.ts';
import { Popover } from '../overlay/Popover.tsx';
import { ChoiceLine } from './Choice.tsx';
import { RowName } from './rowName.ts';

/** The sign of a service, before its name: one of the page's signs, or an app's own. */
interface Sign { icon?: string; app?: string; /** A colour to choose, as "rgb(1, 2, 3)"; "none" for no colour of its own. */ swatch?: string }

export interface SelectOption extends Sign {
  id: string;
  text: string;
  second?: string;
  /** At the right: "in your sim". */
  note?: string;
  /** What marks this row among the others, a line of its own each: an event that counts for it. */
  marks?: readonly string[];
  /** Why it can't be taken, in place of the note; not drawn where the group's name says it. The row stays readable. */
  disabled?: string;
  /** Rows of one group stand together under its name. */
  group?: string;
  /** Other words it is found by, which are not drawn: a name in its true spelling. */
  find?: string;
  /** Its text typed in full is an answer of its own, and not this row. */
  byPress?: true;
}

export interface SelectBoxProps extends Sign {
  label: string;
  value?: { id?: string; text: string; second?: string; unit?: string; /** The second word is shown at every width, under the first. */ keep?: boolean };
  placeholder: string;
  /** One line that says what the choice changes, over the list. */
  explain?: string;
  options: readonly SelectOption[];
  words: {
    /** On the close button a phone has. */
    close: string;
    /** Beside the ring, while the list is read. */
    reading: string;
    /** When nothing fits what was typed. */
    none: string;
    /** Under the rows, when there are more than are drawn. */
    most: string;
    /** Read out after typing: "3 flights". */
    count: (rows: number) => string;
  };
  /** A field over the list. With `onSearch` the page finds the rows, and `failed` stands there when it could not. */
  search?: { hint: string; onSearch?: (text: string) => Promise<readonly SelectOption[]>; failed?: string; /** The id of its own press, where typing asks the core. */ press?: string };
  /** Presses over the rows, each on or off: which rows come first. A pressed one is on, and pressed again it is off. */
  first?: { label: string; ways: readonly { id: string; text: string; /** What a screen reader says in place of it. */ name?: string; on: boolean; press: string }[]; onPress: (id: string) => void };
  /** What is typed may be taken as it is. `check` gives the reason why not. Needs `search`. */
  free?: { check: (text: string) => string | null; onTake: (text: string) => void };
  /** It narrows what the page shows: a choice has a strong edge, and without one its value stands plain. */
  chosen?: boolean;
  /** It is the one thing missing. */
  need?: boolean;
  /** In place of the rows. */
  loading?: boolean;
  failed?: { text: string; again: string; press: string; /** The press leads out of this list. */ leaves?: true; onAgain: () => void };
  empty?: string;
  /** Under the rows: when they were read, and the press that reads them again. */
  again?: { said?: string; text?: string; name: string; press: string; onAgain: () => void };
  /** The rows of the wiring: of the value, and of what stands beside a row. */
  wire?: { value?: string; notes?: string; marks?: string };
  press: string;
  onPick: (id: string) => void;
  /** The list opens or closes. */
  onOpen?: (open: boolean) => void;
  disabled?: boolean;
  /** One line a row, in a narrow list. */
  short?: boolean;
  /** `sheet`: from the lower edge at every width. */
  place?: 'auto' | 'sheet';
}

/** So many rows are drawn at most. */
const MOST = 200;
/** After the last letter: until the page is asked, and until the count is read out. */
const ASK = 150, COUNT = 700;

/** The rows that can be taken: the keys go from one to the next. */
const OPEN = '[role="option"]:not([aria-disabled="true"])';

const drawn = ({ icon, app, swatch }: Sign) => (swatch ? <span className="wl-select-box__swatch" style={swatch === 'none' ? undefined : { background: swatch }} aria-hidden="true" /> : app ? <AppIcon id={app} /> : icon ? <Icon name={icon} /> : null);
const plain = (text: string) => text.trim().toLowerCase();
const fits = (o: SelectOption, typed: string) => {
  const all = plain([o.text, o.second, o.note, o.disabled, o.find, ...(o.marks ?? [])].join(' '));
  return typed.split(/\s+/).every((word) => all.includes(word));
};

function List({ box, onClose, ...p }: SelectBoxProps & { box: RefObject<HTMLButtonElement | null>; onClose: () => void }) {
  const { value, search, free, words, options, first: ways } = p, id = useId(), phone = usePhone() || p.place === 'sheet' || __TABLET__;
  const field = useRef<HTMLInputElement>(null), list = useRef<HTMLDivElement>(null), asked = useRef(0), said = useRef({ text: '', at: 0 });
  const [text, setText] = useState(''), [wrong, setWrong] = useState<string | null>(null), [count, setCount] = useState('');
  const [found, setFound] = useState<{ of: string; rows: readonly SelectOption[] | null }>({ of: '', rows: options });
  const typed = plain(text), asks = search?.onSearch, ask = useRef(asks);
  ask.current = asks;

  useEffect(() => {
    if (!ask.current) return;
    // Every answer but the one to the newest question is late, in whatever order they come.
    const mine = ++asked.current;
    if (!typed) return;
    const tell = (rows: readonly SelectOption[] | null) => { if (mine === asked.current) setFound({ of: typed, rows }); };
    const timer = setTimeout(() => { ask.current!(text.trim()).then(tell, () => tell(null)); }, ASK);
    return () => clearTimeout(timer);
  }, [typed]);
  useEffect(() => () => { asked.current = -1; }, []);

  const answered = !asks || !typed || found.of === typed, missed = Boolean(asks && typed && answered && !found.rows);
  // While an answer is on its way its text may only have grown: rows of another text go at once, or a press takes one of them.
  const near = answered || (found.of !== '' && typed.startsWith(found.of));
  const all = !typed ? options : asks ? (near && found.rows) || [] : options.filter((o) => fits(o, typed));
  // The choice itself, when it is not among the rows.
  const now = !typed && !p.loading && !p.failed && value && !options.slice(0, MOST).some((o) => o.id === value.id) ? { id: 'now', text: value.text, second: p.short ? undefined : value.second } : undefined;
  const rows = all.slice(0, MOST), waits = p.loading || (!answered && !rows.length);
  const open = all.filter((o) => o.disabled === undefined);
  // What Enter takes: what is written in full, else the first row; never a row of an older text, and nothing before a letter is typed.
  const whole = typed && answered ? open.find((o) => !o.byPress && (plain(o.text) === typed || plain(o.id) === typed)) : undefined;
  const aim = whole ?? (typed && answered && !free ? open[0] : undefined);

  useEffect(() => {
    setCount('');
    if (!typed || !answered || missed) return;
    const timer = setTimeout(() => setCount(all.length ? words.count(all.length) : words.none), COUNT);
    return () => clearTimeout(timer);
  }, [typed, answered, missed, all.length]);
  useLayoutEffect(() => {
    // The row that had the focus is gone.
    if (document.activeElement === document.body) (field.current ?? list.current)?.focus({ preventScroll: true });
  });

  const pick = (o: SelectOption) => {
    if (o.disabled) return;
    onClose();
    if (o.id !== value?.id) p.onPick(o.id);
  };
  // The rows that come first are seen at once.
  const lead = (id: string) => { ways?.onPress(id); if (list.current) list.current.scrollTop = 0; };
  const enter = () => {
    if (aim) return pick(aim);
    if (!free || !typed) return;
    const why = free.check(text.trim());
    setWrong(why);
    if (why !== null) return;
    onClose();
    free.onTake(text.trim());
  };
  const keys = (e: KeyboardEvent<HTMLElement>) => {
    if (e.nativeEvent.isComposing) return;
    const every = [...list.current?.querySelectorAll<HTMLElement>(OPEN) ?? []], upwards = [...every].reverse(), here = e.target as HTMLElement;
    const go = (to: HTMLElement | null | undefined) => { e.preventDefault(); to?.focus(); };
    if (here === field.current) {
      if (e.key === 'ArrowDown') go(every[0]);
      else if (e.key === 'Enter') { e.preventDefault(); if (!e.repeat) enter(); }
      return;
    }
    const onRow = here.getAttribute('role') === 'option';
    if (!onRow && here !== list.current) return;
    if (e.key === 'ArrowDown') go(onRow ? every.find((one) => here.compareDocumentPosition(one) & 4) : every[0]);
    else if (e.key === 'ArrowUp') go(upwards.find((one) => here.compareDocumentPosition(one) & 2) ?? field.current);
    else if (e.key === 'Home') go(every[0]);
    else if (e.key === 'End') go(upwards[0]);
    // The key that opened the list is still down.
    else if (e.repeat && (e.key === 'Enter' || e.key === ' ')) e.preventDefault();
    else if (e.key.length === 1 && e.key !== ' ' && !e.ctrlKey && !e.altKey && !e.metaKey) {
      // The letter itself goes into the field.
      if (field.current) return field.current.focus();
      const late = e.timeStamp - said.current.at > 700;
      said.current = { text: (late ? '' : said.current.text) + e.key.toLowerCase(), at: e.timeStamp };
      go(every.find((one) => one.querySelector('.wl-select-box__text')!.textContent!.toLowerCase().startsWith(said.current.text)));
    }
  };
  const first = () => {
    const at = list.current, chosen = at?.querySelector<HTMLElement>('[aria-selected="true"]');
    if (at && chosen) {
      const row = chosen.getBoundingClientRect(), whole = at.getBoundingClientRect();
      at.scrollTop += row.top - whole.top - (whole.height - row.height) / 2;
    }
    return (phone ? undefined : field.current) ?? chosen ?? at?.querySelector<HTMLElement>(OPEN) ?? field.current;
  };

  const row = (o: SelectOption, chosen: boolean, lead: boolean, press: () => void): ReactNode => {
    const signed = Boolean(o.icon || o.app || o.swatch), check = <span className="wl-select-box__check">{chosen && <Icon name="check" size={18} />}</span>;
    const note = o.disabled && plain(o.disabled) === plain(o.group ?? '') ? o.note : o.disabled ?? o.note;
    return (
      <button type="button" key={o.id} id={`${id}-${o.id}`} className={`wl-select-box__option${signed ? ' wl-select-box__option--sign' : ''}`} role="option" tabIndex={chosen || lead ? 0 : -1}
        aria-selected={chosen} aria-disabled={o.disabled ? true : undefined} data-at={o === aim || undefined} data-press={p.press} onClick={press}>
        {signed ? drawn(o) : check}
        <span className="wl-select-box__words">
          <span className="wl-select-box__text">{o.text}</span>
          {o.second && <> <span className="wl-select-box__more">{o.second}</span></>}
        </span>
        {' '}
        {note && <span className="wl-select-box__note" data-v={p.wire?.notes}>{note}</span>}
        {o.marks?.map((mark, i) => <span className="wl-select-box__mark" data-v={p.wire?.marks} key={i}>{i > 0 && ' '}{mark}</span>)}
        {signed && chosen && check}
      </button>
    );
  };
  const has = rows.some((o) => o.id === value?.id);
  const lines = rows.map((o, i) => [o.group && o.group !== rows[i - 1]?.group && <p key={`group ${o.group}`} className="wl-select-box__group" role="presentation">{o.group}</p>, row(o, o.id === value?.id, o === open[0] && !has && !now, () => pick(o))]);
  const say = p.failed?.text ?? (missed ? search!.failed : undefined);
  const none = !say && !waits && !rows.length && !now ? (typed ? words.none : p.empty ?? words.none) : undefined;
  return (
    <Popover anchor={box} open onClose={onClose} title={p.label} close={words.close} narrow={p.short} list sheet={p.place === 'sheet'} first={first}>
      <div className={`wl-select-box__panel${p.short ? ' wl-select-box__panel--short' : ''}`} onKeyDown={keys}>
        {p.explain && <p className="wl-select-box__explain" id={`${id}explain`}>{p.explain}</p>}
        {search && (
          <div className="wl-select-box__search">
            <Icon name="search" />
            <input className="wl-select-box__typed" ref={field} type="text" autoComplete="off" autoCapitalize="off" spellCheck={false} placeholder={search.hint} aria-label={search.hint} data-press={search.press}
              aria-controls={`${id}list`} aria-activedescendant={aim && rows.includes(aim) ? `${id}-${aim.id}` : undefined} aria-invalid={wrong !== null || undefined} aria-describedby={wrong !== null ? `${id}wrong` : undefined}
              value={text} onChange={(e) => { setText(e.target.value); setWrong(null); }} />
          </div>
        )}
        <span className="wl-select-box__error" id={`${id}wrong`} role="status">{wrong}</span>
        {ways && ways.ways.length > 0 && (
          <div className="wl-select-box__first" role="group" aria-label={ways.label}>
            <span aria-hidden="true">{ways.label}</span>
            {ways.ways.map((w) => <button type="button" className="wl-select-box__way" key={w.id} aria-pressed={w.on} aria-label={w.name} data-press={w.press} onClick={() => lead(w.id)}>{w.on && <Icon name="check" size={18} />}{w.text}</button>)}
          </div>
        )}
        {waits && <p className="wl-select-box__state" role="status"><WorkingRing icon="search" work />{words.reading}</p>}
        {!p.loading && say && <div className="wl-select-box__state"><span role="status">{say}</span>{p.failed && <Button kind="link" press={p.failed.press} onPress={() => { if (p.failed!.leaves) onClose(); p.failed!.onAgain(); }}>{p.failed.again}</Button>}</div>}
        {none && <p className="wl-select-box__state">{none}</p>}
        <div className="wl-select-box__list" ref={list} id={`${id}list`} role="listbox" tabIndex={-1} data-scroll="" aria-label={p.label} aria-describedby={p.explain ? `${id}explain` : undefined} aria-busy={!answered || undefined}>
          {now && row(now, true, false, onClose)}
          {!p.loading && !p.failed && lines}
        </div>
        {all.length > MOST && !p.loading && !p.failed && <p className="wl-select-box__state">{words.most}</p>}
        {p.again && !p.loading && !p.failed && (p.again.said || p.again.text) && <div className="wl-select-box__state wl-select-box__read">{p.again.said && <span>{p.again.said}</span>}{p.again.text && <Button kind="link" press={p.again.press} name={p.again.name} onPress={p.again.onAgain}>{p.again.text}</Button>}</div>}
        <span className="wl-said" role="status">{count}</span>
      </div>
    </Popover>
  );
}

/** A box that shows the choice, and opens the full list. In a Row it has the row's name. */
export function SelectBox(props: SelectBoxProps) {
  const { label, value, placeholder, need = false, disabled = false, chosen, press, wire, words, onOpen } = props, reads = props.loading && !value;
  const box = useRef<HTMLButtonElement>(null), [open, setOpen] = useState(false), row = useContext(RowName), id = useId(), sign = reads ? <WorkingRing icon="search" work /> : drawn(props);
  const up = open && !disabled;
  useEffect(() => { if (disabled) setOpen(false); }, [disabled]);
  const told = useRef(onOpen);
  told.current = onOpen;
  useLayoutEffect(() => told.current?.(up), [up]);
  return (
    <>
      <button type="button" ref={box} className={['wl-select-box', sign && 'wl-select-box--sign', row && 'wl-select-box--small'].filter(Boolean).join(' ')} data-press={press} data-need={need || undefined} data-chosen={chosen}
        disabled={disabled} aria-haspopup="listbox" aria-expanded={up} aria-labelledby={row ? `${row.label} ${id}` : undefined} aria-describedby={row?.notes}
        onClick={() => setOpen(true)} onKeyDown={(e) => { if (e.key === 'ArrowDown') { e.preventDefault(); setOpen(true); } }}>
        {sign}
        <span className="wl-select-box__words">
          {!row && <><span className="wl-select-box__label" data-align="label">{label}</span>{' '}</>}
          <span className="wl-select-box__value" id={id} data-v={wire?.value}>
            {value?.text ?? (reads ? words.reading : placeholder)}
            {value?.unit && <span className="wl-select-box__unit">{value.unit}</span>}
            {value?.second && <> <span className="wl-select-box__second" data-keep={value.keep || undefined}>{value.second}</span></>}
          </span>
        </span>
        <span className="wl-select-box__arrow"><Icon name="chevron-down" /></span>
      </button>
      {up && <List {...props} box={box} onClose={() => setOpen(false)} />}
    </>
  );
}

/** The px a letter and the air around an option take in a line, a little more than they need. */
const LETTER = 8.15, OPTION_AIR = 17;
/** All options beside each other where one line has room for them, else a box with its list. */
export function LineOrBox(props: SelectBoxProps & { onPick: (id: string) => void }) {
  const { options, label, value, press, onPick } = props, [place, width] = useWidth<HTMLDivElement>();
  const room = options.reduce((sum, { text }) => sum + text.length * LETTER + OPTION_AIR, 0);
  return (
    <div ref={place}>
      {width !== null && width >= room
        ? <><div className="wl-choice__label" aria-hidden="true">{label}</div><ChoiceLine options={options.map(({ id, text }) => ({ id, text }))} value={value?.id ?? null} label={label} press={press} onPick={onPick} /></>
        : <div className="wl-select-box__alone"><SelectBox {...props} /></div>}
    </div>
  );
}
