import { useEffect, useRef, useState } from 'react';

/**
 * Fetches the pilot's own pictures by id, each once per version, and lets go of those no longer listed. A fetch needs
 * the token, so the picture can't be an address in an <img>.
 */
export function useOwnPictures(versions: Record<string, string> | undefined, fetchPicture: (id: string) => Promise<Blob | null>): Record<string, string> {
  const held = useRef(new Map<string, { version: string; url?: string }>());
  const [urls, setUrls] = useState<Record<string, string>>({});
  const publish = () => setUrls(Object.fromEntries([...held.current].flatMap(([id, entry]) => (entry.url ? [[id, entry.url]] : []))));
  const drop = (id: string) => {
    const url = held.current.get(id)?.url;
    if (url) URL.revokeObjectURL(url);
    held.current.delete(id);
  };
  useEffect(() => {
    const wanted = versions ?? {};
    let dropped = false;
    for (const [id, entry] of [...held.current]) {
      if (wanted[id] === entry.version) continue;
      drop(id);
      dropped = true;
    }
    if (dropped) publish();
    for (const [id, version] of Object.entries(wanted)) {
      if (held.current.has(id)) continue;
      const entry: { version: string; url?: string } = { version };
      held.current.set(id, entry);
      fetchPicture(id).then((picture) => {
        if (held.current.get(id) !== entry || !picture) return;
        entry.url = URL.createObjectURL(picture);
        publish();
      }, () => {});
    }
  }, [JSON.stringify(versions ?? {})]);
  useEffect(() => () => { for (const id of [...held.current.keys()]) drop(id); }, []);
  return urls;
}
