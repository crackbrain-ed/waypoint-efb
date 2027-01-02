import type { EndAs, ReportIs, AnswerAsk, AnswerPageOf, AnswersView, FlightMoments, FlightPage, FlightSetView, QuestionId, Seen, BackupNotice, GoingPress, PluginCatalogue, ProfilesView, AirlineLists, AppMoment, AskId, Coaching, Debrief, GoalChoice, HistoryState, ApproachesView, Insights, Interruption, MuteTopic, NotifyWhere, SessionSite, SetupView, Snapshot, UpdateView, Wallpaper, WallpaperTint } from './state.ts';
import type { ScenarioId } from './viewModel.ts';
import type { EventsView } from './events.ts';
import type { ReportCalls } from './useReport.ts';
import type { PageFault } from './fault.ts';
import type { ReportFact } from './report.ts';
import { mayOpen, NOT_NOW, opensWindow } from './onThePc.ts';
import { PROFILES } from './oldNames.ts';

/** The core refused or didn't answer. `code` is the core's own (`locked`, `wrong-pin` ...), empty without an answer. */
export class CoreError extends Error {
  status: number;
  code: string;
  waitSeconds: number;
  /** The one line the pilot can act on, when the core gave one. */
  fix: string | null;
  constructor(message: string, status = 0, code = '', waitSeconds = 0, fix: string | null = null) {
    super(message);
    this.fix = fix;
    this.status = status;
    this.code = code;
    this.waitSeconds = waitSeconds;
  }
}

/** What the page holds to speak to the core. `session.ts` is the only writer. */
export const credentials = {
  token: null as string | null,
  generation: 0,
  /** Called when the core says 401 `locked` to the token that is still the current one. */
  onLocked: null as (() => void) | null,
};

const notAnswering = "wayPoint isn't answering";

/** In the tablet a press that opens a window on the PC asks first. Here, so that none can go out without. */
async function askFirst(url: string, init?: RequestInit): Promise<void> {
  if (init?.method !== 'POST' || !opensWindow(url, typeof init.body === 'string' ? JSON.parse(init.body) : null)) return;
  if (!await mayOpen()) throw new CoreError('', 0, NOT_NOW);
}

/**
 * The core's answer, or an error with the words to show for it. An answer that arrives after the page locked is
 * rejected whatever it was, so no caller goes on after its `await` with data of the earlier screen.
 */
export async function request<T>(url: string, init?: RequestInit, across = false): Promise<T> {
  if (__TABLET__) await askFirst(url, init);
  const sent = credentials.token;
  const generation = credentials.generation;
  const headers = sent ? { ...(init?.headers as Record<string, string> | undefined), 'X-WayPoint-Token': sent } : init?.headers;
  const response = await fetch(url, headers === init?.headers ? init : { ...init, headers }).catch(() => null);
  const body = response ? await response.json().catch(() => null) : null;
  if (response?.status === 401 && body?.error?.code === 'locked' && sent === credentials.token) credentials.onLocked?.();
  if (!across && generation !== credentials.generation) throw new CoreError('wayPoint is locked. Enter the PIN.', 401, 'locked');
  if (!response) throw new CoreError(notAnswering);
  if (!response.ok || !body) {
    throw new CoreError(body?.error?.message ?? notAnswering, response.status, body?.error?.code ?? '', body?.waitSeconds ?? 0, body?.fix ?? null);
  }
  return body;
}

export const post = <T>(url: string, body?: unknown, across = false) => request<T>(url, {
  method: 'POST', headers: { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body),
}, across);

/** `question` is the interruption as it was shown: the core refuses an answer that no longer matches it. */
export const postAnswer = (flightId: string, action: 'resume' | 'end', question: Interruption) =>
  post<Snapshot>(`/api/flights/${flightId}/${action}`, question);

export interface StartRequest {
  scenario: ScenarioId; from: string; to: string;
  /** The page draws what the look before the flight found, and asks. Without it a look that saw no booking raises no question. */
  asks?: boolean;
  /** The pilot's choices, sent for a flight with a plan only. */
  registration?: string; aircraftType?: string; callsign?: string; departureTime?: string;
  /** The row of the airline's list, the instant it departs, and the pilot's saved SimBrief airframe. */
  row?: { callsign: string | null; departs: string | null }; departureAt?: string; airframe?: string;
  /** No time was chosen: the booking keeps the one the airline's form has. */
  soon?: true;
  /** The profiles were there to choose from: what is sent, the default too, is remembered for the aircraft. */
  keepProfile?: true;
  /** The SimBrief plan already made that is to be used. */
  planId?: string;
}

