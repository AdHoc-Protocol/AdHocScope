// The STM32F103 Blue Pill as the screen sees it ( device.ts ): two analog inputs, eight logic inputs on their own pins,
// a square wave, captures and a stream without gaps.
//
// The pins of the board: CH1 - PA1, CH2 - PA3 ( without a front end 0 .. 3.3 V only ), the logic inputs D0 .. D7 -
// PB8 .. PB15, the square wave generator - PA8, USB - PA11 and PA12, the LED - PC13.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Link from "../../../common/typescript/protocol/Viewer/gen/STM32F103Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/STM32F103Link/Actor0";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { LinkDevice } from "../link.ts";
import { profileOf } from "../profile.ts";
import { COLUMNS, UNITS_PER_DIV, type ChannelSettings, type Device, type Driver, type GeneratorState, type Profile, type Settings, type Told } from "../device.ts";
import { bestPlace, channelTo, overlaid, placed, placeOfRange, replaced, timeTo, triggerTo, type Placing } from "../follow.ts";
import { BoardFollow, type TimeBase } from "./g4/board.ts";
import { CodedFrame, CodedPiece, CodedStream, hysteresisOf } from "./coded.ts";
import { decodeLogic } from "./g4/logic.ts";

const F103 = Viewer.STM32F103_, api = Actor0.Start;
type Conn = InstanceType<typeof Link>;
type Mode = Viewer.STM32F103_.Mode;
type Info = Viewer.STM32F103_.Info;
type Calibration = Viewer.STM32F103_.Calibration;

const ONE = 0 as Mode, BOTH = 1 as Mode, LOGIC = 2 as Mode, CH2 = 3 as Mode;
const FROM_LOGIC = 2 as Viewer.STM32F103_.TriggerSource;
const PEAK = 2, AVERAGE = 1;
const RANGES = 8;                                        // of an input, in Calibration.uv_per_code
const LINES = 0xFF;
/** Above this rate the board gives one analog input to both converters in turn ( acq.c ). */
const IN_TURN_HZ = 1_500_000;
const TURBO_KEPT = "adhocscope.f103.turbo";
const turboKept = (): boolean => { try { return globalThis.localStorage?.getItem(TURBO_KEPT) !== "off"; } catch { return true; } };
/** Instants a second the converters make where Info does not say: of one input, of both, of the lines, mixed. */
const RATE_ONE = 5_142_857, RATE_BOTH = 2_571_428, RATE_LOGIC = 6_000_000, RATE_MIXED = 1_714_285;
/** Instants the capture memory holds at the most. */
const MOST = { one: 6000, both: 2900, logic: 12_000, mixedOne: 3900, mixedBoth: 2300 };
const STREAM = [1000, 10_000, 50_000, 100_000, 200_000, 350_000, 400_000, 700_000];
const STREAM_LOGIC = [1_000_000, 2_000_000, 4_000_000, 6_000_000];
const PROBLEM_WORDS = [
    "The link cannot carry the stream: some of it is lost", "Writing to the memory of the instrument failed", "The instrument is busy",
    "The gateway has no instrument", "The gateway has no such recording", "The gateway could not write the recording",
];

const modeOf = (s: Settings): Mode => {
    const inputs = s.inputs & 3;
    return inputs === 3 ? BOTH : inputs === 2 ? CH2 : inputs === 1 || !s.lines ? ONE : LOGIC;
};
/** The analog input the trigger watches: of one input, that one. */
const watched = (s: Settings): number => (s.inputs & 3) === 3 ? +(s.source === 1) : +((s.inputs & 3) === 2);
const clamp = (v: number, min: number, max: number) => Math.min(max, Math.max(min, v));
const items16 = (list: { array(): Uint16Array; size: number } | undefined) => list?.array().subarray(0, list.size);
const items8 = (list: { array(): Uint8Array; size: number } | undefined) => list?.array().subarray(0, list.size);

interface Trigger { mode?: number; source?: number; edge?: number; level?: number; hysteresis?: number; logic_bit?: number; running?: boolean }
interface Generator { on?: boolean; frequency_hz?: number; duty_permille?: number }
interface Subscription { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }

/** The device of each connection: the handlers of the packs are one for all of them. */
const devices = new WeakMap<object, F103Device>();

