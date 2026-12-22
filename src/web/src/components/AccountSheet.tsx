import { useEffect, useRef, useState } from 'react';
import type { SetupPost } from '../answer.ts';
import type { AirlineIdentity, SessionSite, SessionState, SetupView } from '../state.ts';
import { airlineName, airlineSays } from '../flyModel.ts';
import { AirlinePicker } from './AirlinePicker.tsx';
import { readingWords } from '../reading.ts';
import { identifierRow, proofLine, siteHost, simbriefRow } from '../setup.ts';
import { toolOf } from '../tools.ts';
import { BAD_VATSIM_ID, isVatsimId } from '../vatsimId.ts';
import { BookForMe, SwitchRow } from './SwitchRow.tsx';
import { Icon } from './Icon.tsx';
import { CloseButton } from './Modal.tsx';
import { PcRow } from './PcOnly.tsx';
import { FindHelp } from './FindHelp.tsx';
import { Status } from './Reading.tsx';
import { ToolTile } from './ToolTile.tsx';

export type Account = 'simbrief' | 'vamsys' | 'vatsim' | 'vpilot' | 'fr24';
const titles: Record<Account, string> = { simbrief: 'SimBrief', vamsys: 'vAMSYS', vatsim: 'VATSIM', vpilot: 'vPilot', fr24: 'Flightradar24' };

/** What a row says while its switch is on: whether the pilot is signed in there. A good state is its word alone. */
const sessionRows: Record<SessionState, { status: string; icon: string | null; state: string; reads?: boolean }> = {
  checking: { status: 'waiting', icon: null, state: readingWords('session'), reads: true },
  signedIn: { status: 'ok', icon: null, state: 'Signed in' },
  signedOut: { status: 'needs-you', icon: 'hand', state: 'Not signed in' },
  cantTell: { status: 'waiting', icon: 'info', state: 'Sign-in not checked' },
};

const SignIn = ({ site, name, signIn, words = 'Sign in' }: { site: SessionSite; name: string; words?: string; signIn: (site: SessionSite) => void }) => (
  <button type="button" className="wp-button wp-button--primary wp-button--sm" aria-label={`${words} to ${name}`} onClick={() => signIn(site)}>{words}</button>
);

function Row({ id, name, status, value, flows, state, stateIcon, reads, children }: {
  id: string; name?: string; status: string; value?: string; flows: string; state: string; stateIcon: string | null; children?: React.ReactNode;
  /** The state is being read: the reading sign stands before its words. */
  reads?: boolean;
}) {
  const tool = toolOf(id);
  return (
    <li className="wp-conn" data-status={status}>
      <ToolTile id={id} size="sm" />
      <div className="wp-conn__main">
        <span className="wp-conn__name">
          {name ?? tool.name}
          {value && <span className="wp-conn__value">{value}</span>}
        </span>
        {tool.benefit && <span className="wp-benefit"><Icon name="plus" />{tool.benefit}</span>}
        <span className="wp-conn__flows"><Icon name="flows" />{flows}</span>
      </div>
      <Status reads={reads} icon={stateIcon} as="span" className="wp-conn__state">{state}</Status>
      {children ?? <div className="wp-conn__action" />}
    </li>
  );
}

