// The front panel of the instrument, which the instrument itself does not have: which inputs are taken, volts and time
// a division, where the traces and the trigger stand - and what of it the instrument is told. It only samples; the rest
// is the host's. Pure: no DOM, no Node.

import { bitsOf, takenLines, topRate, AVAILABLE, GAIN_INPUTS, INPUTS, MEMORY, OVERCLOCK } from "./inputs.ts";
import type { Horizontal, Scope, Vertical } from "./scope.ts";

/** What the panel asks of the sampling; the clocks and the converters are chosen elsewhere. */
export type Plan = Omit<Horizontal, "overclock">;

export const VDIV_MV = [5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000] as const;
export const TDIV_NS = [1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6, 5e6, 1e7, 2e7, 5e7, 1e8, 2e8, 5e8, 1e9] as const;
/** A vertical position is counted in these: 25 a division. */
export const UNITS_PER_DIV = 25;
/** Columns of the screen: the trigger position is counted in them. */
export const COLUMNS = 300;
export const PROBES = ["×1", "×10"] as const;
export const COUPLINGS = ["AC", "DC"] as const;
export const SMOOTHING = ["Off", "Low", "Medium", "High"] as const;
export const ACQUIRE = ["Sample", "Average", "Peak"] as const;
export const TRIGGER_MODES = ["Auto", "Normal", "Single"] as const;
/** The levels of a 3.3 V digital input, as volts. */
export const LOGIC_HIGH = 3.3;

/** Samples one screen takes where the converters are fast enough, screens in a record, and the longest record asked. */
const PER_SCREEN = 2000, SCREENS = 4, LONGEST = 32768;
/** A repeating signal is put together out of captures up to this many times finer than they are taken: ets.ts. */
const EQUIVALENT = 16;
/** Instants a second of one converter at its rated clock. */
const ONE_CONVERTER = 2833333;

export interface ChannelSettings { voltsDiv: number; offset: number; coupling: number; probe: number; smoothing: number }
export interface Settings {
    /** The analog inputs taken, bit n - input n; the digital lines taken, bit n - PBn. */
    inputs: number; lines: number;
    acquire: number; timeDiv: number; position: number;
    /** By input. */
    channel: ChannelSettings[];
    /** The input the knobs are of. */
    active: number;
    /** What the measurements and the tools read: the active analog input, or the chosen digital line. */
    digitalFocus: boolean;
    /** The trigger: volts at the input ( behind the probe ); \`digital\` - it watches line \`logicBit\`, else input \`source\`. */
    level: number; source: number; digital: boolean; edge: number; triggerMode: number; logicBit: number;
}

const channel = (): ChannelSettings => ({ voltsDiv: VDIV_MV.indexOf(500), offset: -75, coupling: 1, probe: 0, smoothing: 3 });
export const defaults = (): Settings => ({
    inputs: 1 << 1, lines: 0, acquire: 0, timeDiv: TDIV_NS.indexOf(5e5), position: 150,
    channel: Array.from({ length: INPUTS }, channel), active: 1, digitalFocus: false,
    level: 1.65, source: 1, digital: false, edge: 0, triggerMode: 0, logicBit: 0,
});

/** The settings brought to what goes together: something is taken, the knobs, the tools and the trigger look at what
    is taken, a pin taken as an analog input is no digital line. */
export function settle(s: Settings): void {
    s.inputs &= AVAILABLE; // what was kept by another board, or said by a file
    s.lines &= ~takenLines(s.inputs) & 0xFFFF;
    if (!s.inputs && !s.lines) s.inputs = 1 << 1;
    const inputs = bitsOf(s.inputs), lines = bitsOf(s.lines);
    if (inputs.length && !(s.inputs >>> s.active & 1)) s.active = inputs[0];
    if (lines.length && !(s.lines >>> s.logicBit & 1)) s.logicBit = lines[0];
    if (!inputs.length) s.digital = s.digitalFocus = true;
    if (!lines.length) s.digital = s.digitalFocus = false;
    if (!s.digital && !(s.inputs >>> s.source & 1)) s.source = s.active;
}

/** What of the instrument the sampling depends on: the gains that are on and the wires of the assembly. */
export interface Limits { gained: number; joined: readonly number[] }

