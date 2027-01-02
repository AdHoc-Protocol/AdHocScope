// What the instrument of the page is fed with: scenes, each a signal and the panel that shows it. Every scene is made to
// be read by what the page has for it - a decoder, an analysis, a tool ( test/demo.test.mjs ). No DOM.
//
// The ids of the scenes, as a link names one ( ?instrument=STM32G431&demo&signal=uart, or #signal=uart on a page that
// is already open ):
//
//   overview   the generator on the first input, a second wave, logic lines where the instrument has its own
//   ringing    a fast square with overshoot and ringing
//   pwm        PWM whose duty breathes, and what an RC filter makes of it
//   servo      pulses of a radio control servo
//   uart       a serial line that talks
//   i2c        a temperature sensor read over I²C                      two inputs
//   spi        a flash memory asked over SPI                           two inputs
//   can        frames of a CAN bus
//   ir         an infrared remote ( NEC )
//   onewire    a 1-Wire thermometer DS18B20
//   rail       a supply rail with ripple and dips
//   harmonics  a sine with harmonics and noise, and its spectrum
//   phase      two sines with a phase between them                      two inputs
//   filter     the generator into an RC filter ( frequency response )   a generator
//   charge     a capacitor charged and discharged
//   glitch     a clock with a rare glitch
//   dc         a steady voltage in big digits

import { bitsOf, COLUMNS, defaults, timeDivFor, UNITS_PER_DIV, voltsDivFor, type Settings } from "./panel.ts";
import type { GeneratorState, Profile } from "./device.ts";

/** The generators of the instrument as they are set now, and what comes out of one. */
export interface Sources {
    out(generator: number, t: number): number;
    state(generator: number): GeneratorState | undefined;
}

export interface Play {
    id: string;
    /** The panel that shows it. */
    panel: Settings;
    /** Volts at the analog input of place `k` among those there are, at `t` seconds; `noise` - the share of the noise
        that is left ( a mean has less of it ). */
    volts(k: number, t: number, noise: number): number;
    /** The logic lines of an instrument that has lines of its own. */
    lines?(t: number): number;
    /** The instant the trigger is looked for from, so that what is to be seen follows it; `t` - now. */
    from?(t: number): number;
    /** Samples a second of its captures at its time base, where 2000 a screen are not enough or a whole number of
        them a bit is wanted. */
    rate_hz?: number;
    /** The least time from one capture to the next. */
    every_ms: number;
    /** What a frequency counter on the first input shows. */
    hz: number;
    /** How the generators are set for it; absent: as the demo starts them. */
    generators?: readonly Partial<GeneratorState>[];
    /** The protocol the signal is read as, where the page does not tell it by itself. */
    protocol?: string;
    /** The spectrum is shown with it. */
    spectrum?: boolean;
}

interface Scene { id: string; name: string; needs?: (p: Profile) => boolean; make(p: Profile, gen: Sources): Omit<Play, "id"> }

const HIGH = 3.3;
const inputsOf = (p: Profile) => bitsOf(p.available);
const two = (p: Profile) => inputsOf(p).length > 1;
/** Logic lines of their own, enough for a bus of `n` wires. */
const ownLines = (p: Profile, n: number) => !p.linesFromAnalog && p.lines.length >= n;
const noise = (volts: number) => (Math.random() - 0.5) * volts;
const wrap = (x: number) => x - Math.floor(x);

// ------------------------------------------------------------------------------------------------ the panel of a scene

/** An input of a scene: it swings from `lo` to `hi` volts and is shown between `bottom` and `top`, divisions from the
    middle of the screen. */
interface Lane { lo: number; hi: number; bottom: number; top: number; smoothing?: number }

interface Look {
    screen_s: number;
    position?: number;  // of the trigger, share of the screen from its left
    inputs: Lane[];     // by place
    lines?: number;     // logic lines taken
    /** The trigger: of the input at place `k`, or of a line. */
    k?: number; line?: number; level?: number; falling?: boolean;
    active?: number;    // the place of the input the knobs and the decoder are of
}

