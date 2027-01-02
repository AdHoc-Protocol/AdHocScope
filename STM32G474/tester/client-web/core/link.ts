// The instrument as a program sees it: every command of the protocol as a call that ends with the reply.
// Knows nothing of the DOM or of Node: the bytes go through a Port (usb.web.ts, usb.node.ts).

import AdHoc from "../../protocol/G474Tester/InTS/Console/lib/AdHoc";
import Console from "../../protocol/G474Tester/InTS/Console/gen/Console";
import Usb from "../../protocol/G474Tester/InTS/Console/gen/Usb/Connection";
import Usb_Actor0 from "../../protocol/G474Tester/InTS/Console/gen/Usb/Actor0";
import { Fault, type Cause } from "./format.ts";

export { Console };

/** `send`: the bytes are the link's buffer, filled again afterwards - a line takes ( or copies ) them before it returns. */
export interface Line {
    send(bytes: Uint8Array): void;
    close(): void | Promise<void>;
}
/** `receive` and `gone` may be called already while `open` is under way. */
export interface Port {
    open(receive: (bytes: Uint8Array) => void, gone: (why: string) => void): Promise<Line>;
}

/** The clock of the timers of the instrument: the unit of the times of a record. */
export const TIMER_HZ = 170e6;
/** The full code of the converter to voltage and of the converters of the probes: 12 bits. */
export const DAC_MAX = 4095;
/** Steps of one ProbeRun. */
export const MAX_STEPS = Console.Console_.ProbeRun.steps__.ARRAY_LEN_MAX;
/** What one call of the transmitter may fill. */
const CHUNK = 4096;

/** What a pin of a probe does. */
export const FLOAT = 0, LOW = 1, HIGH = 2, ANALOG = 3;
/** One probe: the pin behind 100 ohm, behind 680 ohm, behind 470 kohm, and the code of the converter while it is Analog. */
export interface Drive { r100: number; r680: number; r470k: number; dac?: number; }
export type Drives = [Drive, Drive, Drive];

export interface Step { drive: Drives; settle_us: number; averages: number; sample: number; buffered: boolean; }

export interface Record_ {
    before: Drives; after: Drives; back?: Drives;
    settle_us: number; sample: number; buffered: boolean;
    period_ticks: number; delay_ticks: number; pre: number; back_at: number; points: number; repeats: number;
}

/** Readings are converter codes in sixteenths, per probe. */
export type Codes = [Uint16Array, Uint16Array, Uint16Array];
export interface Transient { period_ticks: number; delay_ticks: number; pre: number; codes: Codes; }

export interface Info { major: number; minor: number; patch: number; uid: string; hse_hz: number; vdda_mv: number; }
export interface Counter { periods: number; span_ticks: number; high_ticks: number; cycle_ticks: number; timer_hz: number; }

export interface CalibrationData {
    pin_low_ohm: number[]; pin_high_ohm: number[];
    r100_ohm: number[]; r680_ohm: number[]; r470k_ohm: number[];
    follower_offset: number[]; lead_ohm: number[];
    c0_pf: number[]; esr_zero_ohm: number[];
}
const CAL_FIELDS = ["pin_low_ohm", "pin_high_ohm", "r100_ohm", "r680_ohm", "r470k_ohm", "follower_offset", "lead_ohm", "c0_pf", "esr_zero_ohm"] as const;

/** The codes of the refusals of the instrument. */
const REFUSALS: Cause[] = ["badRequest", "probeLive", "busy", "flash"];
export class Refused extends Fault {
    constructor(readonly code: number) {
        super(REFUSALS[code] ?? "refused", ...(code < REFUSALS.length ? [] : [code]));
    }
}

/** What a call ends with when cancel() stops it. */
export class Cancelled extends Fault {
    constructor() { super("stopped"); }
}

// ------------------------------------------------------------------------------------------------ the handlers

interface Waiting {
    id: number;
    kind: "info" | "readings" | "record" | "discharged" | "done" | "calibration";
    take(value: unknown): void;
    fail(why: Error): void;
}

