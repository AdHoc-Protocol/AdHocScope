// The front panel of the viewer, which the instrument itself does not have: which inputs are taken, volts and time a
// division, where the traces and the trigger stand. What of it the instrument is told, its driver says ( device.ts ).
// The page is of one instrument at a time: its profile is set before anything else ( page/boot.ts ). No DOM, no Node.

import { COLUMNS, UNITS_PER_DIV, type ChannelSettings, type Device, type Profile, type Settings, type Told } from "./device.ts";

export { COLUMNS, UNITS_PER_DIV, type ChannelSettings, type Settings };

export const bitsOf = (mask: number): number[] => {
    const list: number[] = [];
    for (let i = 0; i < 32 && mask >>> i; i++) if (mask >>> i & 1) list.push(i); // a shift count is taken modulo 32
    return list;
};

/** The most analog inputs an instrument has ( STM32G474 ): the series of the digital lines are numbered behind them. */
export const INPUTS = 19;
export const SMOOTHING = ["Off", "Low", "Medium", "High"] as const;
/** The levels of a 3.3 V digital input, as volts. */
export const LOGIC_HIGH = 3.3;

export let profile: Profile;
export function useProfile(p: Profile): void { profile = p; }

export const all16 = (): number => (1 << profile.lines.length) - 1;

const channel = (): ChannelSettings => ({
    voltsDiv: nearest(profile.vdiv_mv, 500), offset: -75, coupling: Math.max(0, profile.couplings.indexOf("DC")), probe: 0, smoothing: 3,
});

export const defaults = (): Settings => {
    const first = bitsOf(profile.available);
    const input = first[0] ?? 0;
    return {
        inputs: 1 << input, lines: 0, acquire: 0, timeDiv: nearest(profile.tdiv_ns, 5e5), position: COLUMNS / 2,
        channel: Array.from({ length: Math.max(profile.channels.length, 1) }, channel), active: input, digitalFocus: false,
        level: 1.65, source: input, digital: false, edge: 0, triggerType: 0, triggerMode: 0, logicBit: 0,
    };
};

/** The settings brought to what goes together: something is taken, the knobs, the tools and the trigger look at what
    is taken, every place is one the instrument has. */
export function settle(s: Settings): void {
    s.inputs &= profile.available; // what was kept for another instrument, or said by a file
    s.lines &= all16() & ~(profile.blocked?.(s.inputs) ?? 0); // a pin of an analog input is no digital line
    if (!s.inputs && !s.lines) s.inputs = 1 << (bitsOf(profile.available)[0] ?? 0);
    const inputs = bitsOf(s.inputs), lines = bitsOf(s.lines);
    if (inputs.length && !(s.inputs >>> s.active & 1)) s.active = inputs[0];
    if (lines.length && !(s.lines >>> s.logicBit & 1)) s.logicBit = lines[0];
    if (!inputs.length) s.digital = s.digitalFocus = true;
    if (!lines.length) s.digital = s.digitalFocus = false;
    if (!s.digital && !(s.inputs >>> s.source & 1)) s.source = s.active;
    const place = (i: number, list: readonly unknown[]) => i >= 0 && i < list.length ? i : 0;
    s.timeDiv = place(s.timeDiv, profile.tdiv_ns);
    s.acquire = place(s.acquire, profile.acquires);
    s.edge = place(s.edge, profile.slopes);
    s.triggerType = place(s.triggerType ?? 0, profile.trigger_types);
    s.triggerMode = place(s.triggerMode, profile.trigger_modes);
    for (const c of s.channel) {
        c.voltsDiv = place(c.voltsDiv, profile.vdiv_mv);
        c.probe = place(c.probe, profile.probes);
        c.coupling = place(c.coupling, profile.couplings);
    }
}

/** "-3.3", "250 mV", "1,5u", "20 ns": a value typed with its unit, in the unit itself; NaN - no number of that unit.
    The case of a prefix counts: m is milli, M is mega. */
export function typedValue(text: string, unit: string): number {
    const m = /^\s*([+\-−]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][+\-]?\d+)?)\s*([pnuµμmkMG]?)\s*([a-zA-Z]*)\s*$/.exec(text);
    if (!m || m[3] && m[3].toLowerCase() !== unit.toLowerCase()) return NaN;
    const prefix: Readonly<Record<string, number>> = { "": 1, p: 1e-12, n: 1e-9, u: 1e-6, "µ": 1e-6, "μ": 1e-6, m: 1e-3, k: 1e3, M: 1e6, G: 1e9 };
    return Number(m[1].replace(",", ".").replace("−", "-")) * prefix[m[2]];
}