/** The sampling a time base asks for. */
export function plan(s: Settings, limits: Limits): Plan {
    const screen = 10 * TDIV_NS[s.timeDiv] * 1e-9;
    const analog = bitsOf(s.inputs).length;
    const wanted = (analog ? PER_SCREEN : 2 * PER_SCREEN) / screen;
    // beyond the rated clocks the instrument is overclocked; beyond that a repeating signal is put together by ets.ts
    const top = topRate(s.inputs, limits.gained, analog ? OVERCLOCK.converters : OVERCLOCK.core240, limits.joined);
    const rate = Math.max(1, Math.round(Math.min(wanted, top)));
    const asked = analog && !s.lines ? Math.max(1, Math.round(Math.min(wanted, top * EQUIVALENT))) : rate;
    const most = Math.min(LONGEST, Math.floor(MEMORY / Math.max(1, analog + (s.lines ? 1 : 0))));
    const across = rate * screen; // samples on the screen
    // a slow screen is not waited for four times over
    const screens = screen >= 0.2 ? 1.25 : SCREENS;
    const length = Math.min(most, Math.max(64, Math.round(across * screens)));
    const pretrigger = Math.min(1000, Math.max(0, Math.round(s.position / COLUMNS * across / length * 1000)));
    return { inputs: s.inputs, logic: s.lines, rate_hz: asked, length, pretrigger_permille: pretrigger, acquire: acquisition(s) };
}

/** The acquisition the instrument is told. While a trace is smoothed, its spare speed goes into averaging - where it
    has none, it takes single readings, as with Sample. */
export function acquisition(s: Pick<Settings, "inputs" | "acquire" | "channel">): number {
    if (!s.inputs) return 0;
    return s.acquire === 0 && bitsOf(s.inputs).some(i => s.channel[i].smoothing > 0) ? 1 : s.acquire;
}

/** Readings behind each instant of a capture taken with Average at \`rate\`: the converter of the chip adds a power of two
    of them by itself, up to 256. */
export function boxcarOf(acquire: number, inputs: number, rate: number): number {
    return acquire === 1 && inputs && rate < ONE_CONVERTER ? Math.min(256, 1 << Math.floor(Math.log2(ONE_CONVERTER / rate))) : 1;
}

/** The trigger hysteresis, codes, after the DSO-510: an eighth of the swing - but no less than a quarter of it, held
    between 16 and 64 codes, so that a signal of a few dozen codes still triggers and the noise of an idle input not. */
export const hysteresisOf = (swingCodes: number): number =>
    Math.min(4095, Math.round(Math.max(swingCodes / 8, Math.min(64, Math.max(16, swingCodes / 4)))));

/** The time base nearest to showing \`seconds\` on the screen, at least that much. */
export function timeDivFor(seconds: number): number {
    let i = 0;
    while (i < TDIV_NS.length - 1 && TDIV_NS[i] * 1e-8 < seconds * 0.999) i++;
    return i;
}

/** The finest V/div ( index ) that shows \`volts\` peak to peak at the probe tip in \`divisions\`. */
export function voltsDivFor(volts: number, divisions: number): number {
    let i = 0;
    while (i < VDIV_MV.length - 1 && VDIV_MV[i] / 1000 * divisions < volts) i++;
    return i;
}

export const tenfold = (c: ChannelSettings) => c.probe === 1 ? 10 : 1;
/** Volts a division at the tip of the probe. */
export const perDiv = (c: ChannelSettings) => VDIV_MV[c.voltsDiv] / 1000 * tenfold(c);

export class Panel {
    settings: Settings;
    private readonly scope: () => Scope;

    constructor(scope: () => Scope, settings = defaults()) {
        this.scope = scope;
        this.settings = settings;
        settle(settings);
    }

    /** Of the trigger, codes: from the swing the watched input was last seen to have. */
    private hysteresis = 64;

    /** \`swingCodes\` - of the watched input in the last capture. Told to the instrument when it changes by a quarter. */
    follow(swingCodes: number): void {
        const next = hysteresisOf(swingCodes);
        if (Math.abs(next - this.hysteresis) <= this.hysteresis / 4) return;
        this.hysteresis = next;
        this.scope().setTrigger({ hysteresis: next });
    }

