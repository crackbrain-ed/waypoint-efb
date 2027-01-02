// The sources of the maps that no pinned answer of the core has a value for, each with the C# record and member that sends it
// (wire/contract.test.ts), or the text that writes it where it is written without a member. One that a pinned answer holds comes off the list, and one that is neither pinned nor here fails.
import type { ReaderId } from '../wire/select.ts';

const S = 'WayPoint.Core/Session/Snapshot.cs', OFFER = 'WayPoint.Core/Aircraft/StartOffer.cs', AWAY = 'WayPoint.Core/Session/FlightSession.Away.cs',
  ATC = 'WayPoint.Core/Network/AtcAhead.cs', WX = 'WayPoint.Core/Weather/AirportWeather.cs', REPORT = 'WayPoint.Core/Weather/WeatherReport.cs',
  SETUP = 'WayPoint.App/SetupService.cs', EVENTS = 'WayPoint.Core/Events/EventsView.cs', AIRLINE = 'WayPoint.Core/Events/AirlineEvents.cs',
  INSIGHTS = 'WayPoint.Core/Insights/InsightsView.cs', HISTORY = 'WayPoint.App/HistoryService.cs', PROFILES = 'WayPoint.App/SessionWorker.cs',
  AIRPORT = 'WayPoint.App/AirportView.cs', LOCK = 'WayPoint.App/LockRoutes.cs', PHONE = 'WayPoint.App/PhoneAccess.cs', RESET = 'WayPoint.App/ResetService.cs',
  BACKUP = 'WayPoint.App/BackupService.cs', TABLET = 'WayPoint.App/TabletService.cs', NOTIFY = 'WayPoint.App/ToastService.cs';