function panel(p: Profile, o: Look): Settings {
    const s = defaults(), list = inputsOf(p);
    const probe = Math.max(0, p.probes.indexOf(1)), coupling = Math.max(0, p.couplings.indexOf("DC"));
    s.inputs = 0;
    o.inputs.slice(0, list.length).forEach((lane, k) => {
        const input = list[k]!;
        s.inputs |= 1 << input;
        const voltsDiv = voltsDivFor(lane.hi - lane.lo, lane.top - lane.bottom), per = p.vdiv_mv[voltsDiv]! / 1000;
        const offset = Math.round(((lane.top + lane.bottom) / 2 - (lane.hi + lane.lo) / 2 / per) * UNITS_PER_DIV);
        s.channel[input] = { voltsDiv, offset: Math.max(-100, Math.min(100, offset)), coupling, probe, smoothing: lane.smoothing ?? 2 };
    });
    s.lines = o.lines ?? 0;
    s.active = list[o.active ?? 0] ?? list[0]!;
    s.digital = s.digitalFocus = o.line !== undefined;
    s.logicBit = o.line ?? 0;
    s.source = list[o.k ?? 0] ?? list[0]!;
    s.level = o.level ?? 1.65;
    s.edge = Math.max(0, p.slopes.indexOf(o.falling ? "Falling" : "Rising"));
    s.timeDiv = timeDivFor(o.screen_s);
    s.position = Math.round((o.position ?? 0.5) * COLUMNS);
    s.triggerMode = Math.max(0, p.trigger_modes.indexOf("Auto"));
    s.triggerType = 0;
    s.acquire = 0;
    return s;
}

/** The seconds the screen of a panel holds. */
const screenOf = (p: Profile, s: Settings) => p.divisions_x * p.tdiv_ns[s.timeDiv]! * 1e-9;

// One input in the middle, or two one over the other.
const WHOLE = (lo = 0, hi = HIGH, smoothing?: number): Lane => ({ lo, hi, bottom: -3, top: 3, smoothing });
const UPPER = (lo = 0, hi = HIGH, smoothing?: number): Lane => ({ lo, hi, bottom: 0.3, top: 3.7, smoothing });
const LOWER = (lo = 0, hi = HIGH, smoothing?: number): Lane => ({ lo, hi, bottom: -3.7, top: -0.3, smoothing });

// ------------------------------------------------------------------------------------------------ lines drawn in time

/** A record that repeats: a line written level by level, its edges as a resistance and a capacitance make them. */
class Drawn {
    private readonly samples: Float32Array;
    private end = 0;    // seconds written
    private at = 0;     // samples written
    private volts: number;
    constructor(readonly rate: number, readonly seconds: number, private readonly idle: number, private readonly rise = 0, private readonly fall = rise) {
        this.samples = new Float32Array(Math.round(rate * seconds));
        this.volts = idle;
    }
    private target = -1;
    /** The line is driven to `v` for `s` seconds. */
    hold(v: number, s: number): this {
        this.end += s;
        const to = Math.min(this.samples.length, Math.round(this.end * this.rate));
        const tau = v > this.volts ? this.rise : this.fall, k = tau > 0 ? 1 - Math.exp(-1 / (tau * this.rate)) : 1;
        this.target = v;
        for (; this.at < to; this.at++) this.samples[this.at] = this.volts += (v - this.volts) * k;
        return this;
    }
    /** At rest up to `s` seconds from the beginning. */
    until(s: number): this { return s > this.end ? this.hold(this.idle, s - this.end) : this; }
    get now(): number { return this.end; }
    done(): this { return this.until(this.seconds); }
    read(t: number): number {
        let i = Math.floor(t * this.rate) % this.samples.length;
        if (i < 0) i += this.samples.length;
        return this.samples[i]!;
    }
}

/** A repeating record of `count` messages, a slot each: which one is shown changes every `every` seconds. The message
    begins `lead` into its slot. */
const slots = (slot: number, count: number, every: number, lead: number, guard: number) => (t: number) => {
    const whole = slot * count, k = Math.floor(t / every) % count;
    return Math.floor(t / whole) * whole + k * slot + lead - guard;
};

// ------------------------------------------------------------------------------------------------ the buses

/** 8N1, the low bit first. */
function uartBytes(line: Drawn, text: string, baud: number): void {
    const bit = 1 / baud;
    for (let i = 0; i < text.length; i++) {
        const byte = text.charCodeAt(i);
        line.hold(0, bit);
        for (let n = 0; n < 8; n++) line.hold(byte >> n & 1 ? HIGH : 0, bit);
        line.hold(HIGH, bit);
    }
}
export const UART_BAUD = 9600;
export const UART_TEXTS = ["T=23.4 C\r\n", "Hello, scope\r\n", "rpm=1520 OK\r\n", "V=3.31 I=0.12\r\n", "AdHocScope\r\n", "T=23.5 C\r\n"];

