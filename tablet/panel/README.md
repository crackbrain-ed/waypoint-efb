# The toolbar's panel

`WayPointPanel.html`, `.css` and `.js` are the page the sim opens in a panel; `ICON_TOOLBAR_WAYPOINT.svg` is its icon. `../build.mjs` puts them into the package `waypoint-toolbar`. What the panel shares with the tablet's app is in `../shared/frame.js`.

The page loads only those of the sim's own scripts, styles and templates that it was seen to work with in the sim.

## waypoint-toolbar.spb

The panel's definition as the sim reads it: its id, its page, its icon and its sizes. It was made once from the files in `source/` and is never made by the build. The build stops when its checksum is another one.

SHA-256: `f877adb7ac8fee57f68d586b021da733be198e40ef378f8f29ef826ada79af4a`

To make it again, by hand:

1. Close MSFS. The SDK's tool starts it by itself.
2. Copy `source/` to a folder outside the repository.
3. In a window of its own, with its output not redirected, run `"%MSFS2024_SDK%\Tools\bin\fspackagetool.exe" waypoint-toolbar.xml -rebuild -nopause`. It takes about 70 seconds. Its exit code says nothing: look for the file.
4. Take `waypoint-toolbar.spb` from the `Packages` folder it made, and put its SHA-256 here and into `../build.mjs`.
5. Look at the panel in the sim.
