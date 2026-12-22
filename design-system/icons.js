/*
 * wayPoint EFB icon sprite.
 *
 * Injects one hidden inline <svg> of <symbol>s into the page, so any screen
 * can draw an icon with:
 *   <svg class="wp-icon" aria-hidden="true"><use href="#i-name"/></svg>
 * Lucide-style: 24 grid, round caps and joins; stroke width (1.5) and
 * colour (currentColor) come from .wp-icon in components.css.
 * No network, no build step. Load it anywhere (head or body):
 *   <script src="../icons.js"></script>
 * window.wpIcons lists the names.
 *
 * Stage pictograms (stage-*): one side-view aircraft, nose right, drawn the
 * same way in every stage, so the stage line reads as one aircraft moving
 * through the flight. Ground stages add wheels and a ground line; flying
 * stages tilt it. No ticks: a stage is never drawn as a done task.
 *
 * Round 12 adds two more kinds of symbol to the same sprite:
 *   #app-<name>  the outline app icons of design-system/app-icons/
 *                (24 grid, stroke 1.5), written into APPS below by
 *                tools/app-icons.mjs; draw them inside a .wp-icon-tile.
 *                window.wpAppIcons lists them.
 *   #wp-mark     the wayPoint mark: the solid faceted blue diamond with
 *                the centre dot cut out (source: brand/mark.svg). It is
 *                the only filled, coloured symbol; draw it with
 *                <svg class="wp-mark"><use href="#wp-mark"/></svg>.
 */
