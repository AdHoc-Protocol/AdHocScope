// What the viewer keeps in this browser, and the file that carries it to another one. A group of settings is a pack of
// the protocol ( connection SettingsFile of common/protocol/AdHocScope.cs ), written and read by the generated code.
// In the storage of the browser: its bytes in base64 under "adhocscope.kept.<kind>[:<of what>]". In a settings file:
// the Signature, then a KeptItem per group, or one KeptSealed that holds them encrypted. No DOM.
//
// How versions read each other: a KeptItem holds one pack and nothing else, so a viewer that does not know a kind
// leaves that item and reads the rest. For that a kind that has been released never changes its fields: what needs
// other fields is a new pack.

import AdHoc from "../../common/typescript/protocol/Viewer/lib/AdHoc";
import SettingsFile from "../../common/typescript/protocol/Viewer/gen/SettingsFile/Connection";
import SettingsFile_Actor0 from "../../common/typescript/protocol/Viewer/gen/SettingsFile/Actor0";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import Uint8List from "../../common/typescript/protocol/Viewer/lib/collections/Uint8List";
import { COLUMNS, type Settings } from "./device.ts";

/** The name the Signature of a settings file has where a data file names its instrument. */
export const SETTINGS_FILE = "AdHocScope settings";

// ------------------------------------------------------------------------------------------------ the kinds

/** Every group by its name, which is that of its pack without "Kept". */
export interface Kinds {
    Page: Viewer.Viewer_.KeptPage;
    Gateways: Viewer.Viewer_.KeptGateways;
    Instrument: Viewer.Viewer_.KeptInstrument;
    Panel: Viewer.Viewer_.KeptPanel;
    Voltmeter: Viewer.Viewer_.KeptVoltmeter;
    Watchdog: Viewer.Viewer_.KeptWatchdog;
    Live: Viewer.Viewer_.KeptLive;
    Analysis: Viewer.Viewer_.KeptAnalysis;
    Sources: Viewer.Viewer_.KeptSources;
    Math: Viewer.Viewer_.KeptMath;
    XY: Viewer.Viewer_.KeptXY;
    View: Viewer.Viewer_.KeptView;
    Decoder: Viewer.Viewer_.KeptDecoder;
    Wave: Viewer.Viewer_.KeptWave;
    Bode: Viewer.Viewer_.KeptBode;
    BodeReference: Viewer.Viewer_.KeptBodeReference;
    Recorders: Viewer.Viewer_.KeptRecorders;
    Sequence: Viewer.Viewer_.KeptSequence;
    LanKey: Viewer.Viewer_.KeptLanKey;
    Reference: Viewer.Viewer_.KeptReference;
    Record: Viewer.Viewer_.KeptRecord;
    Zoom: Viewer.Viewer_.KeptZoom;
    Mask: Viewer.Viewer_.KeptMask;
    Beams: Viewer.Viewer_.KeptBeams;
}
export type Kind = keyof Kinds;
export type Group = { [K in Kind]: { kind: K; pack: Kinds[K] } }[Kind];

export const hex = (bytes: Uint8Array): string => Array.from(bytes, b => b.toString(16).padStart(2, "0")).join("");

/** What tells the groups of one kind apart: the instrument they are of, the key. A kind that has one group: none. */
const OF: { [K in Kind]?: (pack: Kinds[K]) => string } = {
    Panel: p => p.instrument ?? "", Sources: p => p.instrument ?? "", Math: p => p.instrument ?? "",
    XY: p => p.instrument ?? "", View: p => p.instrument ?? "", Decoder: p => p.instrument ?? "",
    Wave: p => `${p.instrument ?? ""}:${p.generator}`,
    Zoom: p => p.instrument ?? "",
    Mask: p => p.instrument ?? "",
    Beams: p => p.instrument ?? "",
    LanKey: p => p.device_public ? hex(p.device_public) : "",
};
export const ofWhat = <K extends Kind>(kind: K, pack: Kinds[K]): string => (OF[kind] as ((p: Kinds[K]) => string) | undefined)?.(pack) ?? "";

const KINDS: readonly Kind[] = ["Page", "Gateways", "Instrument", "Panel", "Voltmeter", "Watchdog", "Live", "Analysis",
    "Sources", "Math", "XY", "View", "Decoder", "Wave", "Bode", "BodeReference", "Recorders", "Sequence", "LanKey",
    "Reference", "Record", "Zoom", "Mask", "Beams"];

// ------------------------------------------------------------------------------------------------ packs to bytes

