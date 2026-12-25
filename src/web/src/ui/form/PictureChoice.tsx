import { useState, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { along } from '../lib/arrows.ts';
import { ownPicture } from '../lib/ownPicture.ts';
import { SkyGround, type SkyGroundProps } from '../shell/SkyGround.tsx';
import { useName } from './rowName.ts';

export interface Picture {
  id: string;
  name: string;
  /** An address of wayPoint's own, or a picture the page holds. Any other is not asked for. */
  src?: string;
  /** The sign of a choice that is no picture file. */
  icon?: string;
  /** The sky, drawn as behind the page. Null: the flat ground. */
  sky?: Pick<SkyGroundProps, 'colors' | 'ground'> | null;
  /** It is still being read: the ring, and it can't be chosen yet. */
  loading?: boolean;
  removable?: boolean;
}

export interface PictureChoiceProps {
  options: readonly Picture[];
  value: string | null;
  label?: string;
  press: string;
  onPick: (id: string) => void;
  /** The place behind the last picture that brings a new one. */
  add?: { text: string; press: string; onAdd: () => void; busy?: boolean; disabled?: boolean };
  /** The words in that place when there is no room for another. */
  full?: string;
  /** For the options that are `removable`. The name of the picture is said with it. */
  remove?: { text: string; press: string; onRemove: (id: string) => void };
  /** The id of the picture that is being chosen or taken away: the ring turns on it, and no press does anything. The focus stays. */
  busy?: string;
  disabled?: boolean;
}

const Name = ({ children }: { children: ReactNode }) => <span className="wl-picture-choice__name">{children}</span>;

function Tile({ picture: { name, src, icon, sky, loading }, chosen, busy }: { picture: Picture; chosen: boolean; busy: boolean }) {
  const [failed, setFailed] = useState(false);
  // A picture that can't be shown: its name stands on the flat ground.
  const flat = !loading && src !== undefined && (failed || !ownPicture(src));
  return (
    <>
      <span className="wl-picture-choice__picture">
        {sky !== undefined && <span className="wl-picture-choice__sky"><SkyGround {...sky} /></span>}
        {loading ? <WorkingRing icon="image" work /> : flat ? <Name>{name}</Name>
          : src !== undefined ? <img className="wl-picture-choice__image" src={src} alt="" onError={() => setFailed(true)} /> : icon && <Icon name={icon} />}
        {busy && !loading && <span className="wl-picture-choice__work"><WorkingRing icon="hourglass" work /></span>}
        {chosen && <span className="wl-picture-choice__check"><Icon name="check" size={18} /></span>}
      </span>
      {!flat && <Name>{name}</Name>}
    </>
  );
}

/** One picture out of several. The arrows look along them, Space or Enter takes one. */
export function PictureChoice({ options, value, label, press, onPick, add, full, remove, busy, disabled = false }: PictureChoiceProps) {
  const [at, setAt] = useState<string | null>(null);
  const closed = busy !== undefined;
  const can = (o: Picture) => !o.loading;
  const entry = options.find((o) => o.id === at && can(o)) ?? options.find((o) => o.id === value && can(o)) ?? options.find(can);
  return (
    <div className="wl-picture-choice" role="radiogroup" {...useName(label)} aria-busy={closed || undefined} aria-disabled={disabled || undefined} onKeyDown={(e) => { along(e, '[role="radio"]'); }}>
      {options.map((o) => (
        <div className="wl-picture-choice__place" role="none" key={o.id}>
          <button type="button" className="wl-picture-choice__option" role="radio" value={o.id} aria-checked={o.id === value} aria-busy={o.loading || o.id === busy || undefined} tabIndex={o === entry ? 0 : -1}
            data-press={press} disabled={disabled || o.loading} onFocus={() => setAt(o.id)} onBlur={() => setAt(null)} onClick={() => { if (!closed && o.id !== value) onPick(o.id); }}>
            <Tile key={o.src} picture={o} chosen={o.id === value} busy={o.id === busy} />
          </button>
          {remove && o.removable && !o.loading && <Button kind="link" press={remove.press} disabled={disabled} onPress={() => { if (!closed) remove.onRemove(o.id); }}>{remove.text}<span className="wl-said"> {o.name}</span></Button>}
        </div>
      ))}
      {full !== undefined ? <p className="wl-picture-choice__place"><span className="wl-picture-choice__picture"><Name>{full}</Name></span></p>
        : add && (
          <button type="button" className="wl-picture-choice__option" data-press={add.press} disabled={disabled || add.disabled} aria-busy={add.busy || undefined} onClick={() => { if (!closed && !add.busy) add.onAdd(); }}>
            <span className="wl-picture-choice__picture">{add.busy ? <WorkingRing icon="image" work /> : <Icon name="plus" />}</span>
            <Name>{add.text}</Name>
          </button>
        )}
    </div>
  );
}