/** The airline's lists: what was read, and the presses that read them. */
export interface ListCalls {
  view: () => Promise<AirlineLists>;
  /** Without `again` a held reading serves. */
  read: (again: boolean) => Promise<AirlineLists>;
  aircraft: (to: string, callsign: string | null, departs: string | null, version: string) => Promise<AirlineLists>;
  /** Shows wayPoint's window, when the pilot has something to do in it. */
  show: () => Promise<AirlineLists>;
  /** Opens the sign-in window on vAMSYS's airline choice: the one press that shows it in normal use. */
  choose: () => Promise<AirlineLists>;
  /** Shows the window on the notices the pilot must read there; it marks none. */
  notices: () => Promise<AirlineLists>;
  /** Switches to another of the pilot's airlines in vAMSYS, by the id and name the list showed. Left out, no airline can be picked. */
  switchAirline?: (id: string, name: string) => Promise<AirlineLists>;
  /** Moves the pilot there by jumpseat in vAMSYS. `notThrough`: nothing is pressed, the last one is said to have done nothing. */
  jumpseat: (icao: string, notThrough: boolean) => Promise<AirlineLists>;
  /** Opens vAMSYS in wayPoint's window, for the pilot: wayPoint does nothing on its pages. */
  open?: () => Promise<Snapshot>;
  /** The events for Fly: the airline's own and VATSIM's. Left out, Fly shows none. */
  events?: () => Promise<EventsView>;
  /** Reads the airline's events in vAMSYS: without `again` only where none are held, or old ones. */
  readEvents?: (again: boolean) => Promise<unknown>;
  /** Reads VATSIM's events now. */
  readNetworkEvents?: () => Promise<unknown>;
  /** The SimBrief profiles of an aircraft. Left out, only SimBrief's default is sent. */
  profiles?: (type: string, registration: string) => Promise<ProfilesView>;
  /** The same, with SimBrief's list read again. */
  readProfiles?: (type: string, registration: string) => Promise<ProfilesView>;
}

export const listCalls: ListCalls = {
  view: () => request<AirlineLists>('/api/airline/lists'),
  read: (again) => post<AirlineLists>('/api/airline/read', { again }),
  aircraft: (to, callsign, departs, version) => post<AirlineLists>('/api/airline/aircraft', { to, callsign, departs, version }),
  show: () => post<AirlineLists>('/api/airline/show'),
  choose: () => post<AirlineLists>('/api/airline/choose'),
  notices: () => post<AirlineLists>('/api/airline/notices'),
  switchAirline: (id, name) => post<AirlineLists>('/api/airline/switch', { id, name }),
  jumpseat: (icao, notThrough) => post<AirlineLists>('/api/airline/jumpseat', { icao, notThrough }),
  open: () => post<Snapshot>('/api/airline/open'),
  events: () => request<EventsView>('/api/events'),
  readEvents: (again) => post<unknown>('/api/airline/events/read', { again }),
  readNetworkEvents: () => post<unknown>('/api/events/read'),
  profiles: (type, registration) => request<ProfilesView>(`${PROFILES}?type=${encodeURIComponent(type)}&registration=${encodeURIComponent(registration)}`),
  readProfiles: (type, registration) => post<ProfilesView>(`${PROFILES}/read`, { type, registration }),
};

/** The look before a flight of the airline. */
export const foundCalls = {
  fly: (scenario: ScenarioId, { from, to }: { from: string; to: string }, plan?: string) => post<Snapshot>('/api/found/fly', { scenario, from, to, plan }),
  notItsPlan: (plan: string) => post<Snapshot>('/api/found/not-its-plan', { plan }),
  other: () => post<Snapshot>('/api/found/other'),
  look: () => post<Snapshot>('/api/found/look'),
  back: () => post<Snapshot>('/api/found/back'),
  goOn: () => post<Snapshot>('/api/found/go-on'),
  signIn: () => post<Snapshot>('/api/found/sign-in'),
  leave: () => post<Snapshot>('/api/found/leave'),
};

