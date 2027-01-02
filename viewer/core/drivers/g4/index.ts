// The STM32G474 and the STM32G431 as the screen sees them ( device.ts ): scope.ts speaks their packs and gives codes,
// here they become volts, the panel becomes what the sampling is told ( plan.ts ), a capture becomes the common pack.

import Viewer from "../../../../common/typescript/protocol/Viewer/gen/Viewer";
import Usb474 from "../../../../common/typescript/protocol/Viewer/gen/STM32G474Link/Connection";
import Usb474_Actor0 from "../../../../common/typescript/protocol/Viewer/gen/STM32G474Link/Actor0";
import { instrumentOf, type Instrument } from "../../../../common/typescript/core/instrument.ts";
import { bitsOf } from "../../panel.ts";
import { profileOf } from "../../profile.ts";
import { Rooms } from "../../link.ts";
import { block, lines as packedLines, slot } from "../../capture.ts";
import { COLUMNS, UNITS_PER_DIV, type Device, type Driver, type Events, type Frame, type GeneratorProfile, type GeneratorState, type Piece, type Port, type Profile, type Settings, type Stream, type Told } from "../../device.ts";
import { bestPlace, channelTo, overlaid, placed, placeOfRange, replaced, timeTo, triggerTo, type Placing } from "../../follow.ts";
import { BoardFollow, type TimeBase } from "./board.ts";
import {
    Scope, G431_LINK, MAX_RANGES, items16, type Calibration, type Frame as Coded, type Info, type LinkKind, type Own,
    type Samples, type StreamScale, type Taken,
} from "./scope.ts";
import { plan, acquisition, boxcarOf, hysteresisOf } from "./plan.ts";
import type { Chip } from "./chip.ts";
import * as chip431 from "./chip431.ts";
import * as chip474 from "./chip474.ts";

const VDIV_MV = [5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000];
const TDIV_NS = [1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6, 5e6, 1e7, 2e7, 5e7, 1e8, 2e8, 5e8, 1e9];
/** Points of a custom waveform the screen draws. */
const TABLE = 256;
/** The stream rates offered below the fastest. */
const STREAM = [1000, 10_000, 50_000, 100_000, 200_000, 400_000, 600_000, 800_000, 900_000, 2_000_000, 5_000_000, 10_000_000];
const MODES = ["Auto", "Normal", "Single"], EDGES = ["Rising", "Falling"], COUPLINGS = ["AC", "DC"];
const PROBLEM_WORDS = ["Writing to the memory of the instrument failed", "The instrument is busy", "The waveform is too short"];
const probeTenths = (factor: number) => Math.round(factor * 10);
/** Ticks of the time of a capture the program has put together: a step of its grid. */
const STEP = 1000;
/** As the boards start ( their scope.c ): the analog input A1 alone, its trigger level in the middle. */
const FIRST_INPUT = 1, FIRST_HYSTERESIS = 60;
/** The reports of the gains follow the one of the subscription: waited for that long before the page is told ready. */
const GAINS_MS = 500;

function profile(chip: Chip, constants: Instrument): Profile {
    const square: GeneratorProfile = { pin: chip.PINS.square, name: "Square", waveforms: ["Square"], min_hz: 1, max_hz: 85_000_000, min_vpp: 3.3, max_vpp: 3.3, offset: false, duty: true, table: 0 };
    const wave: GeneratorProfile = {
        pin: chip.PINS.wave, name: "Waveform", waveforms: constants.WAVEFORMS ?? [], min_hz: 1, max_hz: 7_000_000,
        min_vpp: 0, max_vpp: 3.3, offset: true, duty: true, duty_shapes: ["Square", "Triangle"], table: TABLE,
    };
    const lineNames = Array.from({ length: 16 }, (_, n) => `D${n}`);
    return profileOf(constants, {
        channels: chip.INPUT_NAMES.map((name, i) => chip.AVAILABLE >>> i & 1 ? name.slice(1) : ""),
        available: chip.AVAILABLE,
        lines: lineNames,
        linesFromAnalog: false,
        vdiv_mv: VDIV_MV,
        tdiv_ns: TDIV_NS,
        couplings: COUPLINGS,
        trigger_modes: MODES,
        slopes: EDGES,
        generators: [square, wave],
        force_trigger: true,
        blocked: chip.takenLines,
        gained: chip.GAIN_INPUTS,
        notes: {
            inputs: "The inputs take 0 … 3.3 V. A finer scale of an input with an amplifier raises its gain inside the chip, and then one converter samples it.",
            lines: "PB0 … PB15, 0 … 3.3 V. A pin taken as an analog input is no digital line.",
            generators: [`A square wave of 0 … 3.3 V on ${chip.PINS.square}.`, `A waveform of 0 … 3.3 V on ${chip.PINS.wave}, up to 500 µA.`],
            instrument: ["Pins joined by wires let more converters take one input in turn. Empty: no wires."],
        },
    });
}

