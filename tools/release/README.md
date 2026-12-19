# Making a release

`pack.ps1` builds the whole release of wayPoint with [Velopack](https://docs.velopack.io): the installer, the update packages and a portable zip.

## Once

- What a normal build needs (see `src/README.md`): the .NET 10 SDK, Node.js, the MSFS 2024 SDK, and vPilot for its plugin.
- Velopack's packer: `dotnet tool install -g vpk`.

## Each release

1. Set the version in `Directory.Build.props` (`<Version>`), and the same number in `src/web/src/version.ts`. A test fails while the two differ.
2. Refresh the sector outlines: download the newest tagged releases of the two projects named in `tools/sectors/build-sectors.mjs`, run it, and put the same two tags in `src/web/src/atcAhead.ts` and `THIRD-PARTY-NOTICES.md`.
3. Run, on Windows, from the repository:

   ```
   powershell -ExecutionPolicy Bypass -File tools\release\pack.ps1 [-Notes notes.md]
   ```

   It runs `dotnet publish -c Release -r win-x64 --self-contained`, copies in what publish leaves out (the page in `wwwroot`, the vPilot plugin, `tests\fixtures\example-flight.jsonl`, `LICENSE` and `THIRD-PARTY-NOTICES.md`; it stops when the notices are missing), then `vpk pack` with the pack id `wayPointEFB`, the title "wayPoint EFB", the diamond icon, the main exe `WayPoint.App.exe` and the app id `wayPoint.EFB` on the shortcuts (the id wayPoint's Windows notifications use).

4. `tools\release\out\` (not in git) then holds:

   | File | What it is |
   |---|---|
   | `wayPointEFB-win-Setup.exe` | The installer a pilot downloads |
   | `wayPointEFB-win-Portable.zip` | The same program to unzip and run, no install |
   | `wayPointEFB-<version>-full.nupkg` | The full update package |
   | `wayPointEFB-<version>-delta.nupkg` | The update from the version before; only when that version's package is in `out` |
   | `releases.win.json`, `RELEASES` | The feeds installed copies read to find updates |
   | `*.sha256` | Checksums of Setup.exe and the zip |
   | `publish\` | The folder that was packed; not uploaded |

   Keep `out` between releases: Velopack makes the delta package from the earlier full package it finds there.

## Publishing on GitHub

Installed copies look for updates in the GitHub releases of `crackbrain-ed/waypoint-efb`. **Every Velopack file must be attached to the release**, not only Setup.exe: the `.nupkg` files, `releases.win.json` and `RELEASES` are what the updater reads. Either:

- `vpk upload github --outputDir tools\release\out --repoUrl https://github.com/crackbrain-ed/waypoint-efb --token <token> --publish --releaseName "wayPoint EFB <version>" --tag v<version>`, with a token that may write releases (never commit it); then attach the `.sha256` files by hand; or
- create the release by hand (tag `v<version>`) and attach every file in `out` except the `publish` folder.

The release must be published (not a draft, not a pre-release): installed copies only see published, full releases.

## How updates reach a pilot

wayPoint installed by Setup.exe looks for a newer release 60 s after it starts and then every 6 h, never during a flight, and fetches it in the background. Settings › About then says "Version x is ready · Restart to update", the header says it quietly, and one Windows notification says it (switch: Settings › Notifications › Updates). Restart puts the new version in; it is refused during a flight. Run from the zip or a build, wayPoint never updates itself and About says "Updates come with the installer".

## Uninstall

Windows Settings › Apps › wayPoint EFB › Uninstall. It removes the program, its shortcuts and wayPoint's notification registration. The pilot's data in `%LocalAppData%\wayPoint` and the vPilot plugin in vPilot's own folder stay.
