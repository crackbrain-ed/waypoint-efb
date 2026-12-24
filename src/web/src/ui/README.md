# The component library

The parts the new pages are built from. A component gets everything by props and knows nothing of the app: no snapshot, no request, no address, no storage. It imports React, other files of `ui/` and `design-system/line/`; `boundary.test.ts` holds that. The looks are the styles in `design-system/line/components`: a component writes their classes and adds nothing to them.

## Adding a component

Nothing is listed anywhere: every file is found by its name, so two people can add components side by side. For a component `Example` of the group `base`:

| File | What it is |
|---|---|
| `ui/base/Example.tsx` | The component, a named export. Groups: `base`, `form`, `overlay`, `shell`, `line`, `weather`, `data` |
| `ui/base/Example.test.ts` | Its test. `part('base/Example')` loads it and `draw(...)` draws it, both from `src/testing/ui.ts` |
| `ui/gallery/scenes/Example.tsx` | Its scene: every state, with long text too |
| `gallery-shots/Example/` | Its pictures, made by the run below |

Its style and its words are in `design-system/line` already; the README there says how to change them. A helper that draws nothing goes into `ui/lib/`.

- A press takes `press`, its id, and writes it as `data-press`. A value takes `wire` and writes it as `data-v`.
- A state is an attribute (`aria-*`, `data-state`), and has a word, a shape or a thickness beside its colour.
- A value that changes a style goes through React's `style`. No text is put in as HTML.
- A component has no words of its own, labels for a screen reader included: they come by props. Only the scenes have sample texts.
- No product's name, also not in a comment or a scene. Invented data only: XEXA to XEXF, Example Air, XAMPLE1.

## What lies over the page

- Facts or a short list beside the button that opens them: `<Popover anchor={button} open={open} onClose={close} title="Fuel" close="Close">...</Popover>`. At phone width it is a `BottomSheet` by itself. A list to choose from is a `SelectBox`, a question a `Dialog`, things to do a `Menu` in a narrow `Popover`.
- `overlay/useOverlay.ts` does the rest for all of them: the top layer, the focus, Escape for the uppermost only, the wheel. `overlay/layer.ts` is the one file that puts something into the top layer.
- A caution on the page stays readable: panels and sheets go round a `Sentence` with the tone caution or failed.
- In a test look for it in `document`: it is drawn at the end of the page (`src/testing/over.ts`).
- A scene that opens something begins with a view where it is closed: the list of all scenes draws the first one.

## Scenes

A scene's default export draws it. A file named like a component shows that component; any other name, as `themes/cruise.tsx`, is a whole page. `gallery/scene.ts` holds what a scene may say beside that: `views` for several pictures, `sizes` for more window sizes, `keys` pressed before the picture, and `check()`, which measures the drawn scene and gives a sentence for each thing that is wrong. `scenes/Button.tsx` uses most of it. `State` puts a name over one state. A scene that needs a layout of its own imports its own `.css` beside it.

To look at them: `npm run dev`, then `/gallery.html`. `?scene=Button&view=long&theme=light&still` shows one.

## Pictures

```powershell
npm run test:gallery -- Example            # only this scene, some seconds
npm run test:gallery -- Example --update   # keeps its new pictures
npm run test:gallery                       # every scene
```

Every scene is drawn at 1280 x 800, 1024 x 768, 1392 x 814, 800 x 1280 and 390 x 844, in Dark and Light, moving and still. The run fails when

- a picture is not the kept one: the kept, the new and the difference are written to a folder it names,
- the page is higher or wider than the window,
- a button, a link, a field or another control is smaller than 44 px, a sign is not in the sprite, or a whole page has two filled buttons,
- something moves in still mode, or the scene's own `check()` finds something.

What repeats is stopped at one moment for its picture. A still picture is kept only where it is another one than the moving one. Look at a new picture before you commit it: the run only sees that it changed.

The run starts nothing of wayPoint, uses a free port and a new browser profile, and keeps nothing but the pictures, so several runs can go on side by side.
