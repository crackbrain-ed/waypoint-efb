// Dispatch: booking, planning, filing, starting, connecting.
import type { ValueRow } from '../rows.ts';

export const dispatch = {
  'dis.step': { shows: 'The word of the step', reads: ['live.asks', 'live.checks', 'live.starting', 'live.flow'], shape: ['dispatchRun.stepOfAsk', 'dispatchRun.runRows'], missing: { says: 'a stop the flight does not have is not drawn' }, pace: 'step', until: 'E7' },
  'dis.state': { shows: 'How a stop stands: working, your turn, failed, done, skipped', reads: ['live.asks'], shape: ['dispatchRun.askWorks', 'asks.doneByWayPoint'], missing: 'never', pace: 'step', until: 'E7' },
  'dis.dep': { shows: 'Off blocks', reads: ['live.planOffBlocks', 'live.departureTime'], shape: ['flightBand.offBlockMinutes'], missing: 'plan', pace: 'once', until: 'E7' },
  'dis.type': { shows: 'Aircraft', reads: ['live.aircraftType', 'live.aircraft'], shape: ['flightPage.headerMeta'], missing: 'hide', pace: 'once', until: 'E7' },
  'dis.net': { shows: 'Network', reads: ['live.flownOn'], shape: ['viewModel.isOnline'], missing: { says: 'Offline' }, pace: 'once', until: 'E7' },
  'dis.filing': { shows: 'The plan was sent, and how long it is looked for', reads: ['live.filing', 'live.filingState'], shape: ['usePlanAsk.usePlanAsk'], missing: 'hide', pace: '30 s', until: 'E7' },
  'dis.facts': { shows: 'The facts of a finished stop', reads: ['live.plan', 'live.planRead', 'live.filing', 'live.checks'], shape: ['ticket.ticketView', 'planScreen.fixItems'], missing: 'hide', pace: 'step', until: 'E7' },
  'dis.apps': { shows: 'How many apps run, of how many', reads: ['live.startingUp', 'live.startingOf'], shape: ['startRun.runShort'], missing: 'hide', pace: 'step', until: 'E8' },
  'dis.apps.row': { shows: 'Each app: icon, name, state', reads: ['live.startingTools', 'live.tools'], shape: ['startRun.rowSays', 'startRun.alreadyWords'], missing: { says: 'a plain sign for an unknown icon' }, pace: 'step', until: 'E8' },
  'dis.apps.failed': { shows: "An app that didn't start, and why", reads: ['live.startingTools', 'live.startingWhy'], shape: ['startRun.notUpWords'], missing: 'never', pace: 'step', until: 'E8' },
  'dis.apps.sim': { shows: 'The sim is not ready, or was closed', reads: ['live.startingSim', 'live.simLoading'], shape: ['startRun.waitWords', 'viewModel.simComing'], missing: 'never', pace: 'step', until: 'E8' },
  'dis.without': { shows: 'What will not happen without the app', reads: ['live.startingTools'], shape: ['stage/starting.ts'], missing: { says: 'no sentence' }, pace: 'step', until: 'E8' },
  'dis.conn': { shows: 'The callsign the client connects as, and the countdown', reads: ['live.askCountdown', 'live.connect'], shape: ['usePlanAsk.usePlanAsk'], missing: 'never', pace: 'snap', until: 'E7' },
  'dis.trackerIdle': { shows: 'The tracker has not started tracking', reads: ['live.trackerIdle'], shape: ['usePlanAsk.usePlanAsk'], missing: 'never', pace: 'step', until: 'E7' },
} as const satisfies Record<string, ValueRow>;
