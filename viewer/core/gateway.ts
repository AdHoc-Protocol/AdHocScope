// The instrument through the gateway: a WebSocket in the place of the cable, with the same bytes.

import type { Line, Port } from "./device.ts";
import { storedKeys, type LanKey } from "./keys.ts";
import { sealedPort } from "./sealed.ts";

// An address is host:port, and /key behind it for a page that is not of the gateway's computer.

/** The gateway that served this page, else undefined. From outside - through a tunnel or the local network - the page
    lies at the secret path of the gateway's server for outside, /<secret>/, and the secret goes with every address. */
export const ownGateway = (): string | undefined => {
    if (location.protocol !== "http:" && location.protocol !== "https:") return undefined;
    const secret = /^\/([A-Za-z0-9_-]{22,128})\/$/.exec(location.pathname)?.[1];
    if (secret) return `${location.host}/${secret}`;
    return location.protocol === "http:" && (location.hostname === "localhost" || location.hostname === "127.0.0.1") ? location.host : undefined;
};

/** An address at a gateway. A page that came by https - through a tunnel - speaks to its own gateway encrypted too. */
export const urlOf = (kind: "http" | "ws", at: string, path: string): string =>
    `${kind}${globalThis.location?.protocol === "https:" && at.split("/")[0] === location.host ? "s" : ""}://${at}/${path}`;

/** The gateway that served this page, else the one of this computer. */
export const gatewayAddress = (): string => ownGateway() ?? "127.0.0.1:8510";