export const postStart = (typed: StartRequest) => post<Snapshot>('/api/flights', typed);
export const postCancel = (flightId: string) => post<Snapshot>(`/api/flights/${flightId}/cancel`);
/** `without`: "Finish without it", after the core refused Done with `report-open`. */
export const postDone = (flightId: string, without = false) => post<Snapshot>(`/api/flights/${flightId}/done`, without ? { without } : undefined);
/** "Fly on from here". `disconnect`: the page said that this press also disconnects. */
export const postNext = (flightId: string, disconnect: boolean) => post<Snapshot>(`/api/flights/${flightId}/next`, { disconnect });
export const getDebrief = (flightId: string) => request<Debrief>(`/api/flights/${flightId}/debrief`);

/** "Take over here": this wayPoint acts, and the other one on the PC no more. */
export const postTakeHand = () => post<Snapshot>('/api/hand');

/** "Keep them open", for the countdown that was shown. */
export const postKeepOpen = (round: number) => post<Snapshot>('/api/closing/keep', { round });
export const postCloseNow = (round: number) => post<Snapshot>('/api/closing/now', { round });

/** "Leave it to me", for the countdown that was shown. */
export const postLeave = (flightId: string, round: number) => post<Snapshot>(`/api/flights/${flightId}/pegasus/leave`, { round });
export const postEmergency = (flightId: string, on: boolean) => post<Snapshot>(`/api/flights/${flightId}/emergency/${on ? 'on' : 'off'}`);
export const postStopVPilot = (flightId: string, round: number) => post<Snapshot>(`/api/flights/${flightId}/vpilot/stop`, { round });
/** The same, by the role of the program that connects: the pages name no product. */
export const postStopClient = postStopVPilot;

/** For wayPoint's own log. */
export const postPageFault = (fault: PageFault) => post<void>('/api/page/fault', fault);

export const getInsights = () => request<Insights>('/api/insights');
/** Without a type of all of them, without a count the last ten. With a range the band of its approaches comes too. */
export const getApproaches = (type?: string, count?: 10 | 20 | 21 | 50, range?: '50' | 'all') => {
  const asked = [type !== undefined && `type=${encodeURIComponent(type)}`, count && `count=${count}`, range && `range=${range}`].filter(Boolean).join('&');
  return request<ApproachesView>(`/api/insights/approaches${asked && `?${asked}`}`);
};
/** Without `ask` for the type flown last and its last 20. The core refuses what the question does not have. */
export const getAnswerPage = <Id extends QuestionId>(id: Id, ask: AnswerAsk = {}) => {
  const asked = Object.entries(ask).flatMap(([key, value]: [string, string | undefined]) => (value === undefined ? [] : [`${key}=${encodeURIComponent(value)}`])).join('&');
  return request<AnswerPageOf<Id>>(`/api/insights/answer/${id}${asked && `?${asked}`}`);
};
export const getAnswers = (type: string) => request<AnswersView>(`/api/insights/answers?type=${encodeURIComponent(type)}`);
/** The flights behind a number. `set` as the core wrote it in `sets`, or conditions joined by `;` with each value encoded: all of it is encoded once more here. */
export const getFlightSet = (set: string) => request<FlightSetView>(`/api/insights/set?q=${encodeURIComponent(set)}`);
export const getFlightPage = (flightId: string) => request<FlightPage>(`/api/insights/flight/${encodeURIComponent(flightId)}`);
/** Asked after the page of the flight, not with it: it is the larger answer. */
export const getFlightMoments = (flightId: string) => request<FlightMoments>(`/api/insights/flight/${encodeURIComponent(flightId)}/moments`);
/** The page of an answer was opened, for this type or the one flown last. Only for one that is `answered`: the core refuses the others and keeps nothing. */
export const postSeen = (id: QuestionId, type?: string) => post<Seen>(`/api/insights/answer/${id}/seen${type === undefined ? '' : `?type=${encodeURIComponent(type)}`}`);
/** `version` is the goals as the page showed them: the core refuses a save over ones it has since changed. */
export const postGoals = (goals: GoalChoice[], version: string) => post<Coaching>('/api/insights/goals', { goals, version });
export const postMute = (topic: MuteTopic, forGood: boolean) => post<Coaching>('/api/insights/mutes', { topic, forGood });
export const postUnmute = (topic: MuteTopic) => post<Coaching>('/api/insights/mutes/remove', { topic });

