// What the firmware of the VDS3102 does since the build of 31.12.2026 ( packs 56 - 63 ): parts of a record finer than a
// capture for the zoom windows, a history of the captures, a mask test, a square wave on the sync connector. A firmware
// before that does not know these packs and ends the session on one, so none of them goes to it: Info.firmware names the
// build. The instrument tells the state of history, mask test and generator only to a viewer that has sent one of these
// packs, which an empty History does.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import type Link from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Actor0";
import { frameOfCapture } from "../packs.ts";
import { maskOf, MASK_COLUMNS } from "../mask.ts";
import { COLUMNS, UNITS_PER_DIV, type Details, type Events, type Frame, type GeneratorState, type History, type Limits, type MaskTest } from "../device.ts";

import D = Viewer.VDS3102_;

const api = Actor0.Start;
type Conn = InstanceType<typeof Link>;

/** The day of the first build with these packs. */
const SINCE = Date.UTC(2026, 11, 31);
const MONTHS = "JanFebMarAprMayJunJulAugSepOctNovDec";

/** Whether a firmware of this name, "adhoc <version>, Mmm dd yyyy", knows the packs. */
export function hasFeatures(firmware: string | undefined): boolean {
    const m = /^adhoc [\d.]+, ([A-Z][a-z]{2}) +(\d+) (\d{4})$/.exec(firmware ?? "");
    return !!m && Date.UTC(+m[3], MONTHS.indexOf(m[1]) / 3, +m[2]) >= SINCE;
}

/** Parts cut at once ( VDS3102.MAX_ZOOM_SPANS ). */
const MOST_PARTS = 4;
/** Columns of the instrument's screen a division: the mask is made in them. */
const MASK_PER_DIV = 25;
/** The period and the high time the pack takes, microseconds. */
const PERIOD = [20, 10_000_000], HIGH = [5, 10_000_000];
export const PASS_FAIL = D.SyncOutput.PassFail;

/** What of the driver these functions use. */
export interface Driver3102 {
    connected(): boolean;
    send(kind: string, make: (c: Conn) => boolean): void;
    /** A pack on its way takes what is wished later too. */
    wish<P>(kind: string, empty: () => P, change: (p: P) => P, send: (p: P, c: Conn) => boolean): void;
    done(request: number, make: (c: Conn) => boolean, ms?: number): Promise<void>;
    emit<E extends "cut" | "state" | "problem">(event: E, ...args: Parameters<Events[E]>): void;
    running(): boolean | undefined;
    run(on: boolean): void;
    /** true: the captures that come are not shown. */
    hold(on: boolean): void;
    /** A capture of the history on the screen. */
    show(c: Viewer.Capture): void;
    /** Peak detect was asked for when the record was taken: its pairs are then not a packed record. */
    peak(): boolean;
    /** The capture on the screen, when it is a live one. */
    frame(): Frame | undefined;
    /** What the sync connector is ( D.SyncOutput ), whether it is the trigger input, and a change of it. */
    sync(): number | undefined;
    syncTaken(): boolean;
    setSync(sync: number): void;
}

const clamp = (v: number, [low, high]: number[]) => Math.min(high, Math.max(low, Math.round(v)));

export class Features {
    supported = false;
    private parts: readonly (readonly [number, number])[] = [];
    private kept: { on?: boolean; records?: number } | undefined;
    private shownBack: number | undefined;
    private wasRunning = false;
    private reading: { entry?: D.HistoryEntry; got: boolean } | undefined;
    private test: { on?: boolean; stopOnFail?: boolean; tested?: number; failed?: number } | undefined;
    private masks: (Limits | undefined)[] = [];
    private gen: { on?: boolean; period?: number; high?: number } = {};

    constructor(private readonly driver: Driver3102, readonly syncTakenText: string) { }

    /** The instrument told its state. */
    ready(firmware: string | undefined): void {
        this.supported = hasFeatures(firmware);
        if (this.supported) this.driver.send("history", c => api.send_VDS3102_History(D.History.EMPTY_PACK, c));
    }

    closed(): void {
        this.supported = false;
        this.parts = [];
        this.kept = this.test = undefined;
        this.shownBack = this.reading = undefined;
        this.masks = [];
        this.gen = {};
    }