/** A connection with nothing on the other side: packs are pulled from it, or pushed into it. */
function offline(): SettingsFile {
    const link = new SettingsFile();
    link.External({
        isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit(): void { },
        abort(): void { throw new Error("not packs"); },
    } as unknown as AdHoc.Connection.External);
    return link;
}

const api = SettingsFile_Actor0.Start as unknown as Record<string, (pack: unknown, link: SettingsFile) => boolean>;

export function join(parts: readonly Uint8Array[]): Uint8Array<ArrayBuffer> {
    const all = new Uint8Array(parts.reduce((n, p) => n + p.length, 0));
    let at = 0;
    for (const p of parts) { all.set(p, at); at += p.length; }
    return all;
}

/** The bytes of one pack, its id first. `name`: that of the pack in the generated code. */
function written(name: string, pack: unknown): Uint8Array<ArrayBuffer> {
    const link = offline(), parts: Uint8Array[] = [];
    if (!api["send_" + name](pack, link)) throw new Error("The pack can not be written");
    for (;;) {
        const chunk = new Uint8Array(1 << 14);
        const n = link.transmitter.read(new DataView(chunk.buffer), 0, chunk.length) as number;
        if (n <= 0) return join(parts);
        parts.push(chunk.subarray(0, n));
    }
}

type Heard = { name: string; pack: unknown };
let heard: ((h: Heard) => void) | undefined;
let listening = false;

function listen(): void {
    if (listening) return;
    listening = true;
    const on = SettingsFile_Actor0.Start.OnReceived as unknown as Record<string, { handlers: { subscribe(f: (p: unknown) => void): void } }>;
    for (const name of ["Signature", "Viewer_KeptItem", "Viewer_KeptSealed", ...KINDS.map(k => `Viewer_Kept${k}`)])
        on[name].handlers.subscribe(pack => heard?.({ name, pack }));
}

/** Every pack of `bytes`, in order; throws when they are not packs of a settings file. */
function parse(bytes: Uint8Array): Heard[] {
    listen();
    const all: Heard[] = [];
    heard = h => all.push(h);
    try {
        const link = offline();
        link.receiver.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength);
        link.receiver.close();
    } finally { heard = undefined; }
    return all;
}

export const bytesOf = <K extends Kind>(kind: K, pack: Kinds[K]): Uint8Array<ArrayBuffer> => written(`Viewer_Kept${kind}`, pack);

/** Whether the packs read take all of the bytes: what is cut off, or longer than this viewer knows, the receiver drops
    without a word. */
const whole = (all: readonly Heard[], bytes: Uint8Array): boolean =>
    all.reduce((n, h) => n + written(h.name, h.pack).length, 0) === bytes.length;

/** The group `bytes` hold; undefined: a kind this viewer does not know, or damaged. */
export function groupOf(bytes: Uint8Array): Group | undefined {
    let all: Heard[];
    try { all = parse(bytes); }
    catch { return undefined; }
    if (all.length !== 1 || !all[0].name.startsWith("Viewer_Kept") || !whole(all, bytes)) return undefined;
    const kind = all[0].name.slice("Viewer_Kept".length) as Kind;
    return KINDS.includes(kind) ? { kind, pack: all[0].pack } as Group : undefined;
}

// ------------------------------------------------------------------------------------------------ the storage

export interface Room { getItem(name: string): string | null; setItem(name: string, value: string): void; removeItem(name: string): void; key(i: number): string | null; readonly length: number }

export const PREFIX = "adhocscope.kept.";

let room: Room | undefined;
try { room = globalThis.localStorage; }
catch { /* the browser may keep nothing */ }
/** Another storage than the browser's: for the tests. */
export function keepIn(other: Room | undefined): void { room = other; frozen = false; }

const slot = (kind: Kind, of: string) => PREFIX + kind + (of && `:${of}`);

const toText = (bytes: Uint8Array) => { let s = ""; for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000)); return btoa(s); };
const fromText = (text: string) => Uint8Array.from(atob(text), c => c.charCodeAt(0));

function read(name: string): Group | undefined {
    try {
        const text = room?.getItem(name);
        return text ? groupOf(fromText(text)) : undefined;
    } catch { return undefined; }
}

/** The kept group of a kind, if there is one. */
export function load<K extends Kind>(kind: K, of = ""): Kinds[K] | undefined {
    const group = read(slot(kind, of));
    return group?.kind === kind ? group.pack as Kinds[K] : undefined;
}