export class F103Device extends LinkDevice<Conn> implements Device {
    private readonly constants = profileOf(instrumentOf(new Link().id)!);
    readonly profile: Profile = {
        ...this.constants,
        generators: this.constants.generators.map(g => ({ ...g, pin: "PA8" })),
        notes: {
            analog: "CH1: PA1, CH2: PA3. Without a front end: 0 … 3.3 V.",
            lines: "D0 … D7: PB8 … PB15, 0 … 3.3 V.",
            generators: ["A square wave of 0 … 3.3 V on PA8."],
        },
    };
    private settings: Settings | undefined;
    private ready = false;
    private about: Info | undefined;
    private calibration: Calibration | undefined;
    private horizontal: { mode: Mode; rate_hz: number; length: number; with_logic: boolean; acquire: number; pretrigger: number } | undefined;
    /** The order of the time base whose place of the trigger is not yet checked against the record taken. */
    private placing: Placing | undefined;
    /** What the instrument last told of its trigger and of the front end of each input. */
    private triggering: Trigger = {};
    private readonly fronts: ({ range: number; offset: number } | undefined)[] = [];
    /** What the instrument was last known to have, and whose it is. */
    private readonly atBoard = new BoardFollow(told => this.followed(told), (told, code) => this.levelTold(told, code));
    /** The noise reject of an instrument taken as it stood is its own until the trigger is set from this page. */
    private theirNoise = false;
    /** Frames asked for set a stopped instrument running: a page that comes to one stopped by others waits. */
    readonly framesStart = true;
    /** Turbo: the wait for the next rest of the line, and whether one is on. */
    private turboTimer: ReturnType<typeof setTimeout> | undefined;
    private resting = false;
    private restDue = false;
    /** The person lets turbo be used; kept by this browser. */
    private turboAllowed = turboKept();
    private told: Subscription | undefined;
    private armed: boolean | undefined;
    private wave: (Required<Generator> & { actual_mhz: number }) | undefined;
    private hysteresis: number | undefined;
    /** What was last sent, not to send it again. */
    private readonly verticals: string[] = [];
    private readonly smoothed: number[] = [];
    private aimed: Trigger | undefined;
    /** Fields not yet sent: a later order adds to them. */
    private order: Trigger = {};
    private generated: Generator = {};
    private wanted: Subscription = {};
    private scale: Viewer.STM32F103_.StreamScale | undefined;
    /** 8 bit values of the stream were asked, or told so. */
    private eight = false;
    private streamed: CodedStream | undefined;
    private readonly pieces = new CodedPiece();

    constructor() { super(Link); }

    // ------------------------------------------------------------------------------------ the link

    protected opened(): void {
        devices.set(this.conn!, this);
        this.send("state", conn => api.send_GetState(conn));
        this.subscribe({ settings: true });
    }

    protected override closed(): void {
        this.ready = false;
        this.about = undefined;
        this.calibration = undefined;
        this.horizontal = undefined;
        this.triggering = {};
        this.fronts.length = 0;
        this.theirNoise = false;
        this.atBoard.reset();
        this.told = undefined;
        this.armed = undefined;
        this.wave = undefined;
        this.hysteresis = undefined;
        this.scale = undefined;
        this.streamed = undefined;
        clearTimeout(this.turboTimer);
        this.turboTimer = undefined;
        this.verticals.length = 0;
        this.aimed = undefined;
        this.order = {};
        this.generated = {};
        this.wanted = {};
        this.eight = false;
    }

    // ------------------------------------------------------------------------------------ what the instrument tells

    onInfo(p: Info): void {
        this.about = p;
        this.emit("state");
    }

    onCalibration(p: Calibration): void {
        this.calibration = p;
        const s = this.panel;
        if (s) {
            // ranges, offsets and the level are codes of its scales: what this page set is written anew; of what
            // another set, the screen only takes the new meaning
            const told: Told = {};
            for (const i of [0, 1]) {
                if (this.atBoard.mine(`vertical${i}`)) this.vertical(s, i);
                else {
                    const patch = this.channelTold(s, i);
                    if (patch) channelTo(told, i, patch);
                }
            }
            const code = this.triggering.level;
            if (this.atBoard.mine("level")) {
                const aim = this.aim(overlaid(s, told));
                this.aimed = aim;
                if (aim.level !== code) this.sendOrder({ level: aim.level });
            } else if (code !== undefined) this.levelTold(told, code);
            if (told.channels || told.trigger) this.emit("panel", told);
        }
        this.emit("state");
    }

    onHorizontal(p: Viewer.STM32F103_.Horizontal): void {
        this.horizontal = {
            mode: p.mode_hasValue ? p.mode : this.horizontal?.mode ?? ONE,
            rate_hz: p.rate_hz ?? this.horizontal?.rate_hz ?? 0, length: p.length ?? this.horizontal?.length ?? 0,
            with_logic: p.with_logic_hasValue ? p.with_logic : this.horizontal?.with_logic ?? false,
            acquire: p.acquire_hasValue ? p.acquire : this.horizontal?.acquire ?? 0,
            pretrigger: p.pretrigger_permille ?? this.horizontal?.pretrigger ?? 0,
        };
        this.settle();
        const s = this.panel;
        if (s) this.atBoard.hasTime(this.timeTold(s));
        this.emit("state");
        this.turboCycle(0);
    }

    onVertical(p: Viewer.STM32F103_.Vertical): void {
        const get = F103.Vertical.get, has = F103.Vertical.hasValue, input = get.channel(p) as number;
        const front = this.fronts[input] = {
            range: has.input_range(p) ? get.input_range(p)! : this.fronts[input]?.range ?? 0,
            offset: has.offset(p) ? get.offset(p)! : this.fronts[input]?.offset ?? 2048,
        };
        // what the board has now is what the next order of the panel is compared with
        const now = this.verticals[input] = `${front.range} ${front.offset}`, s = this.panel;
        // one number of the two codes, as the follower compares numbers
        if (s) this.atBoard.has(`vertical${input}`, front.range * 0x10000 + front.offset, told => {
            const patch = this.channelTold(overlaid(s, told), input);
            if (patch) channelTo(told, input, patch);
        });
    }

    onTrigger(p: Viewer.STM32F103_.Trigger): void {
        const get = F103.Trigger.get, has = F103.Trigger.hasValue, t = this.triggering;
        if (has.mode(p)) t.mode = get.mode(p)!;
        if (has.source(p)) t.source = get.source(p)!;
        if (has.edge(p)) t.edge = get.edge(p)!;
        if (has.level(p)) t.level = get.level(p)!;
        if (has.hysteresis(p)) t.hysteresis = get.hysteresis(p)!;
        if (has.logic_bit(p)) t.logic_bit = get.logic_bit(p)!;
        if (has.running(p)) t.running = get.running(p)!;
        if (F103.Trigger.hasValue.running(p)) this.armed = F103.Trigger.get.running(p);
        if (this.panel) this.triggerHeard(t);
        this.emit("state");
        this.turboCycle(0);
    }

