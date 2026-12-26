import { useState, type ReactNode } from 'react';
import { AppIcon } from '../base/AppIcon.tsx';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { QrCode } from '../data/QrCode.tsx';
import { WindowsNote, type WindowsNoteProps } from '../data/WindowsNote.tsx';
import { Choice, type ChoiceProps } from './Choice.tsx';
import { PictureChoice, type Picture } from './PictureChoice.tsx';
import { PinForm, type PinPart } from './PinForm.tsx';
import { Row } from './Row.tsx';
import { SelectBox } from './SelectBox.tsx';
import { Slider } from './Slider.tsx';
import { Switch } from './Switch.tsx';
import { TextField } from './TextField.tsx';

/** A press, with what the page needs to make it. `name`: what a screen reader says in place of the text. `opens`: whether what it opens is open. */
export interface SettingPress { press: string; args: Record<string, unknown>; text: string; name?: string; opens?: boolean }
export type SettingControl =
  | { kind: 'switch'; press: string; args: Record<string, unknown>; name: string; on: boolean }
  | ({ kind: 'button'; quiet?: boolean } & SettingPress)
  /** `check` gives what is sent, or why it is not. */
  | { kind: 'field'; press: string; args: Record<string, unknown>; type: 'text' | 'number' | 'secret'; value: string; hint?: string; /** So many signs at most. */ most?: number; text: string; name: string; check?: (typed: string) => { value: string | number } | { says: string } }
  | { kind: 'box'; press: string; args: Record<string, unknown>; value: string | null; hint: string; /** What the choice changes, over the list. */ explain?: string; options: readonly { id: string; text: string; swatch?: string }[]; close: string; none: string }
  | { kind: 'choice'; press: string; args: Record<string, unknown>; value: string; options: ChoiceProps['options'] }
  /** `limit`: the id of its highest value in the wiring. `closed`: it stands at its end and can't be moved. */
  | { kind: 'slider'; press: string; args: Record<string, unknown>; value: number; min: number; max: number; step?: number; unit: string; limit?: string; closed?: boolean };

/** One picture out of several, and what brings a new one or takes one away. */
export interface SettingPictures {
  press: string; label: string; value: string; options: readonly Picture[];
  add?: { text: string; press: string; busy?: boolean };
  full?: string;
  remove?: { text: string; press: string };
  /** The one that is being chosen or taken away. */
  busy?: string;
  /** What can be read under them. */
  note?: string;
}

/** A page outside. `press`: its id in the maps, where it is not the link of the steps. */
export interface SettingLink { url: string; words: string; press?: string }

export interface Setting {
  /** Its own on the page. The label can take the focus under it. */
  key: string;
  label: string;
  sign?: { icon: string } | { app: string };
  detail?: string;
  state?: string;
  tone?: 'caution';
  links?: readonly SettingPress[];
  note?: string;
  /** A second line under the note. */
  more?: string;
  version?: string;
  wide?: boolean;
  still?: boolean;
  /** The id of its value in the wiring. */
  wire?: string;
  control?: SettingControl;
  /** Steps that are read, not set: a press that opens them, and a link to where they are done. */
  steps?: { press: SettingPress; list: readonly string[]; cant: string; link: { url: string; words: string } | null };
  /** In place of a row: the fields of a PIN; an address for a phone's camera; pages outside; a paragraph; what Windows shows. */
  pins?: PinPart;
  code?: { text: string; label: string };
  outs?: readonly SettingLink[];
  pictures?: SettingPictures;
  text?: string;
  /** It is changed somewhere else: a sign stands in the place of its control, and this is the sign's word. With `text` it is the line that tells what the sign is. */
  elsewhere?: string;
  samples?: readonly WindowsNoteProps[];
  /** The rows that are open under it. */
  under?: readonly Setting[];
}

