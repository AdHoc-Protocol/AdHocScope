// One port of the viewer for every instrument ( ViewerPort of ../../protocol/AdHocScope.cs ). An instrument opens a
// session with one byte, the id of its link; the bytes behind it belong to the connection of that link.

/**
 * Takes the bytes of a new session, one per session. `links` are the connections this viewer has, `open` seats the one the
 * first byte names and gives the taker of its bytes, `unknown` hears of an instrument the viewer has no link for.
 */
export function port<L extends { readonly id: number }>(
    links: readonly (new () => L)[],
    open: (link: L) => (bytes: Uint8Array) => void,
    unknown: (id: number) => void,
): (bytes: Uint8Array) => void {
    let take: ((bytes: Uint8Array) => void) | undefined;
    return bytes => {
        if (take) return take(bytes);
        if (!bytes.length) return;
        const id = bytes[0]!;
        const link = links.map(Link => new Link()).find(link => link.id === id);
        if (!link) {
            take = () => { };                                   // nothing of this session can be read
            return unknown(id);
        }
        take = open(link);
        if (bytes.length > 1) take(bytes.subarray(1));
    };
}
