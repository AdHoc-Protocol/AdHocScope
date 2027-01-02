// Captures and the stream of an instrument that sends the codes of a 12 bit converter in sixteenths: volts for the
// screen, the common packs for a file. Shared by the drivers of such instruments ( f103.ts, dso150.ts ).

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import { bitsOf } from "../panel.ts";
import { block, lines as packedLines, slot } from "../capture.ts";
import type { Rooms } from "../link.ts";
import type { Frame, Piece, Stream } from "../device.ts";

/** Whole ticks of a rate: a thousand an instant, fewer where the clock would not fit 32 bits. */
const gridOf = (rate_hz: number): { tick_hz: number; period: number } => {
    const period = Math.max(1, Math.min(1000, Math.floor(4e9 / rate_hz)));
    return { period, tick_hz: Math.round(rate_hz * period) };
};

/** The trigger hysteresis, codes, after the DSO-510: an eighth of the swing - but no less than a quarter of it, held
    between 16 and 64 codes. */
export const hysteresisOf = (swingCodes: number): number =>
    Math.min(4095, Math.round(Math.max(swingCodes / 8, Math.min(64, Math.max(16, swingCodes / 4)))));

interface Taken { input: number; codes: Uint16Array; uv: number; zero: number }

export class CodedFrame implements Frame {
    readonly rate_hz: number;
    readonly triggerIndex: number;
    boxcar = 1;
    inputs = 0;
    lines = 0;
    readonly volts: (Float32Array | undefined)[] = [];
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];
    logic: Uint16Array | undefined;
    private readonly taken: Taken[] = [];

    /** `record` - the number of the capture; `rate` - instants a second; `trigger` - the instant of the trigger point. */
    constructor(private readonly record: number, rate: number, private readonly trigger: number, readonly peak: boolean, readonly triggered: boolean) {
        this.rate_hz = peak ? rate * 2 : rate;
        this.triggerIndex = peak ? trigger * 2 : trigger;
    }

    /** An analog input: `codes` in sixteenths, `uv` microvolts of a code, `zero` the code of 0 V. */
    add(rooms: Rooms, input: number, codes: Uint16Array, uv: number, zero: number): void {
        const volts = rooms.of(input, codes.length), step = uv / 1e6 / 16, z = zero * 16;
        for (let i = 0; i < codes.length; i++) volts[i] = (codes[i] - z) * step;
        this.volts[input] = volts;
        this.inputs |= 1 << input;
        this.step[input] = uv / 1e6;
        this.low[input] = -zero * uv / 1e6;
        this.high[input] = (4095 - zero) * uv / 1e6;
        this.taken.push({ input, codes, uv, zero });
    }

    /** The logic lines, a state for each sample of the arrays. */
    digital(states: Uint16Array, lines: number): void {
        this.logic = states;
        this.lines = lines;
    }

    capture(probe: (input: number) => number): Viewer.Capture {
        const peak = this.peak ? 2 : 1, { tick_hz, period } = gridOf(this.rate_hz / peak), first = -this.trigger * period;
        const capture = new Viewer.Capture();
        capture.record = this.record >>> 0;
        capture.triggered = this.triggered;
        const blocks = capture.blocks_new(this.taken.length);
        this.taken.forEach((t, b) => blocks[b] = block(tick_hz, {
            channel: t.input, codes: t.codes, nv_per_code: t.uv * 1000, zero_q8: t.zero * 256,
            probe_tenths: Math.round(probe(t.input) * 10), first, period,
        }, peak, Viewer.SampleFormat.U16, 16));
        const logic = this.logic;
        if (logic) capture.lines = packedLines(tick_hz, this.lines,
            peak === 1 ? logic : logic.filter((_, i) => i & 1), first, period); // the lines are of the instants
        return capture;
    }
}

export class CodedStream implements Stream {
    readonly step: number[] = [];
    readonly low: number[] = [];
    readonly high: number[] = [];

    /** `uv`, `zero` - by place in `inputs`; `eight` - the values are the upper 8 bits of a code. */
    constructor(readonly rate_hz: number, readonly inputs: number[], readonly logic: number,
        private readonly uv: number[], readonly zero: number[], readonly eight: boolean) {
        uv.forEach((u, k) => {
            this.step[k] = u / 1e6;
            this.low[k] = -zero[k] * u / 1e6;
            this.high[k] = (4095 - zero[k]) * u / 1e6;
        });
    }

    start(probe: (input: number) => number): Viewer.StreamStart {
        const start = new Viewer.StreamStart(), grid = gridOf(this.rate_hz || 1), bytes = this.eight || !this.inputs.length;
        start.tick_hz = grid.tick_hz;
        start.period = grid.period;
        start.format = bytes ? Viewer.SampleFormat.U8 : Viewer.SampleFormat.U16;
        start.divisor = bytes ? 1 : 16;
        start.lines = this.logic;
        const n = bitsOf(this.logic).length;          // a piece of the lines alone is of whole bytes
        start.width = n > 4 ? 8 : n > 2 ? 4 : n;
        const slots = start.slots_new(this.inputs.length);
        this.inputs.forEach((input, k) => {
            // 8 bits: the upper byte of a code, the code itself being raw * 16 + 8
            const nv = this.uv[k] * (this.eight ? 16_000 : 1000), zero_q8 = this.eight ? (this.zero[k] - 8) * 16 : this.zero[k] * 256;
            slots[k] = slot(input, Viewer.SlotKind.Value, nv, zero_q8, Math.round(probe(input) * 10));
        });
        return start;
    }
}

export class CodedPiece implements Piece {
    readonly volts: Float32Array[] = [];
    logic: Uint16Array | undefined;
    private raw: Uint16Array | Uint8Array | undefined;
    private readonly arrays: Float32Array[] = [];
    private states = new Uint16Array(1024);

    /** StreamData.codes: the bytes of the values as they came, the low one of a 16 bit value first. */
    get codes(): Uint8Array | undefined {
        const raw = this.raw;
        return raw && new Uint8Array(raw.buffer, raw.byteOffset, raw.byteLength);
    }

    /** The states of `n` instants, to be filled. */
    room(n: number): Uint16Array {
        if (this.states.length < n) this.states = new Uint16Array(2 * n);
        return this.states.subarray(0, n);
    }

    /** `raw` - the values of the inputs of `stream` in turn, sixteenths or upper bytes. Returns the instants. */
    take(stream: CodedStream, raw: Uint16Array | Uint8Array): number {
        const k = stream.inputs.length, n = k ? Math.floor(raw.length / k) : 0;
        for (let e = 0; e < k; e++) {
            let array = this.arrays[e];
            if (!array || array.length < n) array = this.arrays[e] = new Float32Array(Math.max(n, 1024));
            const volts = this.volts[e] = array.subarray(0, n), zero = stream.zero[e], step = stream.step[e];
            if (raw instanceof Uint16Array) for (let i = 0, at = e, z = zero * 16, s = step / 16; i < n; i++, at += k) volts[i] = (raw[at] - z) * s;
            else for (let i = 0, at = e; i < n; i++, at += k) volts[i] = (raw[at] * 16 + 8 - zero) * step;
        }
        this.volts.length = k;
        this.raw = k ? raw.subarray(0, n * k) : undefined;
        return n;
    }

    /** A piece of the logic lines alone. */
    alone(states: Uint16Array): void {
        this.volts.length = 0;
        this.raw = undefined;
        this.logic = states;
    }
}
