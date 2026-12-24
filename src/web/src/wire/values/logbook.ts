// The Logbook and its figures: the flights, the last flight, the approaches, the pilot, the aircraft, the airports, the evenings.
import type { ValueRow } from '../rows.ts';

const G = [{ source: 'LogRow.g', task: 'C9' }, { source: 'LogRow.word', task: 'C9' }] as const;
const G_LIMIT = [{ source: 'TypeCard.limit', task: 'C9' }] as const;
const UNTOLD = { says: "today's words" } as const;

export const logbook = {
  'log.trend': { shows: 'The landings as one line', reads: ['insights.trend'], shape: ['insightsCharts.linePath', 'insights.rateTrend'], missing: { says: 'no line under two' }, pace: 'press', until: 'F2' },
  'log.lead': { shows: 'The chosen landing', reads: ['insights.trend'], shape: ['insights.ratesText'], missing: { sign: 'Not recorded' }, pace: 'press', until: 'F2' },
  'log.say': { shows: 'One sentence', reads: ['insights.latest', 'insights.band'], shape: ['insightsHome.kicker', 'insightsHome.homeNotes'], missing: { says: 'no sentence' }, pace: 'press', until: 'F2' },
  'log.rows': { shows: 'The flights', reads: ['insights.logbook', 'insights.importedRows'], shape: ['Logbook.Logbook', 'insights.routeText'], missing: { says: 'imported ones keep their mark' }, pace: 'press', until: 'F2' },
  'log.tabs': { shows: 'The figures of the tabs', reads: ['insights.flights', 'approaches.flown'], shape: ['insights.untold'], missing: UNTOLD, pace: 'press', until: 'F2' },
  'log.reading': { shows: 'That the flights are read', reads: [], page: "the page's own read of the insights", shape: ['InsightsPages.InsightsPages'], missing: 'never', pace: 'open', until: 'F2' },
  'log.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.through'], shape: ['insights.measure'], missing: 'never', pace: 'open', until: 'F2' },

  'ins.first': { shows: 'The first page, with no flights', reads: ['insights.flights', 'history.state', 'history.hasId'], shape: ['InsightsPages.FirstHome'], missing: 'never', pace: 'open', until: 'H1' },
  'ins.imported': { shows: 'Imported history and no recorded flight, on every tab', reads: ['insights.flights', 'insights.imported'], shape: ['InsightsPages.InsightsPages', 'InsightsYou.InsightsYou'], missing: 'never', pace: 'open', until: 'H1' },
  'ins.g': {
    shows: 'G at touchdown with its word, wherever a landing is named', reads: ['insights.logbook'], shape: ['stage/insights/touch.ts'], missing: { says: 'the landing rate leads, with its band and no word' }, pace: 'open',
    newInCore: [...G, { source: 'TrendPoint.g', task: 'C9' }, { source: 'TrendPoint.word', task: 'C9' }], until: 'H1',
  },
  'ins.g.how': { shows: 'How the G is judged', reads: [], shape: ['stage/insights/touch.ts'], missing: { says: 'the general limit, said as such' }, pace: 'open', newInCore: G_LIMIT, until: 'H1' },
  'ins.last.head': { shows: 'The last flight, its date and route, and its landing rate', reads: ['insights.logbook', 'insights.latest', 'insights.band'], shape: ['insightsHome.kicker', 'insightsHome.answers'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H1' },
  'ins.last.say': { shows: "The last flight's sentence", reads: ['insights.band'], shape: ['stage/insights/last.ts'], missing: { says: "only the band's word" }, pace: 'open', newInCore: [{ source: 'Insights.home.run', task: 'C8' }], until: 'H1' },
  'ins.last.answers': { shows: 'Stable, in the air, flight score', reads: ['insights.latest'], shape: ['insightsHome.answers'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H1' },
  'ins.last.ring': { shows: 'The landing score', reads: ['insights.latestScore'], shape: ['insightsHome.ring'], missing: { sign: 'No score yet' }, pace: 'open', until: 'H1' },
  'ins.last.parts': { shows: 'The parts of the landing score', reads: ['insights.latestScore'], shape: ['insightsHome.notMeasured'], missing: { says: 'a part with its reason' }, pace: 'open', until: 'H1' },
  'ins.last.profile': { shows: 'The flown profile over the plan', reads: ['insights.latestProfile'], shape: ['insightsHome.flownProfile'], missing: { says: "The recording of this flight can't be read." }, pace: 'open', until: 'H1' },
  'ins.last.notes': { shows: 'What went well, and what to try', reads: ['insights.latestNotes'], shape: ['insightsHome.homeNotes'], missing: 'hide', pace: 'open', until: 'H1' },
  'ins.20': { shows: 'The last 20 flights: rate, gates, score', reads: ['insights.logbook', 'insights.band'], shape: ['insightsHome.strip'], missing: { says: 'a gap; under two rates no chart' }, pace: 'open', until: 'H2' },
  'ins.20.said': { shows: "The chosen flight's sentence", reads: ['insights.logbook'], shape: ['insightsHome.strip'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H2' },
  'ins.form': { shows: 'The six rows of the form', reads: ['insights.form', 'insights.rate', 'insights.latest'], shape: ['insightsHome.formLines'], missing: { says: 'no "was" below 20 flights' }, pace: 'open', until: 'H3' },
  'ins.focus': { shows: 'The goal and its last five', reads: ['insights.goals', 'insights.goalsOpen'], shape: ['FocusPanel.Focus', 'insights.goalName'], missing: { sign: 'No goal yet' }, pace: 'open', until: 'H3' },
  'ins.next': { shows: 'What is next', reads: ['insights.next'], shape: ['InsightsHome.Next'], missing: 'hide', pace: 'open', until: 'H3' },
  'ins.pass': { shows: 'The passport', reads: ['insights.airports', 'insights.home', 'airports.country'], shape: ['insightsHome.stamps'], missing: UNTOLD, pace: 'open', until: 'H4' },
  'ins.rhythm': { shows: 'Flights a week, and the sentence', reads: ['insights.calendar', 'insights.hours'], shape: ['insightsHome.weeks', 'insightsHome.rhythm'], missing: UNTOLD, pace: 'open', until: 'H4' },
  'ins.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', 'InsightsHome.homeMeasure'], missing: 'never', pace: 'open', until: 'H1' },

  'app.how': { shows: 'How it is measured', reads: ['insights.method'], shape: ['insights.measure', 'InsightsApproach.approachMeasure'], missing: 'never', pace: 'open', until: 'H5' },
  'app.height': { shows: 'The height lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.speed': { shows: 'The speed lane', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.config': { shows: 'Flaps and gear along the approach', reads: ['approaches.points'], shape: ['stage/insights/approach.ts', 'approaches.lanes'], missing: { says: 'not drawn, with its reason' }, pace: 'open', until: 'H5' },
  'app.reads': { shows: 'What the approaches show', reads: ['approaches.flown'], shape: ['approaches.settled', 'stage/insights/approach.ts'], missing: { says: 'Too little was recorded to say.' }, pace: 'open', until: 'H5' },
  'app.gates': { shows: 'The gates of the last 20', reads: ['insights.logbook', 'insights.stable'], shape: ['approaches.gatesText'], missing: { says: 'Too little was recorded to say.' }, pace: 'open', until: 'H5' },

  'you.tiles': { shows: 'Flights, block time, online, rate, stable, airports', reads: ['insights.flights', 'insights.blockMinutes', 'insights.online', 'insights.rate', 'insights.stable', 'insights.airportCount', 'insights.imported'], shape: ['InsightsYou.InsightsYou', 'insights.untold'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.rates': { shows: 'Every landing', reads: ['insights.trend', 'insights.rate'], shape: ['insights.ratesText', 'insights.rateTrend'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.scores': { shows: 'The scores', reads: ['insights.scores'], shape: ['InsightsYou.Scores'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.calendar': { shows: 'The calendar', reads: ['insights.calendar'], shape: ['InsightsYou.Calendar'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.hours': { shows: 'The usual hours', reads: ['insights.hours'], shape: ['InsightsYou.Hours'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.months': { shows: 'Hours by month', reads: ['insights.months'], shape: ['InsightsYou.InsightsYou'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.milestones': { shows: 'The milestones', reads: ['insights.milestones'], shape: ['insights.milestoneText'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.muted': { shows: 'The muted notes', reads: ['insights.muted'], shape: ['insights.MUTE_LABELS'], missing: 'hide', pace: 'press', until: 'H6' },

  'ac.rates': { shows: 'The landings of each type', reads: ['insights.types'], shape: ['InsightsAircraft.InsightsAircraft'], missing: { says: 'no landing rate recorded' }, pace: 'open', until: 'H7' },
  'ac.types': { shows: 'The types', reads: ['insights.types'], shape: ['InsightsAircraft.InsightsAircraft'], missing: { sign: 'not recorded' }, pace: 'open', until: 'H7' },
  'ac.type': { shows: 'One type: its figures, airframes and landings', reads: ['insights.types'], shape: ['InsightsAircraft.InsightsType'], missing: { says: 'the reason, for the fuel' }, pace: 'open', newInCore: G_LIMIT, until: 'H7' },
  'ap.map': { shows: 'The globe', reads: ['insights.places', 'insights.routes', 'insights.home'], shape: ['worldMap.project'], missing: { says: 'listed, not drawn' }, pace: 'open', until: 'H8' },
  'ap.list': { shows: 'The airports', reads: ['insights.airports'], shape: ['InsightsAirports.InsightsAirports'], missing: { sign: 'No recorded visit' }, pace: 'open', until: 'H8' },
  'ap.routes': { shows: 'The routes', reads: ['insights.routes'], shape: ['InsightsAirports.InsightsAirports'], missing: UNTOLD, pace: 'open', until: 'H8' },
  'ap.one': { shows: 'One airport', reads: ['insights.airports'], shape: ['InsightsAirports.InsightsAirport'], missing: { sign: 'No recorded visit' }, pace: 'open', until: 'H8' },
  'ev.last': { shows: "The last evening's line", reads: ['insights.lastEvening'], shape: ['insights.PIECE_WORDS'], missing: { says: 'No flight with a Start and a pushback yet.' }, pace: 'open', newInCore: [{ source: 'Piece.step', task: 'C8' }], until: 'H9' },
  'ev.bars': { shows: 'The last 20 evenings', reads: ['insights.evenings', 'insights.eveningMedian'], shape: ['InsightsEvenings.InsightsEvenings'], missing: UNTOLD, pace: 'open', until: 'H9' },
  'ev.caught': { shows: 'What the checks caught', reads: ['insights.caught'], shape: ['insights.caughtText'], missing: UNTOLD, pace: 'open', until: 'H9' },

  'hist.offer': { shows: "The offer of the network's history", reads: ['history.state', 'history.hasId'], shape: ['HistoryPanel.SeedCard'], missing: { says: 'not shown without an ID' }, pace: 'press', until: 'F2' },
  'hist.preview': { shows: 'What the history holds, before it is brought in', reads: ['history.preview', 'history.read', 'history.total', 'history.problem'], shape: ['HistoryPanel.SeedCard'], missing: 'never', pace: 'press', until: 'F2' },
  'hist.in': { shows: 'The history that was brought in', reads: ['insights.imported'], shape: ['HistoryPanel.ImportedPanel'], missing: 'hide', pace: 'press', until: 'F2' },
} as const satisfies Record<string, ValueRow>;
