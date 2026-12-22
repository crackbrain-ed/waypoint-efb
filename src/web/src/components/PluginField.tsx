// One piece for each kind of setting a plugin can declare. All of it is drawn from the catalogue, as text, and each posts to the
// route the catalogue names. No plugin is named here.
import { useState, type KeyboardEvent, type ReactNode } from 'react';
import { doesIt, findOf, noteOf, siteOf, stepOf } from '../pluginNotes.ts';
import { readingWords } from '../reading.ts';
import type { Plugin, PluginRoute, PluginSetting, SessionSite, SessionState, SetupView } from '../state.ts';
import { FindHelp } from './FindHelp.tsx';
import { Icon } from './Icon.tsx';
import { PcRow } from './PcOnly.tsx';
import { Status } from './Reading.tsx';
import { Select } from './Select.tsx';
import { SwitchRow } from './SwitchRow.tsx';

const ON_THE_PC = 'Change this on the PC.';

/** What the rows need of the page. */
export interface PluginPage {
  view: SetupView;
  busy: boolean;
  /** wayPoint isn't answering: nobody knows whether a look still runs. */
  lost: boolean;
  sessions?: Partial<Record<SessionSite, SessionState>>;
  /** Posts to a catalogue's route. True once it is saved and the page shows it; `refused` gets the words of a refusal. */
  save: (route: PluginRoute, value: string | number | boolean | null, refused?: (words: string) => void) => Promise<boolean>;
  signIn: (site: SessionSite) => void;
  /** Goes where an info's link leads; null for a link that leads nowhere. */
  follow: (link: string, from: Plugin) => (() => void) | null;
  /** What stands under an account field, by the setup step the field posts to. */
  under: Record<string, ReactNode>;
}

interface Piece { plugin: Plugin; setting: PluginSetting; page: PluginPage; refused?: boolean; onSaved?: () => void }

/** A field with its presses and the one line under it: the error in the place of the help. */
function Field({ id, label, help, error, input, children }: {
  id: string; label: string; help?: string; error: string | null; input: (described: { 'aria-invalid'?: true; 'aria-describedby'?: string }) => ReactNode; children: ReactNode;
}) {
  return (
    <div className="wp-field">
      <label className="wp-field__label" htmlFor={id}>{label}</label>
      <div className="wp-field__row">
        {input({ 'aria-invalid': error ? true : undefined, 'aria-describedby': error ? `${id}-bad` : help ? `${id}-help` : undefined })}
        {children}
      </div>
      {error ? <p className="wp-field__error" id={`${id}-bad`} role="alert"><Icon name="mismatch" />{error}</p>
        : help && <p className="wp-field__help" id={`${id}-help`}>{help}</p>}
    </div>
  );
}

/** A setting this page may not change from where it is: what is set, and where to change it. */
function OnThePc({ setting, says }: { setting: PluginSetting; says?: string }) {
  return (
    <div className="wp-field">
      <span className="wp-field__label">{setting.label}</span>
      <p className="wp-field__help">{[says, ON_THE_PC].filter(Boolean).join(' ')}</p>
    </div>
  );
}

const SaveButton = ({ label, primary, disabled, save }: { label: string; primary: boolean; disabled: boolean; save: () => void }) => (
  <button type="button" className={primary ? 'wp-button wp-button--primary' : 'wp-button'} aria-label={`Save: ${label}`} disabled={disabled} onClick={save}>Save</button>
);

const onEnter = (run: () => void) => (e: KeyboardEvent) => { if (e.key === 'Enter') run(); };

const fieldId = ({ plugin, setting }: Piece) => `plugin-${plugin.id}-${setting.key}`;
const keepsText = { autoComplete: 'off', autoCapitalize: 'off', spellCheck: false };

/** Text or a number the pilot types: kept while it is refused, gone from the state once it is saved. */
function useTyped({ setting, page }: Piece, value: (typed: string) => string | number) {
  const [typed, setTyped] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const shown = typed ?? String(setting.value ?? '');
  const send = async () => {
    const text = shown.trim();
    if (page.busy || !setting.save || !text) return;
    const bad = noteOf(setting).bad?.(text) ?? null;
    setError(bad);
    if (bad) return;
    if (await page.save(setting.save, value(text), setError)) setTyped(null);
  };
  return { shown, error, send: () => void send(), type: (next: string) => { setError(null); setTyped(next); } };
}

