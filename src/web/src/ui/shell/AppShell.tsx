import { Children, createContext, isValidElement, useContext, type ReactNode } from 'react';
import { usePhone, useShort } from '../lib/phone.ts';
import type { Moment } from '../line/move.ts';
import { SkyGround } from './SkyGround.tsx';
import { Words } from './nowWords.ts';

/** What a stage of a flight puts into the bands. It has no say in their order or size: those are the shell's. */
export interface Stage {
  /** The large value with the small ones. */
  values?: ReactNode;
  /** The one sentence. It stands under the values and is read out before them. */
  sentence?: ReactNode;
  /** Where more than one stands at once: each with its own presses beside it, and under it in a narrow window. `sentence` is over them then. */
  asks?: { key: string; name: string; sentence: ReactNode; presses?: ReactNode[]}[];
  /** The frequency to call: at the right, and in a narrow window a row of its own under the sentence. */
  atc?: ReactNode;
  /** The frequency after it: under the call, and beside it where the row of the frequency has room for both. */
  next?: ReactNode;
  /** The buttons. */
  actions?: ReactNode;
  /** The form before a flight: its boxes, and what stands under them. Both stand in one grid, so that a note can begin under its box. */
  boxes?: ReactNode;
  set?: ReactNode;
  line: ReactNode;
  /** The press for a look at the whole line: at the end of the buttons, and on a phone in the row of the airport's name, right under the line. Beside several questions it makes no column of its own. */
  look?: ReactNode;
  /** Where in the flight the page is, as the line has it: the values and the sentence go over into those of another stage with it. */
  moment?: Moment | null;
  /** On the way from stand to stand, with no step at work: the words, the frequency, the presses and the line keep their places from stage to stage. */
  flying?: boolean;
  /** The flight is on a network: in flight the place of the call is kept also while there is no station to call. */
  network?: boolean;
  /** Before the flight the line stands right under the form and the foot takes what is left. */
  before?: boolean;
  /** A press has a word too long to stand beside the route in a narrow window. */
  long?: boolean;
  /** The weather of one or both airports. */
  foot?: ReactNode;
  /** Quiet lines over the foot: what an event asks of the flight. They take their room from the empty part under the line. */
  notes?: ReactNode[];
  /** Distance and time between the two airports. */
  between?: ReactNode;
  /** Small steps hang from the line, or several questions stand over it: a phone and a low window give them the room. */
  tight?: boolean;
  /** A few quiet words in the empty part under the line. The page scrolls only where there is no room for them. */
  free?: ReactNode;
  /** The drawings behind the foot. They go on behind the rail, to the window's edge. */
  pictures?: ReactNode;
  /** Rows under the line, for one whole flight that is over: the stage scrolls to them. */
  below?: ReactNode;
}

export type AppShellProps = {
  /** The page's name, for who can't see it: its heading, which takes the focus when the page opens. */
  title?: string;
  /** What the page is for, in one line at its top. */
  about?: string;
  /** Where the page is open: on wayPoint's own PC, or on another device or the sim's tablet. */
  place: 'pc' | 'device';
  nav: ReactNode;
  header: ReactNode;
  /** Something about wayPoint itself, over the header. */
  banner?: ReactNode;
  /** The one ground behind everything. Without it that of the page's `Ground`, else the flat tone. */
  sky?: ReactNode;
} & ({ stage: Stage; children?: undefined; fixed?: undefined } | { stage?: undefined; children: ReactNode; /** The page itself does not scroll: a part inside it does. */ fixed?: boolean });

const isLink = (p: ReactNode) => isValidElement<{ kind?: string }>(p) && p.props.kind === 'link';
/** Three buttons leave the words beside them no room in a narrow window: there they stand under them. */
const many = (presses: ReactNode[]) => Children.toArray(presses).filter((p) => !isLink(p)).length > 2;
/** Two links in a row of their own stand beside each other from the left edge. */
const links = (presses: ReactNode[]) => { const all = Children.toArray(presses); return all.length === 2 && all.every(isLink); };