/** A group to fill: every field at its initial value, or absent. */
export function fresh<K extends Kind>(kind: K): Kinds[K] {
    const make = (Viewer.Viewer_ as unknown as Record<string, new () => Kinds[K]>)[`Kept${kind}`];
    return new make();
}

let frozen = false;
/** No more writes by this page: what was taken from a settings file stays till the page is loaded anew. */
export function freeze(): void { frozen = true; }

/** false - this browser keeps nothing, or takes no more. */
export function save<K extends Kind>(kind: K, pack: Kinds[K]): boolean {
    try {
        if (!room || frozen) return false;
        room.setItem(slot(kind, ofWhat(kind, pack)), toText(bytesOf(kind, pack)));
        return true;
    } catch { return false; }
}

/** Changes what is kept of a kind: what is there, else a fresh group, after `edit`. For the kinds that are objects. */
export function change<K extends Kind>(kind: K, of: string, edit: (pack: Kinds[K]) => void): void {
    const pack = load(kind, of) ?? fresh(kind);
    edit(pack);
    save(kind, pack);
}

export function forget(kind: Kind, of = ""): void {
    if (frozen) return;
    try { room?.removeItem(slot(kind, of)); }
    catch { /* nothing is kept */ }
}

function names(): string[] {
    const list: string[] = [];
    try { for (let i = 0; i < (room?.length ?? 0); i++) { const name = room!.key(i); if (name?.startsWith(PREFIX)) list.push(name); } }
    catch { /* nothing is kept */ }
    return list.sort();
}

/** All that is kept. */
export const everything = (): Group[] => names().map(read).filter((g): g is Group => !!g);
/** All kept groups of one kind. */
export const allOf = <K extends Kind>(kind: K): Kinds[K][] => everything().filter(g => g.kind === kind).map(g => g.pack as Kinds[K]);

// ------------------------------------------------------------------------------------------------ the front panel

/** The front panel of the viewer for the screen of `instrument`, as it is kept. */
export function keptPanel(instrument: string, s: Settings): Viewer.Viewer_.KeptPanel {
    const pack = fresh("Panel");
    pack.instrument = instrument;
    pack.inputs = s.inputs;
    pack.lines = s.lines;
    pack.acquire = s.acquire;
    pack.time_div = s.timeDiv;
    pack.position = Math.min(COLUMNS - 1, Math.max(0, s.position)); // the pack is unsigned: a trigger off the screen is not kept
    pack.channels = s.channel.map(c => {
        const channel = new Viewer.Viewer_.KeptChannel();
        channel.volts_div = c.voltsDiv;
        channel.offset = c.offset;
        channel.coupling = c.coupling;
        channel.probe = c.probe;
        channel.smoothing = c.smoothing;
        channel.threshold = c.threshold;
        return channel;
    });
    pack.active = s.active;
    pack.digital_focus = s.digitalFocus;
    pack.level = s.level;
    pack.source = s.source;
    pack.digital = s.digital;
    pack.edge = s.edge;
    pack.trigger_type = s.triggerType;
    pack.trigger_mode = s.triggerMode;
    pack.logic_bit = s.logicBit;
    return pack;
}

/** The kept panel into `s`, which holds the defaults of the instrument; the panel settles what does not fit it. */
export function intoPanel(pack: Viewer.Viewer_.KeptPanel, s: Settings): void {
    Object.assign(s, {
        inputs: pack.inputs, lines: pack.lines, acquire: pack.acquire, timeDiv: pack.time_div, position: pack.position,
        active: pack.active, digitalFocus: pack.digital_focus, level: pack.level, source: pack.source, digital: pack.digital,
        edge: pack.edge, triggerType: pack.trigger_type, triggerMode: pack.trigger_mode, logicBit: pack.logic_bit,
    } satisfies Partial<Settings>);
    s.channel.forEach((c, i) => {
        const k = pack.channels?.[i];
        if (!k) return;
        Object.assign(c, { voltsDiv: k.volts_div, offset: k.offset, coupling: k.coupling, probe: k.probe, smoothing: k.smoothing });
        if (k.threshold === undefined) delete c.threshold;
        else c.threshold = k.threshold;
    });
}

// ------------------------------------------------------------------------------------------------ the file

const ROUNDS = 600_000; // PBKDF2-HMAC-SHA-256, what OWASP asks for

export class Refused extends Error { }

/** Whether this page may encrypt: the browser gives it to localhost, https and files only. */
export const canSeal = (): boolean => !!globalThis.crypto?.subtle;