    onGenerator(p: Viewer.STM32F103_.Generator, actual_mhz: number): void {
        const get = F103.Generator.get;
        this.wave = { on: get.on(p), frequency_hz: get.frequency_hz(p), duty_permille: get.duty_permille(p), actual_mhz };
        this.emit("state");
    }

    onSubscription(p: Viewer.STM32F103_.Subscription): void {
        const get = F103.Subscription.get;
        this.told = { frames: get.frames(p), stream_hz: get.stream_hz(p), stream_8_bit: get.stream_8_bit(p), settings: get.settings(p) };
        this.eight = this.told.stream_8_bit!;
        if (!this.ready && this.about) {                 // the last of the state
            this.ready = true;
            this.emit("ready");
        } else this.emit("state");
    }

    onProblem(p: Viewer.STM32F103_.Problem): void {
        const code = F103.Problem.get.code(p) as number;
        this.emit("problem", PROBLEM_WORDS[code] ?? `Problem ${code}`);
    }

    onLost(count: number, first: number): void { this.emit("lost", count, first); }

    onFrame(p: Viewer.STM32F103_.Frame, record: number): void {
        const mode = p.mode, peak = p.acquire === PEAK && mode !== LOGIC;
        const frame = new CodedFrame(record, p.rate_hz, p.trigger_index, peak, p.triggered);
        this.rooms.next();
        const ch1 = items16(p.ch1), ch2 = items16(p.ch2), front = !!this.calibration?.front_end;
        if (ch1?.length) frame.add(this.rooms, 0, ch1, this.uv(0, p.range1), front ? p.offset1 : 0);
        if (ch2?.length) frame.add(this.rooms, 1, ch2, this.uv(1, p.range2), front ? p.offset2 : 0);
        const logic = items8(p.logic);
        if (logic?.length) {
            const each = peak ? 2 : 1, states = new Uint16Array(logic.length * each);
            if (each === 1) states.set(logic);
            else for (let i = 0; i < logic.length; i++) states[2 * i] = states[2 * i + 1] = logic[i];
            frame.digital(states, LINES);
        }
        if (p.acquire === AVERAGE) frame.boxcar = clamp(Math.floor(this.top(mode, false) / 3 / p.rate_hz + 0.01), 1, 4096);
        this.emit("frame", frame);
        this.turboCycle(0); // the next one at once; the listener first: it may stop the run
    }

    onStreamScale(p: Viewer.STM32F103_.StreamScale): void {
        this.scale = p;
        const mixed = p.mode !== LOGIC && !!this.horizontal?.with_logic;
        this.restream(!mixed && p.mode !== LOGIC && this.eight, mixed);
    }

    private restream(eight: boolean, mixed: boolean): void {
        const p = this.scale!, mode = p.mode;
        const inputs = !p.rate_hz || mode === LOGIC ? [] : mode === BOTH ? [0, 1] : mode === CH2 ? [1] : [0];
        const front = !!this.calibration?.front_end;
        const uv = inputs.map(i => this.uv(i, i ? p.range2 : p.range1));
        const zero = inputs.map(i => front ? i ? p.offset2 : p.offset1 : 0);
        const logic = p.rate_hz && (mode === LOGIC || mixed) ? LINES : 0;
        this.streamed = new CodedStream(p.rate_hz, inputs, logic, uv, zero, eight);
        this.emit("stream", this.streamed);
    }

    onSamples(p: Viewer.STM32F103_.Samples, first: number): void {
        let stream = this.streamed;
        if (!stream?.rate_hz) return;
        const codes = items16(p.codes), high = items8(p.high);
        const source = codes?.length ? codes : high;
        if (!source?.length) return;
        const eight = source === high, mixed = !eight && !!high?.length;
        // what came says what it is, when the scale could not yet
        if (eight !== stream.eight || mixed !== !!(stream.logic && stream.inputs.length) || !stream.inputs.length) {
            this.restream(eight, mixed);
            stream = this.streamed!;
            if (!stream.inputs.length) return;
        }
        const piece = this.pieces, n = piece.take(stream, source);
        if (mixed) {
            const states = piece.room(n);
            for (let i = 0; i < n; i++) states[i] = high![i];
            piece.logic = states;
        } else piece.logic = undefined;
        this.emit("piece", piece, first);
    }

    onLogic(p: Viewer.STM32F103_.Logic, first: number): void {
        if (!this.streamed?.rate_hz || !this.streamed.logic) return;
        const states = this.pieces.room(p.instants);
        decodeLogic(p.code, p.instants, p.lines, p.edges, p.order, items8(p.data) ?? new Uint8Array(0), LINES, states);
        this.pieces.alone(states);
        this.emit("piece", this.pieces, first);
    }

    // ------------------------------------------------------------------------------------ what others set

    /** The panel of the page, once it is what the instrument is compared with. */
    private get panel(): Settings | undefined { return this.ready ? this.settings : undefined; }