export const tenfold = (c: ChannelSettings) => profile.probes[c.probe] ?? 1;
/** Volts a division at the tip of the probe. */
export const perDiv = (c: ChannelSettings) => profile.vdiv_mv[c.voltsDiv] / 1000 * tenfold(c);
export const isAC = (c: ChannelSettings) => profile.couplings[c.coupling] === "AC";

/** The time base nearest to showing `seconds` on the screen, at least that much. */
export function timeDivFor(seconds: number): number {
    const ladder = profile.tdiv_ns;
    let i = 0;
    while (i < ladder.length - 1 && ladder[i] * 1e-9 * profile.divisions_x < seconds * 0.999) i++;
    return i;
}

/** The finest V/div ( index ) that shows `volts` peak to peak at the probe tip in `divisions`. */
export function voltsDivFor(volts: number, divisions: number): number {
    let i = 0;
    while (i < profile.vdiv_mv.length - 1 && profile.vdiv_mv[i] / 1000 * divisions < volts) i++;
    return i;
}

export class Panel {
    settings: Settings;
    private readonly device: () => Device;

    constructor(device: () => Device, settings = defaults()) {
        this.device = device;
        this.settings = settings;
        settle(settings);
    }

    /** The panel the person had, while it waits for the answer whether it is to go into the instrument ( arrive ). */
    private waiting: Settings | undefined;

    /** `volts` - the swing of the watched input in the last capture, at the tip. */
    follow(volts: number): void {
        const s = this.settings;
        this.device().follow(s.source, volts / tenfold(s.channel[s.source]));
    }

    /** The lowest and highest level the trigger can be set to, volts at the input. */
    levelSpan(): [number, number] { return this.device().levelSpan(this.settings); }

    setTime(patch: Partial<Pick<Settings, "inputs" | "lines" | "acquire" | "timeDiv" | "position">>): void {
        const s = this.settings, source = s.source, digital = s.digital, line = s.logicBit;
        this.keep(); // whoever turns something has chosen
        Object.assign(s, patch);
        settle(s);
        this.device().time(s);
        if (source !== s.source || digital !== s.digital || line !== s.logicBit) this.device().trigger(s, {});
    }

    setChannel(input: number, patch: Partial<ChannelSettings>): void {
        this.keep();
        Object.assign(this.settings.channel[input], patch);
        this.device().channel(this.settings, input);
    }

    setTrigger(patch: Partial<Pick<Settings, "level" | "source" | "digital" | "edge" | "triggerType" | "triggerMode" | "logicBit">> & { running?: boolean }): void {
        const { running, ...own } = patch;
        if (Object.keys(own).length) this.keep(); // run and stop set nothing of the panel
        Object.assign(this.settings, own);
        settle(this.settings);
        this.device().trigger(this.settings, { running, mode: own.triggerMode !== undefined });
    }

    /** What the instrument tells of its panel is taken: nothing is sent back. */
    take(told: Told): void {
        const s = this.settings;
        if (told.time) Object.assign(s, told.time);
        told.channels?.forEach((patch, i) => Object.assign(s.channel[i], patch));
        told.taken?.forEach((on, i) => { // a channel off at the instrument gives no signal, to a line either
            if (!on) { s.inputs &= ~(1 << i); s.lines &= ~(1 << i); }
            else if (!((s.inputs | s.lines) >>> i & 1)) s.inputs |= 1 << i;
        });
        if (told.trigger) Object.assign(s, told.trigger);
        settle(s);
    }

    /** Sets the whole instrument as the panel stands. */
    push(running = true): void {
        this.keep();
        this.device().push(this.settings, running);
    }

    /** The instrument has answered. The panel goes into it by itself only if it is `fresh`; else the screen takes what
        stands, and the panel the person had waits for restore() or keep(). `stored`: the person has one - else there is
        nothing to ask about. `unseen`: there may be others the instrument can not name (it is reached through a gateway,
        which it counts as one) - then one that has been set since it started is not taken for this person's alone. A
        panel that already waits ( the link was lost meanwhile ) stays the one asked about. Returns whether the panel went
        in. */
    arrive(stored = true, unseen = false): boolean {
        const d = this.device(), asked = this.waiting;
        if (d.fresh && !(unseen && d.standing?.others && d.standing.set)) {
            if (asked) this.settings = asked;
            this.push();
            return true;
        }
        this.waiting = asked ?? (stored ? structuredClone(this.settings) : undefined);
        if (this.waiting) settle(this.waiting); // what the instrument turns out to lack is not asked about
        d.adopt(this.settings);
        return false;
    }

