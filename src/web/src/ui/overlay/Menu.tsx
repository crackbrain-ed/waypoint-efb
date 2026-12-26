import { useRef } from 'react';
import { Icon } from '../base/Icon.tsx';
import { along } from '../lib/arrows.ts';

export type MenuItem = {
  icon: string;
  text: string;
  press: string;
  /** Under the text: why it can't be pressed now, or what it is about. */
  note?: string;
  disabled?: boolean;
  /** It leaves wayPoint: its sign, with these words for who can't see it. */
  outside?: string;
} & ({ onPress: () => void } | { href: string });

export interface MenuProps {
  label: string;
  items: readonly MenuItem[];
  /** Closes the panel it stands in, before the item does its work. */
  onClose: () => void;
}

/** A short list of presses, in a Popover. The arrows go along it, past the end to the start; a letter goes to the item that starts with it. */
export function Menu({ label, items, onClose }: MenuProps) {
  const list = useRef<HTMLDivElement>(null), all = '[role="menuitem"]';
  const inside = ({ icon, text, note, outside }: MenuItem) => (
    <>
      <Icon name={icon} />
      <span>{text}{note && <span className="wl-menu__note">{note}</span>}</span>
      {outside && <Icon name="external" size={18} label={outside} />}
    </>
  );
  return (
    <div className="wl-menu" ref={list} role="menu" aria-label={label} onKeyDown={(e) => {
      if (along(e, all) || e.key.length !== 1 || e.key === ' ' || e.ctrlKey || e.altKey || e.metaKey) return;
      const said = e.key.toLowerCase();
      [...list.current!.querySelectorAll<HTMLElement>(all)].find((one) => one.textContent!.toLowerCase().startsWith(said))?.focus();
    }}>
      {items.map((item, i) => {
        const common = { className: 'wl-menu__item', role: 'menuitem', tabIndex: -1, 'data-press': item.press, 'data-first': i === 0 || undefined } as const;
        // Only an address of the web, and in the tablet nothing follows a link.
        if ('href' in item) return !__TABLET__ && /^https:\/\//i.test(item.href) && <a key={`${item.press} ${item.text}`} {...common} href={item.href} target="_blank" rel="noreferrer" onClick={onClose}>{inside(item)}</a>;
        return (
          <button type="button" key={`${item.press} ${item.text}`} {...common} aria-disabled={item.disabled || undefined} onClick={() => {
            if (item.disabled) return;
            onClose();
            item.onPress();
          }}>{inside(item)}</button>
        );
      })}
    </div>
  );
}