export const getSetup = () => request<SetupView>('/api/setup');
export const getPlugins = () => request<PluginCatalogue>('/api/plugins?with=page');
/** What is set of a plugin that has no route of its own for it. The folder of the pilot's own aircraft profiles stands there like one. */
export const postPlugin = (route: string, body: Record<string, unknown>) => post<PluginCatalogue>(route, body);
export const ownFolder = '/api/plugins/aircraft.own/settings';

export type HistoryChoice = 'keep' | 'remove';

export type SetupPost =
  | ['scenarios', { scenarios: string[] }]
  | ['tools', { ticked: string[] }]
  | ['simbrief', { value: string; from: 'firstRun' | 'connections' }]
  | ['simbrief/skip']
  /** Generate the plan for me; and SimBrief's page in the pilot's browser in place of wayPoint's window. */
  | ['airline/window', { on: boolean }]
  | ['simbrief/make', { on: boolean }]
  | ['simbrief/browser', { on: boolean }]
  /** `history` answers what happens to the imported history when the ID changes. */
  | ['vatsim', { value: string; history?: HistoryChoice }]
  | ['vatsim/skip', { history?: HistoryChoice }?]
  | ['airline', { value: string }]
  | ['airline/skip']
  | ['airline/window', { on: boolean }]
  | ['vatsim/window', { on: boolean }]
  | ['vpilot/connect', { on: boolean }]
  /** Of the client's plugin. */
  | [`${string}/disconnect-after`, { value: string }]
  | ['done', { later: boolean }]
  | ['window', { on: boolean } | { keepAwake: boolean } | { closeToTray: boolean } | { startWithWindows: boolean }]
  /** Whether wayPoint tells of newer versions of the pilot's apps. */
  | ['app-versions', { on: boolean }]
  /** Windows' sound with the notifications. */
  | ['notifications/sound', { on: boolean }]
  /** Where the notifications appear. */
  | ['notifications/where', { where: NotifyWhere }]
  /** What wayPoint calls the pilot; empty clears it. Taken from wayPoint's own window only. */
  | ['name', { name: string }]
  | ['charts', { on: boolean }]
  /** On: as figures. */
  | ['briefing', { on: boolean }]
  | ['starting', { on: boolean }]
  | ['starting/tool', { id: string; start: boolean }]
  | ['closing', { on: boolean }]
  | ['closing/administrator', { on: boolean }]
  | ['closing/tool', { id: string; close: boolean }]
  | ['pegasus', { on: boolean }]
  | ['pegasus/submit', { on: boolean }]
  | ['flows/swap', { to: string }]
  /** One step up or down in the start order, as the scenario's flow lists it; over MSFS it changes sides. */
  | ['flows/move', { scenario: string; id: string; up: boolean }]
  | ['flows/suggested']
  | ['apps/scan', Record<string, never>?]
  /** One change of one app. `forget` goes alone, and only for an app the pilot added. */
  | ['apps/app', { id: string; on?: boolean; moment?: AppMoment; close?: boolean; options?: string; forget?: true }]
  /** The project on GitHub of an app the pilot added, as typed; empty forgets it. */
  | ['apps/project', { id: string; project: string }]
  | ['wallpaper', { picture?: string; strength?: number; tint?: WallpaperTint; plainInFlight?: boolean; showAircraft?: boolean; panelOpacity?: number; showTips?: boolean; reduceMotion?: boolean }]
  | ['notifications', Partial<Omit<SetupView['notifications'], 'sound' | 'where'>>]
  | ['wallpapers/add', { picture: Blob; thumb: Blob }]
  | ['wallpapers/remove', { id: string }]
  /** The token is sent once and never kept by the page. */
  | ['fr24', { token: string }]
  | ['fr24/remove', Record<string, never>?]
  | ['fr24/usage', Record<string, never>?]
  | ['fr24-ceiling', { ceiling: number }];

