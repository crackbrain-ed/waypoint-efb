// What a picture of the page may be read from: this PC, and nothing else. A name or an address that came with a file is never one.

/** An address of wayPoint's own: one "/", and nothing the browser would read as the start of another host. */
const PATH = /^\/(?![/\\])[^\s\\]*$/;
/** A picture the page holds already: read with the page's token, or drawn by the page. An <img> runs nothing that stands in it. */
const HELD = /^blob:https?:\/\/[^\s\\/]+\/[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}$/, DRAWN = /^data:image\/(svg\+xml|jpeg)[,;][^\s"\\<>]+$/;

export const ownPicture = (src: unknown): src is string => typeof src === 'string' && (PATH.test(src) || HELD.test(src) || DRAWN.test(src));