/** What a sensor at address 48 answers, one reading after another, degrees. */
export const I2C_DEGREES = [23.5, 23.5625, 23.625, 23.75, 24, 24.125, 23.875, 23.625];

/** Both wires of I²C: `bytes` of one message after another, a repeated start between, a stop at the end. */
function i2cMessage(scl: Drawn, sda: Drawn, from: number, parts: readonly { bytes: number[]; nakLast?: boolean }[]): void {
    const h = 1.25e-6; // half of a clock of 400 kHz
    scl.until(from);
    sda.until(from);
    const both = (c: number, d: number, s = h / 2) => { scl.hold(c * HIGH, s); sda.hold(d * HIGH, s); };
    let first = true, data = 1;
    for (const part of parts) {
        if (!first) { both(0, 1); both(1, 1); }
        first = false;
        both(1, 0, h); // the start
        data = 0;
        part.bytes.forEach((byte, n) => {
            const ack = part.nakLast && n === part.bytes.length - 1 ? 1 : 0;
            for (let i = 0; i < 9; i++) {
                const bit = i < 8 ? byte >> (7 - i) & 1 : ack;
                both(0, data, h / 2);
                both(0, data = bit, h / 2);
                both(1, data, h);
            }
        });
        both(0, data);
    }
    both(0, 0);
    both(1, 0, h); // the stop
    both(1, 1, h);
}

/** SPI mode 0, the high bit first, the select low around the message. */
function spiMessage(clk: Drawn, mosi: Drawn, miso: Drawn, cs: Drawn, from: number, out: readonly number[], back: readonly number[]): void {
    const h = 0.5e-6; // half of a clock of 1 MHz
    for (const line of [clk, mosi, miso, cs]) line.until(from);
    const step = (c: number, o: number, i: number, s: number, select = 0) => { clk.hold(c * HIGH, s); mosi.hold(o * HIGH, s); miso.hold(i * HIGH, s); cs.hold(select * HIGH, s); };
    step(0, 0, 1, 2 * h);
    out.forEach((byte, n) => {
        for (let i = 7; i >= 0; i--) {
            step(0, byte >> i & 1, back[n]! >> i & 1, h);
            step(1, byte >> i & 1, back[n]! >> i & 1, h);
        }
    });
    step(0, 0, 1, 2 * h);
    step(0, 0, 1, h, 1);
}
/** With a select: the commands of a flash memory. */
export const SPI_FLASH: readonly [number[], number[]][] = [
    [[0x9F, 0, 0, 0], [0xFF, 0xEF, 0x40, 0x18]],             // the JEDEC identifier
    [[0x05, 0], [0xFF, 0x02]],                                // the status
    [[0x03, 0x00, 0x10, 0x00, 0, 0], [0xFF, 0xFF, 0xFF, 0xFF, 0xA5, 0x5A]], // a read
    [[0x90, 0, 0, 0, 0, 0], [0xFF, 0xFF, 0xFF, 0xFF, 0xEF, 0x17]], // the manufacturer and the device
];
/** Two wires only: what a display is written. */
export const SPI_TEXTS = ["AdHoc", "Scope", "Hello", "SPI ok"];

export function crc15(bits: readonly number[]): number {
    let c = 0;
    for (const b of bits) { const top = b ^ c >> 14 & 1; c = c << 1 & 0x7FFF; if (top) c ^= 0x4599; }
    return c;
}
export const CAN_BAUD = 125_000;
export const CAN_FRAMES: readonly { id: number; data: number[] }[] = [
    { id: 0x1A5, data: [0x05, 0xF0, 0x00, 0x64] }, { id: 0x2F0, data: [0x17, 0x80] },
    { id: 0x1A5, data: [0x06, 0x1A, 0x00, 0x65] }, { id: 0x3B2, data: [0x41, 0x64, 0x48, 0x6F, 0x63] },
];
/** A classic data frame with an 11 bit identifier as the receive line of a transceiver shows it, acknowledged. */
function canFrame(line: Drawn, id: number, data: readonly number[]): void {
    const msb = (v: number, n: number) => Array.from({ length: n }, (_, i) => v >> (n - 1 - i) & 1);
    const body = [0, ...msb(id, 11), 0, 0, 0, ...msb(data.length, 4), ...data.flatMap(b => msb(b, 8))];
    body.push(...msb(crc15(body), 15));
    const sent: number[] = [];
    let last = -1, same = 0;
    for (const b of body) {
        sent.push(b);
        same = b === last ? same + 1 : 1;
        last = b;
        if (same === 5) { sent.push(last = 1 - b); same = 1; }
    }
    sent.push(1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1); // delimiter, acknowledge, its delimiter, end of frame, space
    for (const b of sent) line.hold(b ? HIGH : 0, 1 / CAN_BAUD);
}

