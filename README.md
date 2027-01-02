# wayPoint EFB

**One button gets your sim flight ready.** wayPoint is a free Windows program for Microsoft Flight Simulator 2024. You choose a flight and press **Dispatch**. It books the flight on vAMSYS, plans it in SimBrief and files it on VATSIM, starts your apps in the right order and connects vPilot. Then it follows the flight with you until you park, and writes it into your logbook.

Fly offline? It works too. You need no airline and no VATSIM.

**[Download](https://github.com/crackbrain-ed/waypoint-efb/releases)** · **[See it work](https://waypoint-efb.app/)**

> Booking on vAMSYS is at your own risk. See [Before you use it with vAMSYS](#before-you-use-it-with-vamsys).

![Fly in cruise: the distance to go, the values, the controllers likely online, and the flight as one line with the aircraft on it. Example data.](docs/img/cruise.png)

## What you do for one flight

| How you fly | By hand | With wayPoint |
| --- | --- | --- |
| **For an airline** | Book it on vAMSYS, plan it in SimBrief, file it on VATSIM, start Active Sky, start the sim and wait, start vPilot and connect, start Pegasus and the flight, look up who is online ahead, **fly**, send the report, disconnect vPilot, close your apps | Choose the flight, press Dispatch, **fly** |
| **On VATSIM** | Plan it in SimBrief, file it on VATSIM, start Active Sky, start the sim and wait, start vPilot and connect, look up who is online ahead, **fly**, disconnect vPilot, close your apps | Choose the flight, press Dispatch, **fly** |
| **Offline** | Plan it in SimBrief, start Active Sky, start the sim and wait, start your other apps, **fly**, close your apps | Choose the flight, press Dispatch, **fly** |

If a site needs you, for a sign-in or a security check, wayPoint asks. You can also fly without a SimBrief plan.

## What you get

- **Runs your apps.** Active Sky first, then MSFS, then what needs the sim. Any app on your PC can join, and you set when it starts and whether it closes after the flight. wayPoint asks them to close after MSFS closes, unless you press **Keep them open**.
- **Handles Pegasus.** On an airline flight it presses Pegasus's buttons in your name and submits your flight report. If the flight did not end as planned, it asks you before it sends. Both are on at first; switch them off in **Flows**.
- **Shows the ATC ahead.** Who is likely online where you are and next on your route, with the frequency.
- **Warns about weather.** Thunderstorms and turbulence on your route, and the forecast for your destination.
- **Reconnects you.** If VATSIM drops you, it asks, connects vPilot again, and files again if the plan is gone.
- **Tells you how it went.** The landing, your times against the plan, one thing to try, and the real flight beside yours.
- **Tells you in time.** Before top of descent, when the arrival changes, and how you landed, in Windows or as a card in the sim.
- **Keeps your logbook.** Every flight beside what is usual for you, and what your flights answer: where you start down, where on the runway you land, what crosswind does. All on your PC.
- **Runs on your phone too.** And on a tablet, or in the sim's own tablet.

What it leaves alone: nothing is booked, planned or filed before you press Dispatch. If a form differs from your flight, wayPoint stops and shows you the page. It never cancels or changes a booking, never sees a password and never writes into the aircraft.

It is a tray program with its own window: when you close the window, wayPoint keeps running in the tray. With **Close to the tray** off in Settings, closing exits it, except while a flight or a job of wayPoint is under way. **Exit** in the tray saves your flight first, and asks once if a report is still open. With **Start with Windows** on, wayPoint starts in the tray when you sign in to Windows. It is off at first.

### Every feature

<details>
<summary><b>Dispatch</b></summary>

- **Dispatch, step by step.** wayPoint works on vAMSYS's, SimBrief's and VATSIM's own pages, in a browser window of its own. The window stays hidden and opens only when you are needed: a sign-in, an airline choice, a security check or a problem. Your tools, vPilot (through a plugin) and Pegasus follow. Each step shows who does it and what happened, and nothing starts before the booking, the plan and the filing are confirmed.
- **Five ways to fly.** vAMSYS on VATSIM, vAMSYS offline, SimBrief on VATSIM, SimBrief offline, or Free flight.
- **Your press first.** wayPoint books, plans and files only after you press Dispatch, and presses each site's button at most once per Dispatch. It compares the form with your flight first, and stops if something differs. It never cancels or changes a booking. If you have a booking open already, it asks whether you want to fly that one. If vAMSYS has NOTAMs you must read first, wayPoint says so and waits; **Open the NOTAMs** takes you there. It never confirms one for you. Before your tracker starts it looks whether your booking is still there, and at the gate whether your flight plan is still on VATSIM. If one is gone it asks you: **Book again** and **File it again** look first, and book or file only if it is still missing. Choosing vAMSYS on Fly also reads your airport and your airline's flights.
- **Or do it yourself.** **Book the flight** and **Generate the plan** are on at first; switch either off in Flows and you press the button.
- **Limits.** wayPoint limits how often it asks each online service, and leaves one alone for a while after it refuses.
- **Starts and closes your tools** in your order, what needs the sim only after MSFS is ready: MSFS 2024, Active Sky, vPilot, Pegasus and your own apps. It never starts GSX or Any2GSX. If wayPoint restarts while they still wait, it carries on by itself; if it stopped halfway, **Start the rest** starts what is missing. After MSFS closes, wayPoint counts down and asks Any2GSX, GSX, Active Sky, vPilot and Pegasus to close, unless you press **Keep them open**. It never forces one. An app that runs as administrator stays open, unless you switch on **Also close apps that run as administrator** in **Flows**, on the PC. This closing is on by default, also once for everyone who updates to 1.0.6; switch it off at the foot of **Flows**.
- **Callsign check.** If another pilot is online under your callsign, wayPoint says so before it connects.
- **Events.** Your airline's events from vAMSYS and the VATSIM events in one list, and at the flight they count for. Your airline's events need **Book the flight** on in Flows.
- **Jumpseat.** When vAMSYS has you at another airport than your aircraft, Fly offers a jumpseat there, or to another airport. wayPoint presses it in vAMSYS only after your press, and needs **Book the flight** on in Flows.
- **Airport search.** By ICAO, IATA, name or city, with the airport's name under every code.

</details>

<details>
<summary><b>In flight</b></summary>

- **Follows the flight** from the sim. The line names your stand, the taxiway and the runway, and shows the phase you are in, close up. **Leg** opens it to the whole flight, from parked to on blocks.
- **When a flight goes another way.** A rejected take-off, a turn back, a diversion or a go-around is a branch on the line, with the plan beside it as a dashed line. wayPoint asks which airport you are going to, or you say it yourself: **More**, **Land at another airport**. The landing time, runway, weather and ATC are then those of that airport.
- **Emergency.** Press **More**, **Emergency**, or set squawk 7700 on the network. The nearest medium or large airport stands large on the page, with its distance, longest runway and wind. It is the nearest one, not a recommendation. While it is on, wayPoint sends, closes and disconnects nothing.
- **Silent when you are busy.** No sound, window or notification from lining up to 10,000 ft, and from 10,000 ft down until you have left the runway. A controller's message, the top of descent and an altimeter set wrong still come at once.
- **Weather in plain words** at both ends, from the ATIS on VATSIM or from Active Sky. What can't be read says why.
- **Briefings.** A flight briefing on stand, an arrival briefing from top of descent, a summary once you are parked. They hold the forecast for your destination and the thunderstorm and turbulence SIGMETs on your route. wayPoint reads those from aviationweather.gov and sends it only your destination's airport code. **More**, **Briefing** switches between text and figures.
- **ATC ahead.** On a VATSIM flight the flight page shows who is likely online where you are and next on your route, with the frequency. The sector outlines have no heights, so it always says "likely".
- **ATC is calling you.** A controller's private message, your callsign in a controller's text on frequency, or a SELCAL shows on the flight page and as a notification. So does the end of your connection to VATSIM. It needs **Connect to the network** on in Flows. It does not hear voice and never replies. SELCAL needs a connection made with a code, which wayPoint does not pass by default.
- **A pilot messages you.** Another pilot's private message in vPilot is a notification with their callsign and their text. During take-off and approach it waits, and then comes with its time. The same pilot is told at most once a minute, with the newest text. wayPoint keeps them in memory only and never replies. Switch it off in **Settings › Notifications**. It starts after vPilot's next start, since vPilot loads wayPoint's plugin only then.
- **Step away.** In cruise, **Step away** takes you off VATSIM while the sim flies on. wayPoint calls you before top of descent and before the next ATC, and **I'm back** connects you again with the same callsign. It never leaves or joins VATSIM in the air without your press.
- **Reconnect.** If the connection to VATSIM ends by itself during a flight, also on stand once you were connected, the flight page asks: **Reconnect** or **Stay off**. With **Connect to the network** on, Reconnect connects you once; if a controller is online where you are, it asks you first. Then it looks for your flight plan; if it is gone and **File the plan** is on, wayPoint files it again, once. During take-off, approach and landing it stays quiet.
- **Charts.** Opens your route in Navigraph Charts, in your browser, with your own Navigraph account.
- **Notifications.** When wayPoint needs you, before it acts by itself, and when the flight is done. On stand it tells you when GSX has finished boarding and fuelling. In flight, with a SimBrief plan, it tells you 5 minutes before top of descent. On VATSIM it tells you when a new ATIS at your destination has another runway or QNH. Once you taxi in it tells you your landing rate and G. Each can be switched off in **Settings › Notifications**, and so can their sound.
- **In Windows or in the sim.** With wayPoint in the sim's tablet, a notification can also come as a card in MSFS. **Where** in **Settings › Notifications** is Automatic at first: in the sim while MSFS is in front, else in Windows. Or choose Windows, MSFS or both. What needs a press from you always comes in Windows too. **Send a test** says where it went.
- **Keeps the PC awake** from Dispatch until 30 minutes after you park. The screen may still turn off. Switch it off in Settings.
- **Your tracker in flight.** If Pegasus stops during the flight, wayPoint tells you and offers **Open Pegasus**. It never starts it by itself.
- **MSFS hangs.** After two minutes without a sign of the sim, wayPoint asks: **Keep waiting** or **It crashed**. Only your answer interrupts the flight.
- **Stop for tonight.** One press at the gate, under **More**, ends the evening before the flight. A booking and a filed plan stay, and wayPoint names them.
- **After a restart.** A flight goes on where it was, and so does its end: nothing is sent or closed twice. If wayPoint itself goes down, it starts again by itself, in the tray.
- **End a flight yourself.** A flight that can no longer be cancelled is ended on the flight page: **More**, **End this flight**. In the air it is kept as incomplete, without a score; parked, with its landing and debrief. wayPoint presses nothing in MSFS, vPilot or Pegasus for it.
- **Honest values.** A value it cannot read says what is missing and why, or shows the plan value marked "plan". It never guesses.
- **Read-only towards the sim.** It never writes into the aircraft and never unpauses the sim.

</details>

<details>
<summary><b>After the flight</b></summary>

- **How it ended.** At your destination, back at your departure airport, at another airport, or stopped on the way. If you landed somewhere else, or the tracker was not running all the time, wayPoint asks before it sends the report: **Send it in Pegasus**, **No report** or **Later**. If it saw the end wrong, press **This is not right** in the debrief.
- **Disconnect after parking.** Choose in **Flows** when wayPoint disconnects you from VATSIM: at the stand, 5, 10, 15 or 30 minutes after the engines are off, or never. With minutes it warns you 2 minutes before, and **Stay connected** keeps you online.
- **Logbook.** Every flight is kept on your PC and has a page of its own, with its scores and its landing on the runway. Pick flights by type, landing place, approach, start of descent, touchdown or wind across, and copy them as CSV. Your VATSIM history can be imported.
- **Your last flight.** Insights begins with what was different on it. Seven values, such as the start of descent and the touchdown, stand beside what is usual for you. The usual comes from your own flights, once there are 10 to compare with, for most values on the same type.
- **The whole evening on one line.** Your flight over its plan, from Dispatch to on stand, with the wind along the way, rough air and where ATC was online. Move the aircraft along the line to see what was so at that minute.

  ![Insights: 6 min late into the descent, seven values of the last flight beside your usual, and the flight over its plan with the wind along the way. Example data.](docs/img/insights.png)

- **Your flights answer.** Where do I start down? Am I stable at 1,000 ft? What does crosswind do to my landings? How good is the plan? Each answer opens a page with its flights, and says how it is measured. With too few flights it says how many it needs.

  ![The wind at your last 48 landings, seen from above, landing upwards: each point is a landing, and the farther out it stands, the stronger the wind. Example data.](docs/img/winds.png)

- **Behind a number.** Press an underlined number to see the flights it counts, and open any of them. On a flight's page you can put another one beside it: the same type on the same route or to the same airport.
- **For the next flight.** After 10 flights on a type, or 20 in all, wayPoint names one thing to try. Make it your goal, or choose another. With a flight planned you see your last landing at that airport, if you have landed there. Without one you get up to three ideas from where you are parked.
- **Fly on from here.** In the debrief: opens the next leg from where you are parked and fills in the way back, with your airline's flight and the same aircraft where it fits. If your airline lists no flight back, wayPoint says so and offers a jumpseat. Nothing is booked before you press Dispatch.

</details>

<details>
<summary><b>Phone, tablet and set-up</b></summary>

- **Phone and tablet.** The same page on your home network, behind a PIN.
- **In the sim's tablet.** wayPoint's own page as an app in the tablet of MSFS 2024, and as a panel behind an icon in the sim's toolbar. Off until you press **Add to the tablet** in **Settings › Phone and tablet**; **Remove** takes both out. wayPoint writes only its own two folders in the sim's Community folder, and only while MSFS is closed. It shows wayPoint on this PC only, so wayPoint must be running. With a PIN set, it asks for the PIN. A link opens on the PC's screen, after a question.
- **Plugins.** **Settings › Plugins** lists the networks, the apps on your PC and the aircraft wayPoint knows, each with its state. All are built in. Your accounts, sign-ins and the Flightradar24 key are in **Settings › Accounts**. If the part for one service or app stops working, only that part goes off; wayPoint says why and asks you to do that step.
- **Your own aircraft.** A small file adds the flap names and readings of an aircraft wayPoint doesn't know. It counts only once you switch it on, on the PC. How to write one: [src/README.md](src/README.md#your-own-aircraft-profile).
- **Wallpapers.** Scenes with the aircraft you booked.
- **Report a problem.** In **Settings › wayPoint**: you write what happened, wayPoint adds a few facts and shows each one, and you can remove any. **Open on GitHub** opens the filled-in form in your browser, with your text in the link; nothing is posted until you press Submit there. You need a GitHub account, and reports are public.

</details>

## Before you use it with vAMSYS

**vAMSYS's [Acceptable Use Policy](https://vamsys.co.uk/legal/acceptable-use), section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your vAMSYS account could be affected.**

**Book the flight** is on at first. To keep wayPoint from booking for you, switch it off in **Flows**: you then book yourself, and wayPoint only looks whether you have a booking open when you press **Dispatch**, and at the page you have open, to see your airport and that a booking was made. With it off there is no jumpseat, and your airline's events are not read. With it on, wayPoint looks for your booking again when you come back from booking yourself and before your tracker starts, reads the events page after your flights, and when you open **Events**.

## Requirements

- Windows 10 or 11, x64.
- **Microsoft Flight Simulator 2024.**
- Microsoft Edge WebView2 Runtime (part of current Windows).
- Optional: vAMSYS (your airline's site), SimBrief, VATSIM with vPilot, Pegasus, GSX with Any2GSX, Active Sky.

## Install

1. Download `wayPointEFB-win-Setup.exe` from the [releases](https://github.com/crackbrain-ed/waypoint-efb/releases).
2. Run it. Setup.exe is not signed, so Windows SmartScreen may say "Windows protected your PC": press **More info**, then **Run anyway**.
3. It installs for you alone, with no administrator rights, to `%LocalAppData%\wayPointEFB`, adds wayPoint to the Start menu and the desktop, and starts it. The first run walks you through the setup.

**Updates.** wayPoint looks for a newer release 60 s after it starts and then every 6 h, never by itself during a flight, and when you press **Check now** in **Settings › wayPoint**. A line on Fly and one Windows notification tell you (switch it off in **Settings › Notifications › Updates**). Nothing is downloaded until you press: **Update and restart** fetches the new version, puts it in and starts wayPoint again; it is refused during a flight. A newer build of the same version needs Setup.exe again: wayPoint opens the download page for you.

**Uninstall.** If you added wayPoint to the sim's tablet, press **Remove** in **Settings › Phone and tablet** first, with MSFS closed. Then Windows **Settings › Apps › Installed apps › wayPoint EFB › Uninstall**. It removes the program, its shortcuts and wayPoint's notification registration. **Your data stays**: the logbook, settings and logs in `%LocalAppData%\wayPoint`, and wayPoint's plugin in vPilot's folder. To remove them too, use **Settings › wayPoint › Erase everything** for the data and switch off **Connect to the network** in **Flows** for the plugin before uninstalling, or delete them by hand.

**Without installing.** `wayPointEFB-win-Portable.zip` on the same release: unzip it anywhere and run `WayPoint.App.exe` in it. A zip copy (and a build of your own) never updates itself: wayPoint tells you and opens the download page. Releases are made with [`tools/release/pack.ps1`](tools/release/README.md).

To try it without the sim:

```
WayPoint.App.exe --sim fake --fixture tests\fixtures\example-flight.jsonl --speed 30
```

## Getting started

The first run asks for what your flights need. Every field has a **Where do I find it?** with the steps.

- **VATSIM ID (CID):** your member number on the myVATSIM dashboard, also your vPilot login.
- **SimBrief Pilot ID or username:** SimBrief, Account Settings. You sign in once on SimBrief's own page in wayPoint's window, with your Navigraph email and password. Google, Apple, Microsoft and Facebook sign-ins don't work in that window: press **Use my browser instead**.
- **Your airline's vAMSYS site:** sign in at vAMSYS, choose your airline and copy the address. vAMSYS and VATSIM ask you to sign in on their own pages.
- **Flightradar24 API key (optional):** for the real flight in the debrief. Without one, adsb.lol is used.
- **Pegasus and vPilot:** found once installed; the vPilot plugin goes in with one press.
- **Phone PIN:** 4 to 8 digits, asked only by phones and tablets on your Wi-Fi.

To start over: **Settings › wayPoint › Reset settings** (the logbook stays) or **Erase everything**. `WayPoint.App.exe --reset` resets the settings without the window. Full table with links: [src/README.md](src/README.md#getting-started-what-you-need).

## Build from source

You need the .NET 10 SDK, Node.js 22, the MSFS 2024 SDK (for SimConnect) and, for the vPilot plugin, vPilot installed.

```
cd src/web
npm ci
npm test
cd ../..
dotnet build -c Release
dotnet test -c Release --no-build
```

The build also builds the page in `src/web`. Details, options and every feature: [src/README.md](src/README.md). The design system: [design-system/README.md](design-system/README.md).

## Branches

- `main`: stable.
- `dev`: development.

## Privacy

Everything stays on your PC: settings, logbook and logs are in `%LOCALAPPDATA%\wayPoint`. You sign in on each site's own page; wayPoint never sees or stores your password. The sign-ins are kept by wayPoint's browser window in the same folder. Security checks are left to the browser and to you; wayPoint does nothing to pass them. There is no telemetry.

## Credits

- Airport names and search: [OurAirports](https://ourairports.com/data/), public domain.
- Real flights in the debrief, when no Flightradar24 key is set: contains information from [adsb.lol](https://www.adsb.lol/), which is made available under the [Open Database License (ODbL)](https://opendatacommons.org/licenses/odbl/1-0/).
- ATC sector outlines: the [VATSpy Data Project](https://github.com/vatsimnetwork/vatspy-data-project) and the [SimAware TRACON Project](https://github.com/vatsimnetwork/simaware-tracon-project), by their contributors, both [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Changed: trimmed and merged into one file.
- Heading font of the website: [Bricolage Grotesque](https://github.com/ateliertriay/bricolage), SIL Open Font License 1.1.
- QR codes: `qrcode-generator`, MIT.
- Everything else wayPoint ships, with the licence texts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

wayPoint's own code is MIT. See [LICENSE](LICENSE).

Not under MIT: the ATC sector outlines in `src/WayPoint.Plugins/Vatsim/sectors.json.gz`, which are also inside the installed program. They are changed from the VATSpy Data Project and the SimAware TRACON Project and stay under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). The full licence is in [sectors.LICENSE.txt](src/WayPoint.Plugins/Vatsim/sectors.LICENSE.txt) beside the file and in the program folder. If you pass that file on, credit both projects and keep that licence. Other parts by others: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
