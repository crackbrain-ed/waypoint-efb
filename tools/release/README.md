# Making a release

`pack.ps1` builds the whole release of wayPoint with [Velopack](https://docs.velopack.io): the installer, the update packages and a portable zip.

## Once

- What a normal build needs (see `src/README.md`): the .NET 10 SDK, Node.js, the MSFS 2024 SDK, and vPilot for its plugin.
- Velopack's packer: `dotnet tool install -g vpk`.

## Each release

1. Set the version and the build in `Directory.Build.props` (`<Version>`, `<WayPointBuild>`), and the same two in `src/web/src/version.ts`. A test fails while they differ. A new version starts at build 1; the same version released again gets the next build, 99 at most.

   The packages have a number of their own, `<package>` below, because the updater takes only a higher one and knows no builds: major, minor, and the patch times 100 plus the build. 1.0.22 build 3 is package 1.0.2203, 1.0.23 build 1 is 1.0.2301. `pack.ps1` works it out. The program, the tag and every text keep saying the version and the build.
2. Refresh the sector outlines: download the newest tagged releases of the two projects named in `tools/sectors/build-sectors.mjs`, run it, and put the same two tags in `src/web/src/atcAhead.ts` and `THIRD-PARTY-NOTICES.md`.
3. Run, on Windows, from the repository:

   ```
   powershell -ExecutionPolicy Bypass -File tools\release\pack.ps1 [-Notes notes.md]
   ```

   It runs `dotnet publish -c Release -r win-x64 --self-contained`, copies in what publish leaves out (the page in `wwwroot`, the vPilot plugin, the app for the MSFS tablet in `tablet-package`, `tests\fixtures\example-flight.jsonl`, `LICENSE` and `THIRD-PARTY-NOTICES.md`; it stops when the notices are missing), checks the folder with `check-stand-in.ps1` (it stops when a file holds the SimConnect stand-in of a `-p:SimConnectStandIn=true` build, or when one of the two real SimConnect libraries is missing), then runs `vpk pack` with the pack id `wayPointEFB`, the title "wayPoint EFB", the diamond icon, the main exe `WayPoint.App.exe` and the app id `wayPoint.EFB` on the shortcuts (the id wayPoint's Windows notifications use).

4. `tools\release\out\` (not in git) then holds:

   | File | What it is |
   |---|---|
   | `wayPointEFB-win-Setup.exe` | The installer a pilot downloads |
   | `wayPointEFB-win-Portable.zip` | The same program to unzip and run, no install |
   | `wayPointEFB-<package>-full.nupkg` | The full update package |
   | `wayPointEFB-<package>-delta.nupkg` | The update from the release before; only when that one's full package is in `out` |
   | `releases.win.json`, `RELEASES` | The feeds installed copies read to find updates |
   | `*.sha256` | Checksums of Setup.exe and the zip |
   | `latest.json` | `{"version":"1.0.23","build":2}`: what every wayPoint reads to know the latest one. For 1.0.22 it holds the package's number, `{"version":"1.0.2203"}`, because builds 1 and 2 of it update by themselves only to another version |
   | `publish\` | The folder that was packed; not uploaded |

   Keep the full package of the release before in `out`, and no other: Velopack makes the delta package from it.

5. Check the version and the build of what was packed; it must say `1.0.6.2` for build 2 of 1.0.6:

   ```
   (Get-Item tools\release\out\publish\WayPoint.App.exe).VersionInfo.FileVersion
   ```

## Publishing on GitHub

Installed copies look for updates in the GitHub releases of `crackbrain-ed/waypoint-efb`. **Every Velopack file must be attached to the release**, not only Setup.exe: the `.nupkg` files, `releases.win.json` and `RELEASES` are what the updater reads. Either:

- `vpk upload github --outputDir tools\release\out --repoUrl https://github.com/crackbrain-ed/waypoint-efb --token <token> --publish --releaseName "wayPoint EFB <version>" --tag v<version>`, with a token that may write releases (never commit it); then attach the `.sha256` files and, last, `latest.json` by hand; or
- create the release by hand (tag `v<version>`) and attach every file in `out` except the `publish` folder, `latest.json` together with Setup.exe or after it.

`latest.json` belongs to the release and to nothing else: wayPoint reads `releases/latest/download/latest.json`. From the moment it is there, running copies say that this version and build is out, so Setup.exe must be there too.

The release must be published (not a draft, not a pre-release): installed copies only see published, full releases.

## How updates reach a pilot

wayPoint reads `latest.json` 60 s after it starts, then every 6 h, never by itself during a flight, and on Check now in Settings › About. A higher version, or a newer build of the same one: a line on Fly and one Windows notification (switch: Settings › Notifications › Updates) say it, and "Update and restart" fetches it through Velopack, puts it in and starts wayPoint again; it is refused during a flight. A copy from the zip can't put it in: it gets "Open the download page" and Setup.exe. Nothing is fetched without a press. The first 1.0.6 and everything before it do not read the file: 1.0.5 and older get the higher version through Velopack as before, the first 1.0.6 needs the new Setup.exe by hand.

## Uninstall

Windows Settings › Apps › wayPoint EFB › Uninstall. It removes the program, its shortcuts and wayPoint's notification registration. The pilot's data in `%LocalAppData%\wayPoint` and the vPilot plugin in vPilot's own folder stay.
