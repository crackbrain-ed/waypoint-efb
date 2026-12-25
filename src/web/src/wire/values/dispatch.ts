// Dispatch: booking, planning, filing, starting, connecting.
import type { ValueRow } from '../rows.ts';

export const dispatch = {
  'dis.step': { shows: 'The word of the step', reads: ['live.asks', 'live.checks', 'live.starting', 'live.flow'], shape: ['dispatchRun.stepOfAsk', 'dispatchRun.runRows'], missing: { says: 'a stop the flight does not have is not drawn' }, pace: 'step' },
  'dis.state': { shows: 'How a stop stands: working, your turn, failed, done, skipped', reads: ['live.asks'], shape: ['dispatchRun.askWorks', 'asks.doneByWayPoint'], missing: 'never', pace: 'step' },
  'dis.dep': { shows: 'Off blocks', reads: ['live.planOffBlocks', 'live.departureTime'], shape: ['flightBand.offBlockMinutes'], missing: 'plan', pace: 'once' },
  'dis.type': { shows: 'Aircraft', reads: ['live.aircraftType', 'live.aircraft'], shape: ['flightPage.headerMeta'], missing: 'hide', pace: 'once' },
  'dis.net': { shows: 'Network', reads: ['live.flownOn'], shape: ['viewModel.isOnline'], missing: { says: 'Offline' }, pace: 'once' },
  'dis.filing': { shows: 'The plan was sent, and how long it is looked for', reads: ['live.filing', 'live.filingState'], shape: ['usePlanAsk.usePlanAsk'], missing: 'hide', pace: '30 s' },
  'dis.facts': { shows: 'The facts of a finished stop', reads: ['live.plan', 'live.planRead', 'live.filing', 'live.checks', 'live.from', 'live.to', 'live.offPlugins'], shape: ['ticket.ticketView', 'planScreen.fixItems'], missing: 'hide', pace: 'step' },
  'dis.apps': { shows: 'How many apps run, of how many', reads: ['live.startingUp', 'live.startingOf'], shape: ['startRun.runShort'], missing: 'hide', pace: 'step' },
  'dis.apps.row': { shows: 'Each app: icon, name, state', reads: ['live.startingTools', 'live.tools'], shape: ['startRun.rowSays', 'startRun.alreadyWords'], missing: { says: 'a plain sign for an unknown icon' }, pace: 'step' },
  'dis.apps.failed': { shows: "An app that didn't start, and why", reads: ['live.startingTools', 'live.startingWhy'], shape: ['startRun.notUpWords'], missing: 'never', pace: 'step' },
  'dis.apps.sim': { shows: 'The sim is not ready, or was closed', reads: ['live.startingSim', 'live.simLoading'], shape: ['startRun.waitWords', 'viewModel.simComing'], missing: 'never', pace: 'step' },
  'dis.without': { shows: 'What will not happen without the app', reads: ['live.startingTools'], shape: ['stage/starting.ts'], missing: { says: 'no sentence' }, pace: 'step' },
  'dis.over': { shows: 'Both sides of what differs: the plan and the flight as typed, the filing and the plan', reads: ['live.checks', 'live.filing', 'live.asks'], shape: ['planScreen.overFlight'], missing: 'hide', pace: 'step' },
  'more.planRead': { shows: 'When the plan was read, and whether its weights were converted', reads: ['live.planTakenAt', 'live.planConverted'], shape: ['stage/planFacts.ts'], missing: 'hide', pace: 'once' },
  'more.fuel.block': { shows: "The plan's block fuel", reads: ['live.plan'], shape: ['stage/planFacts.ts'], missing: 'hide', pace: 'once' },
  'more.checks': { shows: 'How many checks match, and what is said of the one that differs', reads: ['live.checks'], shape: ['stage/planFacts.ts'], missing: 'hide', pace: 'step' },
  'more.flightTime': { shows: "The plan's time from the take-off to the landing: between the airports at the stand, and in the list of the plan", reads: ['live.planTakeOff', 'live.planLanding'], shape: ['stage/planFacts.ts'], missing: 'hide', pace: 'once' },
  'more.pax': { shows: "The plan's passengers, also where nothing counts them on board", reads: ['live.planPassengers'], shape: ['stage/planFacts.ts'], missing: 'hide', pace: 'once' },
  'more.planStatus': { shows: 'What is known of the plan the aircraft gets, while it is not this one, and that the last read failed', reads: ['live.planRead'], shape: ['text'], missing: 'hide', pace: 'step' },
  'dis.conn': { shows: 'The callsign the client connects as, and the countdown', reads: ['live.askCountdown', 'live.connect'], shape: ['usePlanAsk.usePlanAsk'], missing: 'never', pace: 'snap' },
  'dis.trackerIdle': { shows: 'The tracker has not started tracking', reads: ['live.trackerIdle'], shape: ['usePlanAsk.usePlanAsk'], missing: 'never', pace: 'step' },
} as const satisfies Record<string, ValueRow>;
