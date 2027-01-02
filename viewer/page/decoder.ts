// What is on the probe: tells it for each capture, and reads it when it is a UART, 1-Wire or infrared line - the bytes
// over the trace and in a log - or a bus on several lines, found with its wires. A protocol of the logic analyzer may be
// chosen instead, with the lines of its wires. For a UART line it also tells what a receiver would meet on it, and catches words off the
// gap-free stream: each one from its first bit, none lost between two captures. Nothing of it is set by hand.

import { bare } from "../core/marks.ts";
import { fixed } from "./fixed.ts";
import type { Capture, Frame } from "../core/dsp.ts";
import { profile } from "../core/panel.ts";
import { Bench, Line, Note, clipped } from "./bench";
import { Caught, Listener } from "./catch";
import { BAUDS, Known, Word, edges, findBaud, messages, piece, uart } from "./decode";
import { Found, Track, bond, detect, tracks } from "./detect";
import { Options, PROTOCOLS, Protocol, carried } from "./protocols";
import { Dump, PAUSE_MS, columns } from "./dump";
import { Fault, LineReport, Setting, checkLine, settle } from "./line.ts";
import { Identity, Kind, identify } from "./signal.ts";
import { field, h, key, named, si, split, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { icon } from "./icons";
import { WordsView } from "./words";

const SAMPLES_PER_BIT = 10;
/** The fastest stream of one input the link carries. */
const FASTEST = 700_000;
const CHECK_EVERY_MS = 1000; // the report is for reading
const TELL_EVERY_MS = 500;  // and so is the answer
const MOST_NOTES = 200; // words over the trace: more cannot be told apart there
/** How long a bus once found is still read where a capture shows too little of it to be found again. */
const BUS_HOLD_MS = 3000;
/** A search of the lines that took longer than this is not made for every capture: its answer stands for ten times as
    long as it took, while the same lines move. Sixteen busy lines of a long record are such. */
const SLOW_SEARCH_MS = 40;

/** A line a protocol may be given: a digital one, or an analog trace read as levels. */
interface Source { name: string; put(bits: Uint8Array, mask: number): void }

/** What a capture offers: the digital lines taken, then the analog inputs. */
function sourcesOf(f: Frame): Source[] {
    const out: Source[] = [], logic = f.logic;
    if (logic) for (let n = 0; n < 16; n++) {
        if (!(f.lines >>> n & 1)) continue;
        out.push({ name: `D${n}`, put: (bits, mask) => { for (let i = 0; i < bits.length; i++) if (logic[i] >> n & 1) bits[i] |= mask; } });
    }
    f.traces.forEach((trace, input) => {
        if (!trace) return;
        out.push({
            name: profile.channels[input], put: (bits, mask) => {
                const found = edges(trace.volts);
                let level = found ? found.first : trace.volts[0] > 1.5, next = 0;
                for (let i = 0; i < bits.length; i++) {
                    while (found && next < found.edges.length && found.edges[next].at <= i) level = found.edges[next++].high;
                    if (level) bits[i] |= mask;
                }
            },
        });
    });
    return out;
}

/** The changes of the lines of a capture, in the order of `sourcesOf`. */
function tracksOf(f: Frame, sources: Source[], length: number): Track[] {
    const port = f.logic ? tracks(f.logic, 16).filter((_, n) => f.lines >>> n & 1) : [], one = new Uint8Array(length);
    return [...port, ...sources.slice(port.length).map(s => { one.fill(0); s.put(one, 1); return tracks(one, 1)[0]; })];
}

/** "I²C · SCL D2 · SDA D3". */
function busText(found: Found, names: readonly string[]): string {
    const p = PROTOCOLS.find(p => p.id === found.id)!;
    return [p.name, ...found.pins.flatMap((pin, wire) => pin < 0 ? [] : [`${p.wires[wire]} ${names[pin]}`])].join(" · ");
}

/** The byte a sample a protocol reads, and the bit each of its wires has in it. A parallel bus is read with its data as
    they stand: the first eight sources, the clock among them or in place of the last. */
function wired(p: Protocol, sources: Source[], chosen: readonly number[], length: number): { bits: Uint8Array; pins: number[] } {
    const bits = new Uint8Array(length);
    if (p.id === "parallel") {
        const clock = chosen[0] < 8 ? chosen[0] : 7;
        for (let k = 0; k < Math.min(8, sources.length); k++) if (k !== clock) sources[k].put(bits, 1 << k);
        sources[chosen[0]].put(bits, 1 << clock);
        return { bits, pins: [clock] };
    }
    return { bits, pins: chosen.map((s, wire) => { if (s < 0) return -1; sources[s].put(bits, 1 << wire); return wire; }) };
}

/** Whether two looks at a signal say the same: their numbers differ by no more than a measurement wavers. */
function same(a: Identity, b: Identity): boolean {
    const near = (x = 0, y = 0, by = 0) => Math.abs(x - y) <= by;
    return a.kind === b.kind && near(a.hz, b.hz, (a.hz ?? 0) * 0.005) && near(a.low, b.low, 0.07) && near(a.high, b.high, 0.07)
        && near(a.duty, b.duty, 0.01) && near(a.dutyTo, b.dutyTo, 0.02) && near(a.pulse, b.pulse, (a.pulse ?? 0) * 0.05)
        && (a.kind !== "steady" || near(a.level, b.level, 0.02));
}

const FAULTS: Record<Fault, string> = {
    "clipped": "The trace leaves the screen, the levels are not whole: change V/div or the position",
    "ac": "AC coupling hides the levels of the line: switch to DC",
    "silent-high": "The line is quiet and high: the sender is there and sends nothing",
    "silent-zero": "The line is at zero, and a UART line at rest is high: the sender is off, a wire is broken, or this is the input of a receiver",
    "silent-negative": "The line rests below zero: RS-232, a TTL adapter will not read it",
    "silent-odd": "The line is quiet between the levels: nothing drives it, or two outputs fight",
    "rs232": "RS-232 levels: a TTL adapter will not read them and may be damaged, an RS-232 converter is needed",
    "inverted": "The quiet line is low: the signal is inverted, an ordinary adapter reads rubbish",
    "low-high": "A zero does not come down: a weak output, two outputs on one line, or no common ground",
    "ones-weak": "Ones are too low: a 3.3 V or 5 V receiver needs about 2 V",
    "logic-1v8": "1.8 V logic: a 3.3 V adapter will not read it",
    "logic-5v": "5 V logic: not for an input that takes only 3.3 V",
    "two-levels": "Ones are not at the level of the quiet line: something else loads or drives the line",
    "off-speed": "The speed is off the standard one: a receiver fails beyond about 3 %",
    "odd-speed": "Not a standard speed: set the adapter to this one",
    "errors": "Bytes with framing or parity errors: another format, or a damaged signal",
    "slow-rise": "A slow rising edge: a weak pull-up, a long wire or a large capacitance",
    "slow-fall": "A slow falling edge: a weak output or a large capacitance",
    "noise": "Much noise on the levels: check the common ground",
    "spikes": "Spikes shorter than half a bit",
    "ringing": "Overshoot after the edges: a long wire, put a resistor at the sender",
    "coarse": "A bit is under 4 samples: shorten the time base for exact numbers",
};

/** The answer in a line, and what a second line adds to it. */
function answer(id: Identity, setting: Setting | undefined, format: string | undefined): [string, string[]] {
    // of a digital line no volts are told: what is empty falls out of the answer
    const span = id.logic ? "" : `${Math.abs(id.low) < 0.05 ? "0" : bare(fixed(id.low, 1))} … ${bare(fixed(id.high, 1))}`, pp = id.logic ? "" : `${(id.high - id.low).toFixed(2)} Vpp`;
    const hz = id.hz ? si(id.hz, "Hz", 3) : "", percent = (x: number) => Math.round(x * 100);
    const said = (...parts: string[]) => parts.filter(Boolean).join(" · ");
    const more: string[] = [];
    if (id.coarse) more.push(t("A pulse is under 3 samples: shorten the time base"));
    if ((id.kind === "irregular" || id.kind === "digital" || id.kind === "wave") && id.periods < 2) more.push(t("Under two periods on the screen: a longer time base would tell more"));
    switch (id.kind) {
        case "uart": {
            const form = format?.startsWith("7") ? format : `8${setting!.parity[0].toUpperCase()}1`;
            return [said("UART", `${Math.round(setting!.baud)} Bd`, form, setting!.invert ? t("inverted") : "", span), more];
        }
        case "onewire": return [said("1-Wire", span), more];
        case "nec": return [said(t("IR remote (NEC)"), span), more];
        case "square":
            if (BAUDS.some(b => Math.abs(id.hz! * 2 / b - 1) < 0.01)) more.push(t("The same as a UART sending 'U' with no pause"));
            return [said(t("Square wave"), hz, span), more];
        case "pwm": return [said(t("PWM"), hz, `${percent(id.duty!)}${id.dutyTo === undefined ? "" : `–${percent(id.dutyTo)}`} %`, span), more];
        case "servo": return [said(t("Servo pulse"), si(id.pulse!, "s", 3), hz), more];
        case "digital": return [said(t("Digital signal"), span, id.pulse ? `${t("shortest pulse")} ${si(id.pulse, "s", 2)}` : ""), more];
        case "sine": case "triangle": case "sawtooth": case "wave":
            return [said(t(SHAPES[id.kind]), hz, pp), more];
        case "irregular": return [said(t("Irregular signal"), pp), more];
        case "steady": return id.logic ? [t("Steady"), more] : [said(`${t("Steady")} ${bare(fixed(id.level, 2))}`, `${t("ripple")} ${si(id.high - id.low, "V", 2)}`, hz), more];
    }
}

const SHAPES = { sine: "Sine", triangle: "Triangle", sawtooth: "Sawtooth", wave: "Periodic signal" } as const;

export class Decoder {
    private kind: Kind | "" = ""; // what the line is, as told
    private candidate: Kind | "" = ""; // what the last capture read as
    private seen = 0; // when it came
    private readonly verdict = h("p", { class: "verdict" });
    private readonly info = h("p", { class: "note" });
    private told: { id: Identity; setting: Setting | undefined; format: string | undefined; text: string; notes: string; at: number } | undefined;
    private readonly report = h("div", { class: "line-report" });
    private checked = 0; // when the report was made
    private readonly log = new Dump();
    private sighted = new Map<string, number>(); // messages of the captures, and when each was last on one
    private pieced = 0; // when a piece of a line that does not pause went to the log
    /** A piece is logged once in this time, ms: a slow capture is shown again and again while it goes on, and what
        one shows is news only when its whole record has passed. */
    private every = CHECK_EVERY_MS;
    /** The UART frames of the capture whose line was in step earliest, seconds from the trigger: they say where the bytes
        begin in a capture that starts within one. */
    private known: Known[] = [];
    private knownFrom = Infinity;
    private noted: Note[] = [];
    private setting: Setting | undefined; // how the UART line is read: what its trace said
    private catching = false;
    private tail = ""; // the end of what ran by, for a wanted text that lies over two pieces
    private readonly words = new WordsView();
    private readonly once = h("input", { type: "checkbox", onchange: () => this.keep() });
    private readonly wanted = named(h("input", { type: "text", class: "wanted", placeholder: t("any word"), onchange: () => this.keep() }), t("Wait for this text"));
    private readonly catchKey = key("record", t("Catch words"), () => { if (this.catching) this.bench.unstream(); else this.start(); }, t("Catch"), "record");
    private readonly catchRow = split([h("label", { class: "check" }, icon("search"), this.wanted), h("label", { class: "check" }, this.once, h("span", { textContent: t("only the first") }))], [this.catchKey]);
    readonly content: Node[];
    private protocol: Protocol | undefined; // chosen by hand; undefined: told by the line itself
    private readonly options: Options = {};
    /** The line of each wire, as chosen; -1: not connected. */
    private readonly chosen = new Map<string, number>();
    private names: string[] = []; // of the lines the last capture had
    private readonly wires = h("div", {});
    /** The bus the lines were last found to be, with the names of the lines then. */
    private bus: { found: Found; names: string; at: number } | undefined;
    private searched: { of: string; found: Found[]; until: number } | undefined; // a slow search, not to be made again at once
    private paired = ""; // the pair the read line was part of on the last capture
    /** The answer over the last capture that was believed. */
    latest: { id: Identity; setting: Setting | undefined } | undefined;
    /** Told of the answer over each capture that is believed ( the probe mode ). */
    answered: ((id: Identity, setting: Setting | undefined, text: string, notes: string) => void) | undefined;
    private readonly bench: Bench;
    private readonly choice: HTMLSelectElement;

    constructor(bench: Bench) {
        this.bench = bench;
        const choose = this.choice = named(h("select", {}, h("option", { value: "", textContent: t("What is on the probe") }),
            ...PROTOCOLS.map(p => h("option", { value: p.id, textContent: p.name }))), t("Read as"));
        choose.onchange = () => {
            this.protocol = PROTOCOLS.find(p => p.id === choose.value);
            const found = this.bus?.found;
            if (found && found.id === choose.value) { // the wires stand as they were found, to be changed from there
                found.pins.forEach((pin, wire) => this.chosen.set(`${found.id}.${wire}`, pin));
                this.options.mode = found.options.mode;
            }
            this.keep();
            if (this.catching) this.bench.unstream();
            this.renew();
            this.bench.annotate([]);
            this.catchRow.hidden = !!this.protocol || !profile.instrument.MAX_STREAM_HZ;
            this.showWires();
            this.bench.reread();
        };
        this.content = [
            field(t("Read as"), choose), this.wires, this.verdict, this.info, this.report, this.catchRow, this.log.el,
            h("div", { class: "keys end" }, key("trash", t("Clear"), () => this.forget(), t("Clear"))),
            h("p", { class: "note", textContent: t("The instrument tells what is on the probe. A few periods of it have to be on the screen: Auto set finds the time base.") }),
        ];
        this.catchRow.hidden = !profile.instrument.MAX_STREAM_HZ; // words are caught off the stream
        this.restore();
    }

    /** How the signal is read, as it was left on this instrument. */
    private restore(): void {
        const was = load("Decoder", profile.instrument.INSTRUMENT);
        if (!was) return;
        this.wanted.value = was.wanted ?? "";
        this.once.checked = was.only_first;
        if (was.spi_mode_hasValue) this.options.mode = was.spi_mode;
        this.options.lsbFirst = was.lsb_first;
        for (const w of was.wires ?? []) if (w) this.chosen.set(`${w.protocol}.${w.wire}`, w.line);
        this.protocol = PROTOCOLS.find(p => p.id === was.protocol);
        this.choice.value = this.protocol?.id ?? "";
        this.catchRow.hidden = !!this.protocol || !profile.instrument.MAX_STREAM_HZ;
        this.showWires();
    }

    private keep(): void {
        const pack = fresh("Decoder");
        pack.instrument = profile.instrument.INSTRUMENT;
        pack.protocol = this.protocol?.id ?? "";
        pack.wires = [...this.chosen].slice(0, 64).map(([at, line]) => {
            const choice = new Viewer.Viewer_.WireChoice(), dot = at.lastIndexOf(".");
            choice.protocol = at.slice(0, dot);
            choice.wire = +at.slice(dot + 1);
            choice.line = line;
            return choice;
        });
        if (this.options.mode === undefined) pack.spi_mode_to_null();
        else pack.spi_mode = this.options.mode;
        pack.lsb_first = !!this.options.lsbFirst;
        pack.wanted = this.wanted.value.slice(0, 200);
        pack.only_first = this.once.checked;
        save("Decoder", pack);
    }

    /** Reads as the protocol of this id from now on, as "Read as" does; "" - what the line tells by itself. */
    choose(id: string): void {
        if ((this.protocol?.id ?? "") === id) return;
        this.choice.value = id;
        this.choice.onchange?.(new Event("change"));
    }

    /** A select for every wire of the chosen protocol, over the lines the captures have. */
    private showWires(): void {
        const p = this.protocol;
        const pick = (name: string, options: [string, string][], value: string, change: (v: string) => void) => {
            const el = h("select", { onchange: () => { change(el.value); this.keep(); this.sighted.clear(); this.bench.reread(); } }, ...options.map(([v, text]) => h("option", { value: v, textContent: text })));
            el.value = value;
            return field(name, el);
        };
        if (!p) return this.wires.replaceChildren();
        const lines: [string, string][] = [["-1", "—"], ...this.names.map((n, i): [string, string] => [`${i}`, n])];
        const rows = p.wires.map((wire, i) => pick(wire, lines, `${this.pin(p, i)}`, v => this.chosen.set(`${p.id}.${i}`, +v)));
        if (p.id === "spi") rows.push(
            pick(t("SPI mode"), [["", t("Auto")], ["0", "0"], ["1", "1"], ["2", "2"], ["3", "3"]], `${this.options.mode ?? ""}`, v => this.options.mode = v === "" ? undefined : +v),
            pick(t("Bit order"), [["0", "MSB"], ["1", "LSB"]], this.options.lsbFirst ? "1" : "0", v => this.options.lsbFirst = v === "1"));
        this.wires.replaceChildren(...rows);
    }

    /** The line of a wire: the one chosen, else the lines in their order; a single wire takes the line that is read. */
    private pin(p: Protocol, wire: number): number {
        const chosen = this.chosen.get(`${p.id}.${wire}`);
        if (chosen !== undefined && chosen < this.names.length) return chosen;
        if (p.wires.length === 1) return this.readLine();
        if (p.id === "uart" && wire) return -1; // the second direction only when it is asked for
        return wire < this.names.length ? wire : -1;
    }

    /** The place among the lines of the one the knobs are of. */
    private readLine(names = this.names): number {
        const s = this.bench.panel().settings;
        return Math.max(0, names.indexOf(s.digitalFocus || !s.inputs ? `D${s.logicBit}` : profile.channels[s.active]));
    }

    /** A capture read by the chosen protocol, or by the bus that was found; how many words it gave. */
    private readBy(p: Protocol, frame: Frame, options = this.options, found?: readonly number[]): number {
        const sources = sourcesOf(frame), names = sources.map(s => s.name);
        if (names.join() !== this.names.join()) { this.names = names; this.showWires(); }
        const chosen = p.wires.map((_, i) => found?.[i] ?? this.pin(p, i));
        this.report.replaceChildren();
        if (chosen.slice(0, p.needs).some(pin => pin < 0)) {
            this.verdict.textContent = p.name;
            this.info.textContent = t("This protocol has more wires than the inputs that are taken: take more lines");
            this.bench.annotate([]);
            return 0;
        }
        const { bits, pins } = wired(p, sources, chosen, frame.logic?.length ?? frame.traces.find(x => x)?.volts.length ?? 0);
        const read = p.read(bits, frame.rate, pins, options), dt = 1 / frame.rate;
        this.verdict.textContent = `${p.name} · ${read.words.length}`;
        this.info.textContent = read.note ? t("A bit is under 4 samples: shorten the time base for exact numbers")
            : read.words.length ? "" : t("Nothing is read: check the wires, the time base and the trigger");
        this.every = Math.max(CHECK_EVERY_MS, bits.length * dt * 1000);
        this.logMessages(p.name, read.words, bits.length);
        this.bench.annotate(read.words.slice(0, MOST_NOTES).map(w => ({ from: (w.from - frame.triggerIndex) * dt, to: (w.to - frame.triggerIndex) * dt, text: w.text, short: w.short, bad: w.bad })));
        return read.words.length;
    }

    private search(lines: Track[], length: number, rate: number, of: string, now: number): Found[] {
        const last = this.searched;
        if (last && last.of === of && now < last.until) return last.found;
        const found = detect(lines, length, rate), took = performance.now() - now;
        this.searched = took > SLOW_SEARCH_MS ? { of, found, until: now + 10 * took } : undefined;
        return found;
    }

    /** What the lines of a capture carry together. `told`: a bus was found and read, nothing more is to be said. Else the
        read line is told by itself; `pair`: it goes with another one, and so is no serial line. */
    private together(frame: Frame): { told: boolean; pair?: string[]; beside: string } {
        const sources = sourcesOf(frame);
        if (sources.length < 2) return { told: false, beside: "" };
        const names = sources.map(s => s.name), length = frame.logic?.length ?? frame.traces.find(x => x)!.volts.length;
        const lines = tracksOf(frame, sources, length), read = this.readLine(names);
        const now = performance.now(), key = names.join();
        const found = this.search(lines, length, frame.rate, `${key} ${length} ${frame.rate} ${lines.map(l => +(l.at.length > 1)).join("")}`, now);
        const quiet = !(lines[read].at.length > 1);
        // the bus of the read line; a resting line gives way to any bus
        const shown = found.find(f => f.pins.includes(read)) ?? (quiet ? found[0] : undefined);
        if (shown) this.bus = { found: shown, names: key, at: now };
        else if (this.bus && (this.bus.names !== key || now - this.bus.at > BUS_HOLD_MS || !quiet && !this.bus.found.pins.includes(read))) this.bus = undefined;
        if (this.bus) {
            const { id, pins, options } = this.bus.found;
            const count = this.readBy(PROTOCOLS.find(p => p.id === id)!, frame, options, pins);
            const told = busText(this.bus.found, names);
            this.verdict.textContent = `${told} · ${count}`;
            // two data lines of SPI look alike: which of them the master drives is not to be seen
            const more = [...found.filter(f => f !== shown && f.id !== id).map(f => busText(f, names)),
                ...(id === "spi" && pins[2] >= 0 ? [t("Which data line is MOSI the signal does not say: choose SPI to swap them")] : [])];
            if (more.length) this.info.textContent = [this.info.textContent, ...more].filter(Boolean).join(". ");
            this.latest = undefined;
            this.told = undefined;
            this.kind = this.candidate = "";
            this.bench.say(told);
            return { told: true, beside: "" };
        }
        const pair = bond(lines, read, length);
        return { told: false, pair: pair?.map(i => names[i]), beside: found.map(f => busText(f, names)).join(". ") };
    }

    /** The whole messages of a capture to the log - words with no long pause between them. One seen a moment ago is not
        news; one that touches an end of the capture may go on past it. */
    private logMessages(name: string, words: readonly Word[], length: number): void {
        const sizes = words.map(w => w.to - w.from).sort((a, b) => a - b), pause = 2 * sizes[sizes.length >> 1], at = Date.now();
        let whole = false;
        for (let i = 1, from = 0; i <= words.length; i++) {
            if (i < words.length && words[i].from - words[i - 1].to <= pause) continue;
            const first = words[from], last = words[i - 1], message = words.slice(from, i);
            from = i;
            if (first.from <= pause || length - last.to <= pause) continue;
            whole = true;
            const text = `${name}: ${message.map(w => w.text).join(" · ")}`, before = this.sighted.get(text);
            this.sighted.set(text, at);
            if (before === undefined || at - before >= PAUSE_MS) this.log.line(text, at);
        }
        // a line that does not pause has no whole message on any capture: what one shows is logged once a second
        if (!whole && words.length > 2 && at - (this.sighted.get(name) ?? 0) >= this.every) {
            this.sighted.set(name, at);
            this.log.line(`${name}: … ${words.slice(1, -1).map(w => w.text).join(" · ")} …`, at);
        }
        if (this.sighted.size > 1000) this.sighted.clear();
    }

    /** Looks anew: nothing that was found before holds. */
    private forget(): void {
        this.log.clear();
        this.words.clear();
        this.renew();
    }

    /** Another point is on the probe: how the line was read says nothing of it. The log stays. */
    renew(): void {
        this.kind = this.candidate = "";
        this.setting = undefined;
        this.latest = undefined;
        this.bus = this.searched = undefined;
        this.known = [];
        this.knownFrom = Infinity;
        this.noted = [];
        this.checked = 0;
        this.sighted.clear();
        this.told = undefined;
        this.verdict.textContent = this.info.textContent = "";
        this.report.replaceChildren();
        this.bench.say("");
    }

    /** Listens to the line and takes every word that comes, until stopped. */
    private start(): void {
        if (!this.bench.device().connected) return;
        // the speed the captures spoke sets the rate of the stream; unknown yet, the fastest stream measures it
        const known = this.setting?.baud ?? 0;
        const asked = known ? known * SAMPLES_PER_BIT : FASTEST;
        if (known * 3 > FASTEST) { this.bench.toast(t("Too fast a baud rate for the stream"), true); return; }
        let listener: Listener | undefined, used: Line | undefined;
        this.bench.lab.show("words", t("Caught words"), host => host.append(this.words.el), () => { if (this.catching) this.bench.unstream(); });
        this.catching = true;
        this.tail = "";
        this.catchKey.classList.add("on");
        this.words.status(t("Listening to the line"));
        this.bench.stream(asked, {
            samples: (v, line) => {
                if (!used || line.rate !== used.rate || line.step !== used.step) { // another scale: the line is listened to anew
                    used = line;
                    const floor = Math.max(0.3, 8 / 256 * (line.high - line.low));
                    const measure = (traffic: Float32Array) => { const found = edges(traffic, floor); return found ? findBaud(found, 1 / line.rate) : 0; };
                    listener = new Listener(floor, line.rate, this.setting?.baud ?? 0, measure, caught => this.hear(caught, used!, listener!));
                    this.waiting(line.rate);
                }
                listener!.feed(v);
            },
            lost: () => listener?.break(),
            ended: () => {
                this.catching = false;
                this.catchKey.classList.remove("on");
                this.words.status(t("Stopped"));
            },
        });
    }

    private waiting(rate: number): void {
        const baud = this.setting?.baud;
        this.words.status(`${t("Waiting for a word")} · ${baud ? `${Math.round(baud)} Bd` : t("the speed is told by the first one")} · ${si(rate, "S/s")}`);
    }

    private hear(caught: Caught, line: Line, listener: Listener): number | void {
        if (!this.catching) return;
        const rate = line.rate;
        const runs = caught.cut || caught.joined; // a piece of a line that does not pause, or of a very long message
        const v = Float64Array.from(caught.codes);
        const { report, setting } = this.look(v, 1 / rate, line);
        if (!setting) return v.length;
        const { words } = uart(v, 1 / rate, setting);
        if (!words.length) return v.length; // a spike, not a word
        this.take(setting);
        this.show(report, false, line);
        if (words.length >= 3 && words.every(w => !w.bad)) listener.tune(setting.baud); // the sender may have changed its speed
        const bytes = words.map(w => w.byte!), bad = words.map(w => !!w.bad), wanted = this.wanted.value, at = Date.now();
        if (runs) return this.run(caught, rate, setting, words, bytes, bad, wanted, at);
        this.waiting(rate);
        if (wanted && !String.fromCharCode(...bytes).includes(wanted)) return;
        this.words.add({ first: at, at, bytes, bad, words, volts: v, seconds: v.length / rate, cut: caught.cut, count: 1 });
        this.log.add(bytes, bad, at, true);
        if (this.once.checked) this.bench.unstream();
    }

    /** Bytes that run on: all of them are shown, a wanted text only says when to stop. Answers how far they were read:
        the next piece goes on from the middle of the last stop bit. */
    private run(caught: Caught, rate: number, setting: Setting, words: Word[], bytes: number[], bad: boolean[], wanted: string, at: number): number {
        const bit = rate / setting.baud, end = words[words.length - 1].to;
        const gaps = words.map((w, i) => w.from - (i ? words[i - 1].to : caught.joined ? 0 : w.from) >= bit * 10);
        this.words.status(`${t("Reading without a pause")} · ${Math.round(setting.baud)} Bd · ${si(rate, "S/s")}`);
        this.words.flow(bytes, bad, gaps, at);
        this.log.flow(bytes, bad, gaps, at);
        const text = this.tail + String.fromCharCode(...bytes);
        this.tail = wanted.length > 1 ? text.slice(1 - wanted.length) : "";
        if (this.once.checked && text.includes(wanted)) this.bench.unstream();
        return Math.floor(end - bit / 2);
    }

    /** What the trace says of the line, and how to read it. */
    private look(v: ArrayLike<number>, dt: number, of: { low: number; high: number; step: number; ac: boolean }): { report: LineReport; setting: Setting | undefined } {
        const report = checkLine(v, dt, { ac: of.ac, clipped: clipped(v, of.low, of.high, of.step) });
        return { report, setting: settle(v, dt, this.setting, report.setting) };
    }

    /** Reads the line this way from now on. */
    private take(setting: Setting): void {
        const was = this.setting;
        if (was && was.parity === setting.parity && was.invert === setting.invert && Math.abs(setting.baud / was.baud - 1) < 0.02) return;
        this.known = []; // what was read another way says nothing
        this.knownFrom = Infinity;
        this.setting = setting;
    }

    /** What a receiver would meet on this line. */
    /** `logic` - of a digital line: what a receiver would meet in volts and in the slopes of the edges is not told. */
    private show(r: LineReport, logic?: boolean, of?: { rate?: number }): void {
        const now = performance.now();
        if (now - this.checked < CHECK_EVERY_MS) return;
        this.checked = now;
        const volt = (x: number) => bare(fixed(x, 2)), edge = (s: number | undefined) => s === undefined ? `< ${si(r.sample * 1.5, "s", 2)}` : si(s, "s", 2);
        const all: [string, string][] = r.silent ? [["Levels", volt(r.low)]] : [
            ["Levels", `${volt(r.low)} … ${volt(r.high)}${r.rest === undefined ? "" : ` · ${t("quiet")} ${volt(r.rest)}`}`],
            ...(r.baud ? [["Speed", `${Math.round(r.baud)} Bd · ${r.standard} ${r.off! < 0 ? "−" : "+"}${Math.abs(r.off! * 100).toFixed(1)} %`] as [string, string]] : []),
            ...(r.format ? [["Format", `${r.format}${r.setting!.invert ? ` · ${t("inverted")}` : ""} · ${t("bytes")} ${r.bytes}, ${t("errors")} ${r.errors}`] as [string, string]] : []),
            ["Edges", `${t("rise")} ${edge(r.rise)}, ${t("fall")} ${edge(r.fall)}`],
            ["Noise", volt(r.noise)],
        ];
        const facts = logic ? all.filter(([name]) => name === "Speed" || name === "Format") : all;
        // the stream is not smoothed; a capture is read before the smoothing of the screen, but it may be averaged
        const smoothed = !of && this.bench.panel().settings.channel.some(c => c.smoothing > 0);
        this.report.replaceChildren(
            ...facts.map(([name, value]) => h("div", {}, h("small", { textContent: t(name) }), " " + value)),
            ...r.findings.map(f => h("p", { class: f.bad ? "bad" : "warn", textContent: `${t(FAULTS[f.fault])}${f.value ? ` ( ${f.value} )` : ""}` })),
            ...(r.findings.length ? [] : [h("p", { class: "ok", textContent: t("Nothing wrong is seen on the line") })]),
            ...(smoothed ? [h("p", { class: "note", textContent: t("Smoothing is on: short spikes and ringing are hidden") })] : []));
    }

    /** The whole messages of a capture to the log. A capture is a look at the line now and then: a message seen a moment
        ago is the same news, not a new one. */
    private tell(words: readonly Word[], bit: number, length: number, step: number | undefined): void {
        const at = Date.now();
        if (words.length && this.log.quietFor(at) < PAUSE_MS) this.log.busy(at);
        const whole = messages(words, bit, length, step);
        for (const message of whole) {
            const bytes = message.map(w => w.byte!), bad = message.map(w => !!w.bad), key = `${bytes}/${bad}`;
            const before = this.sighted.get(key);
            this.sighted.set(key, at);
            if (before === undefined || at - before >= PAUSE_MS) this.log.add(bytes, bad, at, false);
        }
        if (this.sighted.size > 1000) this.sighted.clear();
        // a line that does not pause: a piece of what this capture shows, once a second
        const cut = piece(words, whole, step);
        if (cut.length && at - this.pieced >= this.every) {
            this.pieced = at;
            this.log.add(cut.map(w => w.byte!), cut.map(w => !!w.bad), at, false);
        }
    }

    /** The answer over the trace and in the section. It stands while the signal does, and changes no faster than it can
        be read - another kind of signal is told at once. */
    private tellAnswer(id: Identity, format: string | undefined, text: string, notes: string, now: number): void {
        const was = this.told;
        const moved = !was || !same(was.id, id) || was.setting !== this.setting || was.format !== format || was.notes !== notes;
        if (moved && (!was || was.id.kind !== id.kind || now - was.at >= TELL_EVERY_MS)) {
            this.told = { id, setting: this.setting, format, text, notes, at: now };
            this.verdict.textContent = text;
            this.info.textContent = notes;
        }
        this.bench.say(this.told!.text);
    }

    /** Keeps the frames of the capture in step earliest; a later one that says otherwise is a new message. */
    private remember(now: Known[], from: number, bitTime: number): void {
        if (!now.length) return;
        const end = now[now.length - 1].at;
        const changed = this.known.some(k => k.at >= from && k.at <= end && !now.some(n => n.byte === k.byte && Math.abs(n.at - k.at) < bitTime));
        if (changed || from <= this.knownFrom) { this.known = now; this.knownFrom = from; }
    }

    /** `whole` - the capture with all its lines, for a chosen protocol; without it the line itself tells ( probe mode ). */
    see(line: Capture, whole?: Frame): void {
        if (this.protocol && whole) { this.readBy(this.protocol, whole); return; }
        const several = whole && this.together(whole);
        this.catchRow.hidden = !!several?.told || !profile.instrument.MAX_STREAM_HZ;
        if (several?.told) return;
        const frame = line;
        const v = frame.samples, dt = 1 / frame.sampleRateHz; // read, neither kept nor changed
        this.every = Math.max(CHECK_EVERY_MS, v.length * dt * 1000);
        const { report, setting } = this.look(v, dt, frame);
        const id = identify(v, dt, report, setting, frame.least);
        id.logic = frame.logic;
        // a line that goes with another one may read like a serial line: it is not named as one. Of a line already read
        // as a UART two captures running have to say so: by chance a serial line goes with a counter once in a while
        const pair = several?.pair?.join() ?? "", clocked = pair !== "" && (this.kind !== "uart" || pair === this.paired);
        this.paired = pair;
        if (clocked && (id.kind === "uart" || id.kind === "onewire" || id.kind === "nec")) {
            this.verdict.textContent = `${t("Clock and data")}: ${several!.pair!.join(" · ")}`;
            this.info.textContent = [t("The protocol is not recognized: choose it in Read as"), several!.beside].filter(Boolean).join(". ");
            this.report.replaceChildren();
            this.latest = this.told = undefined;
            this.kind = this.candidate = "";
            this.noted = [];
            this.bench.annotate([]);
            this.bench.say("");
            return;
        }
        // one capture that reads as something else is not believed until the next says so too - unless captures are rare
        const now = performance.now(), rare = now - this.seen > 700 || frame.triggerMode === 2;
        const sure = !this.kind || id.kind === this.kind || id.kind === this.candidate || rare;
        this.seen = now;
        this.candidate = id.kind;
        if (!sure) return;
        if (id.kind !== this.kind) {
            this.kind = id.kind;
            this.noted = [];
            this.checked = 0;
        }
        let words: readonly Word[] = id.words, endless = false, protocol: string | undefined;
        if (id.kind === "uart") {
            this.take(setting!);
            const zero = frame.triggerIndex;
            const r = uart(v, dt, this.setting!, this.known.map(k => ({ at: zero + k.at / dt, byte: k.byte })));
            if (r.step) this.remember(r.words.filter(w => w.from >= r.step! && !w.bad).map(w => ({ at: (w.from - zero) * dt, byte: w.byte! })), (r.step - zero) * dt, 1 / r.baud);
            words = r.words;
            endless = !r.step && words.length >= 3; // no pause: nothing of it is a whole message
            // bytes whose sums and frames say what they are: told by that name, message by message
            const over = carried(r.words, this.setting!);
            if (over) {
                protocol = over.name;
                words = over.words;
            }
            // the log keeps the bytes where they are the text itself
            if (over && over.id !== "nmea") this.logMessages(over.name, words, v.length);
            else this.tell(r.words, 1 / (this.setting!.baud * dt), v.length, r.step);
        } else if (words.length) this.log.line(words.map(w => w.text).join(" "), Date.now());
        const [plain, more] = answer(id, this.setting, report.format);
        const told = protocol ? `${protocol} · ${plain}` : plain;
        if (several?.beside) more.push(several.beside);
        const notes = [...more, ...(endless ? [t("The line sends without pauses: Catch reads every byte of it")] : []), ...(frame.ac ? [t("AC coupling hides the real levels: switch to DC")] : [])];
        this.tellAnswer(id, report.format, told, notes.join(". "), now);
        this.latest = { id, setting: this.setting };
        this.answered?.(id, this.setting, told, notes.join(". "));
        // what a receiver would meet is told of a serial line, and of one that is silent or not yet understood
        if (id.kind === "uart" || id.kind === "steady" || id.kind === "digital") this.show(report, frame.logic);
        else this.report.replaceChildren();
        // a word where it was, give or take the noise of an edge, stays where it was: the eye sees a step of one pixel
        this.noted = words.map(w => {
            const from = (w.from - frame.triggerIndex) * dt, to = (w.to - frame.triggerIndex) * dt;
            const was = this.noted.find(n => n.text === w.text && Math.abs(n.from - from) < (to - from) / 40);
            return { from: was?.from ?? from, to: was?.to ?? to, text: w.text, short: w.short, bad: w.bad };
        });
        this.bench.annotate(this.noted);
    }
}