function Bands({ title, stage: { values, sentence, asks = [], atc, next, actions, boxes, set, line, look: press, moment, flying, network, before, long, foot, notes = [], between, tight, free, pictures, below } }: { title: ReactNode; stage: Stage }) {
  const footed = Boolean(foot || between || pictures), phone = usePhone(), short = useShort();
  // A phone has no height for it beside small steps, nor beside more than one press.
  const fly = flying && !short && !(phone && (tight || Children.count(actions) > 1 || (actions && !atc && !network))), call = atc || (fly && network), look = press && <div className="wl-app-shell__look">{press}</div>, alone = asks.length > 0 && !call && !actions, side = !look || phone || alone ? actions : call ? <div className="wl-app-shell__presses">{actions}{look}</div> : <>{actions}{look}</>;
  return (
    <main className="wl-app-shell__stage" data-before={before || undefined} data-long={long || undefined} data-tight={tight || undefined} data-foot={footed ? undefined : 'none'} data-below={below ? true : undefined} data-free={free ? true : undefined}>
      {pictures && <div className="wl-app-shell__pictures" aria-hidden="true">{pictures}</div>}
      <div className="wl-app-shell__top">
        {title}
        <Words moment={moment} fly={fly}>
          {(sentence || asks.length > 0) && (
            <div className="wl-app-shell__said">
              {sentence}
              {asks.map((a) => (
                <div className="wl-app-shell__ask" role="group" aria-label={a.name} data-ask={a.key} data-many={many(a.presses ?? []) || undefined} key={a.key}>
                  {a.sentence}
                  {!!a.presses?.length && <div className="wl-app-shell__presses" data-links={links(a.presses) || undefined}>{a.presses}</div>}
                </div>
              ))}
            </div>
          )}
          {values && <div className="wl-app-shell__values">{values}</div>}
        </Words>
        {boxes && <div className="wl-app-shell__boxes" data-align="left">{boxes}{set}</div>}
        {(call || side) && <div className={`wl-app-shell__side${call ? ' wl-app-shell__side--atc' : ''}${call && fly ? ' wl-app-shell__side--fly' : ''}`} data-align="right">{call && <div className={`wl-app-shell__call${fly ? ' wl-app-shell__call--fly' : ''}`}>{atc}{next}</div>}{side}</div>}
      </div>
      <div className="wl-app-shell__line">{line}{phone && !footed && look}</div>
      {free && <div className="wl-app-shell__free">{free}</div>}
      {footed && <div className="wl-app-shell__foot">
        {between && <div className="wl-app-shell__between">{between}</div>}
        {notes.length > 0 && <div className="wl-app-shell__notes">{notes.map((n, i) => <p key={i}>{n}</p>)}</div>}
        <div className="wl-app-shell__airports">{foot}{phone && look}</div>
      </div>}
      {below && <div className="wl-app-shell__below">{below}</div>}
    </main>
  );
}

/** What is behind every frame that names no sky of its own. */
export const Ground = createContext<ReactNode>(null);

/** The frame of every page. It fills the window; only the page inside it scrolls. */
export function AppShell({ title, about, place, nav, header, banner, sky, stage, children, fixed }: AppShellProps) {
  const ground = useContext(Ground), heading = title && <h1 className="wl-said" tabIndex={-1}>{title}</h1>;
  return (
    <div className="wl-app-shell" data-place={place}>
      {sky ?? ground ?? <SkyGround />}
      <div className="wl-app-shell__nav">{nav}</div>
      <div className="wl-app-shell__main">
        <div className="wl-app-shell__head">{banner}{header}</div>
        {stage ? <Bands title={heading} stage={stage} /> : <main className="wl-app-shell__page" data-fixed={fixed || undefined}>{heading}{about && <p className="wl-app-shell__about" data-v="tips">{about}</p>}{children}</main>}
      </div>
    </div>
  );
}