    private triggerHeard(t: Trigger): void {
        const a = this.atBoard;
        if (t.mode !== undefined) a.has("mode", t.mode, told => triggerTo(told, { triggerMode: t.mode! }));
        if (t.source !== undefined) a.has("source", t.source, told => triggerTo(told, t.source === FROM_LOGIC ? { digital: true } : { digital: false, source: t.source! }));
        if (t.edge !== undefined) a.has("edge", t.edge, told => triggerTo(told, { edge: t.edge! }));
        if (t.level !== undefined) a.has("level", t.level, told => this.levelTold(told, t.level!));
        if (t.logic_bit !== undefined) a.has("logic_bit", t.logic_bit, told => this.lineTold(told, t.logic_bit!));
        if (t.hysteresis !== undefined) a.has("noise", t.hysteresis, () => {
            this.hysteresis = t.hysteresis;
            this.theirNoise = true;
        });
    }

    /** The watched logic line: one the screen does not show is taken to it, for the screen to keep it ( settle ). */
    private lineTold(told: Told, bit: number): void {
        triggerTo(told, { logicBit: bit });
        const s = overlaid(this.settings!, told);
        if (s.digital && s.lines) timeTo(told, { lines: s.lines | 1 << bit });
    }

    /** What the screen takes of others is what it aims at: only a later change of the panel is sent to the trigger. */
    private followed(told: Told): void {
        this.aimed = this.aim(overlaid(this.settings!, told));
        this.emit("panel", told);
    }

    /** What the trigger level code of the instrument means for the screen: nothing while logic lines are watched. */
    private levelTold(told: Told, code: number): void {
        const s = overlaid(this.settings!, told);
        if (s.digital || modeOf(s) === LOGIC) return;
        const i = watched(s), front = this.fronts[i];
        triggerTo(told, { level: (code - (this.front ? front?.offset ?? 2048 : 0)) * this.uv(i, front?.range ?? 0) / 1e6 });
    }

    /** V/div and offset of the screen for the front end the instrument has at an input; without one they are the
        screen's own. */
    private channelTold(s: Settings, input: number): Partial<ChannelSettings> | undefined {
        const front = this.fronts[input], c = s.channel[input];
        if (!front || !this.front) return undefined;
        const voltsDiv = placeOfRange(this.profile.vdiv_mv.length, c.voltsDiv, front.range,
            v => this.range({ ...s, channel: s.channel.map((o, j) => j === input ? { ...o, voltsDiv: v } : o) }, input)) ?? c.voltsDiv;
        if (this.profile.couplings[c.coupling] === "AC" || this.offset(s, input) === front.offset && voltsDiv === c.voltsDiv) return { voltsDiv };
        const middle = (2048 - front.offset) * this.uv(input, front.range) / 1e6; // volts at the middle of the screen
        return { voltsDiv, offset: -middle * 1000 / this.profile.vdiv_mv[voltsDiv] * UNITS_PER_DIV };
    }

    /** The time base the instrument stands at, as the screen writes it. What the panel `s` asks for already is left as
        it is there: the instrument tells the rate and the length it makes, not those it was asked. */
    private timeTold(s: Settings): TimeBase {
        const h = this.horizontal!;
        const inputs = modeOf(s) === h.mode ? s.inputs : h.mode === BOTH ? 3 : h.mode === CH2 ? 2 : h.mode === LOGIC ? 0 : 1;
        const lines = h.mode === LOGIC || h.with_logic ? s.lines || 0xFF : 0;
        const stood = { ...s, inputs, lines };
        const timeDiv = this.atBoard.placeOf(h) ?? bestPlace(this.profile.tdiv_ns.length, s.timeDiv, i => {
            const made = this.sampled({ ...stood, timeDiv: i });
            return Math.abs(Math.log(made.rate / h.rate_hz)) + Math.abs(Math.log(made.length / h.length));
        });
        let position = s.position; // the place of the trigger is told as it was sent
        const screen = this.profile.divisions_x * this.profile.tdiv_ns[timeDiv] * 1e-9;
        // what was sent: the permille of the record asked, or that of the record the board takes ( settle )
        if (timeDiv !== s.timeDiv || h.pretrigger !== this.pretrigger({ ...stood, timeDiv })
            && Math.abs(h.pretrigger - placed(s.position, screen, h.rate_hz, h.length)) > 1) {
            const across = h.rate_hz * screen;
            position = clamp(Math.round(h.pretrigger / 1000 * h.length / across * COLUMNS), 0, COLUMNS - 1);
        }
        // the lines are taken as they are, whatever the panel asks
        const plain = h.mode === LOGIC || h.with_logic;
        const smooth = s.channel.some((c, i) => inputs >>> i & 1 && c.smoothing);
        const acquire = plain || h.acquire === (s.acquire === 0 && smooth ? AVERAGE : s.acquire) ? s.acquire
            : h.acquire === AVERAGE && smooth ? 0 : h.acquire;
        return { inputs, lines, timeDiv, position, acquire };
    }

    // ------------------------------------------------------------------------------------ the panel

    private get front(): boolean { return !!this.calibration?.front_end; }

    /** Microvolts at the input of one code. */
    private uv(input: number, range: number): number {
        const list = this.about?.range_mv;
        return this.calibration?.raw_uv_per_code?.[input * RANGES + range] || (list && range < list.size ? list.array()[range] : 3300) * 1000 / 4095;
    }