/** Microvolts at the input of one code of an input at a range. */
const uvOf = (info: Info | undefined, c: Calibration | undefined, input: number, range: number): number =>
    c?.raw_uv_per_code[input * MAX_RANGES + range] || (info?.range_mv.array()[range] ?? 3300) * 1000 / 4095;

/** The samples of a capture the program has put together: every input on its grid. */
function gridTaken(f: Coded): Taken {
    const step = Math.max(1, Math.min(STEP, Math.floor(4_000_000_000 / f.rate_hz)));
    const first = Math.round((-f.trigger_index - f.trigger_offset) * step);
    return {
        tick_hz: Math.round(f.rate_hz * step),
        own: bitsOf(f.inputs).map(input => ({ input, first, period: step, codes: items16(f.ch[input])! })),
        logic: f.logic && { pins: f.logic_pins, first, period: step, samples: items16(f.logic)! },
    };
}

class G4Frame implements Frame {
    rate_hz = 0; peak = false; triggerIndex = 0; triggered = false; inputs = 0; lines = 0; boxcar = 1;
    readonly volts: (Float32Array | undefined)[] = [];
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];
    logic: Uint16Array | undefined;
    constructor(private readonly coded: Coded, private readonly info: Info | undefined, private readonly calibration: Calibration | undefined,
        private readonly channelOf: (input: number) => number) { }

    capture(probe: (input: number) => number): Viewer.Capture {
        const f = this.coded, peak = f.acquire === 2 && f.inputs ? 2 : 1, taken = f.taken?.() ?? gridTaken(f);
        const capture = new Viewer.Capture();
        capture.record = f.sequence >>> 0;
        capture.triggered = f.triggered;
        const blocks = capture.blocks_new(taken.own.length);
        taken.own.forEach((own: Own, b) => {
            const nv = uvOf(this.info, this.calibration, own.input, f.range[own.input]) * 1000, zero_q8 = (f.zero[own.input] ?? 0) * 256;
            blocks[b] = block(taken.tick_hz, {
                channel: this.channelOf(own.input), codes: own.codes, nv_per_code: nv, zero_q8, probe_tenths: probeTenths(probe(own.input)),
                first: own.first, period: own.period,
            }, peak, Viewer.SampleFormat.U16, 16);
        });
        const logic = taken.logic;
        if (logic) capture.lines = packedLines(taken.tick_hz, logic.pins, logic.samples, logic.first, logic.period);
        return capture;
    }
}

class G4Stream implements Stream {
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];
    readonly inputs: number[];
    readonly logic: number;
    readonly rate_hz: number;
    constructor(readonly scale: StreamScale, readonly uv: number[], readonly zero: number[], private readonly channelOf: (input: number) => number) {
        this.rate_hz = scale.rate_hz;
        this.inputs = scale.inputs;
        this.logic = scale.inputs.length ? 0 : scale.logic;
        uv.forEach((u, k) => {
            this.step[k] = u / 1e6;
            this.low[k] = -zero[k] * u / 1e6;
            this.high[k] = (4095 - zero[k]) * u / 1e6;
        });
    }

    start(probe: (input: number) => number): Viewer.StreamStart {
        const scale = this.scale, k = scale.inputs.length, width = bitsOf(this.logic).length <= 8 ? 8 : 16; // whole bytes
        const start = new Viewer.StreamStart();
        // the period in whole ticks; a rate that does not divide its clock gets a clock of its own
        const exact = Math.abs(scale.tick_hz / Math.max(1, Math.round(scale.tick_hz / scale.rate_hz)) - scale.rate_hz) <= scale.rate_hz * 1e-7;
        start.tick_hz = exact ? scale.tick_hz : Math.round(scale.rate_hz * STEP);
        start.period = exact ? Math.round(scale.tick_hz / scale.rate_hz) : STEP;
        start.format = scale.bits === 8 || !k ? Viewer.SampleFormat.U8 : Viewer.SampleFormat.U16;
        start.divisor = scale.bits === 8 || !k ? 1 : 16;
        start.lines = this.logic;
        start.width = k ? 0 : width;
        const slots = start.slots_new(k);
        scale.inputs.forEach((input, at) => {
            // 8 bits: the upper byte of a code, the code itself being raw * 16 + 8
            const eight = scale.bits === 8, nv = eight ? this.uv[at] * 16_000 : this.uv[at] * 1000, zero_q8 = eight ? (this.zero[at] - 8) * 16 : this.zero[at] * 256;
            const delay = Math.round((scale.offset_ticks[at] ?? 0) * start.tick_hz / scale.tick_hz);
            slots[at] = slot(this.channelOf(input), Viewer.SlotKind.Value, nv, zero_q8, probeTenths(probe(input)), delay);
        });
        return start;
    }
}