/** The pilot pressed Compare with the real flight: the core fetches the track once. The page reads the debrief again. */
export const postCompare = (flightId: string) => post<{ ok: true }>(`/api/flights/${flightId}/real/compare`);

export const getHistory = () => request<HistoryState>('/api/history');
export const postHistoryRead = () => post<HistoryState>('/api/history/read');
/** `preview` names the preview that was on the screen: the core brings in no other. */
export const postBringIn = (preview: string) => post<HistoryState>('/api/history/bring-in', { preview });
export const postDropHistory = () => post<HistoryState>('/api/history/drop');
export const postRemoveHistory = () => post<HistoryState>('/api/history/remove');

/** `version` is the setup as the page showed it: the core refuses a write over one it has since changed. */
export function postSetup(version: string, ...[step, body]: SetupPost): Promise<SetupView> {
  if (step !== 'wallpapers/add') return post<SetupView>(`/api/setup/${step}`, { ...body, version });
  // A form, so the browser writes its own Content-Type. The two names are fixed: the pilot's is never sent.
  const form = new FormData();
  form.append('picture', body.picture, 'picture.jpg');
  form.append('thumb', body.thumb, 'thumb.jpg');
  return request<SetupView>(`/api/setup/${step}`, { method: 'POST', body: form });
}

/** Asks the core to look whether the pilot is still signed in at the sites wayPoint uses for them. */
export const postCheckSessions = () => post<Snapshot>('/api/sessions/check');
/** "Check SimBrief for a plan" on Fly: one press, one read. */
export const postCheckPlan = () => post<Snapshot>('/api/plan/check');
export const postSignIn = (site: SessionSite) => post<Snapshot>(`/api/sessions/${site}/sign-in`);

export type PlanPost =
  // `book`: the press was "Book it for me", and no other that opens the page.
  | { type: 'open'; book?: true }
  // SimBrief's page in the pilot's own browser from now on.
  | { type: 'browser' }
  // "I've booked it", "I've generated it": the one read of the plan. Nothing reads it without a press.
  | { type: 'read' }
  // The older plan that read found, taken by name; SimBrief is not asked again.
  | { type: 'usePlan'; requestId: string }
  | { type: 'useAirports'; requestId: string; from: string; to: string | null }
  | { type: 'skip' | 'done'; ask: AskId }
  | { type: 'retry' }
  // With `site`: the airline's site or myVATSIM in the pilot's browser, whatever wayPoint does itself.
  | { type: 'filingOpen'; site?: true }
  | { type: 'filingRead' }
  // The plan is no longer on the network: filed once more after a look, or gone on without.
  | { type: 'fileAgain' }
  | { type: 'withoutFiling' }
  | { type: 'track' }
  // Another pilot is online with the callsign: the countdown to connecting starts all the same.
  | { type: 'connectAnyway' }
  // vPilot refused to connect: the countdown starts once more.
  | { type: 'connectAgain' }
  | { type: 'clearMessages' }
  // "End this flight", wherever it is: it is kept as incomplete.
  | { type: 'endNow' }
  | { type: 'tonight' }
  | { type: 'goOnWithOld' }
  // "Step away" and each press in its bar.
  | { type: 'away'; press: 'leave' | 'now' | 'stay' | 'back' | 'connect' | 'file' | 'keep' | 'cancel' | 'end' }
  // Brings Pegasus's window forward, or starts it; nothing is written into it.
  | { type: 'trackerOpen' }
  // The report of a finished flight: "Send it", where wayPoint presses it, and "It's sent", which ends Fly's reminder.
  | { type: 'reportSend' }
  | { type: 'reportSent' }
  // A run held by a step that was skipped; and one that gave MSFS up, or saw it close.
  | { type: 'startAnyway' }
  // Everything of the run that is missing, in the flow's order.
  | { type: 'startRest' }
  | { type: 'notBooked'; press: string | null }
  // The booking is gone, or another one: booked once more, flown as it is shown, or gone on without.
  | { type: 'bookAgain' }
  | { type: 'withoutBooking' }
  | { type: 'cameBack' }
  | { type: 'flyBooking'; from: string | null; to: string | null };

