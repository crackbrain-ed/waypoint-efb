// The bar of a time away from VATSIM: the core says where it stands, the words are here.
import type { PlanPost } from './answer.ts';
import { readingWords } from './reading.ts';
import type { AwayView, Snapshot } from './state.ts';
import { isAirline, networkOf } from './viewModel.ts';
import { durationText, formatNumber, formatTime, inAbout } from './wire/format.ts';

export interface AwayPressed { words: string; what: PlanPost; icon?: string }
export interface AwayBar {
  title: string; line: string;
  /** The one filled button, and the other ways beside it. */
  main?: AwayPressed; others?: AwayPressed[];
  /** wayPoint is at it: nothing is wanted, whatever the pilot may press. */
  waits?: boolean;
  /** The line is a reading of VATSIM under way. */
  reads?: boolean;
  /** The line tells how long until something, anew in each snapshot. */
  ticks?: boolean;
  copies?: [string, string | null][];
  /** A line only, as the bar is without anything to do. Its press stands small beside it. */
  quiet?: true;
}

const AIRLINE = (net: string) => `Your airline may not count time off ${net}.`;
const BY_HAND = 'Disconnect in vPilot', TO_PASTE = 'what to paste in vPilot.';
const MYSELF = 'File it myself', LOOK = 'Look at myVATSIM';
const press = (words: string, name: Extract<PlanPost, { type: 'away' }>['press']): AwayPressed => ({ words, what: { type: 'away', press: name } });
const stayConnected = [press('Stay connected', 'stay')];
const carryOn = press('Go on without it', 'end');
const connectNow = press('Connect now', 'connect');
const fileAgain = press("File SimBrief's plan", 'file');
const myself: AwayPressed = { words: MYSELF, icon: 'external', what: { type: 'filingOpen', site: true } };
const look: AwayPressed = { words: LOOK, icon: 'external', what: { type: 'filingOpen' } };
const sentences = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(' ');

/** What calls the pilot back, first what is already so. */
function ahead(s: Snapshot, away: AwayView): string {
  const { place, atc } = s.flight!;
  const route = place && 'next' in place ? place : null;
  const down = s.stage.id === 'descent' || s.stage.id === 'approach';
  const tod = down ? 'Your aircraft has started down'
    : route?.todMinutes != null ? `Top of descent ${inAbout(route.todMinutes)}` : 'Top of descent: not known';
  const next = atc?.next[0];
  const station = atc?.state === 'none' || atc?.state === 'ok' && !next ? 'No ATC online ahead'
    : next && next.minutes !== null ? `Next ATC ${next.callsign}, likely in ${durationText(next.minutes * 60000)}`
      : next && next.distanceNm !== null ? `Next ATC ${next.callsign}, likely in ${formatNumber(next.distanceNm)} NM` : ['Next ATC: not known', atc?.why?.replace(/\.$/, '')].filter(Boolean).join('. ');
  return [away.here && `${away.here.callsign} is online where you are`, tod, station].filter(Boolean).join(' · ');
}

const ifGone = {
  files: "If it is gone, wayPoint files SimBrief's plan once.",
  asks: "If there is none, wayPoint asks before it files SimBrief's plan.",
  filed: 'wayPoint has filed it once already and does not file it again.',
  byHand: 'If it is gone, you file it yourself.',
};