/** An address as it is pasted: a scheme and a path around it are dropped, a port alone is of this computer. */
export function addressOf(text: string): string | undefined {
    let at = text.trim().replace(/^(ws|http):\/\//i, "").replace(/\/(i|v)?\/*$/, "");
    if (/^\d+$/.test(at)) at = `127.0.0.1:${at}`;
    return /^[^\s/?#@]+:\d{1,5}(\/[A-Za-z0-9_-]+)?$/.test(at) ? at : undefined;
}

/** The part of an address that is shown: without the key. */
export const hostOf = (at: string): string => at.split("/")[0];

/** What the gateway at `at` has now: the first byte of its instrument's session, -1: it runs and has no instrument,
    undefined: it does not answer. */
export function probe(at: string): Promise<number | undefined> {
    return new Promise(done => {
        const ws = new WebSocket(urlOf("ws", at, "i"));
        ws.binaryType = "arraybuffer";
        let open = false;
        const end = (answer: number | undefined) => {
            clearTimeout(late);
            ws.onopen = ws.onmessage = ws.onclose = null;
            ws.close();
            done(answer);
        };
        const late = setTimeout(() => end(open ? -1 : undefined), 1000);
        ws.onopen = () => open = true;
        ws.onmessage = e => end(new Uint8Array(e.data as ArrayBuffer)[0]);
        ws.onclose = () => end(open ? -1 : undefined); // a gateway without a board lets its viewers go
    });
}

export function gatewayPort(at = gatewayAddress(), path: "i" | "s" = "i"): Port {
    return {
        greets: path === "i", // /s is a line of the page's own to the instrument
        open: (receive, gone) => new Promise<Line>((opened, refused) => {
            const ws = new WebSocket(urlOf("ws", at, path));
            ws.binaryType = "arraybuffer";
            let up = false, closed = false;
            ws.onmessage = e => receive(new Uint8Array(e.data as ArrayBuffer));
            ws.onopen = () => {
                up = true;
                opened({
                    send: bytes => { if (ws.readyState === WebSocket.OPEN) ws.send(bytes as Uint8Array<ArrayBuffer>); },
                    close: async () => { closed = true; ws.close(); },
                });
            };
            ws.onclose = () => {
                if (!up) refused(new Error(`no gateway at ${hostOf(at)}`));
                else if (!closed) { closed = true; gone("the gateway closed the connection"); }
            };
        }),
    };
}

// ------------------------------------------------------------------------------------------------ an encrypted link

// An instrument on the network whose link is encrypted says nothing at /i, where the gateway reads it in the
// clear. /s gives the page a connection of its own, and the page does the encryption: the key stays in the browser.

/** No byte of the instrument this long: its link may be encrypted. */
const SILENT_MS = 3000, PROBE_MS = 1500;

/** The instrument of the gateway encrypts its link, and no key of this browser opens it. */
export class LinkSealed extends Error { }

/** This browser holds a key of an instrument, and the one on the network speaks in the clear: it may be an impostor. The
    person says whether to take such a line, `acceptClear`. */
export class LinkInClear extends Error { }

/** The link id of the VDS3102, the one instrument whose LAN link can be encrypted. */
const VDS3102_LINK = 12;

const acceptedClear = new Set<string>(); // the gateways whose open line the person has taken, until the page is left

export const acceptClear = (at: string): void => { acceptedClear.add(at); };

/** true - the gateway reaches its instrument over the network with no key of its own. A gateway that does not say has
    no /s either. */
const overNetwork = (at: string): Promise<boolean> =>
    fetch(urlOf("http", at, "n"), { cache: "no-store", signal: AbortSignal.timeout(1000) })
        .then(async r => r.ok && await r.text() === "network", () => false);

const sealedAt = new Set<string>(); // the gateways that were found so: no waiting for a greeting the next time

let reached: string | undefined;    // the gateway of the last line

/** The keys of the instrument have been changed from this page: `encrypted` is how its LAN link is from now on. The
    next dial goes straight that way, and a link turned open by the person is not asked about again. */
export function linkChanged(encrypted: boolean): void {
    if (!reached) return;
    if (encrypted) { sealedAt.add(reached); acceptedClear.delete(reached); }
    else { sealedAt.delete(reached); acceptedClear.add(reached); }
}

/** A line whose first bytes are held back until its caller has it. `first` resolves when one has come. */
async function held(wire: Port, receive: (bytes: Uint8Array) => void, gone: (why: string) => void) {
    let waiting: Uint8Array[] | undefined = [], lost: string | undefined, wake: (() => void) | undefined, dropped = false;
    const line = await wire.open(bytes => {
        if (!waiting) receive(bytes);
        else { waiting.push(bytes); wake?.(); }
    }, why => {
        lost = why;
        if (dropped) return;
        if (!waiting) gone(why);
        else wake?.();
    });
    return {
        line,
        get lost() { return lost; },
        /** The first byte the instrument has said: it names its link. */
        get link() { return waiting?.[0]?.[0]; },
        /** true - a byte of the instrument has come within `ms`. */
        first: (ms: number) => new Promise<boolean>(done => {
            const end = (heard: boolean) => { clearTimeout(late); wake = undefined; done(heard); };
            const late = setTimeout(() => end(false), ms);
            wake = () => { if (waiting?.length) end(true); else if (lost !== undefined) end(false); };
            wake();
        }),
        /** The line is the caller's from now on. */
        take(): Line {
            setTimeout(() => { const early = waiting!; waiting = undefined; early.forEach(receive); if (lost !== undefined) gone(lost); }, 0);
            return line;
        },
        async drop(): Promise<void> { dropped = true; await line.close(); },
    };
}

/** The instrument of the gateway at `at`, whether its link is in the clear or encrypted. */
export function gatewayReach(at: string, keys: () => LanKey[] = storedKeys, silentMs = SILENT_MS, probeMs = PROBE_MS): Port {
    // a line in the clear is the caller's only when nothing speaks against it
    const taken = async (clear: Awaited<ReturnType<typeof held>>): Promise<Line> => {
        if (clear.link === VDS3102_LINK && !acceptedClear.has(at) && keys().length && await overNetwork(at)) {
            await clear.drop();
            throw new LinkInClear("This browser holds a key, but the instrument answers over the network without encryption. Someone on the network may be posing as it. Connect without encryption only if you turned encryption off yourself.");
        }
        return clear.take();
    };
    return {
        async open(receive, gone): Promise<Line> {
            reached = at;
            if (!sealedAt.has(at)) {
                const clear = await held(gatewayPort(at), receive, gone);
                if (await clear.first(silentMs)) return taken(clear);
                // silent, or let go: the instrument drops a connection that brings no handshake, and the gateway its
                // viewers with it. A gateway that has no /s refuses it: then there is another reason
                const probe = await held(gatewayPort(at, "s"), receive, gone).catch(() => undefined);
                if (!probe) {
                    if (clear.lost !== undefined) throw new Error(clear.lost);
                    return taken(clear);
                }
                await clear.drop();
                if (await probe.first(probeMs)) return taken(probe); // in the clear after all
                await probe.drop();
                sealedAt.add(at);
            }
            const tried = keys();
            let why = "The LAN link is encrypted: import the key of the instrument";
            for (const key of tried)
                try { return await sealedPort(gatewayPort(at, "s"), key).open(receive, gone); }
                catch (e) {
                    why = (e as Error).message;
                    if (why !== "The instrument did not take the key") {
                        sealedAt.delete(at); // the next dial looks anew
                        throw e;
                    }
                }
            if (!tried.length) sealedAt.delete(at);
            throw new LinkSealed(why);
        },
    };
}