/** Everything the pilot presses on a flight with a plan. */
export function postPlan(flightId: string, what: PlanPost): Promise<Snapshot> {
  const flight = `/api/flights/${flightId}`;
  if (what.type === 'open') return post<Snapshot>(`${flight}/plan/open`, what.book ? { book: true } : undefined);
  if (what.type === 'browser') return post<Snapshot>(`${flight}/plan/browser`);
  if (what.type === 'retry') return post<Snapshot>(`${flight}/booking/retry`);
  if (what.type === 'notBooked') return post<Snapshot>(`${flight}/booking/none`, { press: what.press });
  if (what.type === 'bookAgain') return post<Snapshot>(`${flight}/booking/again`);
  if (what.type === 'flyBooking') return post<Snapshot>(`${flight}/booking/fly`, { from: what.from, to: what.to });
  if (what.type === 'cameBack') return post<Snapshot>(`${flight}/booking/back`);
  if (what.type === 'withoutBooking') return post<Snapshot>(`${flight}/booking/without`);
  if (what.type === 'filingOpen') return post<Snapshot>(`${flight}/filing/open`, what.site ? { site: true } : undefined);
  if (what.type === 'filingRead') return post<Snapshot>(`${flight}/filing/read`);
  if (what.type === 'fileAgain') return post<Snapshot>(`${flight}/filing/again`);
  if (what.type === 'withoutFiling') return post<Snapshot>(`${flight}/filing/without`);
  if (what.type === 'trackerOpen') return post<Snapshot>(`${flight}/pegasus/open`);
  if (what.type === 'reportSend') return post<Snapshot>(`${flight}/report/send`);
  if (what.type === 'reportSent') return post<Snapshot>(`${flight}/report/sent`);
  if (what.type === 'startAnyway') return post<Snapshot>(`${flight}/starting/anyway`);
  if (what.type === 'startRest') return post<Snapshot>(`${flight}/starting/rest`);
  if (what.type === 'connectAgain' || what.type === 'connectAnyway') return post<Snapshot>(`${flight}/vpilot/${what.type === 'connectAgain' ? 'again' : 'anyway'}`);
  if (what.type === 'endNow') return post<Snapshot>(`${flight}/end-now`);
  if (what.type === 'goOnWithOld') return post<Snapshot>(`${flight}/go-on`);
  if (what.type === 'tonight') return post<Snapshot>(`${flight}/tonight`);
  if (what.type === 'clearMessages') return post<Snapshot>(`${flight}/messages/clear`);
  if (what.type === 'away') return post<Snapshot>(`${flight}/away/${what.press}`);
  if (what.type === 'track') return post<Snapshot>(`${flight}/network/track`);
  if (what.type === 'read') return post<Snapshot>(`${flight}/plan/read`, { reason: 'made' });
  if (what.type === 'usePlan') return post<Snapshot>(`${flight}/plan/use`, { requestId: what.requestId });
  if (what.type === 'useAirports') {
    return post<Snapshot>(`${flight}/plan/use-airports`, { requestId: what.requestId, from: what.from, to: what.to });
  }
  return post<Snapshot>(`${flight}/asks/${what.ask}/${what.type}`);
}

/** What the pilot says of the way. A yes and a no name the question they answer by its airport and time. */
export const postGoing = (flightId: string, press: GoingPress, airport: string, at: string | null) => post<Snapshot>(`/api/flights/${flightId}/going/${press}`, { airport, at });
/** The answers at the end of a flight that did not go as planned. */
export const postEnd = (flightId: string, press: 'send' | 'no-report' | 'later' | 'disconnect') => post<Snapshot>(`/api/flights/${flightId}/end-question/${press}`);
/** At the warning before the disconnect after parking: this flight is not disconnected any more. */
export const postStay = (flightId: string) => post<Snapshot>(`/api/flights/${flightId}/vpilot/stay`);
/** How a finished flight ended, as the pilot corrects it. What is left out stays as it was seen. */
export const postEndFix = (flightId: string, said: { end?: EndAs; airport?: string; report?: ReportIs }) => post<Snapshot>(`/api/flights/${flightId}/end-correction`, said);
export const postEndFixUndo = (flightId: string) => post<Snapshot>(`/api/flights/${flightId}/end-correction/undo`);
export const postHung = (flightId: string, press: 'wait' | 'crashed', since: string) => post<Snapshot>(`/api/flights/${flightId}/hung/${press}`, { since });