class G4Piece implements Piece {
    readonly volts: Float32Array[] = [];
    logic: Uint16Array | undefined;
    samples: Samples = {};
    get codes(): Uint8Array | undefined {
        const { codes, high } = this.samples;
        if (high) return high.slice();
        if (!codes) return undefined;
        const out = new Uint8Array(2 * codes.length);
        for (let i = 0; i < codes.length; i++) { out[2 * i] = codes[i]; out[2 * i + 1] = codes[i] >> 8; }
        return out;
    }
}

export class G4Device implements Device {
    readonly profile: Profile;
    private readonly scope: Scope;
    private readonly channels: number[];
    private last: Settings | undefined;
    private told = false;
    private late: ReturnType<typeof setTimeout> | undefined;
    /** What the board was last known to have, and whose it is. */
    private readonly atBoard = new BoardFollow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));
    /** The wires the sampling was last planned with. */
    private joined = "";
    /** The noise reject of a board taken as it stood is its own until the trigger is set from this page. */
    private theirNoise = false;
    /** Frames asked for set a stopped instrument running: a page that comes to one stopped by others waits. */
    readonly framesStart = true;
    /** Of the trigger, codes: from the swing the watched input was last seen to have. */
    private hysteresis = 64;
    /** What the instrument was last told of each input. */
    private readonly gains: number[] = [];
    private readonly smoothed: number[] = [];
    private readonly rooms = new Rooms();
    private streamed: G4Stream | undefined;
    private readonly pieces = new G4Piece();
    private readonly listeners: { [E in keyof Events]?: Events[E][] } = {};

    constructor(private readonly chip: Chip, constants: Instrument, link: LinkKind) {
        this.profile = profile(chip, constants);
        this.channels = bitsOf(chip.AVAILABLE);
        this.scope = new Scope(chip, link);
        this.wire();
    }

    // ------------------------------------------------------------------------------------ events

    on<E extends keyof Events>(event: E, listener: Events[E]): () => void {
        const all = this.listeners as { [name: string]: Events[E][] | undefined };
        if (!all[event]?.includes(listener)) all[event] = [...all[event] ?? [], listener];
        return () => { all[event] = all[event]?.filter(l => l !== listener); };
    }
    private emit<E extends keyof Events>(event: E, ...args: Parameters<Events[E]>): void;
    private emit(event: keyof Events, a?: unknown, b?: unknown): void {
        const list = this.listeners[event] as ((a: unknown, b: unknown) => void)[] | undefined;
        if (list) for (let i = 0; i < list.length; i++) list[i](a, b);
    }

    private wire(): void {
        const s = this.scope, state = () => this.emit("state");
        s.on("link", up => {
            if (!up) {
                this.told = this.theirNoise = false;
                this.atBoard.reset();
                clearTimeout(this.late);
                this.late = undefined;
            }
            this.emit("link", up);
        });
        // what the panel is compared with is all of the state: the gains come last
        const ready = () => {
            if (this.told) return;
            clearTimeout(this.late);
            this.late = undefined;
            this.told = true;
            this.emit("ready");
        };
        const gainsTold = () => bitsOf(this.chip.GAIN_INPUTS).every(i => s.vertical[i]);
        s.on("vertical", (input, v) => {
            this.gains[input] = v.input_range;
            this.gainHeard(input, v.input_range);
            if (this.late !== undefined && gainsTold()) ready();
        });
        s.on("failure", why => this.emit("failure", why));
        s.on("subscription", () => {
            if (this.told) return state();
            if (gainsTold()) return ready();
            this.late ??= setTimeout(ready, GAINS_MS);
        });
        s.on("info", state);
        s.on("horizontal", () => { this.settle(); this.timeHeard(); state(); });
        s.on("trigger", t => { this.triggerHeard(t); state(); });
        s.on("generator", state);
        s.on("wave", state);
        s.on("calibration", () => {
            // Of the settings the level alone is a code of the zero and the scale of its input. What this page set is
            // written anew; of what another set, the screen only takes the new meaning
            const p = this.panel, t = s.trigger;
            if (p && t && !t.digital) {
                if (this.atBoard.mine("level")) {
                    const level = this.levelCode(p);
                    if (level !== t.level) this.order({ level });
                } else {
                    const told: Told = {};
                    this.levelTold(told, t.level);
                    this.emit("panel", told);
                }
            }
            state();
        });
        s.on("wiring", () => {
            // wires change how fast the inputs can be taken
            const p = this.panel;
            if (p && this.wires() !== this.joined && this.atBoard.mineTime()) this.sample(p);
            state();
        });
        s.on("frame", f => this.emit("frame", this.frame(f)));
        s.on("stream", scale => {
            const uv = scale.inputs.map((i, k) => uvOf(s.info, s.calibration, i, scale.range[k]));
            const zero = scale.inputs.map(i => s.calibration?.zero[i] ?? 0);
            this.streamed = new G4Stream(scale, uv, zero, i => this.channelOf(i));
            this.emit("stream", this.streamed);
        });
        s.on("samples", (samples, first) => this.piece(samples, first));
        s.on("lost", (count, first) => this.emit("lost", count, first));
        s.on("problem", code => this.emit("problem", PROBLEM_WORDS[code] ?? `Problem ${code}`));
    }

    private channelOf(input: number): number { return Math.max(0, this.channels.indexOf(input)); }

    // ------------------------------------------------------------------------------------ what others set

    /** The panel of the page, once it is what the board is compared with. */
    private get panel(): Settings | undefined { return this.told ? this.last : undefined; }

    private gainHeard(input: number, gain: number): void {
        const p = this.panel;
        if (p && this.chip.GAIN_INPUTS >>> input & 1) this.atBoard.has(`gain${input}`, gain, told => {
            const patch = this.channelTold(overlaid(p, told), input);
            if (patch) channelTo(told, input, patch);
        });
    }

    private timeHeard(): void {
        const p = this.panel;
        // ( nothing finer than the board takes is put together of a time base another set )
        if (p && this.scope.horizontal) this.atBoard.hasTime(this.timeTold(p), () => {
            this.planned = undefined;
            this.scope.leaveRate();
        });
    }

    private triggerHeard(t: NonNullable<Scope["trigger"]>): void {
        if (!this.panel) return;
        const a = this.atBoard;
        a.has("mode", t.mode, told => triggerTo(told, { triggerMode: this.modeTold(t.mode) }));
        a.has("source", t.source, told => triggerTo(told, { source: t.source }));
        a.has("digital", t.digital, told => triggerTo(told, { digital: t.digital }));
        a.has("edge", t.edge, told => triggerTo(told, { edge: t.edge }));
        a.has("level", t.level, told => this.levelTold(told, t.level));
        a.has("logic_bit", t.logic_bit, told => this.lineTold(told, t.logic_bit));
        a.has("noise", t.hysteresis, () => {
            this.hysteresis = t.hysteresis;
            this.theirNoise = true;
        });
    }

    /** The watched logic line: one the screen does not show is taken to it, for the screen to keep it ( settle ). */
    private lineTold(told: Told, bit: number): void {
        triggerTo(told, { logicBit: bit });
        const s = overlaid(this.last!, told);
        if (s.digital && s.lines) timeTo(told, { lines: s.lines | 1 << bit });
    }

    private modeTold(mode: number): number { return Math.max(0, this.profile.trigger_modes.indexOf(MODES[mode])); }

    /** What the trigger level code of the board means for the screen: nothing while a logic line is watched. */
    private levelTold(told: Told, code: number): void {
        const s = overlaid(this.last!, told), i = s.source;
        if (!s.digital) triggerTo(told, { level: (code - this.zero(i)) * this.uv(i, this.gains[i] ?? 0) / 1e6 });
    }

    /** The V/div of the screen for the gain the board has at an input. */
    private channelTold(s: Settings, input: number): { voltsDiv: number } | undefined {
        const gain = this.gains[input], now = s.channel[input].voltsDiv;
        if (gain === undefined || !this.scope.info) return undefined;
        const voltsDiv = placeOfRange(this.profile.vdiv_mv.length, now, gain,
            v => this.range({ ...s, channel: s.channel.map((o, j) => j === input ? { ...o, voltsDiv: v } : o) }, input)) ?? now;
        return { voltsDiv };
    }

    /** The time base the board stands at, as the screen writes it. What the panel `s` asks for already is left as it
        is there: a board tells the rate and the length it makes, not those it was asked. */
    private timeTold(s: Settings): TimeBase {
        const h = this.scope.horizontal!, stood = { ...s, inputs: h.inputs, lines: h.logic };
        const timeDiv = this.atBoard.placeOf(h) ?? bestPlace(this.profile.tdiv_ns.length, s.timeDiv, i => {
            const made = this.made({ ...stood, timeDiv: i });
            return Math.abs(Math.log(made.rate_hz / h.rate_hz)) + Math.abs(Math.log(made.length / h.length));
        });
        let position = s.position; // the place of the trigger is told as it was sent
        const screen = 10 * this.profile.tdiv_ns[timeDiv] * 1e-9;
        // what was sent: the permille of the record asked, or that of the record the board takes ( settle )
        if (timeDiv !== s.timeDiv || h.pretrigger_permille !== this.made({ ...stood, timeDiv }).pretrigger_permille
            && Math.abs(h.pretrigger_permille - placed(s.position, screen, h.rate_hz, h.length)) > 1) {
            const across = h.rate_hz * screen;
            position = Math.min(COLUMNS - 1, Math.max(0, Math.round(h.pretrigger_permille / 1000 * h.length / across * COLUMNS)));
        }
        const smoothed = bitsOf(h.inputs).some(i => s.channel[i]?.smoothing);
        const name = h.acquire === 2 ? "Peak" : h.acquire === 1 && !smoothed ? "Average" : "Sample";
        const acquire = h.acquire === acquisition(stood, this.profile.acquires[s.acquire]) ? s.acquire
            : Math.max(0, this.profile.acquires.indexOf(name));
        return { inputs: h.inputs, lines: h.logic, timeDiv, position, acquire };
    }

    /** What the board makes of the plan of `s` with the gains it has: no converter is faster than its top ( beyond
        that ets.ts puts captures together ). */
    private made(s: Settings) {
        let gained = 0;
        for (const i of bitsOf(s.inputs)) if (this.gains[i]) gained |= 1 << i;
        const joined = this.scope.wiring?.joined ?? [];
        const p = plan(this.chip, s, this.profile.tdiv_ns[s.timeDiv], this.profile.acquires[s.acquire], { gained, joined });
        return { ...p, rate_hz: Math.min(p.rate_hz, this.chip.topRate(s.inputs, gained, s.inputs ? 3 : 2, joined)) };
    }

    private frame(f: Coded): Frame {
        const s = this.scope, peak = f.acquire === 2, out = new G4Frame(f, s.info, s.calibration, i => this.channelOf(i));
        out.rate_hz = f.rate_hz * (peak ? 2 : 1);
        out.peak = peak;
        out.triggerIndex = f.trigger_index * (peak ? 2 : 1);
        out.triggered = f.triggered;
        out.boxcar = boxcarOf(f.acquire, f.inputs, f.rate_hz);
        this.rooms.next();
        for (const i of bitsOf(f.inputs)) {
            const codes = items16(f.ch[i]);
            if (!codes) continue;
            out.inputs |= 1 << i;
            const uv = uvOf(s.info, s.calibration, i, f.range[i]), zero = f.zero[i] ?? 0;
            const volts = out.volts[i] = this.rooms.of(i, codes.length), step = uv / 1e6 / 16, z = zero * 16;
            for (let k = 0; k < codes.length; k++) volts[k] = (codes[k] - z) * step;
            out.step[i] = uv / 1e6;
            out.low[i] = -zero * uv / 1e6;
            out.high[i] = (4095 - zero) * uv / 1e6;
        }
        out.lines = f.logic_pins;
        const logic = items16(f.logic);
        if (logic && peak && f.inputs) {          // each instant of the inputs is two samples
            const twice = new Uint16Array(2 * logic.length);
            for (let i = 0; i < logic.length; i++) twice[2 * i] = twice[2 * i + 1] = logic[i];
            out.logic = twice;
        } else out.logic = logic?.slice();
        return out;
    }

    private piece(samples: Samples, first: number): void {
        const stream = this.streamed;
        if (!stream?.rate_hz) return;
        const p = this.pieces, k = stream.inputs.length;
        p.samples = samples;
        p.logic = samples.logic;
        const source = samples.codes ?? samples.high;
        this.rooms.next();
        for (let e = 0; e < k && source; e++) {
            const n = Math.floor((source.length - e + k - 1) / k), volts = this.rooms.of(e, n), zero = stream.zero[e], step = stream.step[e];
            if (samples.codes) for (let i = 0, at = e, z = zero * 16, st = step / 16; i < n; i++, at += k) volts[i] = (source[at] - z) * st;
            else for (let i = 0, at = e; i < n; i++, at += k) volts[i] = (source[at] * 16 + 8 - zero) * step;
            p.volts[e] = volts;
        }
        p.volts.length = k;
        this.emit("piece", p, first);
    }

    // ------------------------------------------------------------------------------------ the link

    get connected(): boolean { return this.scope.connected; }
    connect(port: Port): Promise<void> { return this.scope.connect(port); }
    disconnect(): void { this.scope.disconnect(); }
    keep(): void { this.rooms.keep(); this.scope.keep(); }

    // ------------------------------------------------------------------------------------ the panel

    /** The highest gain at which the input still reaches the top of the screen; 0 where no amplifier is. */
    private range(s: Settings, input: number): number {
        const c = s.channel[input], list = this.scope.info?.range_mv;
        const top = (4 - c.offset / UNITS_PER_DIV) * this.profile.vdiv_mv[c.voltsDiv]; // millivolts at the input
        if (!list || !(this.chip.GAIN_INPUTS >>> input & 1) || top <= 0) return 0;
        let best = 0;
        for (let i = 1; i < list.size; i++) if (list.array()[i] >= top) best = i; // the ranges go from wide to narrow
        return best;
    }

    private zero(input: number): number { return this.scope.calibration?.zero[input] ?? 0; }
    private uv(input: number, range: number): number { return uvOf(this.scope.info, this.scope.calibration, input, range); }

    private planned: { rate_hz: number; length: number } | undefined;
    /** The order of the time base whose place of the trigger is not yet checked against the record taken. */
    private placing: Placing | undefined;
    private plan(s: Settings) {
        let gained = 0;
        for (const i of bitsOf(s.inputs)) if (this.range(s, i)) gained |= 1 << i;
        return plan(this.chip, s, this.profile.tdiv_ns[s.timeDiv], this.profile.acquires[s.acquire], { gained, joined: this.scope.wiring?.joined ?? [] });
    }

    /** The trigger level as the code the instrument compares with. */
    private levelCode(s: Settings): number {
        const i = s.source, code = s.level * 1e6 / this.uv(i, this.range(s, i)) + this.zero(i);
        return Math.min(4095, Math.max(0, Math.round(code)));
    }

    levelSpan(s: Settings): [number, number] {
        const i = s.source, uv = this.uv(i, this.range(s, i)), zero = this.zero(i);
        return [-zero * uv / 1e6, (4095 - zero) * uv / 1e6];
    }

    private sendTrigger(s: Settings, running?: boolean, mode = false): void {
        const trigger = {
            ...(mode ? { mode: Math.max(0, MODES.indexOf(this.profile.trigger_modes[s.triggerMode])) } : {}), source: s.source, digital: s.digital,
            edge: s.edge, level: this.levelCode(s), hysteresis: this.hysteresis, logic_bit: s.logicBit, ...(running === undefined ? {} : { running }),
        };
        this.order(trigger);
        if (running !== undefined && this.scope.trigger) this.scope.trigger.running = running; // shows at once
    }

    /** Every order to the trigger: what it says is this page's from now on. */
    private order(patch: Parameters<Scope["setTrigger"]>[0]): void {
        const a = this.atBoard;
        for (const key of ["mode", "source", "digital", "edge", "level", "logic_bit"] as const) {
            const value = patch[key];
            if (value !== undefined) a.sent(key, value);
        }
        if (patch.hysteresis !== undefined) a.sent("noise", patch.hysteresis);
        this.scope.setTrigger(patch);
    }

    private wires(): string { return String(this.scope.wiring?.joined ?? []); }

    /** The sampling the panel asks for, sent to the board. */
    private sample(s: Settings): void {
        this.joined = this.wires();
        this.atBoard.sentTime(s);
        const order = this.planned = this.plan(s);
        this.placing = { position: s.position, screen: 10 * this.profile.tdiv_ns[s.timeDiv] * 1e-9, rate: this.made(s).rate_hz, permille: order.pretrigger_permille };
        this.scope.setHorizontal(order);
    }

    /** The trigger put where the panel has it in the record the board said it takes ( follow.ts ). */
    private settle(): void {
        const p = this.placing, h = this.scope.horizontal;
        const next = p && h ? replaced(p, h.rate_hz, h.length, h.pretrigger_permille) : "other";
        if (!p || next === "other") return;
        if (next === "settled") { this.placing = undefined; return; }
        p.permille = next;
        this.scope.setHorizontal({ pretrigger_permille: next });
    }

    private vertical(s: Settings, input: number): void {
        this.gains[input] = this.range(s, input);
        this.atBoard.sent(`gain${input}`, this.gains[input]);
        this.scope.setVertical(input, { input_range: this.gains[input], offset: this.zero(input) });
    }

    /** The instrument stands as it starts: sampling, trigger and gains as at power up. A board says no more of who has
        used it: settings anybody has made differ from those, or lose nothing to being made again. */
    get fresh(): boolean {
        const h = this.scope.horizontal, t = this.scope.trigger;
        return !!h && h.inputs === 1 << FIRST_INPUT && !h.logic && Math.abs(h.rate_hz / 1e6 - 1) < 0.03 && h.length === 2000
            && h.pretrigger_permille === 500 && h.acquire === 0 && !h.overclock
            && !!t && t.mode === 0 && t.source === FIRST_INPUT && !t.digital && t.edge === 0 && t.level === 2048
            && t.hysteresis === FIRST_HYSTERESIS && !t.logic_bit && t.running
            && bitsOf(this.chip.GAIN_INPUTS).every(i => this.scope.vertical[i]?.input_range === 0);
    }

    /** A board that is not as it starts has been set since power up. */
    readonly standing = { set: true };

    /** The screen takes what the instrument has: somebody set it. Nothing is sent. */
    adopt(s: Settings): void {
        this.last = s;
        this.theirNoise = true;
        this.planned = undefined;
        this.placing = undefined;
        const h = this.scope.horizontal, t = this.scope.trigger;
        if (!h || !t) return;
        const told: Told = { channels: [], trigger: {} };
        for (const i of bitsOf(this.chip.GAIN_INPUTS)) {
            const gain = this.scope.vertical[i]?.input_range;
            if (gain === undefined) continue;
            this.gains[i] = gain;
            this.atBoard.took(`gain${i}`, gain);
            const patch = this.channelTold(s, i);
            if (patch && patch.voltsDiv !== s.channel[i].voltsDiv) told.channels![i] = patch;
        }
        const time = this.timeTold(s);
        told.time = time;
        this.joined = this.wires();
        this.atBoard.tookTime(time);
        const trigger = told.trigger!;
        trigger.digital = t.digital;
        if (!t.digital) trigger.source = t.source;
        trigger.edge = t.edge;
        trigger.triggerMode = this.modeTold(t.mode);
        this.lineTold(told, t.logic_bit);
        const i = t.digital ? s.source : t.source;
        trigger.level = (t.level - this.zero(i)) * this.uv(i, this.gains[i] ?? 0) / 1e6;
        this.hysteresis = t.hysteresis;
        for (const key of ["mode", "source", "digital", "edge", "level", "logic_bit"] as const) this.atBoard.took(key, t[key]);
        this.atBoard.took("noise", t.hysteresis);
        s.channel.forEach((c, k) => this.smoothed[k] = c.smoothing);
        this.emit("panel", told);
    }

    push(s: Settings, running: boolean): void {
        this.last = s;
        this.theirNoise = false;
        for (const i of bitsOf(this.chip.GAIN_INPUTS)) this.vertical(s, i);
        s.channel.forEach((c, i) => this.smoothed[i] = c.smoothing);
        this.sample(s);
        this.sendTrigger(s, running, true);
    }

    time(s: Settings): void {
        this.last = s;
        this.sample(s);
    }

    channel(s: Settings, input: number): void {
        this.last = s;
        const gain = this.range(s, input) !== (this.gains[input] ?? 0), smoothing = this.smoothed[input] !== s.channel[input].smoothing;
        this.smoothed[input] = s.channel[input].smoothing;
        if (gain) this.vertical(s, input);
        // a gain leaves one converter: the sampling is planned again
        if (gain || smoothing) this.sample(s);
        if (gain && input === s.source) this.order({ level: this.levelCode(s) });
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.last = s;
        this.theirNoise = false;
        this.sendTrigger(s, o.running, o.mode);
    }

    follow(_input: number, swing_v: number): void {
        const s = this.last;
        if (!s || this.theirNoise) return;
        const next = hysteresisOf(swing_v * 1e6 / this.uv(s.source, this.range(s, s.source)));
        if (Math.abs(next - this.hysteresis) <= this.hysteresis / 4) return;
        this.hysteresis = next;
        this.order({ hysteresis: next });
    }

    forceTrigger(): void { this.scope.forceTrigger(); }

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void { this.scope.subscribe(want); }
    get running(): boolean | undefined { return this.scope.trigger?.running; }
    get stream_hz(): number { return this.scope.subscription?.stream_hz ?? 0; }

    streamRates(s: Settings): { hz: number; eight: boolean; gaps?: boolean }[] {
        const n = bitsOf(s.inputs).length, overclock = this.scope.horizontal?.overclock ?? 0;
        const top = this.chip.streamTop(s.inputs, overclock), logic = this.chip.streamLogic(bitsOf(this.scope.horizontal?.logic ?? 0).length);
        return [...STREAM.filter(hz => hz < top), top].map(hz => ({
            hz, eight: !!n && hz * n > this.chip.STREAM_16, gaps: n ? hz * n > this.chip.STREAM_8 : hz > logic,
        }));
    }

    /** What was asked last: the instrument tells it back later, and whoever waits for a capture compares with it at once. */
    get record(): { rate_hz: number; length: number } | undefined {
        const h = this.planned ?? this.scope.horizontal;
        return h && { rate_hz: h.rate_hz, length: h.length };
    }

    // ------------------------------------------------------------------------------------ generators

    private vdda(): number { return (this.scope.info?.vdda_mv || 3300) / 1000; }

    generator(output: number): GeneratorState | undefined {
        const s = this.scope;
        if (output === 0) {
            const g = s.generator;
            return g && { on: g.on, waveform: 0, frequency_hz: g.frequency_hz, actual_hz: s.actual_mhz ? s.actual_mhz / 1000 : undefined, amplitude_v: 3.3, offset_v: 1.65, duty: g.duty_permille / 1000 };
        }
        const w = s.wave;
        return w && {
            on: w.on, waveform: w.shape, frequency_hz: w.frequency_hz, actual_hz: s.wave_mhz ? s.wave_mhz / 1000 : undefined,
            amplitude_v: w.amplitude / 4095 * this.vdda(), offset_v: w.offset / 4095 * this.vdda(), duty: w.duty_permille / 1000,
        };
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        const s = this.scope, code = (v: number) => Math.min(4095, Math.max(0, Math.round(v / this.vdda() * 4095)));
        const common = {
            ...(want.on === undefined ? {} : { on: want.on }), ...(want.frequency_hz === undefined ? {} : { frequency_hz: want.frequency_hz }),
            ...(want.duty === undefined ? {} : { duty_permille: Math.round(want.duty * 1000) }),
        };
        if (output === 0) {
            if (s.generator) s.generator = { ...s.generator, ...common };
            s.setGenerator(common);
        } else {
            const patch = {
                ...common, ...(want.waveform === undefined ? {} : { shape: want.waveform }),
                ...(want.amplitude_v === undefined ? {} : { amplitude: code(want.amplitude_v) }), ...(want.offset_v === undefined ? {} : { offset: code(want.offset_v) }),
            };
            if (s.wave) s.wave = { ...s.wave, ...patch };
            s.setWave(patch);
        }
    }

    setTable(output: number, values: ArrayLike<number>): void {
        if (output === 1) this.scope.setWaveTable(Uint16Array.from(values, v => Math.round(v * 4095)));
    }

    setMeter(): void { }

    // ------------------------------------------------------------------------------------ the instrument

    restart(): void { this.scope.restart(); }
    bootloader(): void { this.scope.bootloader(); }
    get wiring() {
        return { joined: (): readonly number[] => this.scope.wiring?.joined ?? [], set: (groups: readonly number[]) => this.scope.setWiring(groups) };
    }
    get serial(): string | undefined {
        const uid = this.scope.info?.uid;
        return uid && Array.from(uid, w => w.toString(16).padStart(8, "0")).join("");
    }
    get firmware(): string | undefined {
        const i = this.scope.info;
        return i && `${i.major}.${i.minor}.${i.patch}`;
    }
    info(): string[] {
        const i = this.scope.info;
        return i ? [`${(i.hse_hz / 1e6).toFixed(i.hse_hz % 1e6 ? 3 : 0)} MHz`, `${(i.vdda_mv / 1000).toFixed(3)} V`] : [];
    }
}

// the two links are generated alike, packs and senders; the types of their connections differ in name only
const G474_LINK = { Link: Usb474, api: Usb474_Actor0.Start } as unknown as LinkKind;
const G431 = new G431_LINK.Link().id, G474 = new Usb474().id;

export const driver: Driver = {
    links: [G431, G474],
    create: link => link === G474
        ? new G4Device(chip474, instrumentOf(G474)!, G474_LINK)
        : new G4Device(chip431, instrumentOf(G431)!, G431_LINK),
    usb: [{ vendorId: 0x1209, productId: 0x0006, link: G431 }, { vendorId: 0x1209, productId: 0x0002, link: G474 }],
};