async function keyOf(password: string, salt: Uint8Array<ArrayBuffer>, iterations: number): Promise<CryptoKey> {
    const base = await crypto.subtle.importKey("raw", new TextEncoder().encode(password), "PBKDF2", false, ["deriveKey"]);
    return crypto.subtle.deriveKey({ name: "PBKDF2", hash: "SHA-256", salt, iterations }, base, { name: "AES-GCM", length: 256 }, false, ["encrypt", "decrypt"]);
}

const itemOf = (group: Group): Uint8Array => {
    const item = new Viewer.Viewer_.KeptItem();
    item.pack = Uint8List.RW.from(bytesOf(group.kind, group.pack));
    return written("Viewer_KeptItem", item);
};

/** A settings file of the groups; with a password, encrypted. */
export async function writeSettings(groups: readonly Group[], password?: string): Promise<Uint8Array<ArrayBuffer>> {
    const signature = new Viewer.Signature();
    signature.magic = Viewer.MAGIC;
    signature.format = Viewer.FORMAT;
    signature.instrument = SETTINGS_FILE;
    const head = written("Signature", signature), items = join(groups.map(itemOf));
    if (!password) return join([head, items]);
    const salt = crypto.getRandomValues(new Uint8Array(16)), nonce = crypto.getRandomValues(new Uint8Array(12));
    const sealed = new Viewer.Viewer_.KeptSealed();
    sealed.salt = salt;
    sealed.iterations = ROUNDS;
    sealed.nonce = nonce;
    sealed.items = Uint8List.RW.from(new Uint8Array(await crypto.subtle.encrypt({ name: "AES-GCM", iv: nonce }, await keyOf(password, salt, ROUNDS), items)));
    return join([head, written("Viewer_KeptSealed", sealed)]);
}

export interface SettingsContent {
    groups: Group[];
    /** Items of kinds this viewer does not know: of a newer one. */
    unknown: number;
}

const bytesIn = (list: Uint8List.RW | undefined): Uint8Array => list ? list.array().subarray(0, list.size) : new Uint8Array(0);

const DAMAGED = "This file is damaged, or is not a settings file of AdHocScope";

/** The packs of `bytes`; throws a Refused when they are not all there. */
function all(bytes: Uint8Array): Heard[] {
    let packs: Heard[];
    try { packs = parse(bytes); }
    catch { throw new Refused(DAMAGED); }
    if (!whole(packs, bytes)) throw new Refused(DAMAGED);
    return packs;
}

/** What follows the Signature of a settings file; throws a Refused when it is none. */
function opened(bytes: Uint8Array): Heard[] {
    let packs: Heard[];
    try { packs = parse(bytes); }
    catch { throw new Refused(DAMAGED); }
    const s = packs[0]?.name === "Signature" ? packs[0].pack as Viewer.Signature : undefined;
    if (!s || s.magic !== Viewer.MAGIC || s.instrument !== SETTINGS_FILE) throw new Refused("This is not a settings file of AdHocScope");
    if (!whole(packs, bytes)) throw new Refused(DAMAGED);
    return packs.slice(1);
}

/** Whether a password is needed to read the file. */
export const isSealed = (bytes: Uint8Array): boolean => opened(bytes).some(h => h.name === "Viewer_KeptSealed");

export async function readSettings(bytes: Uint8Array, password?: string): Promise<SettingsContent> {
    let packs = opened(bytes);
    const sealed = packs.find(h => h.name === "Viewer_KeptSealed")?.pack as Viewer.Viewer_.KeptSealed | undefined;
    if (sealed) {
        if (!password) throw new Refused("The file has a password");
        if (!canSeal()) throw new Refused("This page cannot decrypt: the browser allows it on localhost and https only");
        let plain: ArrayBuffer;
        try {
            const key = await keyOf(password, new Uint8Array(sealed.salt!), sealed.iterations);
            plain = await crypto.subtle.decrypt({ name: "AES-GCM", iv: new Uint8Array(sealed.nonce!) }, key, new Uint8Array(bytesIn(sealed.items)));
        } catch { throw new Refused("Wrong password, or the file is damaged"); }
        packs = all(new Uint8Array(plain));
    }
    const groups: Group[] = [];
    let unknown = 0;
    for (const h of packs) {
        if (h.name !== "Viewer_KeptItem") continue;
        const group = groupOf(bytesIn((h.pack as Viewer.Viewer_.KeptItem).pack));
        if (group) groups.push(group);
        else unknown++;
    }
    return { groups, unknown };
}