export interface AppChoice { id: string; name: string }

/** The apps to add one from. */
export const getAppChoices = (from: 'installed' | 'running') => request<{ apps: AppChoice[] }>(`/api/apps/choices?from=${from}`);
/** wayPoint opens Windows' file window on the PC; null when the pilot picked nothing. */
export const postAppBrowse = () => post<{ app: AppChoice | null }>('/api/apps/browse');
/** The answer to a notice; `start` approves a changed file. */
export const postAppNotice = (key: string, start: boolean) => post<Snapshot>(`/api/apps/notices/${key}`, { start });

/** A file of wayPoint's own; null when it does not come. */
async function file(url: string, init?: RequestInit): Promise<Response | null> {
  const response = await fetch(url, init).catch(() => null);
  return response?.ok ? response : null;
}
/** A picture that needs the token, so it can't be an address in an <img>; null when there is none to show. */
const picture = async (url: string): Promise<Blob | null> =>
  (await file(url, credentials.token ? { headers: { 'X-WayPoint-Token': credentials.token } } : undefined))?.blob() ?? null;
/** The text of a file that came with the page: open like the page itself, so no token goes along. */
export const fileText = async (url: string): Promise<string | null> => (await file(url))?.text() ?? null;

/** One of the pilot's own wallpapers, and its thumbnail. */
export const getWallpaper = (id: string) => picture(`/api/wallpapers/${id}`);
export const getWallpaperThumb = (id: string) => picture(`/api/wallpapers/${id}/thumb`);

export interface LockState {
  locked: boolean; pinSet: boolean; waitSeconds: number; asksWaiting: number;
  /** ATC messages on the flight page: their number is all a locked page is told. Left out with none. */
  messagesWaiting?: number;
  /** Which listener answered: the PC's own, or the phone and tablet one. A core without the field is the PC's. */
  here?: Here;
  /** A shipped wallpaper only: an own picture is never told to a locked page. */
  wallpaper?: Wallpaper;
}
export type Here = 'pc' | 'device';

export interface PhoneAddress { address: string; name: string; preferred: boolean }
export interface PhoneView {
  on: boolean; listening: boolean; pinSet: boolean; here: Here; port: number;
  addresses: PhoneAddress[]; address: string | null; url: string | null;
  firewall: 'open' | 'likely-blocked' | 'cant-tell' | null; fix: string | null;
  devices: number; problem: { code: string; message: string; fix: string | null } | null;
  /** The switch is on and this PC has no home-network address: no address is shown. */
  cantTell: boolean;
}
export interface PinSettings { pinSet: boolean; lockAfterMinutes: number }

export const getLock = () => request<LockState>('/api/lock');
export const postUnlock = (pin: string) => post<{ token: string | null }>('/api/lock/unlock', { pin });
export const postInput = () => post<LockState>('/api/lock/input');
export const postLockNow = () => post<LockState>('/api/lock/now', undefined, true);
export const getPhone = () => request<PhoneView>('/api/settings/phone');
export const postPhone = (on: boolean, address?: string) => post<PhoneView>('/api/settings/phone', { on, address });
export const postSignOutDevices = () => post<PhoneView>('/api/settings/phone/sign-out');
export const getPin = () => request<PinSettings>('/api/settings/pin');
export const postPin = (pin: string, current?: string) => post<PinSettings & { token: string | null }>('/api/settings/pin', { pin, current });
export const postRemovePin = (current: string) => post<PinSettings>('/api/settings/pin/remove', { current });
export const postLockAfter = (minutes: number) => post<PinSettings>('/api/settings/lock-after', { minutes });

/** Settings › Reset wayPoint: what each reset takes and keeps, and whether it is allowed now. */
export interface ResetOutline { kind: 'settings' | 'everything'; goes: string[]; stays: string[]; untouched: string[] }
export interface ResetView { allowed: boolean; reason: string | null; settings: ResetOutline; everything: ResetOutline; eraseWord: string }
export interface ResetCalls {
  get: () => Promise<ResetView>;
  reset: (kind: 'settings' | 'everything', word: string, copy: boolean) => Promise<{ restarting: true; copy: string | null }>;
}
export const resetCalls: ResetCalls = {
  get: () => request<ResetView>('/api/reset'),
  reset: (kind, word, copy) => post('/api/reset', { kind, word, copy }),
};