/** An identifier or an address of the pilot's: a piece of its own, with its help and what belongs under it. */
function AccountField(piece: Piece) {
  const { plugin, setting, page } = piece;
  const { shown, error, send, type } = useTyped(piece, (text) => text);
  const note = noteOf(setting);
  const id = fieldId(piece), find = findOf(plugin.id);
  const missing = !setting.value;
  // What a plugin that failed said before is not today's: the help stands in its place.
  const said = plugin.state === 'failed' ? undefined : note.help?.(page.view);
  return (
    <>
      {setting.canChange ? <>
        <Field id={id} label={setting.label} help={said ?? setting.help} error={error}
          input={(described) => <input className="wp-input" id={id} type="text" inputMode={note.numeric ? 'numeric' : undefined} value={shown} placeholder={note.placeholder} {...keepsText} {...described}
            onChange={(e) => type(e.target.value)} onKeyDown={onEnter(send)} />}>
          <SaveButton label={setting.label} primary={missing} disabled={page.busy} save={send} />
        </Field>
        {find && <FindHelp id={find} />}
      </> : <OnThePc setting={setting} says={missing ? undefined : `${setting.value}.`} />}
      {!missing && page.under[stepOf(setting.save) ?? '']}
    </>
  );
}

function NumberField(piece: Piece) {
  const { setting, page } = piece;
  const { shown, error, send, type } = useTyped(piece, Number);
  const note = noteOf(setting);
  const id = fieldId(piece);
  const after = note.after?.(page.view);
  return (
    <>
      {setting.canChange ? (
        <Field id={id} label={setting.label} help={note.help?.(page.view) ?? setting.help} error={error}
          input={(described) => <input className="wp-input" id={id} type="text" inputMode="numeric" value={shown} {...keepsText} {...described}
            onChange={(e) => type(e.target.value)} onKeyDown={onEnter(send)} />}>
          <SaveButton label={setting.label} primary={false} disabled={page.busy} save={send} />
        </Field>
      ) : <OnThePc setting={setting} says={setting.value === undefined ? undefined : `${setting.value}.`} />}
      {after && <p className="wp-conn__quiet">{after}</p>}
    </>
  );
}

/** A key: typed here and sent once. The page never gets it back, and what was typed is gone from it with the press. */
function SecretField(piece: Piece) {
  const { plugin, setting, page, refused, onSaved } = piece;
  const [typed, setTyped] = useState('');
  const [error, setError] = useState<string | null>(null);
  const has = setting.value === 'set';
  const saved = !has ? null : setting.ending ? `Saved, ends in ${setting.ending}.` : 'Saved.';
  // The program takes the tablet for the PC: here the page itself leaves a key to the PC.
  if (__TABLET__) return <PcRow icon="lock" title={setting.label} />;
  if (!setting.canChange) return <OnThePc setting={setting} says={saved ?? undefined} />;
  const send = async (route: PluginRoute | undefined, value: string | null) => {
    if (page.busy || !route) return;
    setTyped('');
    setError(null);
    if (await page.save(route, value, setError)) onSaved?.();
  };
  const save = () => { if (typed.trim()) void send(setting.save, typed); };
  const id = fieldId(piece), find = findOf(plugin.id);
  return (
    <>
      <Field id={id} label={setting.label} help={[saved, (has && refused && noteOf(setting).refused) || setting.help].filter(Boolean).join(' ')} error={error}
        input={(described) => <input className="wp-input" id={id} type="password" value={typed} {...keepsText} {...described}
          onChange={(e) => { setError(null); setTyped(e.target.value); }} onKeyDown={onEnter(save)} />}>
        <SaveButton label={setting.label} primary={!has} disabled={page.busy || !typed.trim()} save={save} />
        {setting.remove && <button type="button" className="wp-button wp-button--ghost" aria-label={`Remove: ${setting.label}`} disabled={page.busy} onClick={() => void send(setting.remove, null)}>Remove</button>}
      </Field>
      {find && <FindHelp id={find} />}
    </>
  );
}

function SwitchField(piece: Piece) {
  const { setting, page } = piece;
  const on = setting.value === true;
  if (!setting.canChange) return <OnThePc setting={setting} says={on ? 'On.' : 'Off.'} />;
  return <SwitchRow id={fieldId(piece)} label={setting.label} help={setting.help} on={on} busy={page.busy} set={(next) => { if (setting.save) void page.save(setting.save, next); }} />;
}