export const IR_ADDRESS = 0x00, IR_COMMANDS = [0x45, 0x46, 0x47, 0x44, 0x40, 0x43];
/** NEC as a receiver module gives it: a mark is low; a frame, then the repeat of a key that is held. */
function necFrame(line: Drawn, from: number, command: number): void {
    const u = 562.5e-6, mark = (s: number) => line.hold(0, s), space = (s: number) => line.hold(HIGH, s);
    line.until(from);
    mark(16 * u); space(8 * u);
    for (const byte of [IR_ADDRESS, ~IR_ADDRESS & 0xFF, command, ~command & 0xFF])
        for (let i = 0; i < 8; i++) { mark(u); space(byte >> i & 1 ? 3 * u : u); }
    mark(u);
    line.until(from + 108e-3);
    mark(16 * u); space(4 * u); mark(u);
}

/** The sum of 1-Wire devices. */
export function crc8dallas(bytes: readonly number[]): number {
    let c = 0;
    for (const b of bytes) { c ^= b; for (let i = 0; i < 8; i++) c = c & 1 ? c >>> 1 ^ 0x8C : c >>> 1; }
    return c;
}
export const ONEWIRE_DEGREES = [21.5, 21.5625, 21.6875, 22, 21.875, 21.625];
/** The scratchpad of a DS18B20 at these degrees. */
export function scratchpad(degrees: number): number[] {
    const raw = Math.round(degrees * 16), bytes = [raw & 0xFF, raw >> 8 & 0xFF, 0x4B, 0x46, 0x7F, 0xFF, 0x0C, 0x10];
    return [...bytes, crc8dallas(bytes)];
}
/** Reset, presence, "skip ROM", "read scratchpad" and the nine bytes of the answer. */
function oneWireRead(line: Drawn, from: number, degrees: number): void {
    const us = 1e-6, low = (s: number) => line.hold(0, s * us), high = (s: number) => line.hold(HIGH, s * us);
    line.until(from);
    low(500); high(30); low(120); high(350);
    for (const byte of [0xCC, 0xBE, ...scratchpad(degrees)])
        for (let i = 0; i < 8; i++)
            if (byte >> i & 1) { low(12); high(58); }
            else { low(60); high(10); }
}

// ------------------------------------------------------------------------------------------------ the scenes