/** Settings › Logbook: how the backups stand. `waiting`: for the flight under way to end. */
export interface BackupView {
  on: boolean; state: 'idle' | 'making' | 'waiting'; last: string | null; kept: number;
  /** The copy from before a format upgrade is there. */
  upgrade: boolean; notice: BackupNotice | null;
}
export interface BackupCalls {
  get: () => Promise<BackupView>;
  turn: (on: boolean) => Promise<BackupView>;
  again: () => Promise<BackupView>;
  /** "Close" and "Not now". */
  leave: () => Promise<BackupView>;
  /** The backup the page showed, by when it was made. */
  use: (at: string) => Promise<BackupView>;
  folder: () => Promise<BackupView>;
}
export const backupCalls: BackupCalls = {
  get: () => request<BackupView>('/api/backup'),
  turn: (on) => post('/api/backup/switch', { on }),
  again: () => post('/api/backup/again'),
  leave: () => post('/api/backup/leave'),
  use: (at) => post('/api/backup/use', { at }),
  folder: () => post('/api/backup/folder'),
};

/** "Close" at the line about a damaged settings file. */
export const postLeftOffSeen = () => post<SetupView>('/api/setup/left-off/seen');

/** Settings › Phone and tablet, "In the sim's tablet". `adds`, `updates` and `removes` wait for MSFS to close. */
export interface TabletView {
  state: 'off' | 'adds' | 'updates' | 'removes' | 'added' | 'notFound' | 'foreign' | 'failed' | 'someLeft' | 'leftOut';
  /** Add was pressed, and not Remove since. */
  wanted: boolean;
  /** It waits because nothing says whether MSFS runs. */
  unsure: boolean;
  /** With `notFound`: Remove was pressed, and waits for the folder. */
  removing?: boolean;
  /** Windows' own words. */
  reason?: string | null;
  /** The package folder's name. */
  folder?: string | null;
}
export interface TabletCalls {
  get: () => Promise<TabletView>;
  add: () => Promise<TabletView>;
  remove: () => Promise<TabletView>;
  /** Opens Windows' folder window on the PC, and answers when it is closed. */
  folder: () => Promise<TabletView>;
}
export const tabletCalls: TabletCalls = {
  get: () => request<TabletView>('/api/tablet'),
  add: () => post('/api/tablet/add'),
  remove: () => post('/api/tablet/remove'),
  folder: () => post('/api/tablet/folder'),
};

/** Whether MSFS can show a notification now, and if not, why. */
export interface NotifySim { state: 'ready' | 'settling' | 'silent' | 'noFlight' | 'notRunning' | 'cantTell' | 'add' | 'missing' | 'adds' | 'updates'; windowsOff?: boolean }
/** Where the test really went. */
export interface NotifySent { windows: boolean; sim: boolean; windowsOff?: boolean }
export const notifyCalls = {
  sim: () => request<NotifySim>('/api/setup/notifications/sim'),
  test: () => post<NotifySent>('/api/setup/notifications/test'),
};

/** "Not now" at the line about newer versions of the apps of a flow. It hides that line until the next start of wayPoint, or until a newer version is out. */
export const postAppsLater = (scenario: string) => post<Snapshot>('/api/apps/updates/later', { scenario });

/** "Not this version" at an app's row in Flows: it is told of again when a higher one is out. Only on the PC. */
export const postAppSkip = (id: string) => post<SetupView>('/api/apps/updates/skip', { id });

/** Check now, Later, and Update and restart: the last fetches the new version, closes wayPoint and starts it again. Refused during a flight. */
export type UpdatePress = 'check' | 'later' | 'install';
export const postUpdate = (what: UpdatePress) => post<UpdateView>(`/api/update/${what}`);

/** What a report is made of, and the answer to the line about a crash. */
export const reportCalls: ReportCalls = {
  facts: (kind, last) => request<ReportFact[]>(`/api/report/facts?kind=${kind}${last ? '&last=1' : ''}`),
  crashSeen: () => post('/api/report/crash/seen'),
};
