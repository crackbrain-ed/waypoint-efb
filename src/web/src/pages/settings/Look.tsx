// Look: the name, the theme, and what is behind the page. The page itself is the preview: what a slider stands at is drawn at once
// (pages/Behind.tsx) and saved after a short rest, or when it is let go.
import { useCallback, useContext, useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { shippedWallpapers } from '../../components/Wallpaper.tsx';
import { behindOf, strengthOf } from '../../stage/behind.ts';
import { lookRows, PICTURES, SHOW, SOLID } from '../../stage/setLook.ts';
import type { WallpaperTint } from '../../state.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import { canFade } from '../../ui/lib/fade.ts';
import { useOwnPictures } from '../../useOwnPictures.ts';
import { ACCEPT, prepare } from '../../wallpaperFile.ts';
import type { Outcome } from '../../wire/actions.ts';
import { read, subscribe, write } from '../../wire/keep.ts';
import { BehindContext, shippedSrc, useEnds, useTheme, type Draft } from '../Behind.tsx';
import { skyColours, useElsewhere } from '../PageSky.tsx';
import type { GroupProps } from './group.ts';
import { SetRows, whereOf } from './SetRows.tsx';
import type { Now } from './useHeld.ts';

/** So long a slider rests before what it stands at is saved. */
const REST = 300;
/** So long the page waits for the core to show what it has saved, before it shows what the core says anyway. */
const SETTLE = 2000;

/**
 * A slider that saves as it goes: after a rest, and when it is let go. Of what comes while one value is on its way only the last goes out.
 * A refusal puts it back to what is saved.
 */
function useSliding(key: string, field: keyof Draft, saved: number | undefined, shown: boolean, save: GroupProps['held']['save'], send: (now: Now, value: number) => Promise<Outcome<unknown>>) {
  const { draft, setDraft } = useContext(BehindContext), at = draft[field];
  const rest = useRef<number | undefined>(undefined), next = useRef<number | null>(null), moving = useRef(false), running = useRef(false), last = useRef<number | null>(null), [turn, again] = useState(0);
  const drop = useCallback(() => setDraft((now) => ({ ...now, [field]: undefined })), [setDraft, field]);
  const put = async (value: number) => {
    window.clearTimeout(rest.current);
    if (value === last.current) return;
    next.current = last.current = value;
    if (running.current) return;
    running.current = true;
    while (next.current !== null) {
      const now = next.current;
      next.current = null;
      let done = false;
      await save(key, async (held) => {
        const out = await send(held, now);
        done = out.end === 'done';
        return out;
      });
      // What came meanwhile is another try. Without one the control goes back.
      if (!done && next.current === null) {
        last.current = null;
        if (!moving.current) drop();
      }
    }
    running.current = false;
    again((n) => n + 1);
  };
  // Over once what is saved is drawn; never while it is moved.
  useEffect(() => {
    if (at === undefined || running.current || moving.current || at !== saved) return;
    last.current = null;
    if (shown) return drop();
    const late = window.setTimeout(drop, SETTLE);
    return () => window.clearTimeout(late);
  }, [at, turn, saved, shown, drop]);
  useEffect(() => () => { window.clearTimeout(rest.current); drop(); }, [drop]);
  return {
    move: (value: number) => {
      moving.current = true;
      setDraft((now) => ({ ...now, [field]: value }));
      window.clearTimeout(rest.current);
      rest.current = window.setTimeout(() => void put(value), REST);
    },
    set: (value: number) => {
      moving.current = false;
      // Back where it was: there is nothing to save.
      if (value === saved && last.current === null) { window.clearTimeout(rest.current); return drop(); }
      again((n) => n + 1);
      void put(value);
    },
  };
}

export function Look(group: GroupProps) {
  const { held, page: { told, actions, last } } = group, { view, catalogue } = held, where = whereOf(group), theme = useTheme(), { draft, thumb, light } = useContext(BehindContext), sky = skyColours(theme, useElsewhere(told, last));
  const wall = view?.wallpaper, own = wall?.own ?? [], picture = wall?.picture ?? null;
  const [unseen, setUnseen] = useState<ReadonlySet<string>>(new Set()), [busy, setBusy] = useState<string | null>(null), [reading, setReading] = useState(false), file = useRef<HTMLInputElement>(null);
  const choice = useSyncExternalStore(subscribe, () => read('theme'));
  const seen = useOwnPictures(Object.fromEntries(own.map((id) => [id, '1'])), async (id) => {
    const blob = await thumb(id).catch(() => null);
    if (!blob) setUnseen((now) => new Set(now).add(id));
    return blob;
  });
  const thumbs = Object.fromEntries(own.map((id) => [id, seen[id] ?? (unseen.has(id) ? null : undefined)]));
  // While it is drawn, the light the page itself goes by. In flight with only the sky an own one is there as its small picture, which is another drawing.
  const isDrawn = light !== null && light.id === picture, small = picture !== null && own.includes(picture);
  const apart = useEnds(isDrawn || picture === null ? null : small ? `thumb/${picture}` : picture, picture === null ? undefined : small ? seen[picture] : shippedSrc(picture)), ends = isDrawn ? light.ends : apart;
  const now = behindOf(told), sliding = {
    [SHOW]: useSliding(SHOW, 'show', wall && strengthOf(wall.strength), !now || now.shown.strength === wall?.strength, held.save, ({ view: { version } }, value) => actions.press('set.bg.show', { version, strength: strengthOf(value) })),
    [SOLID]: useSliding(SOLID, 'solid', wall?.panelOpacity, !now || now.solid === wall?.panelOpacity, held.save, ({ view: { version } }, value) => actions.press('set.bg.boxes', { version, solid: value })),
  } as Record<string, ReturnType<typeof useSliding>>;
  if (!view) return null;

  const change = async (id: string, send: (version: string) => Promise<Outcome<unknown>>) => {
    setBusy(id);
    await held.save(PICTURES, ({ view: { version } }) => send(version));
    setBusy(null);
  };
  const add = __TABLET__ ? undefined : async () => {
    const input = file.current!, chosen = input.files?.[0];
    // Emptied at once, so the same file can be picked again.
    input.value = '';
    if (!chosen) return;
    setReading(true);
    let made: Awaited<ReturnType<typeof prepare>> | null = null;
    await held.run(PICTURES, prepare(chosen).then((both) => { made = both; return { end: 'done', answer: null }; }, (e: Error) => ({ end: 'refused', says: e.message, fix: null, waitSeconds: 0, code: 'picture' })));
    if (made) await held.save(PICTURES, ({ view: { version } }) => actions.press('set.wallpaper.add', { version, ...made! }));
    setReading(false);
  };
  const press = (key: string, id: string, args: Record<string, unknown>, value?: unknown) => {
    const save = (send: (version: string) => Promise<Outcome<unknown>>) => void held.save(key, ({ view: { version } }) => send(version)), on = value === true;
    switch (id) {
      case 'set.name': return save((version) => actions.press('set.name', { version, name: String(value) }));
      case 'set.theme': return write('theme', value as ReturnType<typeof read<'theme'>>);
      case 'set.bg.pick': return void change(value as string, (version) => actions.press('set.bg.pick', { version, picture: value as string }));
      case 'set.wallpaper.add': return file.current?.click();
      case 'set.wallpaper.remove': return void change(args.id as string, (version) => actions.press('set.wallpaper.remove', { version, id: args.id as string }));
      case 'set.bg.show': case 'set.bg.boxes': return sliding[key].set(value as number);
      case 'set.bg.tint': return save((version) => actions.press('set.bg.tint', { version, tint: value as WallpaperTint }));
      case 'set.bg.aircraft': case 'set.bg.skyonly': case 'set.look.tips': case 'set.chartsButton': return save((version) => actions.press(id, { version, on }));
      case 'set.look.motion': return save((version) => actions.press('set.look.motion', { version, less: value === 'less' }));
      case 'plg.toPlugins': return held.lead({ group: 'plugins', plugin: args.plugin as string });
    }
  };
  const rows = lookRows({ s: told, view, catalogue, where, theme, choice, shipped: shippedWallpapers, thumbs, sky, ends, fades: canFade(), draft, busy, reading });
  return (
    <div data-v="set.rows">
      <RowGroup title="Look"><SetRows group={group} rows={rows} onPress={press} onMove={(key, value) => sliding[key].move(value)} /></RowGroup>
      {add && where === 'pc' && <input type="file" ref={file} accept={ACCEPT} hidden onChange={() => void add()} />}
    </div>
  );
}