    /** What putting the waiting panel back would change: undefined - none waits; empty - it is what stands. */
    get asking(): Change[] | undefined { return this.waiting && changes(this.settings, this.waiting); }

    /** The panel that waits: what restore() would put in. */
    get theirs(): Settings | undefined { return this.waiting; }

    /** The panel the browser keeps: the one that waits for its answer is not written over by what stands. */
    get toStore(): Settings { return this.waiting ?? this.settings; }

    /** The answer is yes: the panel that waited goes into the instrument, which goes on running, or stays stopped. */
    restore(running = true): void {
        const mine = this.waiting;
        if (!mine) return;
        this.settings = mine;
        settle(mine);
        this.push(running);
    }

    /** The answer is no, or none is needed: what stands is the panel from now on. */
    keep(): void { this.waiting = undefined; }
}

/** One thing restoring a panel would change; `input` - of which channel. */
export interface Change {
    what: "inputs" | "lines" | "timeDiv" | "position" | "acquire" | "voltsDiv" | "offset" | "coupling" | "threshold" | "level" | "source" | "edge" | "triggerMode" | "triggerType";
    input?: number;
}

/** What of the instrument differs between the panel on the screen and `mine`. What only the screen has - probes,
    smoothing, which input the knobs are of - is not counted; neither is a difference the instrument's own steps make. */
export function changes(now: Settings, mine: Settings): Change[] {
    const list: Change[] = [];
    const differ = (what: Change["what"], a: unknown, b: unknown, input?: number) => { if (a !== b) list.push(input === undefined ? { what } : { what, input }); };
    differ("inputs", now.inputs, mine.inputs);
    differ("lines", now.lines, mine.lines);
    for (const i of bitsOf(now.inputs | mine.inputs)) {
        const a = now.channel[i], b = mine.channel[i];
        if (!a || !b) continue;
        differ("voltsDiv", a.voltsDiv, b.voltsDiv, i);
        differ("coupling", a.coupling, b.coupling, i);
        if (Math.abs(a.offset - b.offset) > 1.5) list.push({ what: "offset", input: i }); // 1/25 of a division each
    }
    // The threshold of a logic line made of an analog input, by line: an instrument tells it in steps of its own.
    // undefined - "Auto"
    if (profile.linesFromAnalog) for (const i of bitsOf(now.lines | mine.lines)) {
        const a = now.channel[i], b = mine.channel[i];
        if (!a || !b || a.threshold === b.threshold) continue;
        if (a.threshold === undefined || b.threshold === undefined || Math.abs(a.threshold - b.threshold) > 0.1 * profile.vdiv_mv[b.voltsDiv] / 1000)
            list.push({ what: "threshold", input: i });
    }
    differ("timeDiv", now.timeDiv, mine.timeDiv);
    if (Math.abs(now.position - mine.position) > 2) list.push({ what: "position" });
    differ("acquire", now.acquire, mine.acquire);
    differ("triggerType", now.triggerType, mine.triggerType);
    differ("triggerMode", now.triggerMode, mine.triggerMode);
    differ("edge", now.edge, mine.edge);
    if (now.digital !== mine.digital || (now.digital ? now.logicBit !== mine.logicBit : now.source !== mine.source)) list.push({ what: "source" });
    else if (!now.digital) {
        const c = mine.channel[mine.source], div = c ? profile.vdiv_mv[c.voltsDiv] / 1000 : 0;
        if (Math.abs(now.level - mine.level) > 0.1 * div) list.push({ what: "level" });
    }
    return list;
}

/** The place of the value of a ladder nearest to `wanted`. */
export const nearest = (ladder: readonly number[], wanted: number): number => ladder.reduce((best, v, i) => Math.abs(v - wanted) < Math.abs(ladder[best] - wanted) ? i : best, 0);
/** The places of the DC coupling and of the Auto mode in the lists of the instrument. */
export const dcCoupling = (): number => Math.max(0, profile.couplings.indexOf("DC"));
export const autoMode = (): number => Math.max(0, profile.trigger_modes.indexOf("Auto"));