/** The connection ended without wayPoint's doing, or the pilot chose to stay off it. */
function unaskedBar(away: AwayView, airline: string | false, net: string): AwayBar {
  const off = away.sinceUnknown ? `Off ${net}` : `Off ${net} since ${formatTime(away.since)}`;
  // Without vPilot's word it is VATSIM's data that says so.
  const other = away.observer && (away.noPlugin ? `${net} shows you as ${away.observer}, not ${away.callsign}` : `vPilot is connected as ${away.observer}, not ${away.callsign}`);
  if (away.quiet) return { title: off, line: `${other || off}. You chose to stay off.`, main: press('Reconnect', 'back'), quiet: true };
  const asks = { main: press('Reconnect', 'back'), others: [press('Stay off', 'stay')] };
  const unsaved = away.notSaved && "wayPoint can't save the flight, so it did not connect.";
  if (other) return {
    title: other,
    line: sentences(unsaved, 'wayPoint does not count that as this flight.', away.noPlugin
      ? `Reconnect shows ${TO_PASTE}` : 'Reconnect asks again before it ends that connection.'), ...asks,
  };
  return {
    title: away.sinceUnknown ? `Off ${net}. wayPoint doesn't know since when. It was not watching.` : off,
    line: sentences(unsaved, "wayPoint doesn't know why the connection ended.", ...(away.ifGone === 'first' ? [away.noPlugin && away.why, away.noPlugin ? `Reconnect files your flight plan again, then shows ${TO_PASTE}`
      : `Reconnect files your flight plan again, then connects you as ${away.callsign}.`] : away.noPlugin
      ? [away.why, `Reconnect checks who is online, then shows ${TO_PASTE}`]
      : [`Reconnect connects vPilot as ${away.callsign} and looks for your flight plan.`,
        away.ifGone && ifGone[away.ifGone]]), airline),
    ...asks,
  };
}