export interface SettingRowsProps {
  rows: readonly Setting[];
  /** The rows whose change is being saved, by their key. */
  busy?: ReadonlySet<string>;
  /** Why a change was not made, at its row. */
  said?: { key: string; text: string } | null;
  /** The row that was saved last, and the one whose change was taken back: what was typed there stays. */
  done?: string | null;
  kept?: string | null;
  words: { saving: string; saved: string };
  onPress: (key: string, press: string, args: Record<string, unknown>, value?: string | number | boolean) => void;
  /** Every value a slider has on its way. What it is let go at is a press. */
  onMove?: (key: string, value: number) => void;
  /** What was typed into the fields of a PIN, in their order. It is handed on once and kept nowhere. */
  onPins?: (key: string, press: string, typed: readonly string[]) => void;
  /** A link to a page outside, where the page draws it another way. */
  link?: (link: SettingLink, args: Record<string, unknown>) => ReactNode;
  /** The ids of the values in the wiring: the switch and the versions of a row. */
  wires?: { control: string; version: string };
}

type Of<Kind extends SettingControl['kind']> = Extract<SettingControl, { kind: Kind }>;
type One = Omit<SettingRowsProps, 'rows'> & { row: Setting };

function Field({ row, control, busy, kept, said, done, words, onPress }: One & { control: Of<'field'> }) {
  const [wrong, setWrong] = useState<string | null>(null), works = busy?.has(row.key) ?? false, told = said?.key === row.key ? said.text : undefined;
  return (
    <TextField kind={control.type} value={control.value} hint={control.hint} most={control.most} press={control.press} save={{ text: control.text, name: control.name }} busy={works} once kept={kept === row.key}
      error={wrong ?? told} note={works ? words.saving : done === row.key && !wrong ? words.saved : undefined} disabled={row.still} onType={() => setWrong(null)}
      onSave={(typed) => {
        const now = control.check?.(typed) ?? { value: typed };
        if ('says' in now) return setWrong(now.says);
        setWrong(null);
        onPress(row.key, control.press, control.args, now.value);
      }} />
  );
}

function Control(p: One & { control: SettingControl }) {
  const { row, control, busy, onPress, onMove, words, wires } = p, works = busy?.has(row.key) ?? false;
  switch (control.kind) {
    case 'switch': {
      const drawn = <Switch on={control.on} press={control.press} label={control.name} busy={works} note={works ? words.saving : undefined} disabled={row.still} onPress={(on) => onPress(row.key, control.press, control.args, on)} />;
      return wires ? <span className="wl-setting-rows__switch" data-v={wires.control}>{drawn}</span> : drawn;
    }
    case 'button': return <Button kind={control.quiet ? 'quiet' : 'link'} press={control.press} name={control.name} opens={control.opens} busy={works} disabled={row.still} onPress={() => onPress(row.key, control.press, control.args)}>{control.text}</Button>;
    case 'field': return <Field {...p} control={control} />;
    case 'box': {
      const now = control.options.find((o) => o.id === control.value);
      return <SelectBox label={row.label} value={now && { id: now.id, text: now.text }} swatch={now?.swatch} placeholder={control.hint} explain={control.explain} options={control.options} words={{ close: control.close, reading: words.saving, none: control.none, most: '', count: String }}
        press={control.press} disabled={row.still || works} onPick={(id) => onPress(row.key, control.press, control.args, id)} />;
    }
    case 'choice': return <Choice options={control.options} value={control.value} press={control.press} busy={works} disabled={row.still} onPick={(id) => onPress(row.key, control.press, control.args, id)} />;
    case 'slider': {
      const drawn = <Slider value={control.value} min={control.min} max={control.max} step={control.step} unit={control.unit} press={control.press} busy={works} disabled={row.still || control.closed}
        onMove={(value) => onMove?.(row.key, value)} onSet={(value) => onPress(row.key, control.press, control.args, value)} />;
      return control.limit ? <span className="wl-setting-rows__switch" data-v={control.limit}>{drawn}</span> : drawn;
    }
  }
}

function Steps({ row: { key }, steps: { press, list, cant, link }, onPress, link: other }: One & { steps: NonNullable<Setting['steps']> }) {
  return (
    <li className="wl-setting-rows__steps">
      <Button kind="link" press={press.press} name={press.name} opens={press.opens} onPress={() => onPress(key, press.press, press.args)}>{press.text}</Button>
      {press.opens && (
        <div>
          <ol className="wl-setting-rows__list">{list.map((one) => <li className="wl-setting-rows__step" key={one}>{one}</li>)}</ol>
          {link && other?.(link, press.args)}
          <p className="wl-setting-rows__step">{cant}</p>
        </div>
      )}
    </li>
  );
}

