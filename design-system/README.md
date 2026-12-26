# wayPoint EFB design system

The design system is **Line**, in [`line/`](line/README.md): every colour, size, text style, component, sign and sentence of the page. Start there. Its gallery is built from the real components: `npm run dev` in `src/web`, then `/gallery.html`.

Beside it, used by the page and the program:

| Folder or file | What it is |
|---|---|
| `brand/` | The wayPoint mark: `mark.svg`, a blue diamond of four faces with the centre dot cut out. `make.ps1` draws the PNGs and the Windows `.ico` from the same geometry; at 24 px and below the hole is larger, so it stays open. Never tinted, outlined, recoloured or used as a status |
| `app-icons/` | The outline icons of apps and services: a grid of 24, a stroke of 1.5, round caps. `line/tools/icons.mjs` takes them into the page's sprite |
| `wallpapers/` | The wallpapers, and in `aircraft/` the aircraft types that fly on them. `make.mjs` draws the wallpapers, `preview.html` shows them |
| `skylines.js` | The drawings of the cities behind their airports, as symbols |