    /** The most sensitive range that still spans the screen; without the front end the only one. */
    private range(s: Settings, input: number): number {
        const list = this.about?.range_mv;
        if (!this.front || !list) return 0;
        const span = this.profile.vdiv_mv[s.channel[input].voltsDiv] * this.profile.divisions_y;
        let best = 0;
        for (let i = 1; i < list.size; i++) if (list.array()[i] >= span) best = i; // the ranges go from wide to narrow
        return best;
    }

    /** The code the front end is to put 0 V at: 0 V of the input stands where the screen draws it. */
    private offset(s: Settings, input: number): number {
        const c = s.channel[input];
        if (!this.front || this.profile.couplings[c.coupling] === "AC") return 2048;
        const middle = -c.offset / UNITS_PER_DIV * this.profile.vdiv_mv[c.voltsDiv] / 1000; // volts at the middle of the screen
        return clamp(Math.round(2048 - middle * 1e6 / this.uv(input, this.range(s, input))), 0, 4095);
    }

    private vertical(s: Settings, input: number): void {
        const range = this.range(s, input), offset = this.offset(s, input), now = `${range} ${offset}`;
        if (this.verticals[input] === now) return;
        this.verticals[input] = now;
        this.atBoard.sent(`vertical${input}`, range * 0x10000 + offset);
        const set = F103.Vertical.set;
        const pack = set.offset(set.input_range(set.channel(F103.Vertical.EMPTY_PACK, input), range), offset);
        this.send(`vertical ${input}`, conn => api.send_STM32F103_Vertical(pack, conn));
    }

    // ------------------------------------------------------------------------------------ turbo

    /* A rate above what the converters make at the normal clock: the instrument takes such a capture overclocked, with
       its USB silent, while the line rests. Who holds the cable rests it: this page on its own USB, else the gateway,
       which reads in the packs what is asked ( common/tool/Turbo.cs ). */

    private get turbo(): boolean {
        const h = this.horizontal;
        if (!h) return false;
        // the rate told is the one made, which may be a hertz above the highest of the normal clock
        const top = this.top(h.mode, h.with_logic && h.mode !== LOGIC);
        return h.rate_hz > top + top / 1000;
    }

    /** The slowest time base that asks for more than `rate`. */
    private slowest(mode: Mode, rate: number): number | undefined {
        const { tdiv_ns, divisions_x } = this.profile;
        for (let i = tdiv_ns.length - 1; i >= 0; i--)
            if ((mode === LOGIC ? 2000 : 1000) / (divisions_x * tdiv_ns[i] * 1e-9) > rate) return i;
        return undefined;
    }

    get boost(): NonNullable<Device["boost"]> {
        const s = this.panel, h = this.horizontal;
        const mode = s ? modeOf(s) : h?.mode ?? ONE, mixed = mode !== LOGIC && !!(s ? s.lines : h?.with_logic);
        const alone = (m: Mode, lines: boolean) => !lines && (m === ONE || m === CH2);
        return {
            turbo: this.turboAllowed,
            setTurbo: on => {
                this.turboAllowed = on;
                try { globalThis.localStorage?.setItem(TURBO_KEPT, on ? "on" : "off"); } catch { /* for this visit only */ }
                if (this.connected && this.panel) this.sampling(this.panel);
                this.emit("state");
            },
            now: {
                turbo: this.connected && this.turbo,
                // Average and Peak run the converters as fast as they go at slow time bases too
                inTurn: this.connected && !!h && alone(h.mode, h.with_logic) && (h.rate_hz > IN_TURN_HZ || h.acquire !== 0),
            },
            from: {
                turbo: this.slowest(mode, this.top(mode, mixed)),
                inTurn: alone(mode, mixed) ? this.slowest(mode, IN_TURN_HZ) : undefined,
            },
        };
    }

    private turboWanted(): boolean {
        return this.connected && this.canRest && this.turbo && this.told?.frames !== false && !this.told?.stream_hz && this.armed !== false;
    }

    /** In `after` ms stop reading, so the instrument takes a capture. */
    private turboCycle(after: number): void {
        clearTimeout(this.turboTimer);
        this.turboTimer = undefined;
        if (this.turboWanted()) this.turboTimer = setTimeout(() => void this.pause(), after);
    }

    private async pause(): Promise<void> {
        this.turboTimer = undefined;
        if (this.resting) { this.restDue = true; return; }
        this.resting = true;
        // Auto shows a capture without the trigger anyway: it is waited for less, the pictures come faster
        try { await this.rest(this.settings?.triggerMode === 0 ? 10 : 40); }
        catch { /* the line is lost: its `gone` tells */ }
        finally { this.resting = false; }
        const due = this.restDue;
        this.restDue = false;
        this.turboCycle(due ? 0 : 60); // and again if no capture comes
    }

    protected override send(kind: string, make: (conn: Conn) => boolean): void {
        super.send(kind, make);
        if (this.turboTimer === undefined) this.turboCycle(20); // a rest that waits is not put off
    }

    /** The highest rate to ask for: that of turbo, unless the person has it off. */
    private most(mode: Mode, mixed: boolean): number {
        const i = this.about;
        const turbo = !this.turboAllowed || !i ? 0 : mixed ? i.turbo_rate_mixed_hz
            : mode === BOTH ? i.turbo_rate_both_hz : mode === LOGIC ? i.turbo_rate_logic_hz : i.turbo_rate_one_hz;
        return turbo || this.top(mode, mixed);
    }