const SCENES_ALL: readonly Scene[] = [
    {
        id: "overview", name: "Overview",
        make(p, gen) {
            const lines = two(p) && ownLines(p, 4) ? 0xF : 0, second = p.generators.length > 1;
            // the logic lanes take the bottom of the screen
            const lanes = !two(p) ? [WHOLE()] : lines ? [{ lo: 0, hi: HIGH, bottom: 1.2, top: 3.8 }, { lo: 0, hi: HIGH, bottom: -1.8, top: 0.8 }] : [UPPER(), LOWER()];
            const talk = new Drawn(1e6, 0.015, HIGH); // nearly without a pause
            talk.until(0.5e-3);
            uartBytes(talk, "AdHoc demo\r\n", UART_BAUD);
            talk.done();
            return {
                panel: panel(p, { screen_s: 4e-3, inputs: lanes, lines }),
                volts(k, t, n) {
                    if (k === 0 && p.generators.length) return gen.out(0, t) + noise(0.02 * n);
                    if (k === 1 && second) return gen.out(1, t) + noise(0.02 * n);
                    if (k === 0) return (wrap(t * 1000) < 0.5 ? HIGH : 0) + noise(0.02 * n);
                    if (k === 1) return 1.65 + (1.3 + 0.2 * Math.sin(t * 1.7)) * Math.sin(2 * Math.PI * 500 * t) + noise(0.02 * n);
                    return 1.65 + 1.2 * Math.sin(2 * Math.PI * (100 + 50 * k) * t + k) + noise(0.02 * n);
                },
                lines: t => (talk.read(t) > 1.65 ? 1 : 0) | ((p.generators.length ? gen.out(0, t) > 1.65 : wrap(t * 1000) < 0.5) ? 2 : 0) | (Math.floor(t * 4000) & 0x3FFF) << 2,
                every_ms: 40, hz: gen.state(0)?.frequency_hz ?? 1000,
            };
        },
    },
    {
        id: "ringing", name: "Overshoot and ringing",
        make(p) {
            const period = 50e-6, w = 2 * Math.PI * 900e3, z = 0.16, wd = w * Math.sqrt(1 - z * z), k = z / Math.sqrt(1 - z * z);
            return {
                panel: panel(p, { screen_s: 100e-6, position: 0.25, inputs: [WHOLE(-0.8, 4.3, 0)] }),
                volts(_k, t, n) {
                    const x = wrap(t / period) * period, high = x < period / 2, since = high ? x : x - period / 2;
                    const to = high ? HIGH : 0, from = HIGH - to;
                    return to + (from - to) * Math.exp(-z * w * since) * (Math.cos(wd * since) + k * Math.sin(wd * since)) + noise(0.03 * n);
                },
                every_ms: 60, hz: 1 / period,
            };
        },
    },
    {
        id: "pwm", name: "PWM",
        make(p) {
            const T = 1e-3, tau = 4e-3;
            const duty = (t: number) => 0.5 + 0.38 * Math.sin(2 * Math.PI * Math.floor(t / T) * T / 7);
            return {
                panel: panel(p, { screen_s: 4e-3, position: 0.25, inputs: two(p) ? [UPPER(), LOWER()] : [WHOLE()] }),
                volts(k, t, n) {
                    const d = duty(t), x = wrap(t / T);
                    if (k === 0) return (x < d ? HIGH : 0) + noise(0.02 * n);
                    const ripple = HIGH * d * (1 - d) * T / tau; // what the filter leaves of the pulses
                    return HIGH * d + ripple * (x < d ? x / d - 0.5 : 0.5 - (x - d) / (1 - d)) + noise(0.01 * n);
                },
                every_ms: 60, hz: 1 / T,
            };
        },
    },
    {
        id: "servo", name: "Servo pulses",
        make(p) {
            const T = 20e-3;
            const width = (t: number, way: number) => (1.5 + way * 0.45 * Math.sin(2 * Math.PI * Math.floor(t / T) * T / 5)) * 1e-3;
            return {
                panel: panel(p, { screen_s: 50e-3, position: 0.1, inputs: two(p) ? [UPPER(), LOWER()] : [WHOLE()] }),
                volts(k, t, n) {
                    const x = wrap((t - k * 3e-3) / T) * T;
                    return (x < width(t - k * 3e-3, k ? -1 : 1) ? HIGH : 0) + noise(0.02 * n);
                },
                every_ms: 100, hz: 1 / T,
            };
        },
    },
    {
        id: "uart", name: "UART text",
        make(p) {
            const s = panel(p, { screen_s: 20e-3, position: 0.1, falling: true, inputs: [{ lo: 0, hi: HIGH, bottom: -2.5, top: 2, smoothing: 1 }] });
            const slot = 2 * screenOf(p, s) + 5e-3, lead = 0.2 * screenOf(p, s);
            const line = new Drawn(1e6, slot * UART_TEXTS.length, HIGH, 0.4e-6);
            UART_TEXTS.forEach((text, i) => { line.until(i * slot + lead); uartBytes(line, text, UART_BAUD); });
            line.done();
            return {
                panel: s,
                volts: (k, t, n) => (k ? HIGH / 2 : line.read(t)) + noise(0.03 * n),
                from: slots(slot, UART_TEXTS.length, 0.7, lead, 50e-6),
                every_ms: 200, hz: UART_BAUD / 2,
            };
        },
    },
    {
        id: "i2c", name: "I²C sensor", needs: two,
        make(p) {
            const s = panel(p, { screen_s: 150e-6, position: 0.1, k: 1, falling: true, active: 1, inputs: [UPPER(0, HIGH, 1), LOWER(0, HIGH, 1)] });
            const slot = 2 * screenOf(p, s) + 100e-6, lead = 0.15 * screenOf(p, s);
            // open drain: the wires rise through their resistors and are pulled down at once
            const scl = new Drawn(20e6, slot * I2C_DEGREES.length, HIGH, 0.25e-6, 0.03e-6), sda = new Drawn(20e6, slot * I2C_DEGREES.length, HIGH, 0.25e-6, 0.03e-6);
            I2C_DEGREES.forEach((degrees, i) => {
                const raw = Math.round(degrees / 0.0625) << 4;
                i2cMessage(scl, sda, i * slot + lead, [{ bytes: [0x90, 0x00] }, { bytes: [0x91, raw >> 8 & 0xFF, raw & 0xFF], nakLast: true }]);
            });
            scl.done(); sda.done();
            return {
                panel: s,
                volts: (k, t, n) => (k === 0 ? scl.read(t) : k === 1 ? sda.read(t) : HIGH / 2) + noise(0.03 * n),
                from: slots(slot, I2C_DEGREES.length, 0.7, lead, 2e-6),
                every_ms: 200, hz: 400e3,
            };
        },
    },
    {
        id: "spi", name: "SPI flash", needs: p => two(p) || ownLines(p, 4),
        make(p) {
            const wired = ownLines(p, 4); // with lines of its own the instrument takes all four wires
            const s = panel(p, wired
                ? { screen_s: 60e-6, position: 0.1, inputs: [], lines: 0xF, line: 3, falling: true }
                : { screen_s: 60e-6, position: 0.1, inputs: [UPPER(0, HIGH, 0), LOWER(0, HIGH, 0)] });
            const messages = wired ? SPI_FLASH : SPI_TEXTS.map((text): [number[], number[]] => [[...text].map(c => c.charCodeAt(0)), [...text].map(() => 0)]);
            const slot = 2 * screenOf(p, s) + 40e-6, lead = 0.15 * screenOf(p, s);
            const [clk, mosi, miso, cs] = [0, HIGH, HIGH, HIGH].map((_, i) => new Drawn(40e6, slot * messages.length, i < 2 ? 0 : HIGH, 0.02e-6));
            messages.forEach(([out, back], i) => spiMessage(clk!, mosi!, miso!, cs!, i * slot + lead, out, back));
            for (const line of [clk, mosi, miso, cs]) line!.done();
            const wires = [clk!, mosi!, miso!, cs!];
            return {
                panel: s,
                volts: (k, t, n) => (k < 2 ? wires[k]!.read(t) : HIGH / 2) + noise(0.03 * n),
                lines: t => wires.reduce((v, line, i) => v | (line.read(t) > 1.65 ? 1 << i : 0), 0),
                from: slots(slot, messages.length, 0.8, lead, 0.4e-6),
                every_ms: 200, hz: 1e6,
            };
        },
    },
    {
        id: "can", name: "CAN bus",
        make(p) {
            const s = panel(p, { screen_s: 2e-3, position: 0.1, falling: true, inputs: [{ lo: 0, hi: HIGH, bottom: -2.5, top: 2, smoothing: 1 }] });
            const slot = 2 * screenOf(p, s) + 0.5e-3, lead = 0.2 * screenOf(p, s);
            const line = new Drawn(8e6, slot * CAN_FRAMES.length, HIGH, 0.15e-6);
            CAN_FRAMES.forEach((frame, i) => {
                const next = CAN_FRAMES[(i + 1) % CAN_FRAMES.length]!;
                line.until(i * slot + lead);
                canFrame(line, frame.id, frame.data);
                line.until(line.now + 80e-6);
                canFrame(line, next.id, next.data);
            });
            line.done();
            return {
                panel: s,
                volts: (k, t, n) => (k ? HIGH / 2 : line.read(t)) + noise(0.04 * n),
                from: slots(slot, CAN_FRAMES.length, 0.8, lead, 10.5e-6),
                rate_hz: 1e6, every_ms: 200, hz: CAN_BAUD / 2, protocol: "can",
            };
        },
    },
    {
        id: "ir", name: "IR remote",
        make(p) {
            const s = panel(p, { screen_s: 100e-3, position: 0.08, falling: true, inputs: [{ lo: 0, hi: HIGH, bottom: -2.5, top: 2, smoothing: 1 }] });
            const slot = 2 * screenOf(p, s) + 20e-3, lead = 0.15 * screenOf(p, s);
            const line = new Drawn(200e3, slot * IR_COMMANDS.length, HIGH, 8e-6);
            IR_COMMANDS.forEach((command, i) => necFrame(line, i * slot + lead, command));
            line.done();
            return {
                panel: s,
                volts: (k, t, n) => (k ? HIGH / 2 : line.read(t)) + noise(0.04 * n),
                from: slots(slot, IR_COMMANDS.length, 0.9, lead, 200e-6),
                every_ms: 300, hz: 38e3,
            };
        },
    },
    {
        id: "onewire", name: "1-Wire thermometer",
        make(p) {
            const s = panel(p, { screen_s: 10e-3, position: 0.08, falling: true, inputs: [{ lo: 0, hi: HIGH, bottom: -2.5, top: 2, smoothing: 0 }] });
            const slot = 2 * screenOf(p, s) + 5e-3, lead = 0.15 * screenOf(p, s);
            const line = new Drawn(2e6, slot * ONEWIRE_DEGREES.length, HIGH, 1.2e-6, 0.1e-6);
            ONEWIRE_DEGREES.forEach((degrees, i) => oneWireRead(line, i * slot + lead, degrees));
            line.done();
            return {
                panel: s,
                volts: (k, t, n) => (k ? HIGH / 2 : line.read(t)) + noise(0.03 * n),
                from: slots(slot, ONEWIRE_DEGREES.length, 0.9, lead, 20e-6),
                rate_hz: 500e3, every_ms: 300, hz: 1 / 70e-6,
            };
        },
    },
    {
        id: "rail", name: "Supply rail",
        make(p) {
            const s = panel(p, {
                screen_s: 50e-3, position: 0.3, level: 2.95, falling: true,
                inputs: two(p) ? [{ lo: 2.5, hi: 3.45, bottom: 0.3, top: 3.2, smoothing: 0 }, { lo: 0, hi: HIGH, bottom: -3.7, top: -1.3 }]
                    : [{ lo: 2.5, hi: 3.45, bottom: -1.5, top: 2.5, smoothing: 0 }],
            });
            const every = 71e-3, at = 30e-3, on = 22e-3; // a motor runs for a while: the rail sags under its start and load
            return {
                panel: s,
                volts(k, t, n) {
                    const x = wrap(t / every) * every, since = x - at, running = since >= 0 && since < on;
                    if (k) return (running ? HIGH : 0) + noise(0.02 * n);
                    const ripple = 0.16 * (0.5 - wrap(t * 100)) + 0.025 * Math.sin(2 * Math.PI * 4700 * t);
                    const sag = since < 0 ? 0 : 0.62 * Math.exp(-since / 1.2e-3) * (1 - Math.exp(-since / 30e-6)) + (running ? 0.23 : 0);
                    return 3.3 + ripple - sag + noise(0.02 * n);
                },
                from: t => Math.floor(t / every) * every + at - 100e-6,
                every_ms: 150, hz: 100,
            };
        },
    },
    {
        id: "harmonics", name: "Sine with harmonics",
        make(p) {
            const w = 2 * Math.PI * 1000;
            return {
                panel: panel(p, { screen_s: 10e-3, inputs: [{ lo: 0.3, hi: 3, bottom: -3, top: 3, smoothing: 0 }] }),
                volts: (_k, t, n) => 1.65 + 1.1 * Math.sin(w * t) + 0.11 * Math.sin(2 * w * t + 0.6) + 0.18 * Math.sin(3 * w * t) + 0.05 * Math.sin(5 * w * t + 1) + noise(0.06 * n),
                every_ms: 80, hz: 1000, spectrum: true,
            };
        },
    },
    {
        id: "phase", name: "Two sines, phase shift", needs: two,
        make(p) {
            const w = 2 * Math.PI * 1000;
            return {
                panel: panel(p, { screen_s: 3e-3, inputs: [WHOLE(0.2, 3.1), WHOLE(0.2, 3.1)] }),
                // the second one lags by 60 degrees and is smaller
                volts: (k, t, n) => 1.65 + (k ? 0.85 * Math.sin(w * t - Math.PI / 3) : 1.4 * Math.sin(w * t)) + noise(0.02 * n),
                every_ms: 60, hz: 1000,
            };
        },
    },
    {
        id: "filter", name: "Generator into a filter", needs: p => p.generators.length > 0,
        make(p, gen) {
            const tau = 200e-6, points = 4096; // an RC low pass, -3 dB at 800 Hz
            let key = "", table = new Float32Array(points), period = 1e-3;
            /** The period of the filtered wave as it stands once the start is forgotten. */
            const filtered = (): void => {
                const g = gen.state(0)!, now = `${g.on} ${g.waveform} ${g.frequency_hz} ${g.amplitude_v} ${g.offset_v} ${g.duty}`;
                if (now === key) return;
                key = now;
                period = 1 / g.frequency_hz;
                const a = Math.exp(-period / points / tau), x = Float64Array.from({ length: points }, (_, i) => gen.out(0, (i + 0.5) / points * period));
                let y = 0;
                for (let i = 0; i < points; i++) y = a * y + (1 - a) * x[i]!;
                y /= 1 - Math.exp(-period / tau);
                for (let i = 0; i < points; i++) table[i] = y = a * y + (1 - a) * x[i]!;
            };
            return {
                panel: panel(p, { screen_s: 5e-3, position: 0.25, k: two(p) ? 1 : 0, inputs: two(p) ? [UPPER(), LOWER()] : [WHOLE()] }),
                volts(k, t, n) {
                    if (k === 1) return gen.out(0, t) + noise(0.02 * n);
                    filtered();
                    return table[wrap(t / period) * points | 0]! + noise(0.015 * n);
                },
                every_ms: 40, hz: 500,
                generators: [{ on: true, waveform: Math.max(0, p.generators[0]!.waveforms.indexOf("Square")), frequency_hz: 500, amplitude_v: HIGH, offset_v: HIGH / 2, duty: 0.5 }],
            };
        },
    },
    {
        id: "charge", name: "Capacitor charge",
        make(p) {
            const every = 260e-3, at = 30e-3, off = 140e-3, up = 20e-3, down = 30e-3;
            return {
                panel: panel(p, { screen_s: 200e-3, position: 0.15, level: 0.4, inputs: [WHOLE(0, HIGH)] }),
                volts(_k, t, n) {
                    const x = wrap(t / every) * every, top = HIGH * (1 - Math.exp(-(off - at) / up));
                    const v = x < at ? HIGH * (1 - Math.exp(-(off - at) / up)) * Math.exp(-(x + every - off) / down)
                        : x < off ? HIGH * (1 - Math.exp(-(x - at) / up)) : top * Math.exp(-(x - off) / down);
                    return v + noise(0.015 * n);
                },
                from: t => Math.floor(t / every) * every + at - 1e-3,
                every_ms: 500, hz: 1 / every,
            };
        },
    },
    {
        id: "glitch", name: "Rare glitches",
        make(p) {
            const T = 100e-6, cycle = 500, odd = 7, record = T * cycle;
            let taken = 0;
            return {
                panel: panel(p, { screen_s: 500e-6, position: 0.2, inputs: [{ lo: 0, hi: 4.3, bottom: -2.5, top: 2.5, smoothing: 0 }] }),
                volts(_k, t, n) {
                    const at = wrap(t / record) * cycle, k = Math.floor(at), x = (at - k) * T;
                    if (k % cycle === odd) {
                        if (x > 72e-6 && x < 76e-6) return 1.5 + noise(0.03 * n);   // a runt: it does not reach a one
                        if (x > 20e-6 && x < 22e-6) return 4.2 + noise(0.03 * n);   // a spike over the supply
                    }
                    return (x < T / 2 ? HIGH : 0) + noise(0.03 * n);
                },
                // one capture of 25 is taken where the glitch is, the others away from it
                from: t => Math.floor(t / record) * record - 2e-6 + T * (++taken % 25 ? 40 + taken * 37 % 400 : odd - 1),
                every_ms: 60, hz: 1 / T,
            };
        },
    },
    {
        id: "dc", name: "DC voltage",
        make(p) {
            return {
                panel: panel(p, { screen_s: 10e-3, inputs: two(p) ? [{ lo: 0, hi: HIGH, bottom: 0, top: 3.3 }, { lo: 0, hi: HIGH, bottom: -3.7, top: -0.4 }] : [{ lo: 0, hi: HIGH, bottom: -3, top: 0.3 }] }),
                volts: (k, t, n) => (k ? 1.206 + 0.002 * Math.sin(t / 3) : 2.498 + 0.004 * Math.sin(t / 2)) + noise(0.008 * n),
                every_ms: 100, hz: 0,
            };
        },
    },
];

export interface SceneName { id: string; name: string }

/** The scenes an instrument can show, the first one is where the demo begins. */
export const scenesOf = (p: Profile): readonly SceneName[] => SCENES_ALL.filter(s => !s.needs || s.needs(p));

/** The scene of this id; one the instrument cannot show, or no such one: the first. */
export function playOf(id: string | undefined, p: Profile, gen: Sources): Play {
    const scene = SCENES_ALL.find(s => s.id === id && (!s.needs || s.needs(p))) ?? SCENES_ALL[0]!;
    return { id: scene.id, ...scene.make(p, gen) };
}