function ChoiceField(piece: Piece) {
  const { setting, page } = piece;
  const [error, setError] = useState<string | null>(null);
  const choices = setting.choices ?? [];
  const id = fieldId(piece);
  if (!setting.canChange) {
    const now = choices.find((c) => c.value === setting.value)?.label;
    return <OnThePc setting={setting} says={now && `${now}.`} />;
  }
  return (
    <div className="wp-field">
      <span className="wp-field__label" id={`${id}-l`}>{setting.label}</span>
      <div className="wp-field__row">
        <Select id={id} labelId={`${id}-l`} choices={choices} value={typeof setting.value === 'string' ? setting.value : null} placeholder="Choose" disabled={page.busy}
          describedBy={error ? `${id}-bad` : setting.help ? `${id}-help` : undefined}
          onPick={(value) => { setError(null); if (setting.save && value !== setting.value) void page.save(setting.save, value, setError); }} />
      </div>
      {error ? <p className="wp-field__error" id={`${id}-bad`} role="alert"><Icon name="mismatch" />{error}</p>
        : setting.help && <p className="wp-field__help" id={`${id}-help`}>{setting.help}</p>}
    </div>
  );
}

const signedWords: Record<SessionState, string> = { checking: readingWords('session'), signedIn: 'Signed in', signedOut: 'Not signed in', cantTell: 'Sign-in not checked' };

/** Whether the pilot is signed in there, and the press where one is needed and there is one. */
function SignInLine({ plugin, setting, page }: Piece) {
  const failed = plugin.state === 'failed';
  const at = siteOf(setting.save);
  // The live session is ahead of the catalogue, which is read again after it.
  const seen = (at && page.sessions?.[at]) || setting.session;
  const session = page.lost && seen === 'checking' ? 'cantTell' : seen;
  // Nothing is looked for there: nothing is said.
  if (!failed && !session) return null;
  const words = failed ? "Can't tell while it has failed" : signedWords[session!];
  const site = setting.canChange && !failed ? at : null;
  const press = session === 'signedOut' ? 'Sign in' : session === 'cantTell' ? 'Check sign-in' : null;
  // One box in every state, so that what came of a look is told where the look was.
  return (
    <div className={press && site ? 'wp-conn__more' : 'wp-conn__quiet'}>
      <Status as="span" reads={!failed && session === 'checking'}>{setting.label}: {words}{press && setting.save && !setting.canChange && !failed && ` · ${ON_THE_PC}`}</Status>
      {press && site && (
        <button type="button" className="wp-button wp-button--primary wp-button--sm" aria-label={`${press} to ${plugin.name}`} onClick={() => page.signIn(site)}>{press}</button>
      )}
    </div>
  );
}

/** What wayPoint does there, or what it goes with: words, and a link to where it is changed. Never a second switch. */
function InfoLine({ plugin, setting, page }: Piece) {
  const { label, value, words, link } = setting;
  const go = link === undefined ? null : page.follow(link, plugin);
  const says = typeof value === 'boolean' ? (doesIt(setting, page.view) ? 'On' : 'Off') : value === undefined ? null : String(value);
  const press = go && (words ?? 'see Flows');
  const plain = [says, !press && words].filter(Boolean).join(' · ');
  return (
    <p className="wp-conn__quiet">
      {label}{(plain || press) && ': '}{plain}{plain && press && ' · '}
      {press && <a className="wp-linkbutton" href="#" aria-label={`${label}: ${press}`} onClick={(e) => { e.preventDefault(); go!(); }}>{press}</a>}
    </p>
  );
}

const kinds = new Map<string, (piece: Piece) => ReactNode>([
  ['account', AccountField], ['secret', SecretField], ['number', NumberField], ['switch', SwitchField], ['choice', ChoiceField], ['signIn', SignInLine], ['info', InfoLine],
]);

const said = new Set<string>();

/** One setting, by its kind. A kind this page does not know draws nothing, and the console is told once. */
export function PluginField(piece: Piece) {
  const kind = String(piece.setting.kind);
  const Kind = kinds.get(kind);
  if (Kind) return <Kind {...piece} />;
  if (!said.has(kind)) {
    said.add(kind);
    console.warn(`wayPoint does not know a setting of the kind "${kind}" and leaves it out.`);
  }
  return null;
}
