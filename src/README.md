# wayPoint: desktop window, Insights and the logbook

One Windows program with a window of its own and a tray icon. It reads the sim (or replays an example flight), works out the flight stage from Prepare to On stand, records the flight into one SQLite file, and serves one page on `http://127.0.0.1:9317`, shown in its window (**The window**, below) and in any browser on this PC: the first run, Fly, Flows, the Logbook with Insights, and Settings. Five scenarios are built: **vAMSYS online on VATSIM**, **vAMSYS offline**, **SimBrief and VATSIM**, **SimBrief offline** and **Free flight**. It never writes into the sim, and it never connects or configures vPilot. After **Dispatch** and the booking and plan it starts your programs (below), never GSX or Any2GSX. After **Dispatch** it books on vAMSYS, makes the plan on SimBrief and files on myVATSIM on those sites' own pages, in a window of wayPoint's own that stays hidden until you are needed: a sign-in, an airline choice, a security check or a problem. It presses each site's button at most once per Dispatch and stops when a value differs. vAMSYS's Acceptable Use Policy, section 8 (https://vamsys.co.uk/legal/acceptable-use), forbids unauthorised automated access and wayPoint has no approval; the switch **Book for me in vAMSYS** turns it off, and **Generate the plan for me** does the same for SimBrief. Your own browser opens only for the ways round, such as **File it myself**. With a VATSIM ID saved it also reads VATSIM's public data.

## Install

1. Download `wayPointEFB-win-Setup.exe` from the [releases](https://github.com/crackbrain-ed/waypoint-efb/releases).
2. Run it. Setup.exe is not signed, so Windows SmartScreen may say "Windows protected your PC": press **More info**, then **Run anyway**.
3. It installs for you alone, with no administrator rights, to `%LocalAppData%\wayPointEFB`, adds wayPoint to the Start menu and the desktop, and starts it. The first run walks you through the setup.

**Updates.** wayPoint looks whether a newer version or build is out 60 s after it starts and then every 6 h, never by itself during a flight, and when you press **Check now** in **Settings › wayPoint**. It reads one small file of the newest release on GitHub and sends nothing about you. If there is a newer one, a line on Fly says so, and one Windows notification (switch it off in **Settings › Notifications › Updates**). **Update and restart** fetches the new version, puts it in and starts wayPoint again; it is refused during a flight. A newer build of the version you have comes from the download page: run `Setup.exe`, and if it says wayPoint is already installed, choose Repair. Nothing is fetched or installed without your press. Installed with Setup, the first 1.0.6 and older versions fetch a newer version by themselves and ask for a **Restart** in **Settings › wayPoint**; they never see a newer build of the version they have.

**The list of app versions.** 60 s after the start and then every 6 h, never during a flight, wayPoint reads one file of its own project on GitHub: the newest version numbers of a few apps. It sends nothing about you or your apps, and keeps the last list in `app-versions.json` in the data folder. Before a flight, one line on Fly names the apps of the chosen flow with a newer version, a day after the list first held one higher than yours. A line about a newer wayPoint goes first. In **Flows › Start your apps** the app's row says which version is out, and its opened row has both versions, a link to the maker's page and **Not this version**. wayPoint fetches and installs none of them.

**The installed versions.** With the first of these looks, wayPoint reads which version of your apps is installed: from the program's file, the app's own small file or Windows' list of installed programs. If nothing has looked for your apps since the start, it does that first. It starts and changes nothing, reads nothing during a flight, and sends none of it. Your answer "Not now" to a newer version holds until the next start of wayPoint and is written nowhere. "Not this version" is kept in `app-versions-told.json` in the data folder; a settings reset takes it away.

**An app you added.** You can name its project on GitHub. wayPoint then asks GitHub's own interface for the number of the project's latest release: when you save it and once a day after that, for at most 10 projects, never during a flight and not with **Tell me about newer versions of my apps** switched off. It uses no account, and GitHub sees that this PC asks about this project. A newer version is told as for the other apps, a day after wayPoint first saw it. The versions seen, with their days, are kept in `app-projects.json` in the data folder; a settings reset takes the file away. Without a project nothing is asked.

**Uninstall.** Windows **Settings › Apps › Installed apps › wayPoint EFB › Uninstall**. It removes the program, its shortcuts and wayPoint's notification registration. **Your data stays**: the logbook, settings and logs in `%LocalAppData%\wayPoint`, and wayPoint's plugin in vPilot's folder. To remove them too, use **Settings › wayPoint › Erase everything** for the data and switch off **Connect to the network** in **Flows** for the plugin before uninstalling, or delete them by hand.

**Without installing.** `wayPointEFB-win-Portable.zip` on the same release: unzip it anywhere and run `WayPoint.App.exe` in it. A zip copy (and a build of your own) never updates itself: it says when a newer one is out and opens the download page. Releases are made with `tools/release/pack.ps1` (see `tools/release/README.md`).

## Getting started: what you need

Each account sheet in **Flows** and the first run has a **Where do I find it?** under its field, with the same steps. Pages that show their labels only after sign-in were checked from outside, so their exact wording may differ.

| Value | Where to find it | Official page |
|---|---|---|
| VATSIM ID (CID) | The member number on your myVATSIM dashboard; also your vPilot login. | https://my.vatsim.net |
| SimBrief Pilot ID or username | SimBrief, Account Settings: the Pilot ID number; your username works too. **Dispatch** opens SimBrief's filled page in wayPoint's own window; you sign in there once with your Navigraph email and password, and wayPoint never sees the password. Google, Apple, Microsoft and Facebook refuse sign-ins there: press **Use my browser instead**, and wayPoint keeps that choice. | https://dispatch.simbrief.com/account |
| vAMSYS airline site | Sign in at vAMSYS, choose your airline, copy the address bar. Several airlines: use `https://vamsys.io/select`. | https://vamsys.io/select |
| Flightradar24 API key (optional) | The Flightradar24 API site, key management; Explorer plan or higher; copy the key when it is shown. Without one, adsb.lol is used. | https://fr24api.flightradar24.com |
| Pegasus | Your airline's download page or Discord; wayPoint finds it once installed. | your airline's own |
| vPilot | VATSIM's pilot client; wayPoint's plugin goes in with one press on the vPilot line. | https://vpilot.rosscarlson.dev |
| Phone PIN | Set in wayPoint: 4 to 8 digits, asked only by phones and tablets on your Wi-Fi. | none |

**Reset wayPoint** is in **Settings › wayPoint**: Reset settings (back to the first run, the logbook stays) or Erase everything; `WayPoint.App.exe --reset` does Reset settings without the page.

Where ATC sectors are comes from two community projects, trimmed and merged into `src/WayPoint.Plugins/Vatsim/sectors.json.gz` by `node tools/sectors/build-sectors.mjs <VATSpy.dat> <Boundaries.geojson> <TRACONBoundaries.geojson> --vatspy <tag> --tracon <tag>`; the script says where the files are. The file stays under CC BY-SA 4.0. `src/web/src/atcAhead.ts` names the same releases, and a test fails while they differ.

Airport names and search use a trimmed copy of the OurAirports data (https://ourairports.com/data, Public Domain), rebuilt by `node tools/airports/build-airports.mjs <airports.csv> <countries.csv> --date <day>`. The runways come from the same source: `node tools/airports/build-runways.mjs <runways.csv> <airports.csv> --date <day>`, both files of one day, after the airports, whose list says which runways are kept.

## You need

- Windows 10 or 11, x64.
- .NET 10 SDK for Windows. From WSL use `dotnet.exe`, never a Linux `dotnet`.
- MSFS 2024 SDK. The build looks at `-p:SimConnectSdk=...`, then `MSFS2024_SDK`, then `C:\MSFS 2024 SDK`. Without the SDK, `-p:SimConnectStandIn=true` builds with a small stand-in (`tests/WayPoint.SimStandIn`) that never finds a sim: for running tests only, never for flying.
- The helper that closes apps that run as administrator is compiled with the clang in the MSFS 2024 SDK, else with LLVM in `C:\Program Files\LLVM` (or pass `-p:CloseHelperLlvm=...`). Without either it is left out.
- Node.js for Windows in `C:\Program Files\nodejs` (or pass `-p:NodeDir=...`).
- The first build needs nuget.org for the .NET Framework reference assemblies the vPilot plugin is built against.
- For the vPilot plugin: vPilot installed (`%LOCALAPPDATA%\vPilot`, or pass `-p:VPilotDir=...`). Without it wayPoint builds and works, and says in **Settings, Plugins** that the build holds no plugin.

## Build and test

From the repository root:

```
dotnet.exe build
dotnet.exe test
```

The build also builds the page (`src/web`) with the Windows Node and copies it beside the program.

On GitHub, `.github/workflows/tests.yml` runs the tests for each pull request into `dev` and each push to it: the web tests and every .NET test that needs no desktop, except one class that GitHub is too slow for. The .NET classes that open a window or a browser run on a PC only: those in a lane of `WebView2Tests` or `WindowsProgramTests`, and those that `tools/tests/run.mjs` names with a reason. So does the slow class; that file names it too. `net` runs the classes of up to five failed cases once more and says which passed only then. `node tools/tests/run.mjs build`, `net` and `page` run the same by hand; `build` takes the stand-in for SimConnect, so build again before you fly.

For a change on a branch, `node tools/tests/affected.mjs` builds and runs every quick test, and of the slow ones on `tools/tests/dear.json` those in the areas the change touches; a file in no area runs them all. It says what it left out. `--print` only shows the choice, `--add` runs more, and `--desktop` also runs the chosen classes that open a window.

Web tests, and the page alone:

```
cd src/web
cmd.exe /c "npm test"
cmd.exe /c "npm ci && npm run build"
```

The web tests draw the page under jsdom (`src/web/src/testing`). They read the snapshots in `tests/fixtures/snapshots`, the setup views in `tests/fixtures/setup` and the debriefs in `tests/fixtures/debriefs`, which the .NET tests write and check. After a change to what the core sends, write them again from WSL with:

```
export WAYPOINT_UPDATE_FIXTURES=1 WSLENV=WAYPOINT_UPDATE_FIXTURES
dotnet.exe test --filter "FullyQualifiedName~StageSnapshot|FullyQualifiedName~SetupView"
unset WAYPOINT_UPDATE_FIXTURES WSLENV
```

The responsive check opens every screen, sheet and dialog in headless Microsoft Edge at 360, 390, 600, 768, 1024, 1280 and 1920 px wide (phone widths with touch), against the program on the fake core. Build first; it starts the program itself, hidden, on a free port with a new data folder and the full example logbook, and stops it afterwards:

```
cd src/web
cmd.exe /c "npm run test:responsive"
```

It fails when the page, a card, a sheet or a dialog scrolls sideways, when an element is cut off by its card, when two controls overlap, when a line of text breaks after every word, or when a control on a phone is less than 44 px high. `--only flows,logbook` checks some views, `--widths 390,1280` some widths, `--shots <folder>` saves a screenshot of each, and `--url http://127.0.0.1:9642/` uses a program that already runs. Dispatch progress is drawn from the recorded snapshot `tests/fixtures/snapshots/starting-one-failed.json`, as the fake core starts no apps. The scripts are `src/web/scripts/responsive.mjs` (the views), `measure.mjs` (the checks, run in the page) and `edge.mjs` (Edge over the DevTools protocol).

This check and the tablet's (`test:tablet`, `-look`, `-finger`, `-hosts`, `-lock`) deal their places to lanes that run side by side, each with a program, an Edge and folders of its own (`scripts/lanes.mjs`). It stays one result with one exit code; a place no lane looked at fails, and so does a lane that ends early. There are 6 lanes, and fewer when little memory is free: the first line says how many. When less than 2 GB is free during the run, lanes end after their place and the others go on; the last line says so. `live/*` are the four places as the program feeds them in cruise, `landed/*` the same once its flight has landed, from a program of their own. `--lanes 1` looks at one place after the other. A view with a comma in its name is given to `--only` as it is: `--only "stages,debrief/unread, by hand"`.

The build makes the page twice: the PC's version in `dist`, and the tablet's version in `dist/tablet`, for the MSFS tablet's browser of 2017. It is the same source; `__TABLET__` is true in the second one. Its script is lowered to ES2015 in one file, and `tablet/filler.js` goes first and adds what that browser lacks. The scenes of the wallpapers and the drawings of the aircraft are files of their own there, and only those that are shown are read. The tablet check opens the places of the page in Edge without those functions, against the built program. It is a stand-in, not the tablet's browser.

```
cmd.exe /c "npm run test:tablet"
```

The tablet's styles are the page's own, converted in the build by `tablet/convert.mjs`: layers, `:is()`, `:has()`, containers, gaps, `min()` and the rest are written the way that browser knows them, right at every size of the page. What a style can't say there, such as a gap in a flex box or `:has()`, is done by `tablet/helper.js` when the page changes. A rule that can't be converted fails the build with its name. Write it another way, or put the tablet's form of it in `tablet/tablet.css`: under `@instead` with the same selector it takes the place of the page's declarations. An animation without end is left out.

That browser gives no grid to the content of a button. In the tablet's version `tablet/buttons.mjs` puts what stands in a button into one element, `wl-in`, which takes over the layout the button asks for (`tablet/tablet.css`). The button itself stays a button.

That browser has none of the PC's fonts, so the tablet's version brings its own: B612, as the page. The files, their checksums and their licence are in `design-system/line/fonts`. A character of the page's words that the font lacks fails `npm test`.

The build ends with `tablet/check.mjs`. It reads the files that ship for the tablet and fails on script or styles its browser doesn't know: syntax after ES2015 (the filler and the helper: after ES5), and names, properties, functions, units and selectors that are not in `tablet/known.json`. The conversion reads the same file. Each name there says where it is known from: "seen in the sim" with the date, or "likely" with the reason. A name of the script that browser lacks passes only behind a guard: a test that it is there, or a `try` with a `catch`. What the page still uses without one stands under `exceptions` with the reason, and an exception that is no longer needed fails the build too.

The look check draws small pages for each kind of conversion, then the stages and main places, the PC's and the tablet's version, at 1392 x 814, 700 x 450 and 1824 x 1090. It fails when a named box differs by more than 2 px, or when a pass of the helper takes longer than 20 ms. `--only` works as above; `--pictures <folder>` leaves both versions side by side.

```
cmd.exe /c "npm run test:tablet-look"
```

In the tablet the page also does this, all of it behind `__TABLET__`:

- **Put away** (`putAway.ts`). The tablet draws nothing then, but the script lives on. After 3 to 4 seconds without an animation frame the page closes its connection and holds its timers. At the first frame it asks for the lock's state, opens one connection and gets the state anew.
- **Wallpapers** (`wallpapers.ts`). The scenes are not in its script: the picture with the booked aircraft is made from the file that shows the scene. The build fails when the text of one is in the script.
- **Typing** (`finger.ts`). It tells the frame around it `field` when a text field is entered and `nofield` when it is left, and once as the page loads, in case it was loaded anew with a field open. Nothing else is ever sent.
- **Titles** (`finger.ts`). A press on something with a `title` tells it, where a mouse would rest on it.
- **The lock** (`pages/around/Lock.tsx`). With a PIN set it starts locked. The PIN is pressed on the page's own keys, so the sim keeps its keyboard. The token stays in the page's memory: opened again, it asks again.
- **On the PC** (`wire/place.ts`). What belongs to the PC is named with "On the PC." and not offered: reset, the PIN, phones, backups, the Flightradar24 key, which apps start and in which order, updates, pictures of your own and the window. This is the page's doing: the program can't tell the tablet from another page on this PC, and its routes answer both the same.

The finger check walks every place at 1392 x 814: each control is at least 44 px in both directions, each title is told by a press, and nothing moves without end. It also tries whether the page fits at 700 x 450, 1000 x 600 and 1824 x 1090. A control that stays smaller is named in the script with its reason. One place of each scene that stands still is watched for 10 s for a movement that begins late; every other place is looked at as it opens and again after its sizes. A full run also plants faults into the page, which it must find; with `--only` they are planted when the check itself differs from `origin/dev`, or with `--planted`. The last line says whether they were.

```
cmd.exe /c "npm run test:tablet-finger"
```

The tablet's version is served at `http://127.0.0.1:9317/tablet/`, to this PC only: the phone's address answers "not found". Its content policy (`WebServer.cs`) lets it load nothing but wayPoint's own files, with no inline script or style, so markup put in as HTML must hold no `style`.

No foreign page opens in the tablet. What is a link in the PC's version is a press there: it sends a name, never an address, to `POST /api/pc/open`, and wayPoint opens the page in the PC's browser. The names and hosts are in `PcLinks.cs`. A route that opens a window on the PC has the mark `OpensWindow` and stands in `src/onThePc.ts`; the tablet then asks first, whoever sends the request. A test compares the two lists.

This walks every place, writes down each request and fails on one to another address, on a link out of the page, and on such a press that doesn't ask:

```
cmd.exe /c "npm run test:tablet-hosts"
```

The lock check looks on every place for what belongs to the PC, and finds none of it in the tablet's version and all of it in the PC's. Then it sets a PIN and opens the tablet's version in a frame of another address with cookies off: nothing of the flight before the PIN, and nothing kept behind after it. A new control that belongs to the PC goes into its list.

```
cmd.exe /c "npm run test:tablet-lock"
```

The small app that shows this page in the tablet is in `tablet/app`, the panel that shows it from the sim's toolbar in `tablet/panel`, and what both share in `tablet/shared`. `tablet/build.mjs` makes a package of each, with exactly the files `tablet/package-files.json` names, and the build puts them beside the program in `tablet-package`. They go into the sim only by the card **In the sim's tablet**, below. `tablet/panel/waypoint-toolbar.spb` was made once with the sim's SDK; the build stops when it is another file, and `tablet/panel/README.md` says how to make it again. The tablet's own library is in `tablet/vendor`, unchanged, with checksums; the app takes only the parts it needs. `npm test` runs both built scripts on stand-ins for the tablet and the panel.

**Cards in the sim.** `Places.cs` decides for each notification whether it goes to Windows, to a card in the sim or to both. wayPoint sends nothing into the sim: `CardDeck.cs` holds the at most 3 cards that are to be seen now, and the app in the tablet asks for them once a second at `GET /tablet/cards?v=1` (`SimCards.cs`). Only the sim's own pages are answered, by their Origin `coui://html_ui`, on this PC. The route is open while wayPoint is locked, and of a controller's messages it gives only the number then. In the first 10 seconds of asking, and again after a break, the app gets no card and Windows gets everything: about 3 seconds after the app starts the sim clears all cards. When the app has not asked for 5 seconds, everything goes to Windows; a card it did not fetch in that time goes there too, once. **Settings**, **Notifications**, **Where** chooses Automatic, Windows, MSFS or Both, on the PC only. The line under it says whether MSFS can show a card now, and if not, why (`SimPlaces` in `Places.cs`). **Send a test** goes where the choice says, once in 5 seconds (`ToastService.TestAsync`): a card counts as sent once the app has fetched it, and if it does not within 3 seconds the card is withdrawn and Windows has the test. Where Windows' own settings hide wayPoint's notifications, the line and the test's answer say so; it is only read (`WindowsToasts.Shows`).

The packages alone:

```
node tablet/build.mjs <folder> 1.0.0.1
```

The whole way, at the desk: this check builds both packages for the port it runs on and puts them on stand-ins for the tablet and for a panel of the toolbar. Each has an Edge of its own without the script functions the tablet's browser lacks, and both are open at once on one wayPoint. Both follow the example flight, a field holds the sim's keyboard once and gives it back once, closing one changes nothing in the other, each asks for the PIN itself, and wayPoint stopped and started again is seen without a press. It also compares the packages beside the program with the ones it tried. The program has no switch for this check: Edge lets the stand-ins' address in on its side (`scripts/frame.mjs`).

```
cmd.exe /c "npm run test:tablet-whole"
```

`node_modules` belongs to one system. Run npm through Windows as above: an install from WSL replaces the Windows native packages and breaks the `dotnet` build. To repair it, delete `src/web/node_modules` and build again.

## Run

With the sim (start it before or after):

```
dotnet.exe run --project src/WayPoint.App
```

With the example flight, 30 times faster:

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 30
```

The program opens its window at start. The tray icon "wayPoint" has **Open** (also double click: it shows the window) and **Exit**. While a PIN is set it also has **Lock** and **Remove PIN** (Windows asks to confirm the removal). A second start shows the window of the running one.

| Option | Default | Meaning |
|---|---|---|
| `--port` | 9317 | page and socket |
| `--bind` | 127.0.0.1 | only loopback addresses are accepted: only this PC is served, with or without a PIN |
| `--sim` | real | `real` or `fake` |
| `--fixture` | | the flight to replay |
| `--speed` | 1 | replay speed |
| `--from` | 0 | start the replay this many seconds in |
| `--history` | 0 | with `--sim fake`: write 0 to 20 earlier completed flights before starting |
| `--logbook` | | with `--sim fake`, not with `--history`: `full` or `one`, an invented logbook |
| `--data` | `%LOCALAPPDATA%\wayPoint` | data folder; a replay uses `replay` inside it |
| `--tray` | | takes no value: starts in the tray, without the start picture and the window |

`--bind` and `--port` can also be set in `appsettings.json` beside the program.

Exit codes: 2 for a bad option or fixture, 3 when the port is in use or Windows keeps it back. Another port is for a trial: the sim's tablet and toolbar know 9317 alone.

## The window

wayPoint's page in a WebView2 window with a bar of its own in the page's colours, dark or light with Windows. It has no address bar, menu, tabs or status bar, and shows wayPoint's own address only.

- **Bar.** Drag it to move and snap, double click it to maximise, resize at every edge. **Minimise**, **Full screen** and **Close** are on it.
- **Close** (also Alt+F4) only hides the window while **Close to the tray** is on, as it is at first; wayPoint goes on tracking. A balloon says so the first time. **Exit** in the tray ends it.
- **Close to the tray** (**Settings**, **Window**). Off: closing the window ends wayPoint, unless a flight is open, interrupted or completed and not done yet, a job at the airline or the network is at work or waits, or an update is being fetched. Then the window hides and a balloon says why, once a run. In `settings.json` it is `closeToTray`.
- **Start with Windows** (**Settings**, **Window**, off at first). On: wayPoint starts in the tray when you sign in to Windows, without the start picture and the window. It is one value, `wayPoint`, under your own `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`: the path of the running `WayPoint.App.exe` and `--tray`. Each start sets the value as the switch says. It goes when you switch it off, reset the settings or uninstall, and before an update, whose new version writes it again. Only an installed wayPoint (or the portable one) changes it: a build started from its own folder can't switch it on. A replay, a test or a run with another data folder never touches it. wayPoint before 1.0.15 does not know `--tray`: switch it off before you go back to one. In `settings.json` it is `startWithWindows`.
- **Balloons.** With **Sound** off (**Settings**, **Notifications**) what the tray icon says comes as a silent notification. If Windows refuses that, the balloon still comes, with its sound.
- **Full screen.** The button or F11; F11 or Esc leaves it (Esc also closes an open sheet on the page).
- **Sizes.** The page is 1280x800 at first and never below 1024x768, at 100 % scale; a smaller screen gets a window of its work area. Place, size, maximised and full screen are remembered in `window.json` in the data folder. A window whose screen is gone opens on the main screen, not in full screen. One whose screen goes while wayPoint runs is brought to the main screen at Open or on leaving full screen; a sign-in window when it is next shown.
- **Touch.** Controls grow to touch size after a touch and shrink again after a mouse click.
- **Keys.** The browser's own keys do nothing (reload, zoom, find, print, developer tools). Copy and paste work; a right click shows only **Copy** and **Paste**, in a field. Nothing can be dragged or dropped.
- **Links.** An https link you click opens in your browser; everything else is refused.
- **Keep wayPoint on top** (**Settings**, tab **Window**, off at first) keeps the window over other programs. wayPoint's sign-in window then stays on top too.
- **Keep the PC awake during a flight** (**Settings**, tab **Window**, on at first) keeps Windows from falling asleep by itself, from **Dispatch** until 30 minutes after you park, or 2 hours if the aircraft never moves. Not while the flight is interrupted. The screen may still turn off; the sleep button, a closed lid and a forced restart still work. No Windows power setting is changed, and Windows drops the hold with wayPoint, also after a crash. In `settings.json` it is `keepAwake`. The fake source holds nothing.
- **Profile.** `app-profile` in the data folder, apart from the sign-in windows' `window-profile`. Its disk cache is cleared at each start.
- **Fallback.** Without the WebView2 runtime, or when the browser or the first page does not start, or it crashes, the page opens in your browser. A crash while the window is closed to the tray opens nothing; **Open** tries again. A log line and a balloon say it once per run.
- **A browser still works** on `http://127.0.0.1:9317`, with the same lock.

**Known gaps:** a touch-only screen can't leave full screen (no bar and no keys there); Windows may only flash the taskbar button instead of bringing the window forward; in a high contrast theme the bar keeps the dark or light colours; a second start while the first is ending opens nothing; while the window is hidden a lock card may appear late (the core refuses at once).

**Check by hand:**

1. Start in Windows' dark mode, then in light: no white flash, bar and page the same colour.
2. Drag the bar, snap left, right and to the top, double click the bar, resize at each edge and corner.
3. Two screens with different scale: sharp on both; full screen on the second with the button and F11; leave with Esc and F11; unplug it and start again.
4. With another program in front: tray **Open**, tray double click and a second start bring wayPoint to the front.
5. Close: one balloon, the first time only. **Exit** ends it.
6. Keys do nothing: F5, Ctrl+R, Ctrl+plus, Ctrl+wheel, F12, Ctrl+P, Ctrl+F. Alt+F4 closes to the tray. Copy and paste work in a field; a right click elsewhere shows nothing; a dropped file does nothing.
7. On a touch screen: controls grow after a touch and shrink after a mouse click, and no press misses.
8. With **Keep wayPoint on top** on, a sign-in window on the fake source opens in front. Lock from the tray and **Remove PIN**: Windows' confirmation is not hidden behind the window.

## Wallpapers

A picture behind every screen, chosen from thumbnails in the **Wallpaper** card on **Settings**, tab **Look**. None is chosen at first, and then nothing differs.

- **Pictures.** Ten empty scenes ship with wayPoint (`design-system/wallpapers`; the assets stay there, none under `src`). **Add your own** takes JPG, PNG or WebP up to 20 MB, six pictures at most; the new one is chosen at once. The page shrinks it to at most 2560 x 8192 and saves it as JPEG, so see-through parts become dark. No file name is kept: they are "Your picture 1" and so on. **Remove** deletes it without asking. Adding and removing work from any signed-in device.
- **Tint.** A strength from 0 to 90 % and a colour: Theme, Blue, Green, Amber or Violet, dark in the dark theme and pale in the light one. The picture follows the slider as it moves; the value is saved on release.
- **Your aircraft.** On a shipped scene the page draws the booked aircraft type (vAMSYS or SimBrief; never the sim's) into the scene's slot, composed in the browser by `wallpaperAircraft.ts` (a port of `design-system/wallpapers/aircraft/compose.mjs`, checked against it by a test) from the art that `wallpaperArt.ts` loads. Its attitude follows the stage; it fades in over 300 ms. **Show my aircraft on the wallpaper** (on at first, saved as `showAircraft`) turns it off. Never on an own picture or the lock screen; plain in flight hides it.
- **Lock screen.** A shipped picture shows while locked. An own picture never does: the screen is plain.
- **Plain background in flight.** With the switch on, every screen is plain from off blocks to on blocks, the lock screen too. An interrupted flight waiting for your answer counts as in flight.
- Headings and lists that stand on the plain background get a solid strip while a picture shows.

**Known gaps:** a browser older than 2024 shows no tint for the four colours (Theme works); a program other than wayPoint's page that posts a JPEG with the PIN token keeps its metadata.

**Check by hand:**

1. **Add your own** opens the file window from wayPoint's own window.
2. A phone photo stored sideways stands upright.
3. The picture fills the window at 1024x768, maximised and in full screen.
4. Both themes, each colour at 0, 45 and 90 %.

## Insights and the Logbook

**Logbook** in the rail has two tabs, **Logbook** and **Insights**. Both read your completed flights (incomplete and cancelled ones never count). Insights has Home (what was different on the last flight, its values beside your usual, its evening beside the plan, one thing for the next flight, your form, milestones), You, Aircraft and one type, Airports and routes and one airport, and Your evenings; the Logbook has your last 20 landings and under them every flight with what stood out on it; a row opens the page of its flight, and **Copy as CSV** puts the numbers of all of them on the clipboard. The panels and figures open **How measured** with their method and version; the type cards and the airport list have none of their own. From 10 flights on one type, or 20 in all, wayPoint names one focus goal: what was missed most often in the last 20 on the type flown last, at least 3 times; it stands under **For the next flight** with the flights it is counted over, and a press there names a flight and opens it. **Make it my goal** keeps it, **Change** opens the page with the seven goals, their aims and how often each was missed, for another, a second or none. **Mute** on the debrief's thing to try stops notes of that topic for 30 days or for good, and Insights home turns them on again. At 1100 px and narrower **Turn on** and **Mute** are not shown, on a narrow window of the PC too.

With an invented logbook (use an empty data folder):

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight-approach.jsonl --logbook full --data <empty folder>
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight-approach.jsonl --logbook one --data <another empty folder>
```

`full` writes 40 completed flights over eight months and one incomplete one: every page has something to show, two goals' worth of history, a flight that ended elsewhere and one of which wayPoint doesn't know the touchdown rate. `one` writes a single flight: Home shows what one flight can, and no trend. The files are in `tests/fixtures/logbook`.

This build moves the flight file to version 8 (it adds the imported VATSIM history). An older wayPoint then can't open that file.

## Your VATSIM history

On Insights (and on the last step of the first run) **See what VATSIM has** reads the past sessions, the last 50 filings and the total hours VATSIM publishes for the saved VATSIM ID. Nothing is stored until **Bring in my VATSIM history**. Imported sessions count for online hours, airports, the calendar, the usual hours and the online share, and for nothing else; a session that is a flight wayPoint recorded counts once, as that flight. **Remove the imported history** takes out all of them and nothing else. Changing or skipping the ID while history is stored asks whether to keep it.

On the fake source nothing is asked of VATSIM: `--vatsim-history <name>` picks an invented answer from `tests/fixtures/vatsim/history-<name>.json`.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight-approach.jsonl --vatsim-history normal --data <empty folder>
```

Save any VATSIM ID in Settings, Plugins, open Insights and press **See what VATSIM has**. The names: `normal` (the default: four sessions, one of them a flight of `--logbook full`), `empty` (no sessions), `refused` (VATSIM refuses part of the way), `slow` (to watch the progress and press **Stop**), `wrong-shape` (an answer wayPoint can't read), `very-long` (to the page limit). After a read wayPoint waits about 30 s before the next.

## The four places

The rail holds **Fly**, **Flows**, **Logbook** and **Settings**, all open with and without a flight (none while locked). One bar under the header says the one thing to do next and holds its press.

- **Fly.** Two switches choose the kind of flight (airline, SimBrief, free) and online or offline: together they are the five scenarios, and the last flown is chosen. An airline flight is picked from your airline's list on the ticket, from the airport your airline has you at, and **Dispatch** books it; with **Book for me in vAMSYS** off you press **Create Booking** in wayPoint's window. Before an airline flight **Dispatch** looks first whether you have a booking open, for 90 seconds at most, and books nothing meanwhile. With one there it asks: **Fly this booking** or **Another flight**. A SimBrief flight takes From, To, an aircraft (your saved SimBrief airframes first, then the types) and a time; the registration and callsign come from the airframe or your last flight and show under **Change**. A free flight takes From and, if you like, To. Departure, passengers, level, alternate and fuel stand in one line, and what nobody told wayPoint reads "By SimBrief" or "By the airline". **Check SimBrief for a plan** looks once for a plan you already made. After **Dispatch** the booking and the plan come first, then the filing; your apps and the sim start last. While that runs the page is the ticket alone: its steps stand on the right, the live one is open and holds the one thing to press, and everything else is under **Other ways**. At wayPoint's own limit for asking myVATSIM it says when it goes on, and files by itself then.
  **Charts** opens the plan's route in Navigraph Charts, in the browser of the PC or the phone: origin, route and destination, or the two airports when the plan has no route text. It is on the ticket beside **Stop** and, after Dispatch, in the flight's header, until the flight is done. It needs your own Navigraph account, and each press makes a new flight in your Navigraph list, so wayPoint never opens it itself and doesn't know whether the route loaded. **Settings**, **Appearance** hides it (`chartsButton`).
- **Flows.** One flight's steps in the order they happen, each saying whether wayPoint does it, with its switch, its **Account** sheet (SimBrief, vAMSYS, VATSIM) or **Swap** (weather programs, when a second one is found). **Change** on the line of an app or a program opens its own controls there: **Start it**, **When**, **Close after the flight**, and for one you added **Start options** and **Take off every flow**. **Add an app** only adds one. **Start my apps and MSFS** and **Close my apps when MSFS closes** stand at the foot.
- **Logbook.** The Logbook and Insights, above.
- **Settings.** Three tabs: **Look** (wallpaper), **Window** (keep on top, keep the PC awake), **Phone and tablet**, with the card that puts wayPoint into MSFS's own tablet.

Start my tools and MSFS, Close my tools when MSFS closes, wayPoint handles Pegasus and Submit the report for me are on from the start. A settings file written by an older wayPoint gets them switched on once; what you switch off after that stays off. **Book for me** of an older settings file is read as off, and there is no switch for it.

## A free flight from Dispatch to Done

On the example flight, five times faster:

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 5
```

1. Open `http://127.0.0.1:9317`. On a fresh data folder the first run shows: tick **Free flight**, **Skip** the PIN and press **Start a flight**. Later runs open on Fly.
2. The replay runs from the start of the program, not from Dispatch, and the engines start 120 s into it. At speed 5 the first run uses up those 24 s. A flight that starts by itself records in the background and the first run stays on the page. Dispatch needs a parked aircraft, so finish the first run once, press **Exit** in the tray, run the same command again, then type and press **Dispatch**. If the replay had already moved by then, the restart asks **Resume flight** or **End as incomplete**: press the second.
3. Type four letters into **From** (made-up codes such as `XEXA` will do), **To** if you like, and press **Dispatch**. If you miss the engine start, the flight records by itself; restart the program to try again.
4. Prepare shows what you typed. The flight then runs itself to On stand, about 10 minutes at this speed.
5. On stand, read the debrief on Fly. wayPoint puts the flight away by itself once nothing of it is open. Fly lists the flight under Recent flights; its row opens the debrief again. **Fly on from here** ends the flight at any time and opens Fly for the next leg: From is where the aircraft stands, and the way back is filled in where it is known, from the airline's list for a flight of the airline. One sentence says what was filled in, and from whose flights. If the airline's whole list has no flight back, Fly says so, and with no booking open **Jumpseat to another airport** opens the jumpseat with that airport filled in: you move only when you press **Jumpseat to** it. If nothing is known, the cursor is in **To**. What you change stays. Nothing is booked, planned or filed before you press Dispatch.

The fake source is connected from its first moment, so the ask to start the sim does not show with it. It comes only with the real sim: when MSFS was seen running for the flight and then went before the link was up, or when wayPoint does not start MSFS.

## First run and a SimBrief offline flight on the fake source

The fake source reads no real service and looks at no program on the PC: SimBrief and Any2GSX answer from the invented files beside the flight (`tests/fixtures/simbrief`, `tests/fixtures/any2gsx`), the list of found tools is fixed, the plan window loads an invented page, and **Open SimBrief** only writes a line in the log.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 2 --data <an empty folder>
```

1. Open `http://127.0.0.1:9317`. The first run shows: **Set up**, tick **SimBrief offline** and **Free flight**, **Continue** past the found tools.
2. Type `example-pilot` as the SimBrief name and press **Continue**: the first press saves it and shows what was read, the second moves on. Press **Skip** on "Protect wayPoint with a PIN", then **Start a flight**. The same settings are later on the sheets in **Flows**.
3. On Fly choose a SimBrief flight, offline, From `XEXA`, To `XEXB`, open **Change** and pick the aircraft (`X-EXMP`, say; pick an aircraft type too if the bar asks) and press **Dispatch**. SimBrief's page is only logged. Press **I've generated it** in the open step.
4. The plan is read at that press and its figures show on Prepare and on the profile strip. The programs that were held for it start then.
5. The replay loads the flight by itself: the load ask closes, and **The plan** says **Plan is current** in its **Status** row. **More later** opens the queue; **Flight record** lists each ask with who saw it.
6. The flight runs itself to On stand. **Open debrief** sets the plan beside what was flown.

The replay does not wait for you: it runs from the start of the program, first run included, so at speed 2 the engines start about a minute after the program starts. Dispatch needs a parked aircraft, so finish the first run once, press **Exit** in the tray, run the same command again, then do step 3; if the restart asks **Resume flight** or **End as incomplete**, press the second.

## A SimBrief and VATSIM flight on the fake source

The fake source asks VATSIM nothing: it answers from `tests/fixtures/vatsim`, and `script.jsonl` there says when. Seconds are counted from Dispatch: nothing online at 0, the filing seen from 40, connected from 100, disconnected from 3600. With **File the plan for me** on (it is, at first) the filing line waits for wayPoint's press instead, and with **Connect vPilot for me** on the connected and disconnected lines wait for its command; each then applies 5 s later.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 1 --data <an empty folder>
```

1. In the first run tick **SimBrief and VATSIM**, give `example-pilot` as the SimBrief name and `9000001` as the VATSIM ID, and **Skip** "Protect wayPoint with a PIN". As above, a flight that starts by itself records in the background while the first run stays, and Dispatch needs a parked aircraft: finish the first run once, press **Exit** in the tray and run the same command again before step 2; press **End as incomplete** if the restart asks.
2. On Fly choose a SimBrief flight on VATSIM, From `XEXA`, To `XEXB`, pick an aircraft and press **Dispatch** at once: the replay does not wait.
3. Press **I've generated it** as above. The ask **File your flight plan** follows; **File it myself** is only logged. The filing shows as seen about 40 s after Dispatch.
4. The briefing shows the ATIS and who is online; **Callsign** and **Type** copy with one press. At about 100 s the script connects and the ask closes.
5. The flight runs itself. The runway, squawk and who is online follow the script; on the stand the disconnect ask waits until the script's 3600 s, or **Not this time**.

## File the plan for me (wayPoint's own myVATSIM window)

The window is on by default, in the VATSIM row in **Settings, Plugins** once a VATSIM ID is saved; only online scenarios use it. With it off nothing differs from today and nothing of WebView2 is created for it.

When the flight's plan is picked, the ask **File your flight plan** is raised and wayPoint first checks: the plan is tonight's (and, on airline flights, the aircraft matches), no filing of yours already stands on VATSIM for those airports, and the plan's own filing link says the same callsign, route, level, airports and off-block time as the plan. Then it opens the link in a window that stays hidden, reads the form back, and presses **File Plan (FPL)** once, only when callsign, type, departure, destination, alternate, level, off-block time and route all equal the link's and have not changed for 3 s. Speed, equipment, endurance and remarks are not compared. The press is written to the flight file before the click, so a restart, reload or Resume never presses again; only the flight's first plan is ever filed by itself. The ask closes only when the VATSIM feed shows the filing; after 3 minutes without it the ask says that wayPoint doesn't know if the plan was filed.

**What may load.** Pages: `my.vatsim.net` and `auth.vatsim.net`, https only. Frames may be other https addresses, and subresources are not filtered. The window shares one browser profile (`window-profile`) with the other windows; to forget the sign-in, close wayPoint and delete that folder. **You sign in on VATSIM's own page**; wayPoint never sees or stores a password.

**What is read.** The fields named above, the buttons, and only the count of visible error elements. No page text is kept or logged; the log has step names.

**When it stops**, the ask says why, and lists the values to copy where one differs, where the form has to be filled in or corrected, or once you file it yourself. At wayPoint's own limit it says when it goes on and files by itself then; **File it myself** stays as the other way. Once you have filed by hand, wayPoint does not file after it, and **Look at the form** works again after the time it says. Else **Look at the form** shows the page, and on an airline flight **File it myself** opens the airline's site, where **Send to VATSIM** on the booking files the plan. It is left out once the plan may be filed. It stops for: a plan already standing on VATSIM; checks that differ; a link that can't be read or disagrees with the plan; a field that differs or is missing; an error on the page; no button, a disabled or a second one; a page that changed; no answer; no saved record; a flight that has moved; no WebView2 runtime (the filing page then opens in your browser). **Sign in to VATSIM** and **Do the security check** show the window when you are needed there, and wayPoint goes on afterwards. While wayPoint files only **Skip filing** is there. On a locked PC no window is shown.

**On the fake flight** the window loads an invented page on 127.0.0.1 (`tests/fixtures/vatsim-page`) and can reach nothing else. Add `--file-page <mode>` to the command of **A SimBrief and VATSIM flight on the fake source**:

| `--file-page` | What you see |
|---|---|
| `ok` (default) | No window: one press, then **Filed on VATSIM** 5 s later |
| `signed-out` | **Sign in** shows an invented sign-in; then it goes on |
| `differs-callsign`, `differs-type`, `differs-departure`, `differs-destination`, `differs-alternate`, `differs-level`, `differs-offblock`, `differs-route` | A stop naming both values |
| `missing`, `no-button`, `disabled`, `twice`, `changed`, `error` | A stop |
| `silent` | One press, no answer; after 3 minutes it is not known |

It is refused with `--sim real`.

**The real page (seen signed in on 19 Dec 2026, nothing filed):** the fields' names, labels and units are those in `integrations.md` section 28; a field is found by its name, else by its label. The level is in feet and the speed in knots.

**Known gaps:** a filing you make by hand seconds before wayPoint, not yet in the feed, can be replaced. The fake page is one local address, so the separate sign-in host is covered by tests of the host rules.

Placed without a design frame (owner to confirm): the switch block in the VATSIM row, the ask's working, sign-in and stopped states with the values to copy, and **File it myself** as a second button.

## Connect vPilot for me (wayPoint's plugin)

The plugin is on by default, in **Settings, Plugins**. wayPoint puts its one file, `WayPoint.VPilotPlugin.dll`, into vPilot's `Plugins` folder while the switch is on, setup is stored and vPilot is ticked, and removes it when not; only while vPilot is closed, and never another file. The row says `ready`, that it works from vPilot's next start, that it waits for vPilot to close, that the build holds no plugin, that vPilot was not found, that another file of that name is there, or that the folder could not be changed.

**Connect** needs: the switch on, the plugin attached, an online scenario, your filing on VATSIM matching the plan with no other callsign, the sim running with the aircraft on the ground at the origin and before off blocks, you not already online, and a wayPoint page open on an unlocked PC. Then the connect ask counts down 10 s with **Stop**, and vPilot is asked to connect with the callsign and type (empty SELCAL). **Disconnect** counts the same way once the flight is completed, parked with engines off, and vPilot is connected under this flight's callsign. A condition lost while counting withdraws it; **Stop** is final. Each happens at most once per flight, also across a restart. The VATSIM feed still closes the connect ask. wayPoint sends nothing when it closes or when the link is lost.

**A callsign in use.** While another pilot is online with the plan's callsign no countdown starts: the connect ask says so, with **Connect anyway**, and goes on by itself once a feed (every 15 s) shows the callsign free. **Connect anyway** starts the countdown all the same; VATSIM refuses a callsign in use. Of the other pilot wayPoint keeps only that there is one. When VATSIM's data can't be read, the countdown runs and its line says that it is not known if the callsign is free.

**Fly on from here** in the debrief also disconnects vPilot when it is still connected under that flight's callsign and wayPoint's one disconnect is unused. The line beside the button says so before you press. If you are still online under that callsign when the next plan is to be filed, wayPoint waits and files once VATSIM shows you offline.

**The link** is one named pipe of this Windows user (`wayPoint-vpilot-1-<SID>`), open only while the switch is on; the plugin refuses a pipe another user owns. Lines carry the protocol version, callsign, type and command results and, since version 2, what a controller sends you: a private message, a text on frequency that names your callsign, or a SELCAL. The plugin drops everything else inside vPilot: other pilots' messages, broadcasts and other traffic. No line is logged or stored.

**An older plugin.** vPilot loads its plugins only as it starts, so after an update the older one (version 1) may still run. Connecting and disconnecting go on as before; only messages wait, and **Settings, Plugins** says: "vPilot still runs wayPoint's older plugin. ATC messages start after vPilot's next start."

**ATC is calling you.** A private message from a controller, a controller's text on frequency with your callsign in it, and a SELCAL show on the flight page and as a notification, the newest five for ten minutes each. They are kept in memory only: not in the log, not in a file, gone after a restart. A locked PC shows their number alone. Voice is not heard and wayPoint never replies. If the connection to VATSIM ends in flight and wayPoint did not end it, the page says since when and asks whether to reconnect (below); without the plugin, VATSIM's own data shows it after two reads. A SELCAL arrives only on a connection made with a code: `"VPilot": { "PassSelcal": true }` in `appsettings.json` makes wayPoint connect with the code of the plan (`SEL/ABCD`). It is off at first.

**ATC ahead.** On a VATSIM flight the Ahead column starts with the ATC online where you are and next on the plan route, worked out from VATSIM's data and the outlines that come with wayPoint. The outlines have no heights, so every row says "likely". An approach whose outline isn't known shows only within 220 NM of its airport; a centre, and an approach whose airport isn't in the list, only in the region its code names. Alerts come about 10 minutes before a sector with ATC, on leaving one, and when a station on the route or at your airports comes online or has been gone for 2 minutes; the first data of a flight, and the first after a gap, tells nothing. wayPoint never tunes a radio. For the line of the flight the answer also cuts the route ahead into stretches (`atc.spans`, worked out in `AtcSpans.cs`): a station, nobody seen online, or not known. Nobody seen is said only inside an outline that comes with the network, and never while a station online can't be placed near it; every doubt is not known.

**Step away.** In cruise on a VATSIM flight, **Step away** takes you off VATSIM and **I'm back** brings you on again. wayPoint saves the time, callsign, type, squawk and your plan as VATSIM showed it in the flight file, then asks vPilot to disconnect; where a controller covers the aircraft, or wayPoint doesn't know if one does, it asks you first. While you are away it calls you 10 minutes before top of descent and before ATC, when ATC comes online where you are and when the aircraft descends. The core also says by when you are needed, about (`flight.away.backBy`): at the top of descent or at the first ATC ahead, whichever comes first, and `mayBeEarlier` where the ATC before that is not known. No page shows it yet. Each stretch flown offline stays with the flight, as times and shares of the route (`aways` in the debrief). Once you are connected again it looks for your plan; **Go on without it** ends that, and until you are connected **Stay away** takes you back. It never leaves or joins VATSIM without your press: not at an alert, not after a time, not after a restart. If you choose **Stay away** after the connect went out and vPilot connects all the same, wayPoint tells you and files nothing by itself.

On **I'm back** it reads who is online, connects vPilot once and looks for your plan on your connection. The same plan: done. Another one: you choose. None in two reads: it files the flight's own SimBrief plan once, with the steps and checks above, and then waits three minutes to see it; it never files twice in one return. If a controller had changed the plan before you left, it asks first. Without the plugin you disconnect and connect in vPilot, and VATSIM's data shows it.

**A connection that ends by itself.** When the connection to VATSIM ends on a flight that was connected and wayPoint did not end it, the page says since when and asks: **Reconnect** or **Stay off**. Reconnect is **I'm back** with the same checks, one connect and one filing at most; if you connect in vPilot yourself and the plan is gone, wayPoint asks before it files. **Stay off** leaves one line and a small **Reconnect**. wayPoint never reconnects without your press, also not after a restart. During take-off, approach and the landing roll a new end is not shown; it shows once you taxi in, and on the stand after landing it stops asking. An end while wayPoint or the sim was closed is told without a time. If you passed over the filing, or somebody had changed your plan, wayPoint asks before it files one. If you pick another plan meanwhile, the question is about that one.

**On the fake flight** a scripted vPilot stands in for the plugin and nothing is written beside vPilot. Run **A SimBrief and VATSIM flight on the fake source** with both switches on, at `--speed 1`, and keep the page open and unlocked:

1. Press **Start** and generate the plan. The filing shows as seen within a minute.
2. The connect ask then reads **Connecting as XAMPLE1** and counts down 10 s. Press **Stop** to see it stay stopped, or let it run: the script shows you connected about 5 s later and the ask closes. The example aircraft leaves the stand about 3 minutes after Start; a countdown not finished by then is withdrawn.
3. Let the flight run (a higher `--speed` shortens it). On the stand with engines off the disconnect ask counts down the same way, if you let the connect run.

To see a connection end by itself, add `--vpilot-drop 600`: the scripted vPilot drops it once, that many seconds of the flight after it first connected. `--drop-plan` says what VATSIM shows of the plan after you press **Reconnect**: `kept` (default), `gone`, `other` or `unreadable`. Being without the plugin is covered by tests only.

**Assumptions about vPilot:** that it loads a plugin from `Plugins`, that its API calls work on the thread that initialised the plugin, and what its events and exceptions are. They are read from the API's documentation only.

**Known gaps:** if MSFS closes while parked there is no live sample and no automatic disconnect; after a restart once parked the completed flight is not held, so disconnect is yours; after a restart between an early connect and the end of loading the briefing may not show; a connect that vPilot makes after wayPoint stopped waiting is counted only through its event and the feed.

Placed without a design frame (owner to confirm): the vPilot row with its switch and line, the countdown with **Stop** in the action bar, and as a banner on other pages.

## What Open SimBrief passes on

**Open SimBrief** and wayPoint's plan window put one set of values in SimBrief's planning address, and the pilot's choices on Fly come first. A saved airframe is sent by its id as `type`. From and To as typed; the aircraft type and registration as chosen; the callsign as typed, with its airline code and flight number when it is three letters and one to four digits; the off-blocks hour and minute (UTC) as typed; and wayPoint's own plan id. What the pilot did not give comes from the sim and then from the picked plan. The set is built in the core, stored with the flight, and the ask lists From, To, Type, Reg, Callsign and Off blocks, so they can be typed in by hand. The ask says what to press: **Open SimBrief**, then **Generate** in SimBrief. A value that can't be told is left out of the address and the ask, never guessed.

- The sim's strings are read with `ATC MODEL`, `ATC ID`, `ATC AIRLINE` and `ATC FLIGHT NUMBER` (`ATC TYPE` is read and not used). Nothing is written into the sim.
- When an aircraft was picked, the sim's airline and flight number are used only if the aircraft loaded in the sim has the picked registration. Otherwise they are left out and the plan may fill them. A callsign typed in another shape leaves airline and flight number out.
- Before the flight moves, the set follows the pilot's choices, then the sim. Once it has moved, a known value stays and a missing one may still fill. A finished or interrupted flight's set never changes.
- The address carries the hour and minute but no day: near midnight UTC SimBrief takes the day itself.
- A registration may show as not known, depending on what an add-on puts in the aircraft strings.
- A `state` line also takes `parkingBrake`: true reads as set; false or left out reads "Not known", never released.
- The fake source's fixture takes five more text fields in a `state` line: `atcModel`, `atcType`, `atcId`, `atcAirline` and `atcFlightNumber`. `tests/fixtures/example-flight.jsonl` carries invented values; `tests/fixtures/example-flight-cant-tell.jsonl` is a short parked flight whose registration is empty and whose airline is a radio name.

## Generate the plan for me (wayPoint's own SimBrief window)

Both switches are on the SimBrief sheet in **Flows** while a name is saved: **Generate the plan for me**, on from the start, and **Use my browser instead**, off.

**Dispatch** on a SimBrief scenario loads SimBrief's filled planning page in a window of wayPoint's own that stays hidden until you are needed. wayPoint checks that the page shows what was sent, presses **Generate Flight** at most once for that Dispatch, waits for the briefing page, reads the plan by its id once and closes the window. With the switch off you press **Generate Flight** there; the rest is the same. A sign-in, a robot check, a value that differs or a page it doesn't know stops wayPoint; the ask's button then shows you the window. Closing the window ends the step and starts nothing: **Open SimBrief again** opens it, and wayPoint presses only if this Dispatch has not pressed yet. **I've generated it** reads the plan at any time. The press is written to the flight file before the click, so a restart does not press again; without a saved record there is no click. The window needs the Microsoft Edge WebView2 runtime; without it SimBrief opens in your browser. wayPoint installs nothing.

**SimBrief profile** on Fly, beside the aircraft, lists SimBrief's public airframes for the type of the aircraft picked (MSFS ones and those without a simulator), and your own in a group of their own once the window has seen them. **Default** sends none. The choice is kept per registration and per type; **Reset** clears it. The public list is fetched when it is first needed, at most once a day, and kept in the data folder.

**What may load.** Pages: `dispatch.simbrief.com`, `www.simbrief.com` and `identity.api.navigraph.com`, https only. A plain https link you click yourself goes to your browser; a link made for a new tab does nothing. Everything else is refused: other schemes and ports, addresses with a user name, look-alike hosts, new windows, downloads, permission requests, programs started by a link, basic sign-in prompts and bad certificates. Frames are looser, because robot checks and consent boxes come from hosts nobody documented: a frame may load any https address. "Refused" means never shown, not never contacted.

**What is read.** The values of the fields wayPoint sent, whether there is a password field, how many **Generate Flight** buttons there are, and which document it is. No other text, no cookie, nothing of a password field. What the page shows in a differing field is put in the ask's line, in memory only: it is not logged or stored. The log names the step only.

**When it does not press**, the ask says why and its button shows the window: you are signed out; a field differs or is missing; there is no single button; the page is not one wayPoint knows; SimBrief does not answer in time; the page stopped; the press could not be saved. After a field or button trouble you press in the window yourself.

**Locked.** While a PIN is set and no screen is unlocked the window works hidden and still presses; a window you asked for shows after an unlock. A closed browser tab still counts as unlocked until it expires. Typing in the window does not count as use of wayPoint, so screens may lock while you sign in there.

**The sign-in** is kept in `window-profile` in the data folder. To forget it, close wayPoint and delete that folder. Do that after changing the SimBrief name, or the window may still be signed in to the old account.

**On the fake flight** the window loads an invented page on 127.0.0.1 and can reach nothing else. Run the fake source as above, then **Dispatch** a SimBrief flight. `--plan-page` picks the case:

| `--plan-page` | What you see |
|---|---|
| `ok` (default) | No window: one press, the invented briefing, the plan is picked |
| `signed-out` | An invented sign-in: **Sign in** shows it; any words will do, then it goes on |
| `signed-out-later` | The planning page turns into the sign-in before the press settles |
| `robot` | An invented robot check: **Do the security check**, press its button, then it goes on |
| `no-answer` | The start page never answers |
| `differs` | **To** shows `ZZZZ`: no press |
| `missing` | The **To** field is gone: no press |
| `no-button` | No **Generate Flight** button: no press |
| `changed` | A page with none of the fields |
| `slow` | The fields fill after 5 s, then one press |
| `silent` | The press gets no answer |

It is refused with `--sim real`. By hand, also check that a link you click in the window goes to the browser: no test can play a real click.

## Reading tonight's plan by its id

On a SimBrief scenario, once **Open SimBrief** (or wayPoint's window) has opened the planning page for a flight, every read of that flight first asks SimBrief for the pilot plus wayPoint's own plan id (`static_id`), the one on that page's address. A plan made in between then no longer hides tonight's. Only when the id is not found is the latest plan read, so a read makes at most two requests; a server error, a timeout, an unknown pilot or an answer that is no plan ends the read after the first. Before the page is opened, in the first run and on the account sheet the latest plan is read, as before. A vAMSYS flight never asks by id. Whether the page was opened is not stored, so after a restart a SimBrief flight that has moved asks by id, and so does one that has not moved and is kept for its programs (one that is not kept is discarded). Every read follows a press of yours; there is no read at a start, on a timer or on return to the window.

**Known gaps:**

- Once tonight's plan is found by id, wayPoint learns of a newer plan from SimBrief only when that plan was made with the same id. Another one is seen only when Any2GSX holds it: the **Status** row then says **Any2GSX holds another plan**. Without Any2GSX nothing shows it. The aircraft still imports the latest plan.
- If a latest-plan read (before the page was opened, or a fallback) took another plan with the same airports, made after Dispatch, a later read by id does not replace it, and the **Status** row says **SimBrief has a newer plan for this flight**.

## Cancelling a flight, and From on Fly

**More**, then **Cancel this flight**, in the bar of Prepare, discards the flight and what it recorded; it is not listed under Recent flights. It is offered while the aircraft has not left the blocks. It is gone once the aircraft moves, after off blocks, while the flight is interrupted or completed, and with the engines running when wayPoint doesn't know the stage or the speed. It also stays gone when, after a silence or a restart, the aircraft is not where it stood or wayPoint can't compare the two places, and after the sim closed or loaded another flight. A started flight that had not moved is different after a restart: it is held afresh, so it can be cancelled. A booking, plan or filing made elsewhere, or a booking wayPoint made in its own window, stays as it is: wayPoint cancels nothing in any other system. Fly is then filled with what was typed for that flight, until the next Dispatch or a restart of wayPoint. What is typed on Fly also stays over a visit to Flows, Settings or a debrief.

**From** is filled in, with a hint, until you type or clear it: with the airport the aircraft stands at as the sim last reported it ("Where your aircraft is"), else with where the last completed flight ended ("From your last flight"), else not at all. "At an airport" means within 5 NM of exactly one: when two are that near, wayPoint picks neither. wayPoint has no airport file: positions come only from the origin, destination and alternate of the newest 50 stored plans of your own flights (the fake source uses only its own), and the newest plan counts. Nothing is learned from a flight. The airport the sim gave stays when the sim goes silent or closes, until the sim reports again (also by loading a flight or the main menu), a flight gets under way, the next Dispatch or a restart of wayPoint. The typed **To** of the last flight is used only when wayPoint has no position to compare the place with.

A cancel closes wayPoint's SimBrief or vAMSYS window, and a booking still open at vAMSYS stops the next Dispatch before its press. When wayPoint pressed **Create Booking** and doesn't know if it booked, the dialog says that such a booking stays at vAMSYS, and the next flight at that site only looks for it. The countdown for closing your tools and its **Keep them open** also show in the cancel dialog.

## The aircraft rows on Fly

These are the rows of a typed route: a SimBrief flight's under **Change**, and an airline flight's after **Type the route**. An airline flight picked from the list takes its aircraft from the airline's own list.

- **Aircraft**: the aircraft loaded in the sim, then the aircraft of the last flight that moved or finished, then the liveries found on this PC (those with a known type first, by registration), each registration once, with its SimBrief type or "type not known", the livery's name or "livery not known", and the airline when the name does not say it. A search field filters by registration, type, livery and airline; every word typed must be found. **Another aircraft** is always the last entry. One entry is chosen for you once the scan is over; with several, none is. On a SimBrief flight the last flown is chosen. The hint says whether the list was looked for, read, not found or not read.
- **Registration**: typed when there is no list or after **Another aircraft**.
- **Aircraft type**: your saved SimBrief airframes, then SimBrief's types. It is remembered for the aircraft, and a remembered type can still be changed.
- **Callsign**: optional, 2 to 7 letters or digits, remembered. **Departure**: hours and minutes in UTC (`1040` is taken as `10:40`), offered as 40 minutes from now, rounded up to 5.

**Dispatch** waits, with the reason in the bar, until the aircraft, type, callsign and time are complete. **Free flight** asks for none of this.

What is remembered goes in `aircraft.json` in the data folder (`replay\aircraft.json` for the fake source): the last callsign, and the types picked, by registration and, for a livery whose type wasn't found, by its model folder and tags. It is replaced whole, written only after a Dispatch was accepted, and a file that is locked or damaged never stops a flight.

What is scanned: from `UserCfg.opt` in the sim's local cache wayPoint reads the `InstalledPackagesPath` line, and under that folder only `Community\*\SimObjects\Airplanes\*`: each model's `liveries\*\*\livery.cfg` and `aircraft.cfg`, and for the type `config\aircraft.cfg` and `common\config\aircraft.cfg` (an assumption: where those are elsewhere wayPoint doesn't know the type and you pick it once). Files are only opened for reading, even when another program holds them. Nothing else is listed: no official, streamed, backup or preset folder.

- The scan runs once per start of the program, for at most 10 s. A livery installed later shows after a restart.
- A folder linked into Community is followed only when its target is inside the packages folder, so packages linked from another folder are not listed.
- A base model's own default registration in a 2020-style package is listed, as wayPoint can't tell it apart from a livery's.
- Table of types: the model folder `FNX_32X` with one of its three type tags in `required_tags` gives that code, and a valid `icao_type_designator` in the model's file is used as is. The table is from the operator's disk look on 15 Dec, not from SimBrief's list; test 28 (integrations 15.2) passed on 16 Dec: SimBrief's public list has all four codes of the table. A code from a model's own file is not checked against that list.
- **Try it on the fake flight.** The fake source scans the `packages` folder beside the fixture file (`tests/fixtures/packages`), which holds invented liveries only. With an empty `packages` folder the list is empty and the registration is typed.
- SimBrief's own API generation is not built: its documentation describes a website integration whose protocol is not public. `IPlanHandOver` is where it would go in.

## How often wayPoint asks

Every request and every page wayPoint opens by itself goes through `OutsideCalls` in `src/WayPoint.Core/Outside`: a shortest gap, an hourly and a daily count for each service, and a hold after 429, 403 or 503. The limits are in `integrations.md` section 26, the counts in `outside-calls.json` in the data folder. A test fails when a client is made anywhere else.

## Your airline's lists

With **Book for me in vAMSYS** on (the vAMSYS sheet in **Flows**, on from the start), `AirlinePages.Automatic` in `src/WayPoint.Core/Booking` lets wayPoint read and book. vAMSYS's Acceptable Use Policy, section 8 (https://vamsys.co.uk/legal/acceptable-use), forbids automated access without their agreement, and wayPoint has none yet: the switch says that your account could be affected. Off, wayPoint reads your airline only when you press **Dispatch**, to see whether you have a booking open, and books nothing. Without one Fly shows **Pick your flight in vAMSYS** with **Open vAMSYS**, and From is the airport the page last showed, with its time.

The lists are read when Fly is open in front of you with vAMSYS chosen (a reading of the last 10 minutes serves again) or when you press **Check again**, and the aircraft when you pick a flight; never behind another window, on a timer or after a sleep.

Fly reads your airline's route list, and the aircraft list of the flight you pick, in wayPoint's own vAMSYS window. It reads only: it presses a page size, the next page, the flight's **Dispatch** link and the aircraft field, types nothing and books nothing. A list is kept in memory with the time it was read, for 10 minutes, never in a file or a log; **Check again** reads it anew. While you are signed out, choosing an airline or at a robot check, the card says so and its button shows the window. Booking and Dispatch end a reading.

Flights that fly today come first, by time, then those of which wayPoint doesn't know the days, then the rest. A flight is booked for now: Off blocks is set to "company time", and the booking keeps the time vAMSYS's form fills in, about ten minutes ahead. To leave in half an hour, at the hour the airline has for the flight ("scheduled", while it is still ahead) or at a time of your own, choose it there; only a time you chose is typed into the form. When the list has no From column, the aircraft read brings it, and Dispatch waits for it.

A page that differs reads as unreadable, never as a wrong press.

## A vAMSYS flight on the fake source

The airline address is the one thing you add for it, and wayPoint opens only that host in your browser. A pilot who flies for several airlines can give `https://vamsys.io/select` and choose there; it is kept and opened as saved. wayPoint reads Pegasus's log folder, and starts Pegasus after **Dispatch** and the booking and plan with your other programs: on the fake source `tests/fixtures/pegasus/example.jsonl` plays the log, with seconds counted from the start of the replay. The lines are **[reported]** from Pegasus's documentation. The vAMSYS plan comes from `tests/fixtures/simbrief/vamsys.json` (tag `vamsys-900001`).

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 1 --data <an empty folder>
```

1. In the first run tick **vAMSYS online on VATSIM**, give `example-pilot`, `9000001` and the airline site `airline.example`, and **Skip** the PIN. Finish once, press **Exit** in the tray and run the command again; if the restart asks **Resume flight** or **End as incomplete**, press the second.
2. On Fly choose a vAMSYS flight on VATSIM and press **Dispatch**. Nothing is picked on Fly: From and To come from the plan. The log says `Would open https://airline.example/`: the booking page, nothing else. There is no callsign to type.
3. The ask **Book your flight in vAMSYS** says what to set there. On the pass press **I've booked it**: SimBrief is read once. The example plan's time stamp is 30 s into the replay: after a Dispatch before that, the press takes it; after a later Dispatch the page says **The new plan isn't there yet** and offers **Use this plan**.
4. After the booking, the aircraft already stands at the origin, so the load ask closes at once. Three asks are open (Pegasus must be ticked): **File your flight plan** first, whose button is **File it myself**; the script shows the filing from 40 s after Dispatch, which closes it. Then **Refresh Pegasus**, which needs **Done** because wayPoint cannot see it, and **Start the flight in Pegasus**. The plan in the aircraft asks nothing: its **Status** says **Plan is current** once Any2GSX shows the plan (from 20 s of replay).
5. The first of the Pegasus lines read after Dispatch at 60, 100 and 150 s of replay (cockpit preparation, tracking, pushback) closes **Start the flight in Pegasus**. Read before the booking, it counts too: the ask then closes as it is raised. Amber is for a real flight that goes off blocks without such a line; this flight does not show it.
6. When filing and loading are done the connect ask comes (loading is done at 100 s of replay, so it can't come earlier), and closes when the script connects, 100 s after Dispatch. If that has passed, the ask never comes.
7. On the stand, about 2,835 s of replay, **Complete the flight in Pegasus** comes, unless **Start the flight** was closed with **Not this time**. `Completed` (2,831 s) has gone by and closes nothing; `Sending PIREP` at 2,900 s closes it with **Pegasus started sending your report**, or **Done** on the ask. About 10 minutes after On stand, about 3,435 s, the disconnect ask comes. It closes when the script disconnects, 3,600 s after Dispatch, or with **Not this time**.
8. Any time after On stand the flight is already under Recent flights. **Fly on from here** closes the flight: its Pegasus log and VATSIM are followed no more.

9. A plan that is not tagged `vamsys-...` is not taken, and the page says "No airline plan in SimBrief yet.". A tagged plan made before Dispatch is not taken when it is 12 hours older than Dispatch or has been flown; the page says "Not tonight's" with its time and offers the booking page again.

Two clocks run apart. The Pegasus lines, the example plan and the flight count from the start of the replay; the VATSIM script counts from Dispatch and is read every 15 s. The flight file holds a 60 s pause at 1,500 s, so later flight events come 60 s after their `t`; the Pegasus lines do not shift. Press **Dispatch** before 120 s of replay: once the engines run, Dispatch is refused. The run takes about an hour at speed 1 when you wait for the disconnect, and under 50 minutes offline. vAMSYS offline has no filing, connect or disconnect ask. A second run on the same data folder starts with **Jumpseat to XEXA first**. It closes with the booking only if **Dispatch** is pressed before 30 s of replay: later than that the example plan counts as already flown.

## Book for me (wayPoint's own vAMSYS window)

With the switch off you book in the same window: wayPoint opens your airline's site, looks only at the page you have open, and after your booking reads the plan once. With it on, **Dispatch** loads your airline's route list in a window of wayPoint's own that stays hidden until you are needed, finds the one flight from From to To, opens its form, chooses your aircraft, sets the network, and the departure time if you chose one, checks what the form shows, and presses **Create Booking** at most once for that Dispatch. After the booking page with its number shows, the window closes and the plan is read once, about 20 s later.

Closing the window ends the step, and **Open vAMSYS again** starts it. The press is written to the flight file and to `booking-presses.json` in the data folder before the click: a restart does not press again, a dispatched flight that has not moved is kept over a restart (more than 12 hours after its departure wayPoint says so and does nothing for it until you press **Go on**; one that moves before that ends as incomplete), and without both saved there is no click. `booking-presses.json` holds one press for each airline site, with its From, To and time, and outlives the flight: it goes once the page did not click, the booking's number is seen, or the plan of that flight comes. Until then nothing is pressed at that site, for any airline there. When the file can't be opened or read, wayPoint books nowhere and says so. **No booking there** is your word that the press made none: it stands beside the button once a look has ended or where wayPoint can't look, ends that one press, and presses nothing itself. The next **Book it for me** looks first and may then press once more. A file that can't be read is kept as `booking-presses.unreadable.json` and a new one begins; one that can't be opened keeps its press, so nothing is pressed until it opens, and the flight can be cancelled or ended. A settings reset leaves it, **Erase everything** deletes it. When it stops, **Try again** looks at your airline first and presses only when no booking is there and none was pressed; with one there it reads the plan instead and presses nothing. A booking you have already is never taken without your word: Fly asks about it before anything is booked. The booking never cancels, changes or rebooks a booking, never jumpseats (that is the next section's own press), never files a report, and never answers a sign-in, a captcha, a consent or a cookie banner.

**What may load.** Pages: your airline's saved host and `vamsys.io`, https only. Everything else is refused as for the SimBrief window above, and frames are looser in the same way.

**What is read.** On the route list, the From and To of each row; on the form, the fields it sets or checks, and the alert texts of a refusal. What a page shows in the way is put in the ask's line, in memory only: it is not logged or stored. The log has the step's name and the page's path without ids.

**When it stops**, the ask says why, its button shows the window, and it hands over From, To, Reg, Type, **Departure** (the time alone), **Network** and **Create Booking** to copy (**Create Booking** is left out once the booking may exist): you are signed out or must choose an airline (it goes on after that); a booking is already open; vAMSYS has you somewhere else; no flight or more than one (open one yourself and it goes on); no aircraft or more than one; wayPoint doesn't know the time zone or the day; a field differs or is missing; the form is not **Ready to dispatch**; vAMSYS refuses; there is no **Create Booking**; the page is not one it knows; vAMSYS does not answer; the page stopped; the site is open at another airline than the one the flight was picked from (told by the username in the page's header; where that can't be read it books as before, and the log says **airline not checked**); the press could not be saved; the flight has moved. If you press **Create Booking** yourself and the booking page of this flight shows, it counts as booked. **Skip booking** ends the job and cancels nothing at vAMSYS.

**The sign-in** is kept in `window-profile` in the data folder, the same as the SimBrief window's. To forget it, close wayPoint and delete that folder.

**On the fake flight** the window loads invented pages on 127.0.0.1 (`tests/fixtures/vamsys-page`) and can reach nothing else.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 1 --data <an empty folder> --book-page ok
```

1. In the first run tick **vAMSYS online on VATSIM**, give `example-pilot`, `9000001` and the airline site `airline.example`, and **Skip** the PIN. Finish once, press **Exit** in the tray and run the command again; press **End as incomplete** if the restart asks.
2. On Fly choose an airline flight on VATSIM, pick the flight to `XEXB` and then `X-EXMP`, keep the offered departure and press **Dispatch**, before 120 s of replay.
3. The window shows the invented pages. The ask says **Booking your flight**, with the step. Then one press and the booking page: **Booked XEXA to XEXB in vAMSYS**. About 20 s later the plan is read and picked up. The flight then goes on as in the section above.

| `--book-page` | What you see |
|---|---|
| `ok` (default) | The whole way: one press, booked, the plan is picked |
| `signed-out` | An invented sign-in: **Sign in** shows it; any words will do, then it goes on |
| `signed-out-later` | The form asks for the sign-in once |
| `choose-airline` | An airline choice: **Choose the airline**, choose, then it goes on |
| `robot` | An invented robot check: **Do the security check**, press its button, then it goes on |
| `no-answer` | The start page never answers |
| `booked` | A booking is already open: stop |
| `elsewhere` | The pilot is at another airport: the booking stops, **Jumpseat first**; a jumpseat from Fly goes the whole way |
| `jumpseat-none` | The airport is not offered: the search lists others, and nothing is pressed |
| `jumpseat-two` | Two entries with the code: the window is shown |
| `jumpseat-slow` | The airports come 5 s after the search |
| `jumpseat-loading` | The first airports take 6 s, and a search typed before they are there is lost |
| `jumpseat-charge`, `jumpseat-field`, `jumpseat-submits` | A charge, a field or a second **Submit** in the box: nothing pressed, the window is shown |
| `jumpseat-booked` | A booking is open, so there is no **Jumpseat** button |
| `jumpseat-no-button` | No **Jumpseat** button |
| `jumpseat-there` | vAMSYS has the pilot there already when the box opens |
| `jumpseat-silent` | **Submit** gets no answer: 60 s, then the flights are read |
| `jumpseat-refused` | vAMSYS refuses with a text |
| `jumpseat-lost` | The box closes, nothing is said and nobody moved |
| `jumpseat-airline` | The site is open at another airline since the list was read: nothing pressed |
| `jumpseat-no-from` | After it the list names no airport: the page's message and menu say it |
| `no-flight` | No such flight: stop |
| `two-flights` | Two such flights: open one, it goes on |
| `no-aircraft`, `two-aircraft` | No single aircraft match: stop |
| `time-jumps` | The time goes back after it is set: stop |
| `no-zone` | The departure time names no zone: stop |
| `no-network` | The network can't be set: stop |
| `callsign` | The form has a callsign. The app can't give a flight one for vAMSYS today, so the whole way runs |
| `other-airline` | The site is open at another airline since the list was read, with the same flights: no press for a flight picked from the list |
| `not-ready` | Not **Ready to dispatch**: no press |
| `refused` | One press, refused with a text |
| `no-button` | No **Create Booking** |
| `changed` | A page wayPoint does not know |
| `silent` | The press gets no answer: not known |
| `two-pages` | The route list has two pages |
| `very-long` | 21 pages: the list is cut and says so |
| `no-flights` | No flights listed |
| `no-booking` | The list as it stands with no booking open |
| `list-changed` | **Check again** gives another list |
| `no-from` | No From column: the aircraft read brings it |
| `no-list-zone` | The times name no zone |
| `fleet-booked` | An aircraft booked by another pilot |

It is refused with `--sim real`. After a restart the fake source forgets that its invented booking was made: it serves the airline script again.

If the form does not show its time zone, every booking stops there and you press.

**Known gaps:**

- The account or airline you are signed in to is not known to wayPoint: only route, aircraft and location must fit.
- A form or sign-in that opens in a new tab, or a sign-in on a third host, is refused: it stops.
- A pressed flight restored after a restart blocks a new **Dispatch** once its plan was picked up, until you press **Cancel this flight** or **Stop for tonight**, while it has not left the blocks. Nothing is cancelled at vAMSYS, and a booking still open there stops the next one.
- An older wayPoint does not know the new event kind in the flight file.
- After **Skip booking** and a restart, a flight is kept, and **Cancel this flight** ends it. Only one whose booking wayPoint had already dealt with, and that had no run of programs, is discarded: a new Dispatch is then a new flight, which presses only when no press at that site is still open.

Placed without a design frame (owner to confirm): the switch block on the vAMSYS sheet, the extra copy values, lines and titles of the booking ask, and the note in the step row.

## Jumpseat in vAMSYS

With **Book for me in vAMSYS** on, and vAMSYS read as having you at another airport than your aircraft, Fly's row offers **Jumpseat to XEXA** and **Another airport**. Only that press starts it. In a hidden window of its own wayPoint opens the route list, presses **Jumpseat**, finds the airport by its whole code in the picker, reads it back and presses **Submit** once; nothing else is ever pressed. It presses only where vAMSYS still has you at the airport and under the username the flights were read with: every airline has the same addresses, and only the username in the page's header tells them apart. The username is compared in memory and is in no file, log or answer. After a sign-in or an airline choice on the way nothing is pressed, and the flights are read again. The box must hold only what it is known to hold: any other text or field, a charge among them, means no press, and the window is shown.

The press is written to `jumpseat.json` in the data folder before the click, and without it there is no click. Then the flights are read again: where that reading has you is the result. Until it is known, also after a restart, no second jumpseat is pressed. While it works, the other vAMSYS presses are refused. It has its own limit: 2 minutes apart, 6 an hour, 12 a day.

To try it on the fake flight use `--book-page elsewhere` or one of the `jumpseat-...` pages of the table above.

## Sign in once

While a SimBrief name or an airline site is saved, wayPoint looks whether you are still signed in at that site: when an **Account** sheet or a SimBrief flight on Fly opens (at most once in 10 minutes) and in the step after **Dispatch**. The look loads one page in the hidden window and presses nothing. Flows and the sheet then say **Checking**, **Signed in**, **Not signed in** or **Sign-in not checked**; the bar on Fly says it when you are signed out. **Sign in** shows the site's page; the window goes once the site knows you. Closing it ends the sign-in only. What the looks said is kept in memory, not in a file.

**Known gaps:**

- A second sign-in page without a password field (a one-time code) on vAMSYS: after 5 s the start page is opened over it.
- A signed-out vAMSYS page after wayPoint's press says wayPoint doesn't know if the booking was made, not that you must sign in: with the press used, wayPoint only watches.
- The **Status** row is not seen while another section of Prepare (loading, a difference) takes its place.
- With Any2GSX not showing tonight's plan, **Connect to VATSIM** may be asked before boarding.

Placed without a design frame (owner to confirm): the row states and **Sign in** on the account sheets, the signed-out line and **Sign in** in the bar, the **Status** row.

## The window rounds (the crash of the window host)

The test run that built the window host once ended with `Internal CLR error (0x80131506)`. `tests/WayPoint.WindowRounds` opens and closes the real window many times in a process of its own: open and close; close while the browser starts, while a page loads and while the script is asked; two windows at once; the UI loop ending while the browser starts or with a window open; the form's closing called by reflection; and wayPoint's own window opened and closed, or disposed while its browser starts. A few rounds of each run with every test run. The long rounds, from WSL:

```
export WAYPOINT_WINDOW_ROUNDS=200 WSLENV=WAYPOINT_WINDOW_ROUNDS
dotnet.exe test WayPoint.slnx --filter "FullyQualifiedName~Many_rounds" --logger "console;verbosity=detailed"
unset WAYPOINT_WINDOW_ROUNDS WSLENV
```

A crash leaves a small dump whose path the test names; delete it after reading. The sign-in windows stay hidden; those of the two cases of wayPoint's own window show for a moment, as do the windows of the tests of that window and of the program itself (`DesktopRunTests`).

## Start my tools and MSFS

After **Dispatch**, wayPoint waits until it has seen the plan (for an airline flight: the booking and the plan), or until you press **Skip booking** or **Skip the plan** on that ask; a free flight starts at once. A failed or refused booking starts nothing. Then it starts the programs of the flight's flow that were found and are switched on: Active Sky first, then MSFS 2024, then vPilot and Pegasus together, and your own apps at their moments. It never starts GSX or Any2GSX; they come with the sim. The switch is **Start my apps and MSFS**, at the foot of **Flows**, on by default; each program has its switch on its Flows line, and a tick behind **Change** there. In `settings.json`, `startTools` is the switch and `dontStart` lists the programs whose tick was taken off.

- A program is looked for just before it is started. One that runs is left alone and reads **Was already running**. When wayPoint doesn't know, it starts nothing and says so, for your own apps too.
- Each program is tried once, and the attempt is saved before it is made. Only your press on **Start the rest** allows one more try each.
- MSFS waits for Active Sky's process, or 30 s. vPilot and Pegasus wait for MSFS, or 180 s. A program not seen within its wait (MSFS 180 s, the others 30 s) reads **Didn't start**. Opened by you, it counts as soon as it is seen, your own apps too (a look every 5 s), and its ask closes by itself. One program's failure holds no other longer than its wait.
- **Start the rest** is the one filled button when something that should run does not: a program failed, MSFS was not ready or closed, or wayPoint closed while it was starting. One press starts all that is missing, in the order of Flows, and waits for MSFS where the order says so. What runs, what is switched off in Flows and what you closed is left out. While others still start, one that failed is only told of; it is asked for at the end. If MSFS itself can't be started by wayPoint, you are asked for it at once, and the rest goes on by itself when it is ready, as it does when you open an MSFS that had closed. **It runs already** is then said of MSFS alone; **Not this time** leaves out what follows it too. A day later nothing goes on by itself: only your press does. **Other ways** has each program to start yourself, **They run already** and **Not this time**. Where wayPoint can start none of it (administrator rights, not found), the button is not offered and the ask says why.
- The **Launch** step has its tick only when every program that should run was seen running, or you closed its ask. Until then it says what is missing: "2 of 5 running", "Waiting for the filing", "MSFS 2024 is not running". Programs switched off in Flows do not count, are not asked for and hold nothing up; with MSFS switched off, the page asks you to start the sim.
- Once MSFS is gone, what ran beside it is looked for again: what closed with it is missing too, is named in the ask, and **Start the rest** brings it back. An app of yours is taken for closed only if wayPoint saw it running under its own path; a launcher that ends once its program runs is left alone, and after a restart of wayPoint reads "Not known".
- An app whose file changed has its own notice. One that was not found can be started again once its file is there.
- A program that asks for administrator rights is started through Windows, which shows its own prompt. Say no, and it is not started. MSFS is started through Steam or the Microsoft Store, whichever installed it; with both, Steam.
- **After a restart of wayPoint while the programs still waited** for the booking, the plan or the filing, the flight goes on by itself: once all is seen, they start in order by the settings of that moment. Nothing starts by itself for a flight that was interrupted, completed or stopped, or whose off-block time (without a plan: its Dispatch) is more than 12 hours ago.
- **After a restart while programs were starting**, nothing starts by itself: wayPoint looks for what ran, and **Start the rest** does what is missing. An interrupted flight has it only after Resume; a completed one asks nothing.
- **Cancel this flight** stops the run. A program already handed to Windows stays open.
- Programs start while wayPoint's booking window works. When both have something to ask, the ask about a program comes before the one about the booking.
- Ending the console of a `dotnet.exe run` may end the programs started from it. The installed program has no such parent.

**Try it on the fake flight.** `--starting <name>` picks a file in `tests/fixtures/starting/` that stands for the programs; it is refused with `--sim real`. Nothing real is looked at or started.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --starting all-start --data <an empty folder>
```

| Name | What happens |
|---|---|
| `all-start` (the default) | every program comes a few seconds after its start, MSFS after 10 |
| `already-running` | Active Sky and MSFS run already |
| `doesnt-come` | vPilot is started and never appears: **Didn't start** after 30 s |
| `needs-admin` | vPilot asks for administrator rights |
| `sim-slow` | MSFS comes after 90 s, so vPilot and Pegasus wait for it |
| `running` | every program runs already |

**Known gaps.** A program that appears in the moment between the last look and the start is started twice over, as Windows can't start one only if it is absent. **Dispatch** while an old MSFS is still closing reads it as running; once it is gone, the page asks you to start it. With two copies of MSFS there is no choice of which.

## Close my tools when MSFS closes

A switch at the foot of **Flows**, on from the start since 1.0.6 (an older settings file gets it switched on once; off after that stays off), with a tick behind **Change** on the line of each tool: Any2GSX, GSX, Active Sky, vPilot and Pegasus, those that were found and are in use. Once MSFS has been seen running and then stays gone for 30 s, the page counts down with **Keep them open**, and each ticked tool's window is asked to close, as if you had pressed X. Nothing is ever forced: a tool that stays open is named with the reason. Nothing is closed while a flight is under way, or when wayPoint doesn't know whether one is. Pegasus is asked only when its log shows no flight held: its own **Starting Pegasus** line is newer than any line about a flight. A send line says only that the report was sent off, not that it arrived, so after one Pegasus stays open, named with "its log doesn't show that the report went through", until it has been started again. The one exception is a report wayPoint sent itself and saw through (see **wayPoint handles Pegasus**): after that one Pegasus is asked to close, unless its log has read of a later flight or report since. Whether Pegasus keeps an unsent report over a restart is not known. A lost sim link is not an exit: only the process list is. Only the real sim source can reach a real program.

In `settings.json`, `closeTools` is the switch and `keepOpen` lists the tools whose tick was taken off.

**Try it on the fake flight.** `tests/fixtures/closing/example.jsonl` stands for the programs: MSFS closes at 2,865 s of replay, Active Sky stays open and vPilot takes 2 s. The sim keeps sending samples after that, as with a link that is alive while the program is gone.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 1 --from 2805 --starting running --data <an empty folder>
```

1. In the first run tick **Free flight**, tick all the tools, **Skip** the PIN and finish. At the foot of **Flows** the switch is on. The countdown starts 60 s after the program did; if that has passed, press **Exit** in the tray and run the command again.
2. The countdown ends at 2,895 s. Active Sky is named as still open, and Pegasus stays open: first because its flight isn't reported yet, and after the send line at 2,900 s because its log doesn't show that the report went through.

With `--speed 30` and no `--from`, the same happens after a whole flight: MSFS closes about 95 s after the program starts.

**Known gaps.** A flight cancelled inside Pegasus looks unreported until Pegasus restarts. Pegasus stays open after every flight you report yourself, until a line that proves a report arrived has been recorded. If wayPoint was restarted in flight and the same flight then reached On stand, the tools stay open until the restart question is answered.

## wayPoint handles Pegasus

Two lines of an airline flight in **Flows**, both on from the start. **Pegasus** presses Continue, Refresh, Next, Start Flight and Complete Flight in Pegasus's window in your name. **Flight report** can be switched while Pegasus is on, keeps its choice over an off and on, and presses Submit: that files your report, without a comment. In `settings.json` they are `handlePegasus` and `submitReport`. With the first off, Pegasus's window is never looked at.

Each button is pressed at most once per flight, and the press is in the flight file before it is made: a restart, Resume or a switch turned off and on never presses it again. wayPoint never presses Cancel and never types. Where only a minimised window keeps it from a press of its own, it asks Windows once for that press to bring the window back without giving it the keyboard, reads it anew and counts down in full. It does so only while the sim says that the aircraft stands on the ground and on no runway, or before the flight while MSFS is closed or in its menu. A window that stays hidden, or sits in the tray, is yours to open, and wayPoint goes on then; on the summary it waits up to 60 s for the page to show again. Before the flight moves it waits out any page it does not know and goes on from whichever page shows next, also when you pressed a button there yourself. On stand a page it does not know is waited for up to 60 s from On stand, then the step ends; a doubt during a countdown there, or on the summary, ends it at once. The ask you already have says in one sentence what you have to do, or that there is nothing to press; the reason is in `waypoint.log`, one line each time it changes ("Pegasus: page not known"). **Done** and **Not this time** on an ask end its step.

| Step | When | What ends it |
|---|---|---|
| Continue | Pegasus shows its beta notice ("Not Logged In" and one Continue button, whatever else stands there); never pressed when the notice does not show, and never twice | the notice goes within 30 s |
| Refresh | a booked flight that has not moved, on the page of the empty bookings, whose one button is pressed | Pegasus's flight view shows within 20 s, with this flight's callsign and route in its user line |
| Next | the pilot page, once the user-info line (callsign, departure-arrival) is this flight's, and the start ask is open | the booking page shows within 30 s |
| Start Flight | the booking page, whose callsign and airports are this flight's again, and the sim runs with the aircraft on the ground at the departure airport, standing still; waited for while the button is disabled ("Waiting for Pegasus to find the sim") | the log says tracking started within 60 s; "could not be started" stops it. Until tracking is seen the ask then says to look in Pegasus first, also once the aircraft moved |
| Complete Flight | On stand at the destination, engines off, parking brake set, the log says Completed; waited for up to 60 s | the summary opens within 10 s |
| Submit | the second switch, after wayPoint's own Complete Flight, on the summary with an empty comment field | the log's sending line and then "No Flight" within 30 s |

At the departure or destination airport means within 5 NM of the plan's position. Complete Flight and Submit also need the flight itself to have ended at the plan's destination, by the last place of its own recording, also after a restart or with another aircraft loaded. Where the departure airport or another one is nearer to that place, wayPoint doesn't know. A flight that ended elsewhere, or of which wayPoint doesn't know it, is never completed or sent by wayPoint; the ask then says why, and the press in Pegasus stays the pilot's. The booking shows when Pegasus's flight view stands with a user line that is this flight's. A page that is not one wayPoint knows, a question, a warning, a disabled or doubled button, a window in the tray, another program folder or Pegasus run as administrator presses nothing: before the flight moves it is waited out and a countdown starts again from 10 s, on stand it is waited for up to 60 s, and during a countdown or on the summary it stops the step. Before the flight moves, once 30 s passed with no press, the ask says "wayPoint needs you" with the one thing to press. Warning words on the notice and in the pilot page's news are not warnings.

**Page by page.** Each look classifies Pegasus's page by its structure (the notice, the empty bookings, the pilot page, the booking page) and only the step whose page shows may act, one press per look. A booking that is not this flight's, read at the user line or at the booking page, stops every step with "Pegasus loaded another flight's booking", and nothing more is pressed; a line or fields wayPoint can't read are waited for. Nothing of the window's text leaves the window class: only whether the callsign and route are the same.

**Countdown.** Every press (Continue, Refresh, Next, Start Flight, Complete Flight and Submit) counts 10 s first, on every page, with **Stop**, which ends wayPoint's part: before the flight moves that is all four of Continue, Refresh, Next and Start Flight, and the ask then names the button of the page that shows. A countdown needs a page that is connected and not locked: without one it waits, and starts again from 10 s when one is back. wayPoint's own window counts only while it is on the screen: closed or minimised, with no other screen open, the countdown waits. MSFS closing stops it, so there are never two countdowns.

**Done on the start ask.** While Pegasus's log shows no tracking, the first Done leaves the ask open and says so, unless the ask already says that wayPoint is at it, that a press may be made or that another booking is loaded; the second closes it, as tracking begun before wayPoint watched the log is not seen. Until Pegasus tracks, the dispatch page says "Pegasus hasn't started the flight" where "Every step is done" would stand.

**Proven 18 Dec 2026** (Pegasus 2.0.19 Beta 12, by looking only): Refresh is the only button inside the `BookingSelectView` and has no name or one icon letter for a name, so it is found by structure (`OnlyButtonIn`, never one in `HeaderControl`); "Start Flight", "Next" and "Continue" are found by name. The step-bar buttons (Pilot, Booking, Flight, PIREP) and Cancel are counted and never pressed. So are, since 28 Dec 2026, the header's buttons named with an icon, the two "Airport Info" of the booking page and the four buttons of a table's scroll bar, each only where it stands; any other named button makes the page unknown. A question that Pegasus opens inside its window (`MsBoxStandardView`) is the pilot's to answer: until then nothing is pressed, there or behind it.

**Known gaps.** The field layout of the booking page is not known, so its callsign and airports are looked for among its texts, and a piece that can't be found reads "not known" (it waits, never presses). Whether the views are in UI Automation's control view on the real window is for the first real run to show: if not, Refresh reads as missing and nothing is pressed. A report that was sent but whose proof wayPoint missed reads "Your report may already be sent. Look in Pegasus before you press anything.", and Pegasus then stays open at closing. On an aircraft where neither brake variable answers, completing always ends in the ask. A flight whose plan has no airport positions is never started or completed by wayPoint. Nothing is read from the summary, so the landing rate shown stays wayPoint's own.

**Try it on the fake flight.** `--pegasus <name>` picks a file in `tests/fixtures/pegasus/` that stands for Pegasus's log and window; it is refused with `--sim real`, and only the real sim source can reach the real program.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight.jsonl --speed 1 --pegasus handled --starting running --data <an empty folder>
```

Speed 1 only, as countdowns run in real time: about 47 minutes to the stand. Follow **A vAMSYS flight on the fake source** with a page left open. The page-driven script presses Continue, Refresh, Next and Start Flight in the first minute, each after its own countdown. At the stand, about 2,835 s of replay, the page counts down to Complete Flight and then to Submit, and the ask closes with **Pegasus sent your report**. With **Close my tools** on, MSFS closes at 2,925 s and Pegasus is closed after it.

| `--pegasus` | At the stand |
|---|---|
| `handled` | completed, submitted and proven |
| `send-fails` | submitted, no proof: "Your report may already be sent. Look in Pegasus before you press anything." |
| `beta` | as `handled`, with the notice as the beta shows it and loading pages in between |
| `pilot-first` | Continue and refresh are pressed by the pilot: wayPoint goes on with Next |
| `other-booking` | the refresh opens another flight's booking: both asks say so and nothing more is pressed |
| `no-sim` | the Start Flight button stays disabled: "Waiting for Pegasus to find the sim" |
| `no-flight-view` | Refresh opens no flight view: after 20 s refresh is yours to press |
| `listed` | this flight's booking is listed already: Refresh is pressed once and the booking opens |
| `tray` | no window: nothing is pressed, and the ask says to open it |
| `question` | a question stands in the window: nothing is pressed |

`example`, the default, plays the log only.

## Try the question after a restart

1. Start the example flight at `--speed 30` and wait for Cruise.
2. Stop the program with tray **Exit**.
3. Start it again with `--from 1600`.
4. The page asks **Resume flight** or **End as incomplete**.

## Phone and tablet

One switch, **Open wayPoint on my phone or tablet** (Settings › Phone and tablet), serves the same page to phones and tablets on the home Wi-Fi. It is off until you turn it on, it needs a PIN, and `--bind` still refuses anything but this PC.

- **A second listener.** The program opens a second web server on the chosen private address (10.x, 172.16-31.x or 192.168.x, preferring the interface with a default gateway), on the same port as the PC's. Turning the switch off closes it at once: the PC's own listener is never touched and nothing restarts. Kestrel binds an address on this PC without a URL ACL or administrator rights. The setting is saved and comes back at start only if a PIN is still set; removing the PIN, here or in the tray, turns it off.
- **Devices enter the PIN once.** A device session is a random token, kept only as a hash in `devices.dat` (Windows-protected, at most 20), valid for 30 days, and carried in an HttpOnly, SameSite=Strict cookie. It ends after 30 days, on Lock on that device, on the tray's Lock, when the PIN is changed or removed, and with **Sign out all** on the PC. Device and PC tokens are never accepted on each other's listener.
- **Wrong PINs from a phone** are counted per address: the 5th starts a 60 s wait that doubles up to an hour, and 20 failures in all make every device wait 5 minutes. They never delay the PC.
- **Changed on the PC only** (403 `pc-only` from a device): the PIN and Lock after, the switch itself and Sign out all, Window settings, and the backups of the flights. A page on the PC that opens the home-network address counts as a device.
- **Firewall.** Windows Firewall drops what comes in and does not stop the bind. wayPoint only reads its rules and says `open`, `likely-blocked` or "not known". When it is not `open`, the page shows one line to run in an administrator terminal: `netsh advfirewall firewall add rule name="wayPoint" dir=in action=allow protocol=TCP localport=<port> profile=private`. Windows may also show its own "Allow access" prompt the first time. A Wi-Fi marked Public in Windows needs to be set to Private as well.
- **A refused turn-on** (no PIN, an address the PC no longer has, a port in use) changes nothing and says why, with the fix where there is one.
- **iPhone and iPad.** An app added to the Home Screen keeps its own cookies: the PIN is entered once more there. Copy is hidden where the browser doesn't give a page the clipboard (plain http on a phone); the address stays selectable. HTTPS is not offered.
- **A phone with the page open counts as a seen screen**, so vPilot's and Pegasus' countdowns run and can be stopped from it; it is never the PC's window.

**In the sim's tablet**, a card on the same page of Settings and on the PC's window only, adds wayPoint to the tablet and the toolbar of MSFS 2024. **Add to the tablet** puts the folders `waypoint-efb-tablet` and `waypoint-toolbar` into the sim's Community folder; **Remove** takes both out. Nothing is written there before the first press. The press is kept in the settings (`simTablet`) for this PC only: `simTabletPc` holds a short hash of the PC's name, and in settings copied from another PC neither the press nor the chosen folder counts. While MSFS runs, or wayPoint doesn't know if it is closed, it waits and looks again every 5 seconds until it is done. A newer package comes only with a newer wayPoint, so the next look is at the next start, and it goes in without a question (`TabletService.cs`, `TabletPackage.cs`). When the sim's own settings name no Community folder, **Choose the folder** asks for it in Windows' window; the choice is kept (`communityFolder`), and no path is ever taken from a request. After a failure wayPoint waits for **Try again** or its next start. On the fake flight the card works and nothing is written. The program can't take the folders out when it is uninstalled: use **Remove** first.

The QR code is drawn by the page with the MIT-licensed `qrcode-generator`. The home-screen icons are made by `node src/web/scripts/icons.mjs`.

## PIN and lock

With a PIN set, every screen starts locked, locks again after a time, and locks from its header or from the tray. While a screen is locked the core itself refuses everything except the page's files, the lock status and unlock. Recording goes on.

On the fake flight:

1. Open **Settings** in the rail, tab **Phone and tablet**, press **Set** and type a PIN of 4 to 8 digits twice. This screen stays open; every other screen locks.
2. Press the lock button in the header. The lock card asks for the PIN. Open a second tab: it asks too. A reload or a new tab always asks for the PIN. A lock keeps what was typed on Fly in this tab: it is held in the page's memory only, never stored or sent, and a reload does not keep it.
3. On the same tab, set **Lock after** to 1 minute. Touch, key and wheel keep the screen open; leave it alone for a minute and it locks. The lock can come up to 15 s early, never late.
4. Type five wrong PINs: the sixth try waits 30 s, then 60, 120 and so on up to an hour.
5. Right-click the tray icon and press **Lock**: every screen locks.
6. A forgotten PIN: tray **Remove PIN**. It needs Windows' own confirmation (Windows Hello, or your PIN or password), because the PIN guards your flights from anyone at the PC.

The `--sim fake` run uses the real Windows protection and the real confirmation, in the `replay` data folder.

## The scores on the fake flight

The debrief scores the landing and the flight out of 100 ("draft 3"), gives at most two notes and draws the final approach in four lanes. Use the approach fixture: the older `example-flight.jsonl` has none of the new values.

```
dotnet.exe run --project src/WayPoint.App -- --sim fake --fixture tests/fixtures/example-flight-approach.jsonl --speed 30 --data <an empty folder>
```

- With an empty data folder, the debrief is that of a first flight: milestones, and the landing as parts only.
- `--history 3` gives the first score (a score starts with the fourth flight on a type).
- `--history 5` gives a line of history under a note ("3 of your last 5").

The history flights are written before the program starts, so Fly lists them under Recent flights. A flight already written is left as it is: use an empty folder to change the number.

The draft's numbers are all in `src/WayPoint.Core/Insights/ScoreDraft.cs`, those of the G at touchdown in `Touchdown.cs` beside it. Scores and notes are worked out from the stored metrics each time a debrief is opened, so a changed number shows at once. A change to how a metric is measured also needs a new `FlightMetrics.Method`, and the metrics are then worked out again.

## Your apps

The last step of the first run has a card "Your apps": the simmer programs wayPoint knows and finds on this PC, the five tools it starts by its own rules, and the programs you add. In **Flows** each has the same controls on its own line, under **Change**, and **Add an app** lists what was found and is not on yet. The known ones are listed in `src/WayPoint.Plugins/Apps/known-apps.json`.

- wayPoint looks in the Start menu, in Windows' list of installed programs and at what the sim starts itself (`exe.xml`). **Scan again** looks once more. **Add an app** stands at the step "Start your apps", shut or open, on the PC only. It (in the first run **Add your own**) takes one from the installed list, from what runs now, or from Windows' file window.
- An app you switch on starts **with wayPoint**, or with a flight: **before MSFS** or **after MSFS is ready**, in the one order shown on **Flows**. Those of a flight wait for its booking, plan and filing, as the programs do. Nothing is started that already runs, or that the sim starts itself.
- **Close after the flight** asks an app wayPoint started to close, with the tools, after MSFS closed. It is never forced.
- **Take off every flow** switches one you added off, in every flow. wayPoint keeps its options and the file you approved in `settings.json`, and the app stays under **Add an app**.
- **Forget this app** asks once and then takes one you added out of `settings.json` and out of the start order: its options, its path and the hash of the file you approved. `settings.unreadable.json` is deleted if it holds any of them. The app itself is not touched, flights already flown keep its name, and a copy saved with Reset stays as it is. Added again, it is a new app.
- The first switch-on keeps the file's hash. A changed file is not started until you say Start on the notice.
- A program you added has **Start options (optional)**: the words it needs after its name, up to 200 characters on one line, passed on as typed. Example: ReShade's `inject64.exe` needs `FlightSimulator2024.exe` there, and starts **Before MSFS**. It waits for MSFS and then ends. An app with options that starts before MSFS and is gone while MSFS runs has done its work: it stays "Started" and is not started again until MSFS has closed too.
- Start options can be read by any program on the PC while the app runs, so a password does not belong there.
- A program that asks for administrator rights is started through Windows, which shows its own prompt. Say no, and it is not started.
- Changes, the start order's too, are made on the PC only; another device sees them.
- A second weather program found on this PC can be swapped in from the weather line in **Flows**, or none started.
- On `--sim fake` the apps are invented ones: nothing on the PC is scanned, started or closed.

Known gaps:

- Discord installs each version in its own folder: after an update wayPoint may keep the old one, or say it can't find the file.
- A launcher that starts another program and ends is not the program that gets closed.
- If wayPoint is restarted before the sim closes, the apps it had started are left open.

## Icons

A tool or app is drawn with an outline icon from `design-system/app-icons`, one from `design-system/line/icons`, or its group's. No picture is read from a program, a package or a site. An `icons` folder an older wayPoint left in the data folder is not read.

## Radar

While VATSIM's data says you are online, the flight header has **Radar**. It opens your own flight on VATSIM Radar in the PC's browser. In a window 1000 px wide or less, **Charts** and **Radar** are in the menu of the online state instead.

## Check by hand

No automated run does these: they act on the real PC.

1. Flows, **Add an app**: the programs you have and that are not on are listed, and the states are right with one running and one not.
2. Switch one on for each moment, press Dispatch: each starts at its moment (those for Dispatch and before the sim after the booking and plan), and one already running is not started again.
3. An app the sim starts itself says "Started by the sim".
4. Close after the flight: close MSFS after a landed flight and see the app asked to close.
5. Online on VATSIM, press Radar in the header: it opens your flight.

## Your own aircraft profile

wayPoint knows some aircraft by itself: the names of their flap steps, and switches the sim's own values don't show. For another aircraft you can write a profile. It is one small file with data and nothing that runs.

1. Settings, Plugins, Aircraft, **Open the folder** (on the PC). It is the folder `profiles` in wayPoint's data folder.
2. Save the profile there as a `.json` file, then press **Check again**. It is listed with the badge **Yours**.
3. Switch it on. Until then nothing of it counts, and after every change of the file it is off again.

An invented aircraft with everything a profile can hold:

```json
{
  "id": "example-xtwn",
  "name": "Example XTWN",
  "contract": 1,
  "match": { "icaoTypes": ["XTWN"], "titleContains": ["Example Twin"] },
  "flapNames": ["0", "1", "2", "FULL"],
  "variables": [
    { "key": "brake", "name": "L:EXAMPLE_PARK_BRAKE", "unit": "number", "min": 0, "max": 3 },
    { "key": "pilot", "name": "L:EXAMPLE Pilot", "unit": "bool", "min": 0, "max": 1 }
  ],
  "readings": {
    "parkingBrake": { "from": "brake", "onWhen": 1, "zeroCountsAfterOne": true },
    "autopilot": { "from": "pilot", "onWhen": 1 }
  },
  "sources": { "flapNames": "the aircraft's manual" }
}
```

- `id`: small letters, digits and hyphens, and none that wayPoint has already. `name`: up to 40 characters, and not the name of one of wayPoint's own. `contract`: 1.
- `match`: the ICAO types it is for, up to 15. With `titleContains` it is only for those whose title in the sim holds one of these texts; leave it out for every aircraft of the type.
- `flapNames`: a name for each step of the flap lever, from up to full, up to 12 characters each. Leave it out if you don't know them.
- `variables`: what the sim is asked for, read only, each with the range its value can have. `readings` says what it means: `parkingBrake` or `autopilot` is on when the variable has the value `onWhen`. With `zeroCountsAfterOne` a 0 says off only once it has been on in this flight.
- `sources`: where you read it, for yourself.
- Not taken from your file: `atcModelEquals`, `notDriven`, `noteChanges` and `onEveryAircraft`. They reach past your one aircraft, or are for wayPoint's own notes.

What wayPoint knows itself always comes first: your profile adds what is missing and changes nothing. Flap names count at once. What is read from the sim counts from the next time the sim connects, because the sim is told what to read only then.

No automatic step of wayPoint's ever goes by your profile: presses, stages and the end of loading go by the sim's own values and wayPoint's own profiles alone. An autopilot reading shows on the page; a parking brake reading shows nowhere yet.

A file wayPoint can't take is listed as **Not used**, with the reason. At most 20 files are read, the first ones by name, each up to 64 KB, with plain letters, digits, spaces and `_ . - ( )` in its name. Links and sub-folders are not followed. All profiles that are on, wayPoint's own included, may ask for 40 values together.

## Adding a plugin

What wayPoint does with one product stands in `WayPoint.Plugins`, a folder for each. The core and the app go by roles (airline, planner, flying network, its client, tracker, ground handling, loading, weather). A product's name stands elsewhere only as an old name that files, start options and older pages hold (`OldNames.cs`, `ProgramNames.cs`, `oldNames.ts`), in the sentences of the page's screens, and where the build puts vPilot's plugin and the outlines' licence. `ProductWordTests` holds the list of the old names and fails on any other in the core, the app and the page's tables. Plugins are built in and listed in `BuiltIn.cs`: none is loaded from a folder, and there are none from others. A pilot's own aircraft profile (above) is the one thing that is added without a build.

A complete example is in the tests: `ExampleTool.cs` (a program), the profile in `AircraftProfileTests.cs`, and `AddedPluginsTests.cs`, which flies with both. An invented airline, planner and network lie beside them in the same folder.

### An aircraft

Put one `.json` file into `WayPoint.Plugins/Aircraft`, in the shape shown under **Your own aircraft profile**. Nothing else is needed: the build takes it in. It is data and may ask for nothing. A built-in one may also have `atcModelEquals`, `notDriven`, `noteChanges` and `onEveryAircraft`. In `sources` say for every entry where it was read; a test asks for it.

### A program on this PC

1. A class that implements `IPlugin` in a new folder, in the namespace of that folder, with a manifest of the kind `PluginKind.App`: id, name, version, contract, icon, tint, one line of benefit. The id is saved in the pilots' settings, so it never changes.
2. The capabilities it needs and no more (below), and its program (`ProgramAccess`): the process name, how it is found, and its place in the start and closing order.
3. The contracts it can fill, such as `ILoadingStatus`, `IGroundHandling`, `ISimWeather`, `INetworkClient`, `IFlightTracker` or `IClosingGuard`. An answer it can't give is `Answer.CantTell`, never a guess.
4. A line in `BuiltIn.cs`, and its id in the role of a way to fly in `Scenarios.cs`. Without that it is only shown in Settings.

A program that is only started and closed needs no plugin: one entry in `Apps/known-apps.json` does. wayPoint then finds and offers it, and starts it once the pilot has switched it on.

### A network, an airline or a planner

The same with `PluginKind.Network`, and these contracts:

| It is | It fills | And, where it can |
|---|---|---|
| a flying network | `IFlyingNetwork` | `IFilesPlans` with `IFilingPage`; its client is a plugin of its own, and each names the other |
| an airline | `IAirline` | `IAirlinePages`, `IBooksFlights` with `IBookingPage`, `IJumpseats` with `IJumpseatPage`, `ISwitchesAirlines`, `ISendsPlans` |
| a planner | `IPlanSource` | `IMakesPlans` with `IPlanningPage` |
| a source of real flights | `IFindsFlights`, `IKnowsRoutes` | it says in `Keeps` for how many days its answers are kept |

Every part a service does not have is left out, and that step is the pilot's. A page script is a `.js` file in the plugin's folder: a fixed text that gets its values as data. What wayPoint may do on a page (the button's name, the fields) is declared in the manifest.

### What it declares

- **Settings:** `Settings`, each a `PluginSetting`: a switch, a number, a choice, an account, a secret, a sign-in or a line of words. The page draws it, the core checks and saves it. `Saved` is the name in the settings file: it begins with the plugin's id and never changes. A switch for something wayPoint does for the pilot says so with `Use`.
- **Sites:** `Sites`, each with its hosts, the shortest gap between two calls and the most in an hour and a day. Nothing outside is asked without one. `LinkHosts` are the hosts its links lead to, such as the plan's own page; they open in the pilot's browser.
- **Files:** `Program.Reads` names where the folder it reads in may be: the first place that is there counts. `SetupFiles` names files of the data folder that **Reset settings** takes away.
- **Sign-ins:** `SignIn` with the page it starts on, the other hosts it leads over, and a script that only looks. `ISignInPage` says what the look means. The pilot types the password on the service's own page; the plugin never gets it, nor a cookie.
- **Routes:** a plugin adds no route of its own making: `Routes` gives a path to something the core already does, with the core's guards before it. A setting needs none.

What one plugin holds (an id, a host, a process, a saved name, a sign-in, a route) no other can have. The second one is refused.

### Capabilities

A plugin reaches nothing by itself: no file, network, process, registry, thread or timer. It asks the host it is given at the start (`host.Get<ILoopbackReader>()`) for the service of a capability in its manifest. Asking for one it did not declare puts the whole plugin out.

| Capability | What it gives | Kept by the core |
|---|---|---|
| `sim.read` | the `L:` variables it declares, up to 40 | read only |
| `loopback.get` | a GET to this PC, on the port in one of its variables | declared paths only, never wayPoint's own port |
| `outside.http` | a GET to its declared hosts | https, the limiter, no redirect |
| `page.window` | a window of wayPoint's own on its declared hosts, with its own script | no cookie, no profile folder |
| `files.read` | text files in its declared folder, and its daily log | read only, no link below it is followed, a limit of size |
| `install.read` | whether its program is on this PC | no path is given |
| `process.watch` | whether its program runs | its declared process only |
| `window.read`, `window.press` | the declared buttons in its own program's window | a press only within an action the core started, once |
| `secret` | a secret the pilot saves | the plugin never sees it: the core puts it on the call |
| `plugin.file`, `pipe.own` | one companion file beside its program, one pipe to it | one declared name each; the file is put there and taken away only while the program is closed |
| `program.start`, `program.close` | the core starts or closes its program | nothing is added to the start |
| `action.…` | book, jumpseat, switch airline, generate the plan, file, connect, disconnect, and the tracker's start, complete and submit | the core decides and calls, on the flight's own plugin, while the pilot's switch is on |

A network plugin may have `outside.http`, `page.window`, `secret` and actions only. An aircraft has none.

**What the core does itself:** when something is asked, the limits, the order of a flight's steps, every comparison before a press, the countdowns, and saving. A call is given up after 50 ms in the sim's loop and after 10 s elsewhere, longer for a call outside. After three failures in a row that part is off until wayPoint restarts, its values say "not known", its step asks the pilot, and Settings, Plugins and its Flows line say why.

**What no plugin gets, and no capability will give:** writing to the sim or sending it an event, a command to the ground handling or its loader, unpausing, cancelling or changing a booking, filing a report other than with the tracker's own button, another plugin's secrets, pages or values, starting any program but its own, or a route without the core's guards. If a product seems to need one of these, the step stays the pilot's.

### Tests

- Its own class in `tests/WayPoint.Tests/Plugins`, on invented answers in `tests/fixtures/<id>`: each contract with a good answer, a broken one and none; each press with a value that differs. No real names, numbers or keys.
- They run by themselves over every plugin in the list: `PluginScanTests` (what the code uses, its folder, what it claims), `ManifestTests`, and `ProductWordTests`, whose list of words gets the new product's name.
- They hold today's list and get a line for the new one: `PluginSettingsTests`, `CataloguePageTests` with `tests/fixtures/page`, and in the pin (`tests/fixtures/pin`) the catalogue and the lists the plugin adds to: its settings, sites, sign-in page, program and variables. No other line of the pin may change.

## Data and logs

- Real flights: `%LOCALAPPDATA%\wayPoint\waypoint.sqlite`
- Example flight: `%LOCALAPPDATA%\wayPoint\replay\waypoint.sqlite`
- Backups of the flights: the folder `backups` beside each database. After every completed flight wayPoint copies the file there, checks the copy and keeps the newest ten. A backup holds the same as the logbook, stays on this PC and is never sent; the zip before a reset leaves it out too. What Flightradar24 and adsb.lol answered is not in it, as that may be kept for 30 days only: the comparisons are, the real flight's number, type and day from Flightradar24 are not. The flights file itself clears those three, and what else was answered, 30 days after it was received: at the start and every hour. Off and on: **Settings**, **Logbook**.
- The copy from before a format upgrade: `waypoint.version-<number>.sqlite` beside the database. It is not counted among the ten and never removed. Like a backup it holds nothing of what Flightradar24 and adsb.lol answered.
- When the flights file can't be read, wayPoint offers the newest good backup. **Use it** renames the damaged file to `waypoint.sqlite.damaged-<time>` and puts a copy of the backup in its place. No file of the pilot's is deleted, and if the copy does not open the damaged file goes back. A swap cut off by a crash is undone at the next start.
- Logs: `logs\waypoint.log` beside each database.
- What was remembered of the aircraft: `aircraft.json` beside `pin.dat` (in `replay` for the fake source).
- The window's place: `window.json` beside `settings.json`. Its browser profile: the folder `app-profile` there.
- A value of `settings.json` that can't be read loses only itself, and the file as it was is kept as `settings.unreadable.json`. A switch for booking, filing, sending, connecting, starting or closing that can't be read is off.
- The PIN: `pin.dat` beside `settings.json`. It is protected for your Windows account and holds a salted hash, never the PIN.
- Your own wallpapers: the folder `wallpapers` in the data folder, two files per picture.
- Your own aircraft profiles: the folder `profiles` in the data folder. **Reset settings** leaves the files and switches them off; **Erase everything** removes them. "Save a copy" holds them, but nothing behind a link there; a backup of the flights does not.

## Stop

Use tray **Exit**: it saves and closes. If the tray is not reachable, end the process by its exact process id, never by name.