/** The sign of a row that is changed somewhere else. The same in the line that tells what it is. */
const Elsewhere = ({ label }: { label?: string }) => <span className="wl-setting-rows__sign"><Icon name="monitor" label={label} /></span>;

/** What stands between the rows and has no control of a row. */
function Part({ row, busy, said, onPins, onPress, link: other }: One) {
  const { key, pins, code, outs, pictures, text, samples } = row;
  return (
    <li className="wl-setting-rows__part" id={key} data-v={row.wire}>
      {/* Another question is another form: what was typed for one is never in the next. */}
      {pins && <PinForm key={pins.press} {...pins} busy={busy?.has(key)} says={said?.key === key ? said.text : undefined} onDone={(typed) => onPins?.(key, pins.press, typed)} />}
      {code && <QrCode text={code.text} label={code.label} />}
      {outs && <span className="wl-setting-rows__outs">{outs.map((one) => <span key={one.url}>{other?.(one, {})}</span>)}</span>}
      {pictures && (
        <>
          <PictureChoice options={pictures.options} value={pictures.value} label={pictures.label} press={pictures.press} busy={pictures.busy} full={pictures.full} disabled={row.still} onPick={(id) => onPress(key, pictures.press, {}, id)}
            add={pictures.add && { ...pictures.add, onAdd: () => onPress(key, pictures.add!.press, {}) }} remove={pictures.remove && { ...pictures.remove, onRemove: (id) => onPress(key, pictures.remove!.press, { id }) }} />
          <p className="wl-setting-rows__words" role="status">{pictures.note}</p>
          <p className="wl-row__note" role="status" data-tone="caution">{said?.key === key ? said.text : undefined}</p>
        </>
      )}
      {text && <p className="wl-setting-rows__words">{text}</p>}
      {samples && <span className="wl-setting-rows__samples">{samples.map((one) => <WindowsNote key={one.title} {...one} />)}</span>}
    </li>
  );
}

function One(p: One) {
  const { row, said, busy, onPress, wires } = p, { control, under } = row, version = (text: string | undefined) => (text && wires ? <span data-v={wires.version}>{text}</span> : text);
  if (row.text && row.elsewhere) return <li className="wl-setting-rows__over" id={row.key}><Elsewhere /><p>{row.text}</p></li>;
  if (row.steps) return <Steps {...p} steps={row.steps} />;
  if (row.pins || row.code || row.outs || row.pictures || row.text || row.samples) return <Part {...p} />;
  // A field says by itself why it was refused.
  const says = said?.key === row.key && control?.kind !== 'field' ? said.text : undefined;
  return (
    <Row at={row.key} label={row.label} sign={row.sign && ('app' in row.sign ? <AppIcon id={row.sign.app} /> : <Icon name={row.sign.icon} />)} detail={version(row.detail)} state={row.state} tone={row.tone} version={version(row.version)}
      leads={row.links?.length ? row.links.map((l) => <Button key={l.press + l.text} kind="link" beside press={l.press} name={l.name} opens={l.opens} disabled={busy?.has(row.key) && l.opens === undefined} onPress={() => onPress(row.key, l.press, l.args)}>{l.text}</Button>) : undefined}
      note={row.note} consequence={row.more} says={says} wide={row.wide} wire={row.wire}
      under={under?.length ? <SettingRows {...p} rows={under} wires={undefined} /> : undefined}>
      {control ? <Control {...p} control={control} /> : row.elsewhere && <Elsewhere label={row.elsewhere} />}
    </Row>
  );
}

/** Settings drawn from what the page says of each: the label, its one control, and the rows that open under it. */
export function SettingRows({ rows, ...rest }: SettingRowsProps) {
  return <>{rows.map((row) => <One key={row.key} {...rest} row={row} />)}</>;
}