export const unpinned: Partial<Record<ReaderId, [file: string, member: string | { text: string }]>> = {
  'live.recorderProblem': [S, 'RecorderView.Problem'], 'live.backupNotice': [S, 'Snapshot.Backup'], 'live.update': [S, 'Snapshot.Update'], 'live.appUpdates': [S, 'Snapshot.AppUpdates'],
  'live.leftOff': [S, 'Snapshot.LeftOff'], 'live.hand': [S, 'Snapshot.Hand'], 'live.crashedLastTime': [S, 'Snapshot.CrashedLastTime'], 'live.showTips': [S, 'LookView.ShowTips'], 'live.figuresBrief': [S, 'SetupBrief.BriefFigures'], 'live.wallpaper': [S, 'Snapshot.Wallpaper'], 'live.boxes': [S, 'LookView.PanelOpacity'],
  'live.disconnectsOnNext': [S, 'FlightView.DisconnectsOnNext'], 'live.unsentReport': [S, 'Snapshot.UnsentReport'], 'live.unsentReportFlight': [S, 'Snapshot.UnsentReportFlight'], 'live.unsentReportTracker': [S, 'Snapshot.UnsentReportTracker'], 'live.unsentReportElsewhere': [S, 'Snapshot.UnsentReportElsewhere'], 'live.unsentReportCount': [S, 'Snapshot.UnsentReportCount'], 'live.unsentReportAt': [S, 'Snapshot.UnsentReportAt'], 'live.unsentReportStands': [S, 'Snapshot.UnsentReportStands'], 'live.parkedDisconnect': [S, 'Snapshot.ParkedDisconnect'], 'live.stillConnected': [S, 'Snapshot.StillConnected'],
  'live.airlineAirport': [S, 'Snapshot.AirlineAirport'], 'live.jumpseat': [S, 'Snapshot.Jumpseat'], 'live.jumpseatAt': ['WayPoint.Core/Booking/JumpseatSteps.cs', 'JumpseatView.At'],
  'live.listsAirline': [S, 'ListsStamp.Airline'], 'live.listsAt': [S, 'ListsStamp.At'],
  'live.scenarios': [S, 'SetupBrief.Scenarios'], 'live.found': [S, 'Snapshot.Found'],
  'live.offerFlown': [OFFER, 'StartOffer.Flown'], 'live.offerCallsign': [OFFER, 'StartOffer.Callsign'], 'live.offerPlan': [OFFER, 'StartOffer.Plan'],
  'live.offerPlanLook': [OFFER, 'StartOffer.PlanLook'],
  'live.slew': ['WayPoint.Core/Session/FlightSession.cs', { text: '["slew"] = View(true)' }], 'debrief.slew': [S, 'FiguresView.Slew'],
  'live.simRate': ['WayPoint.Core/Session/FlightSession.cs', { text: '["simRate"] = View(rate)' }], 'debrief.simRate': [S, 'FiguresView.SimRate'],
  // No typed member: the tracker's plugin has a key of its own on the flight, made of its id.
  'live.trackerIdle': ['WayPoint.Core/Plans/PlanFlow.Tracker.cs', { text: '[$"{id}NotStarted"] = line' }],
  'live.atcNext': [ATC, 'AtcAheadView.Next'], 'live.atcUnplaced': [ATC, 'AtcAheadView.NearUnplaced'],
  // The example is flown without a G, so its answers hold the reason alone.
  'live.touchdownG': [S, 'TouchdownView.G'], 'live.touchdownWord': [S, 'TouchdownView.Word'], 'live.touchdownLimit': [S, 'TouchdownView.Limit'],
  'live.standing': [S, 'FlightView.BookingStanding'],
  'live.planGone': [S, 'FlightView.PlanGone'],
  'live.staysOpen': [S, 'FlightView.StaysOpen'], 'live.endQuestion': [S, 'FlightView.EndQuestion'], 'live.startedAgainAt': [S, 'FlightView.StartedAgainAt'], 'live.messages': [S, 'FlightView.Messages'], 'live.offSince': [S, 'FlightView.OffSince'],
  'live.awayLine': [AWAY, 'AwayView.Line'],
  'live.awayObserver': [AWAY, 'AwayView.Observer'],
  'live.awayOnline': [AWAY, 'AwayView.Online'], 'live.awaySquawk': [AWAY, 'AwayView.Squawk'],
  'live.weatherWas': [WX, 'AirportWeatherView.Was'], 'live.weatherDiffers': [WX, 'AirportWeatherView.Differs'], 'live.windGust': [REPORT, 'WeatherReport.GustKt'], 'live.windAcrossGust': [WX, 'AirportWeatherView.AcrossGustKt'],
  'live.visibilityLowest': [REPORT, 'WeatherReport.LowestM'], 'live.cloudKinds': [REPORT, 'CloudLayer.Kind'], 'live.weatherUnread': [REPORT, 'WeatherReport.Unread'],
  'live.transitionLevel': [REPORT, 'WeatherReport.TransitionLevel'],
  'lists.switchAt': ['WayPoint.Core/Booking/AirlineIdentity.cs', 'AirlineSwitch.At'],
  'setup.featuredAt': [S, 'SetupBrief.FeaturedAt'], 'setup.trafficEnding': [SETUP, 'RealAccountView.Last4'],
  'setup.plannerInBrowser': [S, 'SetupBrief.PlanInBrowser'], 'setup.traffic': [SETUP, 'RealAccountView.HasKey'], 'setup.trafficUsage': [SETUP, 'RealAccountView.SourceLast30Days'],
  'setup.trafficLimit': [SETUP, 'RealAccountView.Ceiling'], 'setup.trafficLeft': [SETUP, 'RealAccountView.Left'], 'setup.picture': [SETUP, 'WallpaperSetup.Picture'], 'setup.ownPictures': [SETUP, 'WallpaperSetup.Own'],
  // Left out while it is off.
  'live.closesAdministrators': [S, 'SetupBrief.CloseAdministrators'], 'setup.closesAdministrators': [S, 'SetupBrief.CloseAdministrators'],
  // Pinned as nothing: no fixture holds a name.
  'setup.callMe': [SETUP, 'SetupView.CallMe'],
  'live.pluginReasons': ['WayPoint.Core/Setup/ProgramList.cs', 'PluginUse.Reason'], 'live.pluginLines': ['WayPoint.Core/Setup/ProgramList.cs', 'PluginUse.Line'],
  // All are on in the pinned ones.
  'live.offPlugins': ['WayPoint.Core/Setup/ProgramList.cs', 'PluginUse.On'],
  'live.needs': [S, 'Snapshot.Needs'],
  // No pinned flight has a place that was read.
  'live.airportPlace': [S, 'FlightView.AirportPlace'], 'live.keptPlaces': [S, 'FlightView.KeptPlaces'],
  // No pinned flight has a rejected take-off or a go-around.
  'live.rejections': [S, 'FlightView.Rejections'], 'live.goArounds': [S, 'FlightView.GoArounds'], 'live.afterRejected': [S, 'FlightView.AfterRejected'],
  // Nor an emergency.
  'live.emergency': [S, 'FlightView.Emergency'], 'live.afterEmergency': [S, 'FlightView.AfterEmergency'],
  // Every flight of the pins goes to its destination.
  'live.notHeadingThere': [S, 'FlightView.NotHeadingThere'], 'live.goingAsk': [S, 'FlightView.GoingAsk'], 'live.hungAsk': [S, 'FlightView.HungAsk'], 'live.goingTo': [S, 'FlightView.GoingTo'],
  // Nor does a tracker stop in one.
  'live.trackerGone': [S, 'FlightView.TrackerGone'],
  // Only for a page that asks by name and may switch; the pinned answer is the one without.
  'plugins.use': ['WayPoint.Core/Plugins/PluginCatalogue.cs', 'CataloguePlugin.Use'],
  // All is on in the one that is read here.
  'plugins.off': ['WayPoint.Core/Plugins/PluginCatalogue.cs', 'CataloguePlugin.IsOff'], 'plugins.whenOff': ['WayPoint.Core/Plugins/PluginCatalogue.cs', 'CataloguePlugin.WhenOff'],
  'plugins.reasons': ['WayPoint.Core/Plugins/PluginCatalogue.cs', 'CataloguePlugin.Reason'], 'plugins.keptKeys': ['WayPoint.Core/Plugins/CataloguePage.cs', 'CataloguePage.Kept'],
  'events.airline': [AIRLINE, 'AirlineEventsView.Events'], 'events.airlineAt': [AIRLINE, 'AirlineEventsView.At'], 'events.airlineReadAt': [AIRLINE, 'AirlineEventsView.ReadAt'],
  'events.airlineLimit': [AIRLINE, 'AirlineEventsView.Limit'], 'events.network': [EVENTS, 'EventsView.Network'], 'events.networkAt': [EVENTS, 'EventsView.NetworkAt'],
  'events.networkReadAt': [EVENTS, 'EventsView.NetworkReadAt'], 'events.places': [EVENTS, 'EventsView.Places'],
  'debrief.real': [S, 'DebriefView.Real'],
  'insights.before': [INSIGHTS, 'InsightsView.Before'], 'insights.latest': [INSIGHTS, 'HomeView.Latest'], 'insights.latestNotes': [S, 'DebriefView.Notes'],
  'insights.latestProfile': [S, 'ProfileView.Points'], 'insights.muted': [INSIGHTS, 'CoachingView.Muted'],
  'insights.goesWith': ['WayPoint.Core/Insights/Answers.cs', 'AnswersView.GoesWith'],
  'approaches.flown': [INSIGHTS, 'ApproachesView.Approaches'], 'approaches.points': [INSIGHTS, 'FlownApproach.Points'],
  'history.state': [HISTORY, 'HistoryStateView.State'], 'history.hasId': [HISTORY, 'HistoryStateView.HasId'], 'history.read': [HISTORY, 'HistoryStateView.Read'],
  'history.total': [HISTORY, 'HistoryStateView.Total'], 'history.problem': [HISTORY, 'HistoryStateView.Problem'], 'history.preview': [HISTORY, 'HistoryStateView.Preview'],
  // The two kept sets have nothing still to come.
  'flightSet.toCome': ['WayPoint.Core/Insights/FlightSet.cs', 'FlightSetView.ToCome'],
  'profiles.listed': [PROFILES, 'ProfilesView.Listed'], 'profiles.saved': [PROFILES, 'ProfilesView.Saved'], 'profiles.remembered': [PROFILES, 'ProfilesView.Remembered'],
  'airports.icao': [AIRPORT, 'AirportView.Icao'], 'airports.name': [AIRPORT, 'AirportView.Name'], 'airports.country': [AIRPORT, 'AirportView.Country'],
  'airports.lat': [AIRPORT, 'AirportView.Lat'], 'airports.lon': [AIRPORT, 'AirportView.Lon'],
  'lock.here': [LOCK, 'LockAnswer.Here'], 'lock.locked': [LOCK, 'LockAnswer.Locked'], 'lock.waitSeconds': [LOCK, 'LockAnswer.WaitSeconds'], 'lock.asksWaiting': [LOCK, 'LockAnswer.AsksWaiting'],
  // Both are written where they are answered, without a record of their own.
  'pin.set': [LOCK, { text: 'Settings() => new { pinSet = pin.PinSet, lockAfterMinutes = ' }], 'pin.lockAfter': [LOCK, { text: ', lockAfterMinutes = pin.LockAfterMinutes }' }],
  'phone.on': [PHONE, 'PhoneView.On'], 'phone.address': [PHONE, 'PhoneView.Address'],
  'reset.allowed': [RESET, 'View.Allowed'], 'reset.reason': [RESET, 'View.Reason'],
  'backup.on': [BACKUP, 'BackupView.On'], 'backup.last': [BACKUP, 'BackupView.Last'],
  'tablet.state': [TABLET, 'TabletView.State'], 'tablet.reason': [TABLET, 'TabletView.Reason'],
  // The first two are written where they are answered, without a record of their own.
  'notify.sim': ['WayPoint.App/NotifyRoutes.cs', { text: 'Results.Json(new { state = ' }], 'notify.windowsOff': ['WayPoint.App/NotifyRoutes.cs', { text: 'windowsOff = shows == false }' }], 'notify.sent': [NOTIFY, 'NotifyTested.Windows'],
};