/** A command of a measurement: its reply carries its number, and cancel() stops it. */
const measures = (kind: Waiting["kind"]) => kind === "readings" || kind === "record" || kind === "discharged";

const sendCounter = (conn: Usb, on: boolean, gate_ms: number) =>
    Usb_Actor0.Start.send_Console_CounterSetup(Console.Console_.CounterSetup.New.of(on, gate_ms), conn);

/** What `p` ends with, if within `ms`: a port that hangs is an instrument that does not answer. */
const within = (ms: number, p: Promise<unknown>) => new Promise<void>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Fault("noAnswer")), ms);
    p.then(() => { clearTimeout(timer); resolve(); }, e => { clearTimeout(timer); reject(e); });
});

/** The link a connection of the protocol belongs to: what is received goes to it. */
const links = new WeakMap<Usb, Link>();
let subscribed = false;

function subscribe(): void {
    if (subscribed) return;
    subscribed = true;
    const on = Usb_Actor0.Start.OnReceived;
    on.Device_Info.handlers.subscribe((p: Console.Device_.Info, c: Usb) => links.get(c)?.onInfo(p));
    on.Calibration.handlers.subscribe((p: Console.Calibration, c: Usb) => links.get(c)?.onCalibration(p));
    on.Device_ProbeReadings.handlers.subscribe((p: Console.Device_.ProbeReadings, c: Usb) =>
        links.get(c)?.take("readings", p.id, [samples(p.tp1), samples(p.tp2), samples(p.tp3)]));
    on.Device_TransientData.handlers.subscribe((p: Console.Device_.TransientData, c: Usb) =>
        links.get(c)?.take("record", p.id, { period_ticks: p.period_ticks, delay_ticks: p.delay_ticks, pre: p.pre, codes: [samples(p.tp1), samples(p.tp2), samples(p.tp3)] }));
    on.Device_Discharged.handlers.subscribe((p: Console.Device_.Discharged, c: Usb) =>
        links.get(c)?.take("discharged", p.id, { mv: [p.tp1_mv, p.tp2_mv, p.tp3_mv], took_ms: p.took_ms }));
    on.Device_CounterReading.handlers.subscribe((p: Console.Device_.CounterReading, c: Usb) => links.get(c)?.onCounter?.({
        periods: p.periods, span_ticks: p.span_ticks, high_ticks: p.high_ticks, cycle_ticks: p.cycle_ticks, timer_hz: p.timer_hz,
    }));
    on.Device_Button.handlers.subscribe((c: Usb) => links.get(c)?.onButton?.());
    on.Device_Done.handlers.subscribe((c: Usb) => links.get(c)?.take("done", 0, undefined));
    on.Device_Problem.handlers.subscribe((p: Console.Device_.Problem, c: Usb) => {
        const get = Console.Device_.Problem.get;
        links.get(c)?.refused(get.id(p), get.code(p));
    });
}

type List = { array(): Uint16Array; size: number } | undefined;
const NONE = new Uint16Array(0);
/** The samples of a received list where they are: the pack and its arrays are new with every reply. */
const samples = (l: List): Uint16Array => {
    if (!l) return NONE;
    const all = l.array();
    return all.length === l.size ? all : all.subarray(0, l.size);
};

/** The packs a link sends, filled anew for each command: one command is under way at a time. */
class Packs {
    readonly probe = new Console.Console_.ProbeRun();
    readonly steps: Console.Step[] = [];
    readonly record = new Console.Console_.TransientRun();
    readonly before = new Console.Pins();
    readonly after = new Console.Pins();
    readonly back = new Console.Pins();
}

function wordOf(d: Drive): Console.ProbeDrive {
    const set = Console.ProbeDrive.set;
    let v = Console.ProbeDrive.EMPTY_PACK;
    v = set.r100(v, d.r100);
    v = set.r680(v, d.r680);
    v = set.r470k(v, d.r470k);
    if (d.r470k === ANALOG) v = set.dac(v, Math.min(DAC_MAX, Math.max(0, Math.round(d.dac ?? 0))));
    return v;
}