    /** Microvolts at the input of one code. */
    uv(input: number, range: number): number {
        const s = this.scope(), c = s.calibration;
        return c?.raw_uv_per_code[input * 8 + range] || (s.info?.range_mv.array()[range] ?? 3300) * 1000 / 4095;
    }

    /** The highest gain at which the input still reaches the top of the screen; 0 where no amplifier is. */
    range(input: number): number {
        const c = this.settings.channel[input], list = this.scope().info?.range_mv;
        const top = (4 - c.offset / UNITS_PER_DIV) * VDIV_MV[c.voltsDiv]; // millivolts at the input
        if (!list || !(GAIN_INPUTS >>> input & 1) || top <= 0) return 0;
        let best = 0;
        for (let i = 1; i < list.size; i++) if (list.array()[i] >= top) best = i; // the ranges go from wide to narrow
        return best;
    }

    /** What the instrument is told of an input, and the code that reads 0 V there. */
    vertical(input: number): Vertical {
        return { input_range: this.range(input), offset: this.scope().calibration?.zero[input] ?? 0 };
    }

    limits(): Limits {
        let gained = 0;
        for (const i of bitsOf(this.settings.inputs)) if (this.range(i)) gained |= 1 << i;
        return { gained, joined: this.scope().wiring?.joined ?? [] };
    }

    /** The trigger level as the code the instrument compares with. */
    levelCode(): number {
        const i = this.settings.source, v = this.vertical(i);
        const code = this.settings.level * 1e6 / this.uv(i, v.input_range) + v.offset;
        return Math.min(4095, Math.max(0, Math.round(code)));
    }

    /** The lowest and highest level the trigger can be set to, volts at the input. */
    levelSpan(): [number, number] {
        const i = this.settings.source, v = this.vertical(i), uv = this.uv(i, v.input_range);
        return [-v.offset * uv / 1e6, (4095 - v.offset) * uv / 1e6];
    }

    horizontal(): Plan { return plan(this.settings, this.limits()); }

    setTime(patch: Partial<Pick<Settings, "inputs" | "lines" | "acquire" | "timeDiv" | "position">>): void {
        const s = this.settings, taken = patch.inputs !== undefined || patch.lines !== undefined;
        Object.assign(s, patch);
        const source = s.source, digital = s.digital, line = s.logicBit;
        settle(s);
        this.scope().setHorizontal(this.horizontal());
        if (taken && (source !== s.source || digital !== s.digital || line !== s.logicBit)) this.sendTrigger();
    }

    setChannel(input: number, patch: Partial<ChannelSettings>): void {
        const before = this.range(input);
        Object.assign(this.settings.channel[input], patch);
        const gain = this.range(input) !== before;
        if (gain) this.scope().setVertical(input, this.vertical(input));
        // a gain leaves one converter: the sampling is planned again
        if (gain || patch.smoothing !== undefined) this.scope().setHorizontal(this.horizontal());
        if (gain && input === this.settings.source) this.scope().setTrigger({ level: this.levelCode() });
    }

    setTrigger(patch: Partial<Pick<Settings, "level" | "source" | "digital" | "edge" | "triggerMode" | "logicBit">> & { running?: boolean }): void {
        const { running, ...own } = patch;
        Object.assign(this.settings, own);
        settle(this.settings);
        this.sendTrigger(running, own.triggerMode !== undefined);
    }

    /** The mode goes only when it is chosen: the instrument arms again on it, and a level moved must not end a Stop. */
    private sendTrigger(running?: boolean, mode = false): void {
        const s = this.settings;
        this.scope().setTrigger({
            ...(mode ? { mode: s.triggerMode } : {}), source: s.source, digital: s.digital, edge: s.edge, level: this.levelCode(),
            hysteresis: this.hysteresis, logic_bit: s.logicBit, ...(running === undefined ? {} : { running }),
        });
    }

    /** Sets the whole instrument as the panel stands: after it has connected. */
    push(running = true): void {
        for (const i of bitsOf(GAIN_INPUTS)) this.scope().setVertical(i, this.vertical(i));
        this.scope().setHorizontal(this.horizontal());
        this.sendTrigger(running, true);
    }
}