    /** The highest rate of a mode at the normal clock. */
    private top(mode: Mode, mixed: boolean): number {
        const i = this.about;
        if (mixed) return i?.max_rate_mixed_hz || RATE_MIXED;
        return mode === BOTH ? i?.max_rate_both_hz || RATE_BOTH : mode === LOGIC ? i?.max_rate_logic_hz || RATE_LOGIC : i?.max_rate_one_hz || RATE_ONE;
    }

    /** The captures a time base calls for: the seconds of the screen, instants a second and of one capture. */
    private sampled(s: Settings): { screen: number; rate: number; length: number } {
        const mode = modeOf(s), mixed = mode !== LOGIC && !!s.lines;
        const screen = this.profile.divisions_x * this.profile.tdiv_ns[s.timeDiv] * 1e-9;
        const rate = Math.max(1, Math.round(Math.min((mode === LOGIC ? 2000 : 1000) / screen, this.most(mode, mixed))));
        const most = mixed ? mode === BOTH ? MOST.mixedBoth : MOST.mixedOne : mode === LOGIC ? MOST.logic : mode === BOTH ? MOST.both : MOST.one;
        const across = rate * screen;                    // instants of the screen; four screens where they are cheap
        const length = Math.min(most, Math.max(64, Math.round(across * (screen >= 0.2 ? 1.25 : 4))));
        return { screen, rate, length };
    }

    /** Where in a capture the trigger is asked to fall, thousandths of it. */
    private pretrigger(s: Settings): number {
        const { screen, rate, length } = this.sampled(s);
        return clamp(Math.round(s.position / COLUMNS * rate * screen / length * 1000), 0, 1000);
    }

    private sampling(s: Settings): void {
        const mode = modeOf(s), mixed = mode !== LOGIC && !!s.lines;
        const { screen, rate, length } = this.sampled(s);
        const smooth = s.channel.some((c, i) => s.inputs >>> i & 1 && c.smoothing);
        const acquire = mixed || mode === LOGIC ? 0 : s.acquire === 0 && smooth ? AVERAGE : s.acquire;
        const pack = new F103.Horizontal();
        pack.mode = mode;
        if (mode !== LOGIC) pack.with_logic = mixed;
        pack.rate_hz = rate;
        pack.length = length;
        const permille = pack.pretrigger_permille = this.pretrigger(s);
        this.placing = { position: s.position, screen, rate, permille };
        pack.acquire = acquire as Viewer.BasicAcquire;
        s.channel.forEach((c, i) => this.smoothed[i] = c.smoothing);
        this.atBoard.sentTime(s);
        this.send("horizontal", conn => api.send_STM32F103_Horizontal(pack, conn));
    }

    /** The trigger put where the panel has it in the record the board said it takes ( follow.ts ). */
    private settle(): void {
        const p = this.placing, h = this.horizontal!;
        const next = p ? replaced(p, h.rate_hz, h.length, h.pretrigger) : "other";
        if (!p || next === "other") return;
        if (next === "settled") { this.placing = undefined; return; }
        p.permille = next;
        const pack = new F103.Horizontal();
        pack.pretrigger_permille = next;
        // dropped if a newer order of the panel has come meanwhile
        this.send("place", conn => this.placing !== p || api.send_STM32F103_Horizontal(pack, conn));
    }

    private levelCode(s: Settings): number {
        const i = watched(s), zero = this.front ? this.offset(s, i) : 0;
        return clamp(Math.round(s.level * 1e6 / this.uv(i, this.range(s, i)) + zero), 0, 4095);
    }

    levelSpan(s: Settings): [number, number] {
        const i = watched(s), uv = this.uv(i, this.range(s, i)), zero = this.front ? this.offset(s, i) : 0;
        return [-zero * uv / 1e6, (4095 - zero) * uv / 1e6];
    }

    /** Every order to the trigger: what it says is this page's from now on. */
    private sendOrder(order: Trigger): void {
        const a = this.atBoard;
        for (const key of ["mode", "source", "edge", "level", "logic_bit"] as const) {
            const value = order[key];
            if (value !== undefined) a.sent(key, value);
        }
        if (order.hysteresis !== undefined) a.sent("noise", order.hysteresis);
        this.order = { ...this.order, ...order };
        this.send("trigger", conn => {
            const o = this.order, set = F103.Trigger.set;
            let v = F103.Trigger.EMPTY_PACK;
            if (o.mode !== undefined) v = set.mode(v, o.mode as Viewer.BasicTriggerMode);
            if (o.source !== undefined) v = set.source(v, o.source as Viewer.STM32F103_.TriggerSource);
            if (o.edge !== undefined) v = set.edge(v, o.edge as Viewer.Edge);
            if (o.level !== undefined) v = set.level(v, o.level);
            if (o.hysteresis !== undefined) v = set.hysteresis(v, o.hysteresis);
            if (o.logic_bit !== undefined) v = set.logic_bit(v, o.logic_bit);
            if (o.running !== undefined) v = set.running(v, o.running);
            if (!api.send_STM32F103_Trigger(v, conn)) return false;
            this.order = {};
            return true;
        });
    }

    /** What the trigger watches and where. */
    private aim(s: Settings): Trigger {
        const source = s.digital || modeOf(s) === LOGIC ? FROM_LOGIC : watched(s) as Viewer.STM32F103_.TriggerSource;
        return { source, edge: s.edge, level: this.levelCode(s), logic_bit: s.logicBit };
    }