export function awayBar(s: Snapshot): AwayBar | null {
  const away = s.flight?.away;
  if (!away) return null;
  const net = networkOf(s.flight!.start?.scenario);
  const airline = isAirline(s.flight!.start?.scenario) && AIRLINE(net);
  const stayAway = [press(away.unasked ? 'Stay off' : 'Stay away', 'cancel')];
  const before = away.seenFiled ? 'The filed plan read' : away.unasked ? 'Before the connection ended it read' : 'When you left it read';
  const back = `Back on ${net} as ${away.callsign}`;
  // The pilot's own page, for as long as the filing is theirs.
  const mine = away.byHand ? myself : undefined;
  switch (away.step) {
    case 'askLeave': return {
      title: away.here ? 'Ask the controller before you leave' : `Step away from ${net}`,
      line: away.notSaved ? `wayPoint can't save the flight, so it did not disconnect. ${away.here ? `${BY_HAND} once they agree.` : 'If a controller covers you, tell them first. Then disconnect in vPilot.'}`
        : sentences(away.here ? `${away.here.callsign} · ${away.here.frequency} is online here. VATSIM asks for their permission first.`
          : "wayPoint doesn't know if a controller covers you. If one does, tell them first.", airline),
      main: press('Disconnect now', 'now'), others: stayConnected,
    };
    case 'leaving': return { title: `Leaving ${net}`, line: 'wayPoint asked vPilot to disconnect.' };
    case 'leaveByHand': return {
      title: BY_HAND, line: 'vPilot did not disconnect. wayPoint will see it when you have.', others: stayConnected,
    };
    case 'away': return away.unasked ? unaskedBar(away, airline, net) : {
      title: `Away, offline since ${formatTime(away.since)}`,
      line: sentences(away.notSaved && "wayPoint can't save the flight, so it did not connect.", ahead(s, away),
        airline && Date.parse(s.now) - Date.parse(away.since) < 60000 && `· ${airline}`),
      main: press("I'm back", 'back'), ticks: true,
    };
    case 'checking': return { title: `Going back to ${net}`, line: readingWords('online', net), reads: true };
    case 'taken': return {
      title: `${away.callsign} is already online, flown by someone else`, line: `Press ${away.unasked ? 'Reconnect' : "I'm back"} again when it is free.`,
      main: press('Connect anyway', 'connect'), others: stayAway,
    };
    case 'connectedAs': return {
      title: `vPilot is connected as ${away.observer ?? 'another flight'}`, line: `Connect now ends that and connects ${away.callsign}.`,
      main: connectNow, others: stayAway,
    };
    case 'coordinate': return {
      title: away.here ? `${away.here.callsign} is online here · ${away.here.frequency}` : 'A controller is online here',
      line: 'VATSIM asks you to agree your return first: connect as an observer in vPilot and message them.', main: connectNow, others: stayAway,
    };
    case 'observer': return {
      title: away.observer ? `You are an observer as ${away.observer}` : 'You are an observer',
      line: `When ${away.here?.callsign ?? 'the controller'} agrees, press Connect now. wayPoint ends the observer connection and connects your flight.`,
      main: connectNow, others: stayAway,
    };
    case 'cantTellAtc': return {
      title: "wayPoint doesn't know who is online here", line: "Look at vPilot's controller list before you connect.", main: connectNow, others: stayAway,
    };
    case 'filingFirst': return { title: 'Filing your flight plan again', line: away.line ?? `wayPoint connects you to ${net} once it is filed.`, others: stayAway, waits: true };
    case 'planNotFiled': {
      const way = away.filed || !away.button ? undefined : away.button === MYSELF ? myself : { ...look, words: away.button };
      return { title: `You are still off ${net}`, line: away.line ?? '', main: way ?? press(away.filed ? 'Connect now' : 'Connect anyway', 'connect'), others: [...(way ? [press('Connect anyway', 'connect')] : []), ...stayAway] };
    }
    case 'connecting': return { title: `Connecting as ${away.callsign}`, line: 'wayPoint asked vPilot to connect.', others: stayAway, waits: true };
    case 'connectByHand': return {
      title: 'Connect in vPilot', line: away.line ?? 'wayPoint goes on once you are connected.', copies: [['Callsign', away.callsign], ['Type', away.type]],
      others: stayAway,
    };
    case 'lookingForPlan': return { title: back, line: readingWords('filedPlan', net), reads: true, main: mine, others: mine && [carryOn], waits: !mine };
    case 'planUnread': return {
      title: "wayPoint doesn't know if your flight plan is attached", line: `No connection to ${net}. wayPoint keeps looking.`, main: mine, others: [carryOn], waits: !mine,
    };
    case 'planWaits': return { title: back, line: 'A plan is filed, not attached yet.', main: mine, others: [carryOn], waits: true };
    case 'planChanged': return {
      title: `Your flight plan on ${net} has changed`, line: `It now reads ${away.mine}. ${before} ${away.theirs}.`,
      main: press('Keep this plan', 'keep'), others: [away.fileByHand ? myself : mine ?? fileAgain],
    };
    case 'planGone': return {
      title: away.mine ? `Your flight plan is no longer on ${net}` : `No flight plan of yours is on ${net}`,
      line: away.mine ? `${before} ${away.mine}. SimBrief's plan says ${away.theirs}.` : `SimBrief's plan says ${away.theirs}. File SimBrief's plan files it once.`, main: fileAgain, others: [myself, carryOn],
    };
    case 'planByHand': return { title: `Your flight plan is no longer on ${net}`, line: 'wayPoint does not file this one. It will see yours.', main: myself, others: [carryOn] };
    case 'filing': return {
      title: 'Filing your flight plan again', line: away.line ?? '',
      main: !away.button ? undefined : away.button === MYSELF ? myself : { ...look, words: away.button }, others: away.button ? [carryOn] : undefined,
    };
    case 'filingUnknown': return { title: "wayPoint doesn't know if the plan was filed.", line: `${net} doesn't show it yet. wayPoint keeps looking.`, main: look, others: [carryOn] };
    case 'back': {
      const online = !away.online ? 'not known' : away.online.length === 0 ? 'No ATC online' : away.online.map((a) => `${a.callsign} ${a.frequency}`).join(', ');
      return { title: back, line: `${back}.${away.filed ? ' wayPoint filed your flight plan again.' : ''} Check your squawk${away.squawk ? `: ${away.squawk} as last assigned` : ''}. Online here: ${online}.`, quiet: true };
    }
  }
}