    /** The acquisition runs: a capture of the history is not on the screen any more. */
    resumed(): void {
        if (this.shownBack === undefined) return;
        this.shownBack = undefined;
        this.driver.emit("state");
    }

    // ------------------------------------------------------------------------------------ parts in detail

    readonly details: Details = {
        most: MOST_PARTS,
        ask: parts => {
            if (!this.supported || !this.driver.connected()) return;
            this.parts = parts.slice(0, MOST_PARTS);
            const pack = new D.ZoomSpans(), list = pack.spans_new(this.parts.length);
            this.parts.forEach(([from, to], i) => {
                const span = list[i] = new D.ZoomSpan();
                span.start = Math.round(from * 1e12);
                span.length = Math.max(1, Math.round((to - from) * 1e12));
            });
            this.driver.send("zoom", c => api.send_VDS3102_ZoomSpans(pack, c));
        },
    };

    onZoom(p: D.Zoom): void {
        const part = this.parts[p.span];
        if (!part || !p.blocks?.length) return;
        const capture = new Viewer.Capture();
        capture.record = p.record;
        capture.triggered = true;
        const list = capture.blocks_new(p.blocks.length);
        for (let i = 0; i < list.length; i++) list[i] = p.blocks[i];
        const frame = frameOfCapture(capture, channel => channel & 1, 0);
        if (!frame.inputs) return;
        frame.packed = frame.peak && !this.driver.peak();
        frame.recordNo = p.record;
        this.driver.emit("cut", { record: p.record, from: part[0], to: part[1], frame });
    }

    // ------------------------------------------------------------------------------------ the history

    readonly history: History = (() => {
        const features = this;
        return {
            told: () => this.supported ? this.kept : undefined,
            set: (on: boolean) => {
                if (!on) this.history.live();
                this.driver.send("history", c => api.send_VDS3102_History(D.History.set.on(D.History.EMPTY_PACK, on), c));
            },
            get shown() { return features.shownBack; },
            show: async (back: number) => {
                if (this.reading) throw new Error("The instrument is busy");
                if (this.shownBack === undefined) this.wasRunning = this.driver.running() !== false;
                // stopped, the instrument keeps no more: the captures stay where they are while they are looked through
                if (this.driver.running() !== false) this.driver.run(false);
                this.driver.hold(true);
                const reading: NonNullable<Features["reading"]> = this.reading = { got: false };
                try {
                    await this.driver.done(D.ReadHistory.__id, c => api.send_VDS3102_ReadHistory(D.ReadHistory.New.of(back), c));
                    if (!reading.got) throw new Error("A part of the record was lost");
                    this.shownBack = back;
                    return reading.entry!.age_ms;
                } finally {
                    this.reading = undefined;
                    this.driver.emit("state");
                }
            },
            live: () => {
                if (this.shownBack === undefined) return;
                this.shownBack = undefined;
                this.driver.hold(false);
                if (this.wasRunning) this.driver.run(true);
                this.driver.emit("state");
            },
        };
    })();

    onHistory(p: D.History): void {
        const has = D.History.hasValue, get = D.History.get;
        this.kept = { ...this.kept, ...has.on(p) ? { on: get.on(p) } : {}, ...has.records(p) ? { records: get.records(p) } : {} };
        this.driver.emit("state");
    }

    onHistoryEntry(p: D.HistoryEntry): void { if (this.reading) this.reading.entry = p; }

    /** true: the capture is the one of the history that was asked for, and it is on the screen now. A capture that was
        on its way while the instrument stopped has another number. */
    took(c: Viewer.Capture): boolean {
        const r = this.reading;
        if (!r?.entry || c.record !== r.entry.record) return false;
        r.got = true;
        this.driver.show(c);
        return true;
    }

    // ------------------------------------------------------------------------------------ the mask test