    /** Only what the panel has changed since it last aimed: the rest may be what another set. */
    private reaim(s: Settings): void {
        const before = this.aimed, aim = this.aimed = this.aim(s);
        const changed = Object.entries(aim).filter(([key, value]) => before?.[key as keyof Trigger] !== value);
        if (changed.length) this.sendOrder(Object.fromEntries(changed));
    }

    /** The instrument stands as it starts: captures and trigger as at power up. A board says no more of who has used
        it: settings anybody has made differ from those, or lose nothing to being made again. */
    get fresh(): boolean {
        const h = this.horizontal, t = this.triggering;
        return !!h && h.mode === ONE && !h.with_logic && h.acquire === 0 && Math.abs(h.rate_hz / 1e6 - 1) < 0.03 && h.length === 2000
            && h.pretrigger === 500
            && t.mode === 0 && t.source === 0 && t.edge === 0 && t.level === 2048 && t.hysteresis === 24 && t.logic_bit === 0 && t.running === true
            && [0, 1].every(i => this.fronts[i]?.range === 0 && this.fronts[i]?.offset === 2048);
    }

    /** A board that is not as it starts has been set since power up. */
    readonly standing = { set: true };

    /** The screen takes what the instrument has: somebody set it. Nothing is sent. */
    adopt(s: Settings): void {
        this.settings = s;
        this.theirNoise = true;
        this.placing = undefined;
        const h = this.horizontal, t = this.triggering, told: Told = { channels: [], trigger: {} };
        if (!h) return;
        const time = this.timeTold(s);
        told.time = time;
        this.atBoard.tookTime(time);
        s.channel.forEach((c, i) => this.smoothed[i] = c.smoothing);
        const stood = { ...s, ...time };
        const scaled = s.channel.map((c, i) => {
            const front = this.fronts[i];
            if (!front) return c;
            this.verticals[i] = `${front.range} ${front.offset}`;
            this.atBoard.took(`vertical${i}`, front.range * 0x10000 + front.offset);
            const patch = this.channelTold(stood, i);
            if (!patch) return c;
            told.channels![i] = patch;
            return { ...c, ...patch };
        });
        const trigger = told.trigger!;
        trigger.digital = t.source === FROM_LOGIC;
        if (!trigger.digital && t.source !== undefined) trigger.source = t.source;
        trigger.edge = t.edge;
        trigger.triggerMode = t.mode;
        if (t.logic_bit !== undefined) this.lineTold(told, t.logic_bit);
        const i = watched({ ...stood, channel: scaled, source: trigger.source ?? s.source }), front = this.fronts[i];
        if (t.level !== undefined) trigger.level = (t.level - (this.front ? front?.offset ?? 2048 : 0)) * this.uv(i, front?.range ?? 0) / 1e6;
        this.hysteresis = t.hysteresis;
        for (const key of ["mode", "source", "edge", "level", "logic_bit"] as const) {
            const value = t[key];
            if (value !== undefined) this.atBoard.took(key, value);
        }
        if (t.hysteresis !== undefined) this.atBoard.took("noise", t.hysteresis);
        this.aimed = this.aim(overlaid(s, told));
        this.emit("panel", told);
    }

    push(s: Settings, running: boolean): void {
        this.settings = s;
        this.theirNoise = false;
        this.verticals.length = 0;
        this.vertical(s, 0);
        this.vertical(s, 1);
        this.sampling(s);
        this.armed = running;
        this.sendOrder({ ...(this.aimed = this.aim(s)), mode: s.triggerMode, running });
        // the noise reject is not sent with the panel: what stands is what later reports are compared with
        this.atBoard.sent("noise", this.hysteresis ?? this.triggering.hysteresis ?? 0);
    }

    time(s: Settings): void {
        this.settings = s;
        this.sampling(s);
        this.reaim(s);
    }

    channel(s: Settings, input: number): void {
        this.settings = s;
        this.vertical(s, input);
        if (this.smoothed[input] !== s.channel[input].smoothing) this.sampling(s);
        this.reaim(s);
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        this.theirNoise = false;
        if (o.running !== undefined) this.armed = o.running;
        this.sendOrder({
            ...(this.aimed = this.aim(s)),
            ...(o.mode ? { mode: s.triggerMode } : {}),
            ...(o.running === undefined ? {} : { running: o.running }),
        });
    }

    follow(input: number, swing_v: number): void {
        const s = this.settings;
        if (!s || this.theirNoise || modeOf(s) === LOGIC || input !== watched(s)) return;
        const next = hysteresisOf(swing_v * 1e6 / this.uv(input, this.range(s, input)));
        if (this.hysteresis !== undefined && Math.abs(next - this.hysteresis) <= this.hysteresis / 4) return;
        this.hysteresis = next;
        this.sendOrder({ hysteresis: next });
    }

    forceTrigger(): void { this.send("force", conn => api.send_ForceTrigger(conn)); }

    // ------------------------------------------------------------------------------------ what it sends by itself

    subscribe(want: Subscription): void {
        this.wanted = { ...this.wanted, ...want };
        this.eight = want.stream_8_bit ?? this.eight;
        this.send("subscription", conn => {
            const w = this.wanted, set = F103.Subscription.set;
            let v = F103.Subscription.EMPTY_PACK;
            if (w.frames !== undefined) v = set.frames(v, w.frames);
            if (w.stream_hz !== undefined) v = set.stream_hz(v, Math.round(w.stream_hz));
            if (w.stream_8_bit !== undefined) v = set.stream_8_bit(v, w.stream_8_bit);
            if (w.settings !== undefined) v = set.settings(v, w.settings);
            if (!api.send_STM32F103_Subscription(v, conn)) return false;
            this.wanted = {};
            return true;
        });
    }