(function () {
  "use strict";
  /* the stage aircraft: side view, nose right, level. BODY is the
     fuselage and fin, AC adds the wing (flying stages), GEAR the wheels
     (ground stages, drawn without the wing so the wheels stay clear). */
  var BODY = '<path d="M2.5 13.5h16a1.75 1.75 0 0 0 0-3.5H7.5L5 6.5H3Z"/>';
  var AC = BODY + '<path d="M11.5 13.5 9.75 16.5h1.75l3-3"/>';
  var GEAR = '<path d="M9 13.5v2.25"/><circle cx="9" cy="17.25" r="1.25"/><path d="M17 13.5v2.25"/><circle cx="17" cy="17.25" r="1.25"/>';
  var I = {
    /* status */
    "ok": '<circle cx="12" cy="12" r="10"/><path d="m8.5 12 2.5 2.5 4.5-5"/>',
    "check": '<path d="M20 6 9 17l-5-5"/>',
    "needs-you": '<circle cx="12" cy="12" r="10"/><circle cx="12" cy="10" r="3"/><path d="M7 20.66V19a2 2 0 0 1 2-2h6a2 2 0 0 1 2 2v1.66"/>',
    "mismatch": '<path d="M10.27 3.98a2 2 0 0 1 3.46 0l8 14A2 2 0 0 1 20 21H4a2 2 0 0 1-1.73-3.02Z"/><path d="M12 9v4"/><path d="M12 17h.01"/>',
    "plug": '<path d="M12 22v-5"/><path d="M9 8V2"/><path d="M15 8V2"/><path d="M18 8v5a4 4 0 0 1-4 4h-4a4 4 0 0 1-4-4V8Z"/>',
    /* in progress: a static loader (eight short spokes), never animated;
       it replaced an open arc that read as a spinning loader */
    "running": '<path d="M12 2v4"/><path d="m16.2 7.8 2.9-2.9"/><path d="M18 12h4"/><path d="m16.2 16.2 2.9 2.9"/><path d="M12 18v4"/><path d="m4.9 19.1 2.9-2.9"/><path d="M2 12h4"/><path d="m4.9 4.9 2.9 2.9"/>',
    "loader": '<path d="M12 2v4"/><path d="m16.2 7.8 2.9-2.9"/><path d="M18 12h4"/><path d="m16.2 16.2 2.9 2.9"/><path d="M12 18v4"/><path d="m4.9 19.1 2.9-2.9"/><path d="M2 12h4"/><path d="m4.9 4.9 2.9 2.9"/>',
    "info": '<circle cx="12" cy="12" r="10"/><path d="M12 16v-4"/><path d="M12 8h.01"/>',
    "failed": '<circle cx="12" cy="12" r="10"/><path d="m15 9-6 6"/><path d="m9 9 6 6"/>',
    "skipped": '<circle cx="12" cy="12" r="10"/><path d="M8 12h8"/>',
    "pending": '<path d="M10.1 2.18a10 10 0 0 1 3.8 0"/><path d="M13.9 21.82a10 10 0 0 1-3.8 0"/><path d="M17.61 3.72a10 10 0 0 1 2.69 2.7"/><path d="M2.18 13.9a10 10 0 0 1 0-3.8"/><path d="M20.28 17.61a10 10 0 0 1-2.7 2.69"/><path d="M21.82 10.1a10 10 0 0 1 0 3.8"/><path d="M3.72 6.39a10 10 0 0 1 2.7-2.69"/><path d="M6.39 20.28a10 10 0 0 1-2.69-2.7"/>',
    "error": '<circle cx="12" cy="12" r="10"/><path d="M12 8v4"/><path d="M12 16h.01"/>',
    /* notifications (round 15) */
    "bell": '<path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>',
    "clock": '<circle cx="12" cy="12" r="10"/><path d="M12 6v6l4 2"/>',
    "stale": '<circle cx="12" cy="12" r="10"/><path d="M12 6v6l4 2"/>',
    /* idle: fine but not running yet ("Not running", "Off") */
    "idle": '<path d="M12 2v10"/><path d="M18.4 6.6a9 9 0 1 1-12.77.04"/>',
    /* paused: the sim is paused (nav-rail foot, status row, rack) */
    "paused": '<circle cx="12" cy="12" r="10"/><path d="M10 9v6"/><path d="M14 9v6"/>',
    /* unknown: "Not known", "Not recorded", "VATSIM not read". Never the plug, which means Not connected */
    "unknown": '<circle cx="12" cy="12" r="10"/><path d="M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3"/><path d="M12 17h.01"/>',
    "hourglass": '<path d="M6 2h12"/><path d="M6 22h12"/><path d="M7 2v4a5 5 0 0 0 10 0V2"/><path d="M7 22v-4a5 5 0 0 1 10 0v4"/>',
    "other-tool": '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M9 15 15 9"/><path d="M10 9h5v5"/>',
    "accepted": '<path d="M18 6 7 17l-5-5"/><path d="m22 10-7.5 7.5L13 16"/>',
    "minus": '<path d="M5 12h14"/>',
    "plus": '<path d="M12 5v14"/><path d="M5 12h14"/>',

    /* navigation */
    "home": '<path d="M3 10.5 12 3l9 7.5"/><path d="M5 9v11a1 1 0 0 0 1 1h4v-6h4v6h4a1 1 0 0 0 1-1V9"/>',
    "plane": '<path d="M17.8 19.2 16 11l3.5-3.5C21 6 21.5 4 21 3c-1-.5-3 0-4.5 1.5L13 8 4.8 6.2c-.5-.1-.9.1-1.1.5l-.3.5c-.2.5-.1 1 .3 1.3L9 12l-2 3H4l-1 1 3 2 2 3 1-1v-3l3-2 3.5 5.3c.3.4.8.5 1.3.3l.5-.2c.4-.3.6-.7.5-1.2z"/>',
    "flight": '<path d="M17.8 19.2 16 11l3.5-3.5C21 6 21.5 4 21 3c-1-.5-3 0-4.5 1.5L13 8 4.8 6.2c-.5-.1-.9.1-1.1.5l-.3.5c-.2.5-.1 1 .3 1.3L9 12l-2 3H4l-1 1 3 2 2 3 1-1v-3l3-2 3.5 5.3c.3.4.8.5 1.3.3l.5-.2c.4-.3.6-.7.5-1.2z"/>',
    "flows": '<rect x="3" y="3" width="6" height="6" rx="1.5"/><rect x="15" y="15" width="6" height="6" rx="1.5"/><path d="M9 6h4a3 3 0 0 1 3 3v6"/>',
    "book": '<path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20"/><path d="M8 7h7"/>',
    "logbook": '<path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20"/><path d="M8 7h7"/><path d="M8 11h5"/>',
    "settings": '<path d="M4 6h9"/><path d="M17 6h3"/><circle cx="15" cy="6" r="2"/><path d="M4 12h3"/><path d="M11 12h9"/><circle cx="9" cy="12" r="2"/><path d="M4 18h11"/><path d="M19 18h1"/><circle cx="17" cy="18" r="2"/>',
    "waypoint": '<path d="M12 2 22 12 12 22 2 12Z"/><circle cx="12" cy="12" r="3"/>',
    "list": '<path d="M9 6h11"/><path d="M9 12h11"/><path d="M9 18h11"/><circle cx="4.5" cy="6" r="1"/><circle cx="4.5" cy="12" r="1"/><circle cx="4.5" cy="18" r="1"/>',
    "stages": '<circle cx="6" cy="5" r="2"/><circle cx="6" cy="12" r="2"/><circle cx="6" cy="19" r="2"/><path d="M6 7v3"/><path d="M6 14v3"/><path d="M11 5h9"/><path d="M11 12h9"/><path d="M11 19h6"/>',
    "panel-right": '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M15 3v18"/>',

    /* chevrons and arrows */
    "chevron-down": '<path d="m6 9 6 6 6-6"/>',
    "chevron-up": '<path d="m18 15-6-6-6 6"/>',
    "chevron-right": '<path d="m9 18 6-6-6-6"/>',
    "chevron-left": '<path d="m15 18-6-6 6-6"/>',
    "arrow-right": '<path d="M5 12h14"/><path d="m12 5 7 7-7 7"/>',
    "arrow-left": '<path d="M19 12H5"/><path d="m12 19-7-7 7-7"/>',
    "arrow-up": '<path d="M12 19V5"/><path d="m5 12 7-7 7 7"/>',
    "arrow-down": '<path d="M12 5v14"/><path d="m19 12-7 7-7-7"/>',
    "back": '<path d="M9 14 4 9l5-5"/><path d="M4 9h10.5a5.5 5.5 0 0 1 0 11H11"/>',
    "undo": '<path d="M9 14 4 9l5-5"/><path d="M4 9h10.5a5.5 5.5 0 0 1 0 11H11"/>',
    "external": '<path d="M15 3h6v6"/><path d="M10 14 21 3"/><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/>',
    "refresh": '<path d="M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8"/><path d="M21 3v5h-5"/><path d="M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16"/><path d="M8 16H3v5"/>',

    /* actions */
    "x": '<path d="M18 6 6 18"/><path d="m6 6 12 12"/>',
    "play": '<path d="M6 3v18l14-9Z"/>',
    "pause": '<rect x="6" y="4" width="4" height="16" rx="1"/><rect x="14" y="4" width="4" height="16" rx="1"/>',
    "stopped": '<rect x="5" y="5" width="14" height="14" rx="2"/>',
    "more": '<circle cx="12" cy="12" r="1"/><circle cx="19" cy="12" r="1"/><circle cx="5" cy="12" r="1"/>',
    "trash": '<path d="M3 6h18"/><path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6"/><path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2"/>',
    "pencil": '<path d="M17 3a2.83 2.83 0 0 1 4 4L7.5 20.5 2 22l1.5-5.5Z"/><path d="m15 5 4 4"/>',
    "search": '<circle cx="11" cy="11" r="8"/><path d="m21 21-4.3-4.3"/>',
    "grip": '<circle cx="9" cy="5" r="1"/><circle cx="15" cy="5" r="1"/><circle cx="9" cy="12" r="1"/><circle cx="15" cy="12" r="1"/><circle cx="9" cy="19" r="1"/><circle cx="15" cy="19" r="1"/>',
    "link": '<path d="M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71"/><path d="M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"/>',
    "log-out": '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><path d="m16 17 5-5-5-5"/><path d="M21 12H9"/>',
    "inbox": '<path d="M22 12h-6l-2 3h-4l-2-3H2"/><path d="M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z"/>',
    "bell": '<path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>',
    "keyboard": '<rect x="2" y="5" width="20" height="14" rx="2"/><path d="M6 9h.01"/><path d="M10 9h.01"/><path d="M14 9h.01"/><path d="M18 9h.01"/><path d="M7 15h10"/>',
    "sun": '<circle cx="12" cy="12" r="4"/><path d="M12 2v2"/><path d="M12 20v2"/><path d="m4.93 4.93 1.41 1.41"/><path d="m17.66 17.66 1.41 1.41"/><path d="M2 12h2"/><path d="M20 12h2"/><path d="m6.34 17.66-1.41 1.41"/><path d="m19.07 4.93-1.41 1.41"/>',
    "moon": '<path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"/>',

    /* tools, data, things */
    "monitor": '<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8"/><path d="M12 17v4"/>',
    "sim": '<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8"/><path d="M12 17v4"/><path d="m7 12 3-3 2 2 5-5"/>',
    "app": '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M3 9h18"/><path d="M7 6h.01"/><path d="M10 6h.01"/>',
    "tablet": '<rect x="4" y="2" width="16" height="20" rx="2"/><path d="M12 18h.01"/>',
    "terminal": '<path d="m4 17 6-6-6-6"/><path d="M12 19h8"/>',
    "file": '<path d="M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z"/><path d="M14 2v4a2 2 0 0 0 2 2h4"/>',
    "file-code": '<path d="M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z"/><path d="M14 2v4a2 2 0 0 0 2 2h4"/><path d="m10 12-2 2 2 2"/><path d="m14 16 2-2-2-2"/>',
    "folder": '<path d="M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z"/>',
    "box": '<path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z"/><path d="m3.3 7 8.7 5 8.7-5"/><path d="M12 22V12"/>',
    "cloud": '<path d="M17.5 19H9a7 7 0 1 1 6.71-9h1.79a4.5 4.5 0 1 1 0 9Z"/>',
    "globe": '<circle cx="12" cy="12" r="10"/><path d="M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"/><path d="M2 12h20"/>',
    "radio": '<path d="M4.9 19.1C1 15.2 1 8.8 4.9 4.9"/><path d="M7.8 16.2c-2.3-2.3-2.3-6.1 0-8.5"/><circle cx="12" cy="12" r="2"/><path d="M16.2 7.8c2.3 2.3 2.3 6.1 0 8.5"/><path d="M19.1 4.9C23 8.8 23 15.1 19.1 19"/>',
    "fuel": '<path d="M3 22h12"/><path d="M4 9h10"/><path d="M14 22V4a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v18"/><path d="M14 13h2a2 2 0 0 1 2 2v2a2 2 0 0 0 4 0V9.83a2 2 0 0 0-.59-1.42L18 5"/>',
    "users": '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
    "user": '<circle cx="12" cy="8" r="4"/><path d="M4 21v-1a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v1"/>',
    "briefcase": '<path d="M16 20V4a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16"/><rect x="2" y="6" width="20" height="14" rx="2"/>',
    "gauge": '<path d="M12 14 16 10"/><path d="M3.34 19a10 10 0 1 1 17.32 0"/>',
    "record": '<circle cx="12" cy="12" r="10"/><circle cx="12" cy="12" r="4"/>',
    "route": '<circle cx="6" cy="19" r="3"/><path d="M9 19h8.5a3.5 3.5 0 0 0 0-7h-11a3.5 3.5 0 0 1 0-7H15"/><circle cx="18" cy="5" r="3"/>',
    "map-pin": '<path d="M20 10c0 6-8 12-8 12s-8-6-8-12a8 8 0 0 1 16 0Z"/><circle cx="12" cy="10" r="3"/>',
    "pin": '<path d="M12 17v5"/><path d="M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V17h14v-1.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1Z"/>',
    "flag": '<path d="M4 22V4"/><path d="M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1"/>',
    "storm": '<path d="M6 16.3A7 7 0 1 1 15.7 8h1.8a4.5 4.5 0 0 1 .5 9"/><path d="m13 12-3 5h4l-3 5"/>',
    "turbulence": '<path d="M2 7c2-3 4-3 6 0s4 3 6 0 4-3 6 0"/><path d="M4 13c2-3 4-3 6 0s4 3 6 0 4-3 6 0"/><path d="M2 19c2-3 4-3 6 0s4 3 6 0 4-3 6 0"/>',
    "coffee": '<path d="M10 2v2"/><path d="M14 2v2"/><path d="M16 8a1 1 0 0 1 1 1v8a4 4 0 0 1-4 4H7a4 4 0 0 1-4-4V9a1 1 0 0 1 1-1h14a4 4 0 1 1 0 8h-1"/><path d="M6 2v2"/>',

    /* flight stages and backward moves */
    "takeoff": '<path d="M2 22h20"/><path d="M6.36 17.4 4 17l-2-4 1.1-.55a2 2 0 0 1 1.8 0l.17.1a2 2 0 0 0 1.8 0L8 12 5 6l.9-.45a2 2 0 0 1 2.09.2l4.02 3a2 2 0 0 0 2.1.2l4.19-2.06a2.41 2.41 0 0 1 1.73-.17L21 7a1.4 1.4 0 0 1 .87 1.99l-.38.76c-.23.46-.6.84-1.07 1.08L7.58 17.2a2 2 0 0 1-1.22.18Z"/>',
    "landing": '<path d="M2 22h20"/><path d="M3.77 10.77 2 9l2-4.5 1.1.55c.55.28.9.84.9 1.45s.35 1.17.9 1.45L8 8.5l3-6 1.05.53a2 2 0 0 1 1.09 1.52l.72 5.4a2 2 0 0 0 1.09 1.52l4.4 2.2c.42.22.78.55 1.01.96l.6 1.03c.49.88-.06 1.98-1.06 2.1l-1.18.15c-.47.06-.95-.02-1.37-.24L4.29 11.15a2 2 0 0 1-.52-.38Z"/>',
    "go-around": '<path d="M3 20h8"/><path d="M5 20c0-8 5-13 14-13"/><path d="m15 3 4 4-4 4"/>',
    "return": '<path d="M9 14 4 9l5-5"/><path d="M4 9h11a5 5 0 0 1 0 10h-3"/><path d="M8 19h.01"/>',
    "divert": '<path d="M12 22v-8"/><path d="M12 10V2" stroke-dasharray="2 3"/><path d="M12 14c0-3 3-6 8-6"/><path d="m17 5 3 3-3 3"/>',
    "split": '<path d="M16 3h5v5"/><path d="M8 3H3v5"/><path d="M12 22v-8.3a4 4 0 0 0-1.17-2.83L3 3"/><path d="m15 9 6-6"/>',
    "gap": '<path d="M3 12h3"/><path d="M18 12h3"/><path d="M10 12h.01"/><path d="M14 12h.01"/><path d="M6 8v8"/><path d="M18 8v8"/>',
    "loop": '<path d="M17 2.1 21 6l-4 3.9"/><path d="M3 11v-1a4 4 0 0 1 4-4h14"/><path d="m7 21.9-4-3.9 4-3.9"/><path d="M21 13v1a4 4 0 0 1-4 4H3"/>',

    /* flight stages: one aircraft through the flight (see the header) */
    "stage-prepare": '<g transform="translate(-1 0)">' + BODY + GEAR + '</g><path d="M1.5 19.5h21"/><path d="M13.5 9.5V8h8.75"/><path d="M13.5 8V5.5h8.75"/><path d="M20 8v11.5"/>',
    "stage-taxi-out": '<g transform="translate(2 0)">' + BODY + GEAR + '</g><path d="M1.5 19.5h21"/><path d="M1 9.5h2"/><path d="M1 12.5h2.5"/>',
    "stage-climb": '<g transform="rotate(-22 12 12) translate(0 1)">' + AC + '</g><path d="M2 21h6"/>',
    "stage-cruise": '<g transform="translate(0 0.5)">' + AC + '</g>',
    "stage-descent": '<g transform="rotate(16 12 12)">' + AC + '</g>',
    "stage-approach": '<g transform="translate(-1.5 -3) rotate(12 12 12)">' + AC + '<path d="M8 13.5v1.75"/><path d="M17 13.5v1.75"/></g><path d="M12 21.5h10.5"/><path d="M14.5 19.25h1.5"/><path d="M18.5 19.25h1.5"/>',
    "stage-taxi-in": '<g transform="translate(1.5 2) scale(0.82)">' + BODY + GEAR + '</g><path d="M1.5 19.5h21"/><path d="M19.5 6.5h3v3h-3Z"/><path d="M21 9.5v10"/><path d="M0.75 11.5h1.5"/><path d="M0.75 14.5h2"/>',
    "stage-on-stand": '<g transform="translate(-1.5 2) scale(0.9)">' + BODY + GEAR + '</g><path d="M1.5 19.5h21"/><path d="M19.5 6.5h3v3h-3Z"/><path d="M21 9.5v10"/><path d="m9.25 19.5 1-1.75 1 1.75"/><path d="m16.5 19.5 1-1.75 1 1.75"/>',
    "stage-debrief": '<rect x="4.5" y="4" width="15" height="18" rx="2"/><path d="M9 2.5h6v3H9Z"/><g transform="translate(5.6 9.2) scale(0.55)">' + AC + '</g><path d="M8 18.5h8"/>',
    /* the aircraft in a route, top view, pointing right */
    "route-plane": '<g transform="rotate(45 12 12)"><path d="M17.8 19.2 16 11l3.5-3.5C21 6 21.5 4 21 3c-1-.5-3 0-4.5 1.5L13 8 4.8 6.2c-.5-.1-.9.1-1.1.5l-.3.5c-.2.5-.1 1 .3 1.3L9 12l-2 3H4l-1 1 3 2 2 3 1-1v-3l3-2 3.5 5.3c.3.4.8.5 1.3.3l.5-.2c.4-.3.6-.7.5-1.2z"/></g>',

    /* things the screens name: checks, tiles, tools (Lucide style) */
    "headset": '<path d="M3 11h3a2 2 0 0 1 2 2v3a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-5Zm0 0a9 9 0 1 1 18 0m0 0v5a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3Z"/><path d="M21 16v2a4 4 0 0 1-4 4h-5"/>',
    "truck": '<path d="M14 18V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v11a1 1 0 0 0 1 1h2"/><path d="M15 18H9"/><path d="M19 18h2a1 1 0 0 0 1-1v-3.65a1 1 0 0 0-.22-.62l-3.48-4.35A1 1 0 0 0 17.52 8H14"/><circle cx="17" cy="18" r="2"/><circle cx="7" cy="18" r="2"/>',
    "fuel-truck": '<path d="M2 17V9a2 2 0 0 1 2-2h8v10"/><path d="M12 10h4.5l3.5 3.5V17h-2"/><path d="M9 17h6"/><circle cx="6.5" cy="17.5" r="2"/><circle cx="17" cy="17.5" r="2"/><path d="M5 11h4"/>',
    "pulse": '<path d="M22 12h-4l-3 8L9 4l-3 8H2"/>',
    "runway": '<path d="M7.5 22 10 2"/><path d="M16.5 22 14 2"/><path d="M12 4v2"/><path d="M12 10v3"/><path d="M12 17v3"/>',
    "wind": '<path d="M12.8 19.6A2 2 0 1 0 14 16H2"/><path d="M17.5 8a2.5 2.5 0 1 1 2 4H2"/><path d="M9.8 4.4A2 2 0 1 1 11 8H2"/>',
    "calendar": '<rect x="3" y="4" width="18" height="18" rx="2"/><path d="M16 2v4"/><path d="M8 2v4"/><path d="M3 10h18"/>',
    "ticket": '<path d="M2 9a3 3 0 0 1 0 6v2a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-2a3 3 0 0 1 0-6V7a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2Z"/><path d="M13 5v2"/><path d="M13 17v2"/><path d="M13 11v2"/>',
    "booking": '<path d="M2 9a3 3 0 0 1 0 6v2a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-2a3 3 0 0 1 0-6V7a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2Z"/><path d="M13 5v2"/><path d="M13 17v2"/><path d="M13 11v2"/>',
    "building": '<rect x="4" y="2" width="16" height="20" rx="2"/><path d="M9 22v-4h6v4"/><path d="M8 6h.01"/><path d="M12 6h.01"/><path d="M16 6h.01"/><path d="M8 10h.01"/><path d="M12 10h.01"/><path d="M16 10h.01"/><path d="M8 14h.01"/><path d="M12 14h.01"/><path d="M16 14h.01"/>',
    "tower": '<path d="M6.5 7h11l-2 5h-7Z"/><path d="M9.5 12 9 21"/><path d="M14.5 12l.5 9"/><path d="M5 21h14"/><path d="M12 7V3.5"/><path d="M10 3.5h4"/>',
    "hangar": '<path d="M2 21V12a10 7 0 0 1 20 0v9"/><path d="M1 21h22"/><path d="M7 21v-6h10v6"/>',
    "sparkle": '<path d="M11 3.5 12.9 8.6 18 10.5 12.9 12.4 11 17.5 9.1 12.4 4 10.5 9.1 8.6Z"/><path d="M19 15v5"/><path d="M16.5 17.5h5"/>',
    "weight": '<circle cx="12" cy="5" r="3"/><path d="M6.5 8a2 2 0 0 0-1.9 1.46L2.1 18.5A2 2 0 0 0 4 21h16a2 2 0 0 0 1.92-2.54L19.4 9.5A2 2 0 0 0 17.48 8Z"/>',
    "passengers": '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
    "clipboard": '<rect x="8" y="2" width="8" height="4" rx="1"/><path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><path d="M12 11h4"/><path d="M12 16h4"/><path d="M8 11h.01"/><path d="M8 16h.01"/>',
    "map": '<path d="M14.1 5.55a2 2 0 0 0 1.8 0l3.65-1.83A1 1 0 0 1 21 4.62v12.76a1 1 0 0 1-.55.9l-4.55 2.27a2 2 0 0 1-1.8 0l-4.2-2.1a2 2 0 0 0-1.8 0l-3.65 1.83A1 1 0 0 1 3 19.38V6.62a1 1 0 0 1 .55-.9l4.55-2.27a2 2 0 0 1 1.8 0Z"/><path d="M15 5.76v15"/><path d="M9 3.24v15"/>',
    "altitude": '<path d="m8 8 4-4 4 4"/><path d="M12 4v12"/><path d="M3 20h18"/>',
    "speed": '<path d="M12 14 16 10"/><path d="M3.34 19a10 10 0 1 1 17.32 0"/>',
    "door": '<path d="M13 4h3a2 2 0 0 1 2 2v14"/><path d="M2 20h3"/><path d="M13 20h9"/><path d="M10 12v.01"/><path d="M13 4.56v16.16a1 1 0 0 1-1.24.97L5 20V5.56a2 2 0 0 1 1.52-1.94l4-1A2 2 0 0 1 13 4.56Z"/>',
    /* off blocks: the wheel rolls off its chock */
    "off-blocks": '<circle cx="8" cy="14" r="4"/><path d="M2 20h10"/><path d="M14 20l2.5-3.5"/><path d="M15 9h6"/><path d="m18.5 6.5 2.5 2.5-2.5 2.5"/>',
    /* vertical speed: up and down from a level mark */
    "vertical-speed": '<path d="M12 3v18"/><path d="m8 7 4-4 4 4"/><path d="m8 17 4 4 4-4"/><path d="M4 12h4"/><path d="M16 12h4"/>',
    /* the flap lever: a wing from the side, its flap down */
    "flaps": '<path d="M2 11c3-4 8-4.5 13-1.5L14 13H4a2 2 0 0 1-2-2Z"/><path d="m17 12 5 6"/>',
    /* the autopilot: the aircraft from behind, held between four corners */
    "autopilot": '<circle cx="12" cy="12" r="3"/><path d="M4 12h5"/><path d="M15 12h5"/><path d="M12 9V5"/><path d="M3 7V3h4"/><path d="M17 3h4v4"/><path d="M21 17v4h-4"/><path d="M7 21H3v-4"/>',
    "stand": '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M9 17V7h4a3 3 0 0 1 0 6H9"/>',
    "id-card": '<rect x="2" y="5" width="20" height="14" rx="2"/><circle cx="8" cy="12" r="2"/><path d="M5 16.5a3 3 0 0 1 6 0"/><path d="M14 10h5"/><path d="M14 14h3"/>',
    "radio-tower": '<path d="M4.9 16.1C1 12.2 1 5.8 4.9 1.9"/><path d="M7.8 4.7a6.14 6.14 0 0 0-.8 7.5"/><circle cx="12" cy="9" r="2"/><path d="M16.2 4.8c2 2 2.26 5.11.8 7.47"/><path d="M19.1 1.9a9.96 9.96 0 0 1 0 14.1"/><path d="M9.5 18h5"/><path d="m8 22 4-11 4 11"/>',
    "alternate": '<path d="M20 10c0 6-8 12-8 12s-8-6-8-12a8 8 0 0 1 16 0Z"/><path d="M12 7v6"/><path d="M9 10h6"/>',
    "thermometer": '<path d="M14 4v10.54a4 4 0 1 1-4 0V4a2 2 0 0 1 4 0Z"/>',
    "heading": '<circle cx="12" cy="12" r="10"/><path d="m16.24 7.76-2.12 6.36-6.36 2.12 2.12-6.36Z"/>',
    "timer": '<path d="M10 2h4"/><path d="M12 14l3-3"/><circle cx="12" cy="14" r="8"/>',
    "star": '<path d="M12 2.5l2.9 6 6.6.9-4.8 4.6 1.2 6.5L12 17.4l-5.9 3.1 1.2-6.5-4.8-4.6 6.6-.9Z"/>',
    "seat": '<path d="M7 18v-6a5 5 0 0 1 10 0v6"/><path d="M5 21v-3a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v3"/><path d="M5 11v4"/><path d="M19 11v4"/>',
    /* round 4: asks (can wayPoint see the result?) and hand-over values */
    "eye": '<path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/>',
    "eye-off": '<path d="M9.9 5.2A9.6 9.6 0 0 1 12 5c6.5 0 10 7 10 7a17.6 17.6 0 0 1-2.6 3.6"/><path d="M6.6 6.6C3.7 8.4 2 12 2 12s3.5 7 10 7a9.7 9.7 0 0 0 5.4-1.6"/><path d="M9.9 9.9a3 3 0 0 0 4.2 4.2"/><path d="m2 2 20 20"/>',
    "copy": '<rect x="8" y="8" width="13" height="13" rx="2"/><path d="M16 8V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h3"/>',
    "hand": '<path d="M18 11V6a2 2 0 0 0-4 0v5"/><path d="M14 10V4a2 2 0 0 0-4 0v6"/><path d="M10 10.5V6a2 2 0 0 0-4 0v8"/><path d="M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.9-6-2.4l-3.6-3.6a2 2 0 0 1 2.8-2.8L7 15"/>',
    /* Insights and the debrief (round 7) */
    "insights": '<path d="M3 3v16a2 2 0 0 0 2 2h16"/><path d="m7 15 4-5 3.5 3L20 6"/>',
    "target": '<circle cx="12" cy="12" r="9.5"/><circle cx="12" cy="12" r="5.5"/><circle cx="12" cy="12" r="1.5"/>',
    "award": '<circle cx="12" cy="9" r="6"/><path d="m8.5 14-1.5 8 5-3 5 3-1.5-8"/>',
    "import": '<path d="M12 3v11"/><path d="m7.5 9.5 4.5 4.5 4.5-4.5"/><path d="M4 16v3a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-3"/>',
    "lock": '<rect x="4.5" y="11" width="15" height="10" rx="2"/><path d="M8 11V7.5a4 4 0 0 1 8 0V11"/>',
    "note": '<path d="M5 4h14a1 1 0 0 1 1 1v10l-5 5H5a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1Z"/><path d="M15 20v-4a1 1 0 0 1 1-1h4"/><path d="M8 9h8"/><path d="M8 13h4"/>',
    "bars": '<path d="M5 21V10"/><path d="M12 21V4"/><path d="M19 21v-7"/>',
    /* round 12: the new organisation (Fly, Flows, Logbook, Settings) */
    "swap": '<path d="M16 3l4 4-4 4"/><path d="M20 7H4"/><path d="M8 21l-4-4 4-4"/><path d="M4 17h16"/>',
    "image": '<rect x="3" y="3" width="18" height="18" rx="2"/><circle cx="9" cy="9" r="2"/><path d="m21 15-3.1-3.1a2 2 0 0 0-2.8 0L6 21"/>',
    "window": '<rect x="2" y="4" width="20" height="16" rx="2"/><path d="M2 8h20"/><path d="M6 6h.01"/><path d="M9 6h.01"/>',
    "power": '<path d="M12 2v10"/><path d="M18.4 6.6a9 9 0 1 1-12.77.04"/>',
    "mute": '<path d="M10.3 21a2 2 0 0 0 3.4 0"/><path d="M17 17H4.5s2-1.6 2-6.5c0-.9.2-1.8.6-2.6"/><path d="M9.3 4.6A5.4 5.4 0 0 1 17.5 9c0 2.2.4 3.9.9 5.1"/><path d="m3 3 18 18"/>'
  };

  /* BEGIN app icons (written by tools/app-icons.mjs) */
  var APPS = {
    "activeSky": '<path d="M7 18.5a4.5 4.5 0 0 1-.6-8.9 6 6 0 0 1 11.5-.8 4.9 4.9 0 0 1-.4 9.7Z"/><path d="M12.300 10v5.500M8.800 13.800l3.500-1.800 3.500 1.800M10.900 16l1.400-.8 1.400.8"/>',
    "any2gsx": '<path d="M2.500 18.500c3 0 5-2.500 7-6.500 1.500-3 3-5.500 5.500-6.500L14 18.500M6.500 14H15"/><path d="M19 9.500v6M16 12.500h6"/>',
    "discord": '<path d="M8.6 5.5C7 5.8 5.600 6.300 4.700 6.900 3.200 9.600 2.500 12.600 2.700 16.200c1.500 1.200 3 1.900 4.600 2.300l1.100-1.900c2.400.7 4.800.7 7.200 0l1.100 1.900c1.600-.4 3.100-1.100 4.600-2.300.2-3.600-.5-6.600-2-9.300-.9-.6-2.300-1.100-3.900-1.400l-.8 1.500a12 12 0 0 0-5.200 0Z"/><circle cx="9" cy="12.300" r="1.300"/><circle cx="15" cy="12.300" r="1.300"/>',
    "fenix": '<path d="M12 21c-3-2-4-4.500-3-7.500C6 13 4 10 4 5.500c2.500 1 4.500 2.700 5.500 5C9.800 7.500 10.500 5 12 3c1.500 2 2.200 4.500 2.500 7.500 1-2.300 3-4 5.500-5 0 4.500-2 7.500-5 8 1 3 0 5.500-3 7.500Z"/>',
    "fsuipc7": '<rect x="3" y="3" width="18" height="18" rx="3"/><path d="M11 8.500H7V17M7 12.500h3.300M13 8.500h4.500L14.300 17"/>',
    "gsx": '<path d="M7.300 9.600A2.600 2.600 0 0 0 2.500 11v2a2.500 2.500 0 0 0 5 0v-.6H5.400M14 9.400c-.5-.8-1.300-1-2-1-1.200 0-2 .7-2 1.700 0 2.400 4.200 1.400 4.200 3.800 0 1-.9 1.700-2.100 1.700-.9 0-1.700-.4-2.200-1.200M16.700 8.500l5 7M21.700 8.500l-5 7"/><path d="M3 19h18"/>',
    "logitech-g-hub": '<path d="M12 4.500a7.500 7.500 0 1 0 0 15M12.500 12H19v7.500M16 4.500h3"/>',
    "msfs2024": '<circle cx="12" cy="12.5" r="2.6"/><path d="M9.5 13 2 11M14.5 13 22 11M12 9.9V4.5M8.8 5.6h6.4"/><circle cx="6.7" cy="14.6" r="1.2"/><circle cx="17.3" cy="14.6" r="1.2"/><path d="M10.8 18.6h2.4"/>',
    "navigraph-charts": '<path d="M3.500 6.200 9 4v14l-5.500 2.200ZM9 4l6 2.200v14L9 18M15 6.200 20.500 4v14L15 20.200"/>',
    "navigraph-hub": '<circle cx="12" cy="12" r="9"/><path d="m12 5 1.700 5.300L19 12l-5.300 1.700L12 19l-1.700-5.300L5 12l5.300-1.700Z"/>',
    "navigraph-simlink": '<circle cx="12" cy="12" r="9"/><path d="m16.800 7.200-3.600 9.600-1.900-4.100-4.100-1.900Z"/>',
    "pegasus": '<path d="M3 20.500 8.500 10 21 3l-6 8Z"/><path d="M8 21l3-5 9-5.500-4 6Z"/>',
    "pmdg-operations-center": '<circle cx="12" cy="12" r="2.800"/><path d="M12 6.500A5.500 5.500 0 1 0 17.500 12M6 5.200A9 9 0 0 1 21 12c0 2.600-1 4.700-2.700 6.300M3.200 10A9 9 0 0 0 14 20.800"/>',
    "rex-atmos-core": '<rect x="3" y="3" width="18" height="18" rx="4"/><path d="M6 14.5a6 6 0 0 1 12 0M9 14.5a3 3 0 0 1 6 0M6 17.5h12"/>',
    "simapppro": '<path d="M3 4.500c0 3 1.600 4.700 4.500 5M21 4.500c0 3-1.600 4.700-4.500 5M7.500 9.500C8.800 8.300 10.300 7.800 12 7.800s3.200.5 4.500 1.700c0 3.500-.8 5.700-2 7.500v1.500c0 1-.9 1.700-2.500 1.700s-2.500-.7-2.500-1.700V17c-1.200-1.800-2-4-2-7.500Z"/><path d="M9.900 12.500h.01M14.100 12.500h.01M11 17.800h.01M13 17.800h.01"/>',
    "simapppro2": '<path d="M3 4.500c0 3 1.600 4.700 4.500 5M21 4.500c0 3-1.600 4.700-4.500 5M7.500 9.500C8.800 8.300 10.300 7.800 12 7.800s3.200.5 4.500 1.700c0 3.500-.8 5.700-2 7.500v1.500c0 1-.9 1.700-2.500 1.700s-2.500-.7-2.500-1.700V17c-1.200-1.800-2-4-2-7.500Z"/><path d="M9.900 12.500h.01M14.100 12.500h.01M11 17.800h.01M13 17.800h.01"/>',
    "simtoolkitpro": '<path transform="translate(12 12) rotate(90) scale(1.12)" stroke-width="1.34" d="M0-8c.9 0 1.3 1 1.3 2.2v3L8 1.6v1.8L1.3 1.6v3.3l2 1.5v1.3L0 6.9l-3.3.8V6.4l2-1.5V1.6L-8 3.4V1.6l6.7-4.4v-3C-1.3-7-.9-8 0-8Z"/>',
    "volanta": '<path d="M3 5.500 11.500 20 13 15.500 7.500 9.500Z"/><path d="M21 5.500 12.500 20M21 5.500l-5 3.800-3 6.200"/>',
    "vpilot": '<circle cx="12" cy="12" r="9"/><path transform="translate(12 12) rotate(90) scale(0.66)" stroke-width="2.27" d="M0-8c.9 0 1.3 1 1.3 2.2v3L8 1.6v1.8L1.3 1.6v3.3l2 1.5v1.3L0 6.9l-3.3.8V6.4l2-1.5V1.6L-8 3.4V1.6l6.7-4.4v-3C-1.3-7-.9-8 0-8Z"/>'
  };
  /* END app icons */

  /* the wayPoint mark, same drawing as brand/mark.svg (ids prefixed) */
  var MARK = '<symbol id="wp-mark" viewBox="0 0 256 256"><defs>' +
    '<linearGradient id="wp-mark-a" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#A9D8FF"/><stop offset="1" stop-color="#5FAEF0"/></linearGradient>' +
    '<linearGradient id="wp-mark-b" x1="1" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5FAEF0"/><stop offset="1" stop-color="#1F7BCB"/></linearGradient>' +
    '<linearGradient id="wp-mark-c" x1="0" y1="1" x2="1" y2="0"><stop offset="0" stop-color="#2C86D3"/><stop offset="1" stop-color="#0B66B8"/></linearGradient>' +
    '<linearGradient id="wp-mark-d" x1="1" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#0A4F8F"/><stop offset="1" stop-color="#0B66B8"/></linearGradient>' +
    '<mask id="wp-mark-m"><rect width="256" height="256" fill="#fff"/><circle cx="128" cy="128" r="30" fill="#000"/></mask>' +
    '</defs><g mask="url(#wp-mark-m)" stroke="none">' +
    '<path d="M128 8 128 128 8 128Z" fill="url(#wp-mark-a)"/><path d="M128 8 248 128 128 128Z" fill="url(#wp-mark-b)"/>' +
    '<path d="M8 128 128 128 128 248Z" fill="url(#wp-mark-c)"/><path d="M248 128 128 128 128 248Z" fill="url(#wp-mark-d)"/>' +
    '</g></symbol>';

  var names = Object.keys(I);
  var apps = Object.keys(APPS);
  var svg = '<svg xmlns="http://www.w3.org/2000/svg" width="0" height="0" aria-hidden="true" focusable="false" data-wp-icons>';
  for (var k = 0; k < names.length; k++) {
    svg += '<symbol id="i-' + names[k] + '" viewBox="0 0 24 24">' + I[names[k]] + "</symbol>";
  }
  for (var a = 0; a < apps.length; a++) {
    svg += '<symbol id="app-' + apps[a] + '" viewBox="0 0 24 24">' + APPS[apps[a]] + "</symbol>";
  }
  svg += MARK + "</svg>";

  function inject() {
    if (document.querySelector("svg[data-wp-icons]")) return;
    document.body.insertAdjacentHTML("afterbegin", svg);
    /* By script, not in the markup: a page that allows no inline style (the tablet's) refuses it there. */
    document.body.firstElementChild.style.cssText = "position:absolute;width:0;height:0;overflow:hidden";
  }
  if (document.body) inject();
  else document.addEventListener("DOMContentLoaded", inject);

  window.wpIcons = names.map(function (n) { return "i-" + n; });
  window.wpAppIcons = apps.map(function (n) { return "app-" + n; });
})();
