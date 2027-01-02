// Once: what this browser kept as strings under names of their own becomes the packs of core/kept.ts, and the strings
// go. Imported before everything that reads them ( boot.ts ). To be deleted, with that import, when no browser holds the
// old names any more.

import { change, fresh, keptPanel, save, type Room } from "../core/kept.ts";
import type { ChannelSettings, Settings } from "../core/device.ts";
import { instrumentOf } from "../../common/typescript/core/instrument.ts";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import Uint8List from "../../common/typescript/protocol/Viewer/lib/collections/Uint8List";
import Float32List from "../../common/typescript/protocol/Viewer/lib/collections/Float32List";

const number = (v: unknown): number => typeof v === "number" && Number.isFinite(v) ? v : 0;

/** A text of numbers, comma separated or in a list, as numbers; what is none is left out. */
const numbers = (list: unknown): number[] => Array.isArray(list) ? list.filter(Number.isFinite) as number[] : [];

/** The front panel as it was kept: the object of the page, in JSON. */
function panel(instrument: string, text: string): void {
    const was = JSON.parse(text) as Partial<Settings>;
    if (!Array.isArray(was.channel)) return;
    const channel = was.channel.map((c: Partial<ChannelSettings>): ChannelSettings => ({
        voltsDiv: number(c.voltsDiv), offset: number(c.offset), coupling: number(c.coupling), probe: number(c.probe),
        smoothing: number(c.smoothing), ...typeof c.threshold === "number" ? { threshold: c.threshold } : {},
    }));
    save("Panel", keptPanel(instrument, {
        inputs: number(was.inputs), lines: number(was.lines), acquire: number(was.acquire), timeDiv: number(was.timeDiv),
        position: number(was.position), channel, active: number(was.active), digitalFocus: !!was.digitalFocus,
        level: number(was.level), source: number(was.source), digital: !!was.digital, edge: number(was.edge),
        triggerType: number(was.triggerType), triggerMode: number(was.triggerMode), logicBit: number(was.logicBit),
    }));
}

/** Takes one old name. false - it is none of them. */
function take(name: string, value: string): boolean {
    const page = (edit: (p: Viewer.Viewer_.KeptPage) => void) => change("Page", "", edit);
    const of = (prefix: string): string | undefined => name.startsWith(prefix) ? name.slice(prefix.length) : undefined;
    let rest: string | undefined;

    if (name === "adhocscope.ui") page(p => p.language = value.slice(0, 8));
    else if (name === "adhocscope.lang") page(p => p.voice_language = value.slice(0, 8));
    else if (name === "adhocscope.date") page(p => p.date = ["ymd", "dmy.", "dmy/", "mdy/"].indexOf(value) + 1);
    else if (name === "adhocscope.hours") page(p => p.hours = ["24", "12"].indexOf(value) + 1);
    else if (name === "adhocscope.voice") page(p => p.say_aloud = value !== "0");
    else if (name === "adhocscope.slots") page(p => p.measurements = Uint8List.RW.from(numbers(value.split(",").map(Number)).slice(0, 3)));
    else if (name === "panel.stowed") page(p => { if (!p.panel_stowed_hasValue) p.panel_stowed = value === "1"; });
    else if ((rest = of("panel.")) !== undefined) {
        const fold = rest;
        if (value === "1") page(p => p.open_folds = [...(p.open_folds ?? []).filter(f => f !== fold), fold]);
    } else if (name === "adhocscope.gateways") {
        const pack = fresh("Gateways");
        pack.addresses = value.split("\n").filter(Boolean).slice(0, 8).map(a => a.slice(0, 200));
        save("Gateways", pack);
    } else if (name === "adhocscope.instrument") {
        const instrument = instrumentOf(+value)?.INSTRUMENT;
        if (instrument) change("Instrument", "", p => p.instrument = instrument);
    } else if ((rest = of("adhocscope.panel.")) !== undefined) panel(rest, value);
    else if ((rest = of("adhocscope.math.")) !== undefined) {
        const pack = fresh("Math");
        pack.instrument = rest;
        pack.expression = value.slice(0, 200);
        save("Math", pack);
    } else if ((rest = of("adhocscope.xy.")) !== undefined) {
        const [x, xTyped, y, yTyped, persistence] = value.split("\n"), pack = fresh("XY");
        const axis = (choice = "", expression = "") => {
            const a = new Viewer.Viewer_.XyAxis();
            a.choice = choice.slice(0, 16);
            a.expression = expression.slice(0, 200);
            return a;
        };
        pack.instrument = rest;
        pack.x = axis(x, xTyped);
        pack.y = axis(y, yTyped);
        pack.persistence = Number(persistence) || 0;
        save("XY", pack);
    } else if (name === "adhocscope.voltmeter") {
        const was = JSON.parse(value) as { on?: boolean; width?: number; color?: string };
        const color = /^#[0-9a-f]{6}$/i.test(was.color ?? "") ? parseInt(was.color!.slice(1), 16) : 0x100_0000;
        save("Voltmeter", Viewer.Viewer_.KeptVoltmeter.New.of(was.on ?? true, was.width ?? 50, color));
    } else if (name === "adhocscope.live") {
        const [what, rows, minutes] = value.split(",");
        save("Live", Viewer.Viewer_.KeptLive.New.of(what === "trend" ? 1 : 0, Number(rows) || 1000, Number(minutes) || 1));
    } else if (name === "watchdog.limits") {
        const was = JSON.parse(value) as { low?: string; high?: string }, pack = fresh("Watchdog");
        const limit = (text: string | undefined) => text ? Number(text) : undefined;
        pack.below = limit(was.low);
        pack.above = limit(was.high);
        save("Watchdog", pack);
    } else if (name === "bode.reference") {
        const was = JSON.parse(value) as { hz?: unknown; volts?: unknown }, pack = fresh("BodeReference");
        pack.raw_hz = Float32List.RW.from(numbers(was.hz));
        pack.raw_volts = Float32List.RW.from(numbers(was.volts));
        save("BodeReference", pack);
    } else if (name === "analysis") change("Analysis", "", a => a.chosen = value.slice(0, 32));
    else if ((rest = of("analysis.")) !== undefined) {
        const dot = rest.indexOf(".");
        const option = new Viewer.Viewer_.AnalysisOption();
        option.analysis = rest.slice(0, dot);
        option.option = rest.slice(dot + 1);
        option.value = value.slice(0, 200);
        if (dot > 0 && value) change("Analysis", "", a => a.options = [...(a.options ?? []), option]);
    } else return false;
    return true;
}

/** The names of `old` that the page wrote before the packs. */
export function convertKept(old: Room): void {
    const names: string[] = [];
    for (let i = 0; i < old.length; i++) names.push(old.key(i)!);
    for (const name of names) {
        let taken = false;
        try { taken = take(name, old.getItem(name)!); }
        catch { /* what cannot be read is not taken */ }
        // "panel.stowed" stays: other pages of this origin keep their panel under it
        if (taken && name !== "panel.stowed") old.removeItem(name);
    }
}

try { convertKept(localStorage); }
catch { /* the browser may keep nothing */ }