function fill(pins: Console.Pins, drive: Drives): Console.Pins {
    pins.tp1 = wordOf(drive[0]);
    pins.tp2 = wordOf(drive[1]);
    pins.tp3 = wordOf(drive[2]);
    return pins;
}

// ------------------------------------------------------------------------------------------------ the link

export class Link {
    info: Info | undefined;
    calibration: CalibrationData | undefined;
    connected = false;
    onLink?: (up: boolean) => void;
    onFailure?: (why: Error) => void;
    onCounter?: (reading: Counter) => void;
    onButton?: () => void;

    private conn: Usb | undefined;
    private line: Line | undefined;
    private port: Port | undefined;
    private session = 0;                                   // disconnect() ends it: what an old line says is not heard
    private packs = new Packs();
    private waiting: Waiting | undefined;
    private stale = false;                                 // a command got no reply: see renew()
    private stops = 0;                                     // how many times cancel() was called
    private cut = 0;                                       // the command cancel() stopped last: the instrument says Busy of it
    private streaming: number | undefined;                 // the gate the counter streams with; undefined: it is off
    private tail: Promise<unknown> = Promise.resolve();   // one command at a time
    private id = 0;

    async connect(port: Port): Promise<void> {
        subscribe();
        const closed = this.disconnect(), mine = this.session;
        this.port = port;
        await closed;                                       // the old line has let go of the instrument
        if (this.session !== mine) return;                  // connected or disconnected again meanwhile
        await this.openLine(port);
        if (this.port !== port) return;
        this.connected = true;
        this.onLink?.(true);
        try {
            await this.getState();
        } catch (e) {
            if (this.port === port) await this.disconnect();   // an instrument that does not tell who it is is not one
            throw e;
        }
    }

