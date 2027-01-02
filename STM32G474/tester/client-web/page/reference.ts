// A part or a measurement that others are compared with. It is kept in this browser as lines of fields between tabs.

import type { Quantity } from "../core/format.ts";
import type { Found, Value } from "../core/semi.ts";
import { keep, kept } from "./ui.ts";

export type What = "r" | "c" | "l";
/** A measurement between two probes: ohms ( Infinity - nothing conducts ), farads with the series resistance, henries
    ( 0 - no coil is seen ). */
export interface Measured { what: What; a: number; b: number; value: number; esr?: number; }

export interface Reference { found?: Found[]; measured?: Measured; }

const KEPT = "tester.reference.2";          // 2: keys and numbers; what was kept as words is not read

/** A quantity as five fields; "-": no fixed prefix ( "" is one ). */
const fields = (q: Quantity | undefined) => q ? [q.x, q.unit, q.digits ?? "", q.prefix ?? "-", q.is ?? ""] : ["", "", "", "-", ""];
const quantityOf = ([x, unit, digits, prefix, is]: string[]): Quantity => ({
    x: Number(x), unit: unit as Quantity["unit"], digits: digits ? Number(digits) : undefined,
    prefix: prefix === "-" ? undefined : prefix as Quantity["prefix"], is: (is || undefined) as Quantity["is"],
});

export function save(r: Reference | undefined): void {
    const lines: string[] = [];
    for (const f of r?.found ?? []) {
        lines.push(`F\t${f.kind}\t${f.title}\t${f.number ?? ""}`);
        for (const p of f.pins) lines.push(`P\t${p.probe}\t${p.role}`);
        for (const { name, value: v } of f.items)
            lines.push(["I", name, ...typeof v.of === "string" ? [v.of, "", "", "", "", ""] : ["", ...fields(v.of)],
                ...fields(v.at), v.by ?? "", v.bracket ? "1" : "", v.how ?? ""].join("\t"));
        for (const note of f.notes) lines.push(`N\t${note.key}\t${note.probe ?? ""}`);
    }
    const m = r?.measured;
    if (m) lines.push(`M\t${m.what}\t${m.a}\t${m.b}\t${m.value}\t${m.esr ?? ""}`);
    keep(KEPT, lines.join("\n"));
}

export function load(): Reference | undefined {
    const found: Found[] = [];
    let measured: Measured | undefined;
    for (const line of (kept(KEPT) ?? "").split("\n")) {
        const all = line.split("\t"), [tag, a = "", b = "", c = "", d = "", e = ""] = all;
        const last = found[found.length - 1];
        if (tag === "F") found.push({ kind: a as Found["kind"], title: b as Found["title"], number: c ? Number(c) : undefined, pins: [], items: [], notes: [] });
        else if (tag === "P") last?.pins.push({ probe: Number(a), role: b as Found["pins"][number]["role"] });
        else if (tag === "I") {
            const value: Value = { of: b ? b as Extract<Value["of"], string> : quantityOf(all.slice(3, 8)) };
            if (all[8]) value.at = quantityOf(all.slice(8, 13));
            if (all[13]) value.by = all[13] as Value["by"];
            if (all[14]) value.bracket = true;
            if (all[15]) value.how = all[15] as Value["how"];
            last?.items.push({ name: a as Found["items"][number]["name"], value });
        } else if (tag === "N") last?.notes.push({ key: a as Found["notes"][number]["key"], probe: b ? Number(b) : undefined });
        else if (tag === "M") measured = { what: a as What, a: Number(b), b: Number(c), value: Number(d), esr: e ? Number(e) : undefined };
    }
    return found.length ? { found } : measured ? { measured } : undefined;
}

/** Percent by which `now` differs from `reference`; undefined - there is nothing to count it from. */
export const deviation = (now: number, reference: number): number | undefined =>
    Number.isFinite(now) && Number.isFinite(reference) && reference > 0 ? (now - reference) / reference * 100 : undefined;

/** The same for a value of a part; a limit ( "< …", "above …" ) or words in place of a number have no difference. */
export function difference(now: Value, reference: Value): number | undefined {
    const a = now.of, b = reference.of;
    if (typeof a === "string" || typeof b === "string" || a.unit !== b.unit) return undefined;
    if (a.is === "below" || a.is === "above" || b.is === "below" || b.is === "above") return undefined;
    return deviation(a.x, b.x);
}

/** The same part as the reference one: its kind, its title and its leads on the same probes. */
export function alike(a: Found, b: Found): boolean {
    const leads = (f: Found) => f.pins.map(p => `${p.probe}${p.role}`).sort().join();
    return a.kind === b.kind && a.title === b.title && a.number === b.number && leads(a) === leads(b);
}