/** SimBrief: the Pilot ID or username, who presses Generate, and where its page opens. */
function SimBriefRow({ view, busy, save, set }: {
  view: SetupView; busy: boolean; save: (value: string) => Promise<boolean>; set: (step: 'simbrief/make' | 'simbrief/browser', on: boolean) => void;
}) {
  const [open, setOpen] = useState(false);
  const [typed, setTyped] = useState('');
  const row = simbriefRow(view);
  const missing = view.simbrief !== 'saved';
  const proof = proofLine(view);
  const send = async () => {
    if (busy || !typed.trim()) return;
    // The area stays open: the proof line in it says whether that was the right name.
    if (await save(typed)) {
      setTyped('');
      setOpen(true);
    }
  };
  return (
    <Row id="simbrief" status={row.status} value={view.identifier ?? undefined}
      flows={toolOf('simbrief').flows} state={row.state} stateIcon={row.icon}>
      <div className="wp-conn__action">
        {!missing && (
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-controls="simbrief-edit" aria-expanded={open}
            aria-label="Change SimBrief" onClick={() => setOpen(!open)}>Change</button>
        )}
      </div>
      <div className="wp-conn__edit" id="simbrief-edit" hidden={!open && !missing}>
        <div className="wp-conn__edit-row">
          <label className="wp-conn__edit-label" htmlFor="simbrief-in">SimBrief Pilot ID or username</label>
          <input className="wp-input" id="simbrief-in" type="text" value={typed} placeholder="Pilot ID or username" autoComplete="off" spellCheck={false}
            onChange={(e) => setTyped(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') void send(); }} />
          <button type="button" className={missing ? 'wp-button wp-button--primary wp-button--sm' : 'wp-button wp-button--sm'} disabled={busy}
            onClick={() => void send()}>Save</button>
        </div>
        <p className="wp-conn__proof">
          <Icon name={missing ? 'search' : 'info'} />
          {proof?.text ?? 'The Pilot ID on SimBrief\'s Account Settings page, or your username. wayPoint never asks for your password.'}
        </p>
      </div>
      {!missing && (
        <div className="wp-conn__edit" id="simbrief-window">
          <SwitchRow id="make-plan" label="Generate the plan for me" on={view.makePlan === true && !view.simBriefInBrowser} busy={busy || !!view.simBriefInBrowser}
            set={(on) => set('simbrief/make', on)}
            help="wayPoint opens SimBrief in a window you can see, checks the values it filled in and presses Generate Flight once. Off, you press it there." />
          <SwitchRow id="simbrief-browser" label="Use my browser instead" on={view.simBriefInBrowser === true} busy={busy} set={(on) => set('simbrief/browser', on)}
            help="For a sign-in with Google, Apple, Microsoft or Facebook. SimBrief opens in your browser, and you press Generate there." />
        </div>
      )}
      <div className="wp-conn__edit wp-conn__help"><FindHelp id="simbrief" /></div>
    </Row>
  );
}

/** Change opens the field with the saved value; Change or Save closes it. Not added yet, it stands open. */
function VatsimRow({ view, busy, save, track, file, session, signIn }: {
  view: SetupView; busy: boolean; save: (value: string) => Promise<boolean>; track?: () => void; file: (on: boolean) => void;
  session?: SessionState; signIn: (site: SessionSite) => void;
}) {
  // Null while the field is closed: what was typed is not kept for the next opening.
  const [typed, setTyped] = useState<string | null>(null);
  const [bad, setBad] = useState(false);
  const row: (typeof sessionRows)[SessionState] = view.fileForMe && session ? sessionRows[session] : identifierRow(view.vatsim);
  const missing = view.vatsim !== 'saved';
  const value = typed ?? view.vatsimId ?? '';
  const send = async () => {
    if (busy || !value.trim()) return;
    if (!isVatsimId(value)) {
      setBad(true);
      return;
    }
    if (await save(value.trim())) setTyped(null);
  };
  return (
    <Row id="vatsim" status={row.status} value={view.vatsimId ?? undefined}
      flows={toolOf('vatsim').flows} state={row.state} stateIcon={row.icon} reads={row.reads}>
      <div className="wp-conn__action">
        {view.fileForMe && session === 'signedOut' && <SignIn site="vatsim" name="VATSIM" signIn={signIn} />}
        {/* The same window: it closes by itself where the pilot is signed in. */}
        {view.fileForMe && session === 'cantTell' && <SignIn site="vatsim" name="VATSIM" words="Check sign-in" signIn={signIn} />}
        {track && (
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={track}>
            <Icon name="external" />Track on VATSIM Radar
          </button>
        )}
        {!missing && (
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-controls="vatsim-edit" aria-expanded={typed !== null}
            aria-label="Change VATSIM" onClick={() => { setBad(false); setTyped(typed === null ? view.vatsimId ?? '' : null); }}>Change</button>
        )}
      </div>
      <div className="wp-conn__edit" id="vatsim-edit" hidden={typed === null && !missing}>
        <div className="wp-conn__edit-row">
          <label className="wp-conn__edit-label" htmlFor="vatsim-in">VATSIM ID</label>
          <input className="wp-input" id="vatsim-in" type="text" inputMode="numeric" value={value} placeholder="VATSIM ID" autoComplete="off"
            spellCheck={false} aria-invalid={bad || undefined} aria-describedby={bad ? 'vatsim-bad' : undefined}
            onChange={(e) => { setBad(false); setTyped(e.target.value); }} onKeyDown={(e) => { if (e.key === 'Enter') void send(); }} />
          <button type="button" className={missing ? 'wp-button wp-button--primary wp-button--sm' : 'wp-button wp-button--sm'} disabled={busy}
            onClick={() => void send()}>Save</button>
        </div>
        {bad && <p className="wp-field__error" id="vatsim-bad">{BAD_VATSIM_ID}</p>}
        <p className="wp-conn__proof">
          <Icon name="info" />wayPoint reads public data for this ID. It never asks for your VATSIM password.
        </p>
      </div>
      {!missing && (
        <div className="wp-conn__edit" id="vatsim-window">
          <SwitchRow id="file-for-me" label="File the plan for me" on={view.fileForMe === true} busy={busy} set={file}
            help="wayPoint fills in your filing at myVATSIM and presses File Plan once, when every value matches your plan. You sign in on VATSIM's own page." />
        </div>
      )}
      <div className="wp-conn__edit wp-conn__help"><FindHelp id="vatsim" /></div>
    </Row>
  );
}

/** What wayPoint's plugin in vPilot's folder is up to, in one line. */
const pluginWords: Record<SetupView['vPilot']['state'], string> = {
  ready: "wayPoint's plugin is in vPilot.",
  nextStart: "It works from vPilot's next start.",
  waits: 'vPilot is running: wayPoint changes its plugin once vPilot has closed.',
  leftOut: 'This build of wayPoint holds no vPilot plugin.',
  notFound: "wayPoint can't find vPilot on this PC.",
  foreign: "Another file of that name is in vPilot's Plugins folder: wayPoint leaves it alone.",
  failed: "wayPoint couldn't change vPilot's Plugins folder.",
};

/** vPilot's switch. The row is there also when vPilot isn't found, so it can be turned off. */
function VpilotRow({ view, busy, connect }: { view: SetupView; busy: boolean; connect: (on: boolean) => void }) {
  const { on, state, older } = view.vPilot;
  const there = view.detected.some((d) => d.id === 'vpilot' && d.found);
  return (
    <Row id="vpilot" status={there ? 'ok' : 'waiting'} flows={toolOf('vpilot').flows} state={there ? 'Found' : 'Not found'} stateIcon={there ? null : 'info'}>
      <div className="wp-conn__action" />
      <div className="wp-conn__edit" id="vpilot-connect">
        <SwitchRow id="connect-for-me" label="Connect vPilot for me" on={on} busy={busy} set={connect}
          help="wayPoint connects vPilot when your filing is on VATSIM and you are at the gate, and disconnects it once you are parked. Each after a countdown you can stop." />
        {(on || state !== 'ready') && <p className="wp-conn__proof"><Icon name="info" />{on && older
          ? "vPilot still runs wayPoint's older plugin. ATC messages start after vPilot's next start." : pluginWords[state]}</p>}
      </div>
      <div className="wp-conn__edit wp-conn__help"><FindHelp id="vpilot" /></div>
    </Row>
  );
}

/** The airline's site: one address, no sign-in. The pilot books there in their own browser. */
function AirlineRow({ view, busy, save, airline, chooseAirline, switchAirline, airlineBusy, book, session, signIn }: {
  session?: SessionState; signIn: (site: SessionSite) => void;
  view: SetupView; busy: boolean; save: (value: string) => Promise<boolean>; book: (on: boolean) => void;
  /** The airline the pilot flies for and the press that opens its choice; left out while wayPoint may not read it. */
  airline?: AirlineIdentity | null; chooseAirline?: () => void;
  /** Switches to another of the pilot's airlines; `airlineBusy` while vAMSYS is read. */
  switchAirline?: (id: string, name: string) => void; airlineBusy?: boolean;
}) {
  const says = airlineSays(airline);
  const [typed, setTyped] = useState<string | null>(null);
  const row = identifierRow(view.airline);
  const missing = view.airline !== 'saved';
  const host = siteHost(view.airlineSite);
  const value = typed ?? view.airlineSite ?? '';
  const send = async () => {
    if (busy || !value.trim()) return;
    if (await save(value.trim())) setTyped(null);
  };
  return (
    <Row id="vamsys" name="vAMSYS airline site" status={row.status} value={host} flows={toolOf('vamsys').flows} state={row.state} stateIcon={row.icon}>
      <div className="wp-conn__action">
        {!missing && session === 'cantTell' && <SignIn site="vamsys" name="vAMSYS" words="Check sign-in" signIn={signIn} />}
        {!missing && (
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-controls="airline-edit" aria-expanded={typed !== null}
            aria-label="Change vAMSYS airline site" onClick={() => setTyped(typed === null ? view.airlineSite ?? '' : null)}>Change</button>
        )}
      </div>
      <div className="wp-conn__edit" id="airline-edit" hidden={typed === null && !missing}>
        <div className="wp-conn__edit-row">
          <label className="wp-conn__edit-label" htmlFor="airline-in">Your airline's site address</label>
          <input className="wp-input" id="airline-in" type="text" value={value} placeholder="https://" autoComplete="off" spellCheck={false}
            onChange={(e) => setTyped(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') void send(); }} />
          <button type="button" className={missing ? 'wp-button wp-button--primary wp-button--sm' : 'wp-button wp-button--sm'} disabled={busy}
            onClick={() => void send()}>Save</button>
        </div>
        <p className="wp-conn__proof"><Icon name="info" />Copy it from the address bar. wayPoint opens it in a window of its own, where you sign in. wayPoint never sees your password. If you fly for several airlines, wayPoint lists them here once you are signed in.</p>
      </div>
      {!missing && airline !== undefined && (
        <div className="wp-conn__proof" id="vamsys-airline">
          <Icon name="ticket" /><span id="vamsys-airline-label">Airline:</span>
          {says.list && switchAirline
            ? <AirlinePicker id="vamsys-airline-pick" labelId="vamsys-airline-label" identity={airline} busy={!!airlineBusy} pick={switchAirline} />
            : ` ${airlineName(airline)}`}
        </div>
      )}
      {!missing && airline !== undefined && says.words && (
        <p className="wp-conn__proof" role="status" id="vamsys-airline-says">
          <Icon name="info" />{says.words}
          {says.window && chooseAirline && <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={chooseAirline}>Open the window</button>}
        </p>
      )}
      {!missing && (
        <div className="wp-conn__edit" id="vamsys-window">
          <BookForMe on={view.bookForMe === true} busy={busy} set={book} />
          <p className="wp-conn__proof"><Icon name="info" />Off, you pick the flight and book it yourself, in wayPoint's window.</p>
        </div>
      )}
      <div className="wp-conn__edit wp-conn__help"><FindHelp id="vamsys" /></div>
    </Row>
  );
}

const wholeCredits = /^\d{1,6}$/;
export const BAD_CEILING = 'Choose a whole number of credits from 0 to 100,000.';

/**
 * Flightradar24: the token is typed here and sent once; the page never keeps it. What is shown of it is its last four.
 * The credits left are the pilot's own ceiling less what wayPoint's ledger counts; Flightradar24 gives no balance.
 */
function Fr24Row({ view, busy, send, replace }: { view: SetupView; busy: boolean; send: (...what: SetupPost) => Promise<SetupView | null>; replace?: boolean }) {
  const [token, setToken] = useState('');
  const [typedCeiling, setTypedCeiling] = useState<string | null>(null);
  const [bad, setBad] = useState(false);
  const read = useRef(false);
  const account = view.realWorld;
  // Once, on opening: Flightradar24's own count of credits used. It costs nothing.
  useEffect(() => {
    if (read.current) return;
    read.current = true;
    void send('fr24/usage');
  }, [send]);
  const press = async (...what: SetupPost) => {
    try {
      return await send(...what);
    } finally {
      // Success or not, what was typed is gone from the page.
      setToken('');
    }
  };
  const ceiling = typedCeiling ?? String(account?.ceiling ?? 2000);
  const saveCeiling = async () => {
    if (!wholeCredits.test(ceiling.trim()) || Number(ceiling) > 100000) {
      setBad(true);
      return;
    }
    if (await send('fr24-ceiling', { ceiling: Number(ceiling) })) setTypedCeiling(null);
  };
  const has = account?.hasKey === true;
  // A key Flightradar24 refused is replaced here: saving a new one checks it first, and the old one stays until then.
  const field = !has || !!replace;
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => { if (replace) input.current?.focus(); }, [replace]);
  const credits = (n: number | null) => (n === null ? 'not known' : n.toLocaleString('en-GB'));
  return (
    <Row id="fr24" status={has ? 'ok' : 'waiting'} value={has ? `…${account!.last4}` : undefined} flows={toolOf('fr24').flows}
      state={has ? 'Key saved' : 'Not added'} stateIcon={has ? null : 'info'}>
      <div className="wp-conn__action">
        {!__TABLET__ && has && (
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={busy} aria-label="Remove the Flightradar24 key"
            onClick={() => void press('fr24/remove')}>Remove key</button>
        )}
      </div>
      {__TABLET__ ? <div className="wp-conn__edit" id="fr24-edit"><PcRow icon="lock" title="Flightradar24 API token" /></div> : field && (
        <div className="wp-conn__edit" id="fr24-edit">
          <div className="wp-conn__edit-row">
            <label className="wp-conn__edit-label" htmlFor="fr24-in">{has ? 'New Flightradar24 API token' : 'Flightradar24 API token'}</label>
            <input ref={input} className="wp-input" id="fr24-in" type="password" value={token} autoComplete="off" spellCheck={false}
              onChange={(e) => setToken(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter' && token.trim()) void press('fr24', { token }); }} />
            <button type="button" className="wp-button wp-button--primary wp-button--sm" disabled={busy || !token.trim()}
              onClick={() => void press('fr24', { token })}>{has ? 'Replace key' : 'Add key'}</button>
          </div>
          <p className="wp-conn__proof"><Icon name="info" />{has ? 'Flightradar24 did not accept the saved key. A new one is checked with Flightradar24 before it replaces it. The token stays on this PC.'
            : 'Without a key wayPoint uses a free source, adsb.lol, which only knows the route. The token stays on this PC.'}</p>
        </div>
      )}
      {has && (
        <div className="wp-conn__edit" id="fr24-credits">
          <p className="wp-conn__proof" id="fr24-left"><Icon name="info" />Credits left this month: {credits(account!.left)} of your {credits(account!.ceiling)}</p>
          <p className="wp-conn__proof" id="fr24-last30"><Icon name="info" />{account!.fr24Last30Days == null ? 'Credits used in the last 30 days: not read from Flightradar24'
            : `Flightradar24 counts ${credits(account!.fr24Last30Days)} credits used in the last 30 days`}</p>
        </div>
      )}
      <div className="wp-conn__edit" id="fr24-ceiling">
        <div className="wp-conn__edit-row">
          <label className="wp-conn__edit-label" htmlFor="fr24-ceiling-in">Monthly credit ceiling</label>
          <input className="wp-input" id="fr24-ceiling-in" type="text" inputMode="numeric" value={ceiling} autoComplete="off" spellCheck={false}
            aria-invalid={bad || undefined} aria-describedby={bad ? 'fr24-ceiling-bad' : undefined}
            onChange={(e) => { setBad(false); setTypedCeiling(e.target.value); }} onKeyDown={(e) => { if (e.key === 'Enter') void saveCeiling(); }} />
          <button type="button" className="wp-button wp-button--sm" disabled={busy} onClick={() => void saveCeiling()}>Save</button>
        </div>
        {bad && <p className="wp-field__error" id="fr24-ceiling-bad">{BAD_CEILING}</p>}
      </div>
      {!__TABLET__ && <div className="wp-conn__edit wp-conn__help"><FindHelp id="fr24" /></div>}
    </Row>
  );
}

/** One service's account: what is saved, what wayPoint does with it, and whether the pilot is signed in. */
export function AccountSheet({ account, replaceKey, view, busy, sessions, save, set, send, signIn, track, onClose, behind, airline, chooseAirline, switchAirline, airlineBusy }: {
  account: Account; view: SetupView; busy: boolean; sessions?: Partial<Record<SessionSite, SessionState>>;
  /** Flightradar24 only: the field for a new key shows, with one saved, and takes the focus. */
  replaceKey?: boolean;
  send: (...what: SetupPost) => Promise<SetupView | null>;
  save: (step: Exclude<Account, 'fr24' | 'vpilot'>, value: string) => Promise<boolean>;
  set: (step: 'simbrief/make' | 'simbrief/browser' | 'airline/window' | 'vatsim/window' | 'vpilot/connect', on: boolean) => void;
  signIn: (site: SessionSite) => void; track?: () => void; onClose: () => void;
  airline?: AirlineIdentity | null; chooseAirline?: () => void;
  switchAirline?: (id: string, name: string) => void; airlineBusy?: boolean;
  /** Held behind the history question: kept, with what was typed, but not shown. */
  behind?: boolean;
}) {
  return (
    <section className="wp-sheet wp-sheet--wide" role="dialog" aria-modal="true" aria-labelledby="account-title" data-open={behind ? undefined : ''} hidden={behind}>
      <div className="wp-sheet__head">
        <div><h2 className="wp-sheet__title" id="account-title" tabIndex={-1}>{account === 'vpilot' ? 'vPilot' : `${titles[account]} account`}</h2></div>
        <CloseButton label={account === 'vpilot' ? 'Close vPilot' : 'Close account'} onClose={onClose} />
      </div>
      <ul className="wp-conn-group__list">
        {account === 'simbrief' && (
          <SimBriefRow view={view} busy={busy} save={(value) => save('simbrief', value)} set={set} />
        )}
        {account === 'vamsys' && (
          <AirlineRow view={view} busy={busy} save={(value) => save('vamsys', value)}
            airline={airline} chooseAirline={chooseAirline} switchAirline={switchAirline} airlineBusy={airlineBusy} book={(on) => set('airline/window', on)} session={sessions?.vamsys} signIn={signIn} />
        )}
        {account === 'vatsim' && (
          <VatsimRow view={view} busy={busy} track={track} save={(value) => save('vatsim', value)} file={(on) => set('vatsim/window', on)}
            session={sessions?.vatsim} signIn={signIn} />
        )}
        {account === 'fr24' && <Fr24Row view={view} busy={busy} send={send} replace={replaceKey} />}
        {account === 'vpilot' && <VpilotRow view={view} busy={busy} connect={(on) => set('vpilot/connect', on)} />}
      </ul>
    </section>
  );
}