    private async openLine(port: Port): Promise<void> {
        const conn = new Usb(), session = ++this.session;
        links.set(conn, this);
        const chunk = new Uint8Array(CHUNK), view = new DataView(chunk.buffer);
        let asked = false, line: Line | undefined, lost: string | undefined;
        const pump = () => {
            asked = false;
            while (this.session === session && line !== undefined) {
                const n = conn.transmitter.read(view, 0, CHUNK) as number;
                if (n <= 0) return;
                line.send(chunk.subarray(0, n));
            }
        };
        const wake = () => { if (!asked) { asked = true; queueMicrotask(pump); } };
        const broken = () => queueMicrotask(() => { if (this.session === session) this.drop(new Fault("damaged")); });
        const external = { isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit: wake, abort: broken, close: broken } as unknown as AdHoc.Connection.External;
        conn.External(external);
        this.stale = false;
        line = await port.open(
            bytes => {
                if (this.session !== session) return;
                conn.receiver.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength);
            },
            why => {
                if (this.session !== session) return;
                if (this.line === undefined) lost = why;    // while opening: connect() rejects with it
                else this.drop(new Error(why));            // the words of the port: its own
            });
        if (this.session !== session || lost !== undefined) {
            void line.close();
            if (lost !== undefined) throw new Error(lost);
            return;
        }
        this.conn = conn;
        this.line = line;
        this.packs = new Packs();
        wake();
    }

    private drop(why: Error): void {
        this.onFailure?.(why);
        this.disconnect();
    }

    /**
     * The stream has no frames: a half of a pack, at either end, takes what follows it as its rest. So after a command
     * without a reply the line is opened anew - both ends start over - before the next command is sent. `connected` and
     * what is known of the instrument stay; a counter that was streaming is started again.
     */
    private async renew(): Promise<void> {
        const port = this.port, line = this.line, gate = this.streaming;
        this.stale = false;
        if (!port || !line) return;
        const session = ++this.session;                    // the old line is not heard any more
        this.conn = undefined;
        this.line = undefined;
        try {
            await within(3000, Promise.resolve(line.close()).then(() =>
                this.session === session ? this.openLine(port) : undefined));    // else disconnected or connected again
            if (gate !== undefined && this.line) await this.once("done", 2000, conn => sendCounter(conn, true, gate));
        } catch (e) {
            if (this.port === port) this.drop(e as Error);
        }
    }

    disconnect(): Promise<void> {
        const line = this.line, was = this.connected;
        this.session++;
        this.port = undefined;
        this.conn = undefined;
        this.line = undefined;
        this.connected = false;
        this.stale = false;
        this.streaming = undefined;
        this.waiting?.fail(new Fault("disconnected"));
        const closed = Promise.resolve(line?.close());
        if (was) this.onLink?.(false);
        return closed;
    }

    // ------------------------------------------------------------------------------------ the replies

    /** @internal */ take(kind: Waiting["kind"], id: number, value: unknown): void {
        const w = this.waiting;
        if (w && w.kind === kind && (w.id === 0 || w.id === id)) w.take(value);
    }
    /** @internal */ refused(id: number, code: number): void {
        const w = this.waiting;
        if (id !== 0 && id === this.cut) return;           // the run that cancel() stopped, known to the program
        if (w && (id === 0 || w.id === id)) w.fail(new Refused(code));
        else this.onFailure?.(new Refused(code));
    }
    /** @internal */ onInfo(p: Console.Device_.Info): void {
        const uid = p.uid ? [...p.uid].map(w => w.toString(16).padStart(8, "0")).join("") : "";
        this.info = { major: p.major, minor: p.minor, patch: p.patch, uid, hse_hz: p.hse_hz, vdda_mv: p.vdda_mv };
        this.take("info", 0, this.info);
    }
    /** @internal */ onCalibration(p: Console.Calibration): void {
        const c = {} as CalibrationData;
        for (const name of CAL_FIELDS) c[name] = Array.from((p as unknown as Record<string, Float32Array | undefined>)["raw_" + name] ?? [0, 0, 0]);
        this.calibration = c;
        this.take("calibration", 0, c);
    }

    /** One command and the wait for its reply, after the commands before it. */
    private ask<T>(kind: Waiting["kind"], timeout_ms: number, send: (conn: Usb, id: number) => boolean): Promise<T> {
        const stops = this.stops;
        const start = () => stops !== this.stops && measures(kind)
            ? Promise.reject<T>(new Cancelled()) : this.once<T>(kind, timeout_ms, send);
        const run = () => this.stale ? this.renew().then(start) : start();
        const next = this.tail.then(run, run);
        this.tail = next.catch(() => { });
        return next;
    }

    /** The command and its reply, at once: the caller sees that no other one is under way. */
    private once<T>(kind: Waiting["kind"], timeout_ms: number, send: (conn: Usb, id: number) => boolean): Promise<T> {
        return new Promise<T>((resolve, reject) => {
            if (!this.conn) return reject(new Fault("notConnected"));
            const id = measures(kind) ? (this.id = this.id % 0xFFFF + 1) : 0;
            const timer = setTimeout(() => done(() => {
                this.stale = true;
                reject(new Fault("noAnswer"));
            }), timeout_ms);
            const done = (end: () => void) => {
                clearTimeout(timer);
                if (this.waiting === mine) this.waiting = undefined;
                end();
            };
            const mine: Waiting = { id, kind, take: v => done(() => resolve(v as T)), fail: e => done(() => reject(e)) };
            this.waiting = mine;
            const offer = () => {
                if (this.waiting !== mine || !this.conn) return;
                if (!send(this.conn, id)) setTimeout(offer, 5);     // the send queue is full
            };
            offer();
        });
    }

    // ------------------------------------------------------------------------------------ the commands

    async getState(): Promise<void> {
        // the calibration comes after the information
        await this.ask<CalibrationData>("calibration", 2000, conn => Usb_Actor0.Start.send_Console_GetState(conn));
    }

    /** The arrays of the reply are the program's to keep. */
    probeRun(steps: Step[]): Promise<Codes> {
        // more steps than the protocol carries cannot be written; a command without steps the instrument refuses itself
        if (steps.length > MAX_STEPS) return Promise.reject(new Fault("tooManySteps", steps.length, MAX_STEPS));
        let ms = 0;
        for (const s of steps) ms += s.settle_us / 1000 + s.averages * 0.02;
        return this.ask<Codes>("readings", 3000 + ms * 2, (conn, id) => {
            const { probe: p, steps: pool } = this.packs;
            p.id = id;
            const list = p.steps ?? (p.steps = []);
            list.length = steps.length;
            for (let i = 0; i < steps.length; i++) {
                const s = steps[i];
                let to = pool[i];
                if (!to) (to = pool[i] = new Console.Step()).pins = new Console.Pins();
                fill(to.pins, s.drive);
                to.settle_us = Math.round(s.settle_us);
                to.averages = s.averages;
                to.sample = s.sample;
                to.buffered = s.buffered;
                list[i] = to;
            }
            return Usb_Actor0.Start.send_Console_ProbeRun(p, conn);
        });
    }

    transient(r: Record_): Promise<Transient> {
        const ms = r.repeats * (r.settle_us / 1000 + r.period_ticks * r.points / (TIMER_HZ / 1000));
        return this.ask<Transient>("record", 4000 + ms * 1.5, (conn, id) => {
            const { record: p, before, after, back } = this.packs;
            p.id = id;
            p.before = fill(before, r.before);
            p.after = fill(after, r.after);
            p.back = r.back ? fill(back, r.back) : undefined;
            p.settle_us = Math.round(r.settle_us);
            p.sample = r.sample;
            p.buffered = r.buffered;
            p.period_ticks = Math.round(r.period_ticks);
            p.delay_ticks = Math.round(r.delay_ticks);
            p.pre = r.pre;
            p.back_at = r.back_at;
            p.points = r.points;
            p.repeats = r.repeats;
            return Usb_Actor0.Start.send_Console_TransientRun(p, conn);
        });
    }

    discharge(): Promise<{ mv: number[]; took_ms: number }> {
        return this.ask("discharged", 16000, (conn, id) => Usb_Actor0.Start.send_Console_Discharge(Console.Console_.Discharge.New.of(id), conn));
    }

    /**
     * Stops a measurement: the run or record under way and those waiting for their turn end with Cancelled - so a
     * measurement of several commands ( identify, inductance ) ends with it too - and the probes are discharged.
     */
    cancel(): Promise<{ mv: number[]; took_ms: number }> {
        this.stops++;
        const run = this.waiting;
        if (run && measures(run.kind)) {
            this.cut = run.id;
            run.fail(new Cancelled());
        }
        return this.discharge();                           // Discharge stops the run of the instrument
    }

    async counter(on: boolean, gate_ms = 200): Promise<void> {
        if (!on) this.streaming = undefined;
        await this.ask("done", 2000, conn => sendCounter(conn, on, gate_ms));
        if (on) this.streaming = gate_ms;
    }

    /**
     * The instrument answers with the calibration as it has it now, then with Done, or with Problem when the flash did
     * not take it: the call ends with the latter two.
     */
    async writeCalibration(c: CalibrationData): Promise<void> {
        await this.ask("done", 3000, conn => {
            const p = new Console.Calibration();
            const fields = p as unknown as Record<string, Float32Array>;
            for (const name of CAL_FIELDS) fields["raw_" + name] = Float32Array.from(c[name]);
            return Usb_Actor0.Start.send_Calibration(p, conn);
        });
    }

    restart(): void { this.unanswered(conn => Usb_Actor0.Start.send_Console_Restart(conn)); }
    /** Into the bootloader of the ROM, for a new firmware. */
    bootloader(): void { this.unanswered(conn => Usb_Actor0.Start.send_Console_Bootloader(conn)); }

    /** A command without a reply goes past the ones that wait, unless the line has to be opened anew first. */
    private unanswered(send: (conn: Usb) => unknown): void {
        const now = () => { if (this.conn) send(this.conn); };
        if (!this.stale) return now();
        this.tail = this.tail.then(() => this.stale ? this.renew() : undefined).then(now).catch(() => { });
    }
}
