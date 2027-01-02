// All that this browser keeps, as one settings file, and such a file taken into another browser: the groups of
// kept.ts and the records of the reference library. No DOM; the library is handed in ( page/library.ts ).

import { bytesOf, everything, fresh, load, ofWhat, save, type Group, type Kinds, type SettingsContent } from "./kept.ts";
import { hostOf } from "./gateway.ts";
import Uint8List from "../../common/typescript/protocol/Viewer/lib/collections/Uint8List";

export interface Entry { name: string; made: number; seconds: number; edges: number }

export interface Library {
    list(): Promise<(Entry & { id: number })[]>;
    read(id: number): Promise<Uint8Array | undefined>;
    add(entry: Entry, record: Uint8Array): Promise<unknown>;
}

export interface Reference { entry: Entry; record: Uint8Array }

const CHUNK = 1 << 16; // RECORD_CHUNK of the protocol
const MOST_GATEWAYS = 8;

const addressesOf = (pack: Kinds["Gateways"] | undefined): string[] => (pack?.addresses ?? []).filter((a): a is string => !!a);

function gatewaysOf(addresses: string[]): Group {
    const pack = fresh("Gateways");
    pack.addresses = addresses.slice(0, MOST_GATEWAYS);
    return { kind: "Gateways", pack };
}

/** The groups of a reference record: what the list shows of it, then its data file in pieces. */
function referenceGroups({ entry, record }: Reference): Group[] {
    const pack = fresh("Reference");
    pack.name = entry.name.slice(0, 200);
    pack.made_ms = entry.made;
    pack.seconds = entry.seconds;
    pack.edges = entry.edges;
    pack.bytes = record.length;
    const groups: Group[] = [{ kind: "Reference", pack }];
    for (let at = 0; at < record.length; at += CHUNK) {
        const piece = fresh("Record");
        piece.bytes = Uint8List.RW.from(record.subarray(at, at + CHUNK));
        groups.push({ kind: "Record", pack: piece });
    }
    return groups;
}

/** The records of the groups of a file; one whose pieces do not make its length is left out. */
function referencesOf(groups: readonly Group[]): Reference[] {
    const all: Reference[] = [];
    let open: { entry: Entry; record: Uint8Array; at: number } | undefined;
    for (const g of groups) {
        if (g.kind === "Reference") {
            const p = g.pack;
            open = { entry: { name: p.name ?? "", made: p.made_ms, seconds: p.seconds, edges: p.edges }, record: new Uint8Array(p.bytes), at: 0 };
        } else if (g.kind === "Record" && open) {
            const piece = g.pack.bytes;
            if (!piece || open.at + piece.size > open.record.length) { open = undefined; continue; }
            open.record.set(piece.array().subarray(0, piece.size), open.at);
            open.at += piece.size;
            if (open.at === open.record.length) {
                all.push({ entry: open.entry, record: open.record });
                open = undefined;
            }
        }
    }
    return all;
}

/** What goes into a settings file. Without `keys` the keys of the encrypted links stay out, and the addresses of the
    gateways go without theirs. */
export async function collect(library: Library | undefined, keys: boolean): Promise<Group[]> {
    const groups = everything().flatMap((g): Group[] => {
        if (keys) return [g];
        if (g.kind === "LanKey") return [];
        return g.kind === "Gateways" ? [gatewaysOf(addressesOf(g.pack).map(hostOf))] : [g];
    });
    for (const entry of await library?.list() ?? []) {
        const record = await library!.read(entry.id);
        if (record?.length) groups.push(...referenceGroups({ entry, record }));
    }
    return groups;
}

export interface Plan {
    /** Groups this browser has otherwise, and those it has not. */
    replaced: Group[];
    added: Group[];
    references: Reference[];
    /** Items of a newer viewer: left in the file. */
    unknown: number;
}

const bytesEqual = (a: Group, b: Group): boolean => {
    const x = bytesOf(a.kind, a.pack), y = bytesOf(b.kind, b.pack);
    return x.length === y.length && x.every((v, i) => v === y[i]);
};

/** The list of gateways this browser will have: that of the file first, its addresses without a key take the one
    known here, then what was here besides. */
function mergedGateways(file: string[], here: string[]): string[] {
    const known = new Map(here.map(a => [hostOf(a), a]));
    const first = file.map(a => a.includes("/") ? a : known.get(a) ?? a);
    return [...first, ...here.filter(a => !first.some(f => hostOf(f) === hostOf(a)))].slice(0, MOST_GATEWAYS);
}

/** What taking `content` would change. A group the file has not stays as it is. */
export async function plan(content: SettingsContent, library: Library | undefined): Promise<Plan> {
    const replaced: Group[] = [], added: Group[] = [];
    for (let group of content.groups) {
        if (group.kind === "Reference" || group.kind === "Record") continue;
        if (group.kind === "Gateways") group = gatewaysOf(mergedGateways(addressesOf(group.pack), addressesOf(load("Gateways"))));
        const here = load(group.kind, ofWhat(group.kind, group.pack));
        if (here === undefined) added.push(group);
        else if (!bytesEqual(group, { kind: group.kind, pack: here } as Group)) replaced.push(group);
    }
    const have = new Set((await library?.list() ?? []).map(e => `${e.made}:${e.name}`));
    const references = referencesOf(content.groups).filter(r => !have.has(`${r.entry.made}:${r.entry.name}`));
    return { replaced, added, references, unknown: content.unknown };
}

/** Writes what `plan` says. false - this browser did not take all of it. */
export async function apply({ replaced, added, references }: Plan, library: Library | undefined): Promise<boolean> {
    let all = true;
    for (const g of [...replaced, ...added]) all = save(g.kind, g.pack) && all;
    for (const r of references)
        try { await library!.add(r.entry, r.record); }
        catch { all = false; }
    return all;
}