    get running(): boolean | undefined { return this.armed; }
    get stream_hz(): number { return this.told?.stream_hz ?? 0; }

    streamRates(s: Settings): { hz: number; eight: boolean; gaps?: boolean }[] {
        const mode = modeOf(s), logic = mode === LOGIC, mixed = !logic && !!s.lines, n = mode === BOTH ? 2 : 1;
        return (logic ? [...STREAM, ...STREAM_LOGIC] : STREAM).map(hz => ({
            hz,
            eight: !logic && !mixed && hz * n > 400_000,
            gaps: !logic && (mixed ? hz * (n === 2 ? 5 : 3) > 800_000 : hz * n > 700_000),
        }));
    }

    get record(): { rate_hz: number; length: number } | undefined {
        const h = this.horizontal;
        return h && { rate_hz: h.rate_hz, length: h.length };
    }

    // ------------------------------------------------------------------------------------ the generator

    generator(output: number): GeneratorState | undefined {
        const g = output === 0 ? this.wave : undefined;
        return g && {
            on: g.on, waveform: 0, frequency_hz: g.frequency_hz, actual_hz: g.actual_mhz ? g.actual_mhz / 1000 : undefined,
            amplitude_v: 3.3, offset_v: 1.65, duty: g.duty_permille / 1000,
        };
    }

    setGenerator(output: number, want: Partial<GeneratorState>): void {
        if (output !== 0) return;
        const patch: Generator = {
            ...(want.on === undefined ? {} : { on: want.on }),
            ...(want.frequency_hz === undefined ? {} : { frequency_hz: Math.round(want.frequency_hz) }),
            ...(want.duty === undefined ? {} : { duty_permille: clamp(Math.round(want.duty * 1000), 0, 1000) }),
        };
        if (this.wave) this.wave = { ...this.wave, ...patch };
        this.generated = { ...this.generated, ...patch };
        this.send("generator", conn => {
            const g = this.generated, set = F103.Generator.set;
            let v = F103.Generator.EMPTY_PACK;
            if (g.on !== undefined) v = set.on(v, g.on);
            if (g.frequency_hz !== undefined) v = set.frequency_hz(v, g.frequency_hz);
            if (g.duty_permille !== undefined) v = set.duty_permille(v, g.duty_permille);
            if (!api.send_STM32F103_Generator(v, 0, conn)) return false;
            this.generated = {};
            return true;
        });
    }

    setTable(): void { }
    setMeter(): void { }

    // ------------------------------------------------------------------------------------ the instrument

    restart(): void { this.send("restart", conn => api.send_Restart(conn)); }

    get frontEnd(): NonNullable<Device["frontEnd"]> {
        const calibration = this.calibration;
        return {
            fitted: calibration?.front_end,
            set: fitted => {
                if (!calibration) return;
                calibration.front_end = fitted;
                this.send("calibration", conn => api.send_STM32F103_Calibration(calibration, conn));
                this.emit("state");
            },
        };
    }

    get serial(): string | undefined {
        const uid = this.about?.uid;
        return uid && Array.from(uid, w => w.toString(16).padStart(8, "0")).join("");
    }
    get firmware(): string | undefined {
        const i = this.about;
        return i && `${i.major}.${i.minor}.${i.patch}`;
    }
    info(): string[] {
        const c = this.calibration;
        return !c ? [] : [c.front_end ? "With a front end: ranges and offsets" : "No front end: the inputs take 0 … 3.3 V"];
    }
}

const on = Actor0.Start.OnReceived, of = (conn: object) => devices.get(conn);
on.STM32F103_Info.handlers.subscribe((p, conn) => of(conn)?.onInfo(p));
on.STM32F103_Calibration.handlers.subscribe((p, conn) => of(conn)?.onCalibration(p));
on.STM32F103_Horizontal.handlers.subscribe((p, conn) => of(conn)?.onHorizontal(p));
on.STM32F103_Vertical.handlers.subscribe((p, conn) => of(conn)?.onVertical(p));
on.STM32F103_Trigger.handlers.subscribe((p, conn) => of(conn)?.onTrigger(p));
on.STM32F103_Generator.handlers.subscribe((p, h, conn) => of(conn)?.onGenerator(p, Number(h.actual_mhz)));
on.STM32F103_Subscription.handlers.subscribe((p, conn) => of(conn)?.onSubscription(p));
on.STM32F103_Frame.handlers.subscribe((p, h, conn) => of(conn)?.onFrame(p, h.capture_sequence));
on.STM32F103_StreamScale.handlers.subscribe((p, conn) => of(conn)?.onStreamScale(p));
on.STM32F103_Samples.handlers.subscribe((p, h, conn) => of(conn)?.onSamples(p, h.first_index));
on.STM32F103_Logic.handlers.subscribe((p, h, conn) => of(conn)?.onLogic(p, h.first_index));
on.STM32F103_Problem.handlers.subscribe((p, conn) => of(conn)?.onProblem(p));
on.LostSamples.handlers.subscribe((p, h, conn) => of(conn)?.onLost(Number(p), h.first_index));

export const driver: Driver = {
    links: [new Link().id],
    create: () => new F103Device(),
    usb: [{ vendorId: 0x1209, productId: 0x0001 }],
};