    readonly mask: MaskTest = {
        told: () => this.supported ? this.test : undefined,
        limits: input => this.masks[input],
        make: (vertical_div, horizontal_div) => {
            const f = this.driver.frame();
            if (!f) throw new Error("No capture to make a mask from");
            const blocks = f.capture(() => 1).blocks ?? []; // the probe is set anew by whoever saves it
            f.volts.forEach((v, input) => {
                const slot = blocks.flatMap(b => b.slots ?? []).find(s => (s.channel & 1) === input);
                if (!v || !slot || input > 1) return;
                // the codes as the capture has them, what the instrument compares: 0 V stands at code `zero`
                const step = f.step[input], zero = slot.zero_q8 / 256, codes = new Int8Array(v.length);
                for (let i = 0; i < v.length; i++) codes[i] = Math.max(-128, Math.min(127, Math.round(v[i] / step + zero)));
                const limits = maskOf(codes, vertical_div * UNITS_PER_DIV, Math.round(horizontal_div * MASK_PER_DIV));
                this.masks[input] = limits;
                const pack = this.maskPack(input);
                pack.low_new(MASK_COLUMNS).array().set(new Uint8Array(limits.low.buffer));
                pack.high_new(MASK_COLUMNS).array().set(new Uint8Array(limits.high.buffer));
                this.driver.send(`mask${input}`, c => api.send_VDS3102_Mask(pack, c));
            });
            this.driver.emit("state");
        },
        clear: () => {
            this.masks = [];
            for (const input of [0, 1]) {
                const pack = this.maskPack(input);
                this.driver.send(`mask${input}`, c => api.send_VDS3102_Mask(pack, c));
            }
            this.driver.emit("state");
        },
        set: want => {
            this.test = { ...this.test, ...want };
            this.driver.wish<D.MaskTest>("masktest", () => new D.MaskTest(), pack => {
                if (want.on !== undefined) pack.on = want.on;
                if (want.stopOnFail !== undefined) pack.stop_on_fail = want.stopOnFail;
                return pack;
            }, (pack, c) => api.send_VDS3102_MaskTest(pack, c));
        },
    };

    private maskPack(input: number): D.Mask {
        const pack = new D.Mask();
        pack.channel = input as Viewer.TwoChannels;
        return pack;
    }

    onMaskTest(p: D.MaskTest): void {
        this.test = {
            ...this.test,
            ...p.on_hasValue ? { on: p.on } : {}, ...p.stop_on_fail_hasValue ? { stopOnFail: p.stop_on_fail } : {},
            ...p.tested !== undefined ? { tested: p.tested } : {}, ...p.failed !== undefined ? { failed: p.failed } : {},
        };
        this.driver.emit("state");
    }

    // ------------------------------------------------------------------------------------ the generator

    /** The square wave on the sync connector as the page shows a generator; undefined: not told. */
    generator(): GeneratorState | undefined {
        const { on, period, high } = this.gen;
        if (!this.supported || on === undefined || !period) return undefined;
        const hz = 1e6 / period;
        return { on, waveform: 0, frequency_hz: hz, actual_hz: hz, amplitude_v: 3.3, offset_v: 1.65, duty: (high ?? period / 2) / period };
    }

    setGenerator(want: Partial<GeneratorState>): void {
        if (!this.supported) return;
        if (want.on) {
            if (this.driver.syncTaken()) return this.driver.emit("problem", this.syncTakenText);
        }
        const g = this.gen;
        if (want.on !== undefined) g.on = want.on;
        const times = want.frequency_hz !== undefined || want.duty !== undefined;
        if (times) {
            const was = g.period ? (g.high ?? g.period / 2) / g.period : 0.5;
            const period = clamp(want.frequency_hz ? 1e6 / want.frequency_hz : g.period ?? 1000, PERIOD);
            g.high = clamp(period * (want.duty ?? was), [HIGH[0], Math.min(HIGH[1], period - HIGH[0])]);
            g.period = period;
        }
        this.driver.wish<D.Generator>("generator", () => D.Generator.EMPTY_PACK, pack => {
            if (want.on !== undefined) pack = D.Generator.set.on(pack, want.on);
            return times ? D.Generator.set.high_us(D.Generator.set.period_us(pack, g.period!), g.high!) : pack;
        }, (pack, c) => api.send_VDS3102_Generator(pack, c));
        this.driver.emit("state");
    }

    onGenerator(p: D.Generator): void {
        const has = D.Generator.hasValue, get = D.Generator.get, g = this.gen;
        if (has.on(p)) g.on = get.on(p);
        if (has.period_us(p)) g.period = get.period_us(p);
        if (has.high_us(p)) g.high = get.high_us(p);
        this.driver.emit("state");
    }
}
