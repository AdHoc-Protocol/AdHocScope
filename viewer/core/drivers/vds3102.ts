// The OWON VDS3102 as the screen sees it: two analog inputs of 25 codes a division, edge, video, slope and pulse
// triggers and three the instrument's software qualifies ( runt, window, dropout ), high resolution, a record memory of up to 10 M samples, USB and LAN. No screen and no keys of its own and no stream. What the
// firmware does since 31.12.2026 - parts of a record in detail, a history, a mask test, a square wave on the sync
// connector - is in vds3102-features.ts. A settings pack is not acknowledged: the instrument answers only what it did not take as sent. Done and
// Problem name the pack they answer. A stopped record keeps the settings it was taken with: what is set afterwards
// moves and scales it in the page alone. The instrument drops a viewer that is silent for a minute, so an empty
// Subscription goes now and then. The factory calibration and the adjustment packs are in vds3102-factory.ts.

import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import Link from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Connection";
import Actor0 from "../../../common/typescript/protocol/Viewer/gen/VDS3102Link/Actor0";
import { instrumentOf } from "../../../common/typescript/core/instrument.ts";
import { crc32, LinkDevice } from "../link.ts";
import { profileOf } from "../profile.ts";
import { block } from "../capture.ts";
import { frameOfCapture } from "../packs.ts";
import { COLUMNS, UNITS_PER_DIV, type Device, type Driver, type Frame, type GeneratorState, type LinkKeys, type Network, type Profile, type Service, type Setting, type Settings, type Told } from "../device.ts";
import { factory } from "./vds3102-factory.ts";
import { Features } from "./vds3102-features.ts";
import { channelTo, Follow, takenTo, timeTo, triggerTo } from "../follow.ts";

import D = Viewer.VDS3102_;

const api = Actor0.Start;
type Conn = InstanceType<typeof Link>;

/** Columns of the screen of the instrument, and of them of the middle: its trigger position is counted from there. */
const SCREEN = 1000, MIDDLE = 500;
const LEVEL = 125, OFFSET = 12500;
const NOISE_AT_START = 14; // the noise reject of an instrument nobody has set, codes
/** The kinds of the trigger on the screen: the four of D.TriggerKind, then the three the instrument's software qualifies
    on the records of the four, each switched by `on` in a pack of its own. */
const KINDS = ["Edge", "Video", "Slope", "Pulse", "Runt", "Window", "Dropout"];
const RUNT = 4, WINDOW = 5, DROPOUT = 6;
/** The trigger positions the pack takes: before the middle of the screen the record reaches half its length, past it
    1.5 G columns of the instrument. The firmware clamps to what its record allows and tells what it took. */
const EARLIEST = -150_000_000, LATEST = 1_500_000_000;
const FLASH_BYTES = 4 << 20;
/** What the factory bench is asked for, by BenchRequest.item; past them: Done. */
const BENCH_ITEMS = ["Wave", "Frequency", "Amplitude", "Offset", "Output", "Buzzing"];
/** The bits of Info.languages: what the menu of the instrument was enabled to speak. */
const LANGUAGES = ["Chinese", "Traditional Chinese", "English", "French", "Spanish", "Russian", "German", "Polish", "Portuguese", "Italian", "Japanese", "Korean"];
const KEEPALIVE_MS = 15_000;
/** A line that has gone dead says nothing, and an instrument that waits for a trigger says nothing either: after
    this long without a byte the state is asked for, and as long again without one is a lost instrument. */
const SILENT_MS = 10_000, WATCH_MS = 5_000;
/** What one Block of a data file holds, and how many of them a Capture holds. */
const BLOCK_SAMPLES = 65536, MOST_BLOCKS = 32;
const COUPLINGS = [Viewer.Coupling.DC, Viewer.Coupling.AC, Viewer.Coupling.GND];
const ACQUIRES = [Viewer.BasicAcquire.Sample, Viewer.BasicAcquire.Average, Viewer.BasicAcquire.Peak];
const AVERAGES = [4, 16, 64, 128];
const DEPTHS = ["1k", "10k", "100k", "1M", "10M"];
/** The units of the holdoff and of the pulse and slope times, seconds, and the longest of each in its units. */
const HOLDOFF_UNIT = 100e-9, TIME_UNIT = 10e-9, LONGEST = 1e9;
/** What the firmware says in a Problem, in the words of the page ( lang/ ). A text that is not here is shown as it
    came. */
const SAID: Readonly<Record<string, string>> = {
    "set the connector to pass / fail first: the generator drives its verdict output": "Set the sync connector to Pass/Fail first: the generator comes out of it",
    "no record that far back": "The instrument keeps no record that far back",
    "autoset or calibration runs": "The instrument is busy with an auto set or a calibration",
    "the connector is the trigger input: choose another trigger source first": "The sync connector is the input of the external trigger: choose another trigger source first",
    "a group MAC address": "This MAC address is a group address: the instrument did not take it",
    "auto set did not start": "Auto set did not start",
    "auto set got no records from the acquisition": "Auto set got no records from the acquisition",
    "auto set found no signal: the defaults are set": "Auto set found no signal: the default settings are set",
    "self calibration did not finish": "The self calibration did not finish",
    "inputs not quiet: remove or short the probes; calibration unchanged": "The inputs are not quiet: remove or short the probes. The calibration is unchanged",
    "stop the acquisition first": "Stop the acquisition first",
    "another transfer or a calibration runs": "The instrument is busy with another transfer or a calibration",
    "that input was off when the record was taken": "That input was off when the record was taken",
    "the acquisition runs again": "The acquisition runs again: the record memory was not read to its end",
    "the send queue is full: read again": "The record memory did not come whole: read it again",
    "the record is not ready": "The record is not ready",
    "a flash read runs": "A copy of the flash memory is being read already",
    "outside the flash": "Outside the flash memory",
    "the calibration script is too long": "The calibration script is too long",
    "the flash write did not verify": "The flash memory did not take what was written",
    "the script is being sent": "The instrument is busy sending the calibration script",
    "not a calibration script: no END": "This file is not a calibration script",
    "not enough noise yet: try again in a few seconds": "The instrument has not gathered enough noise for keys yet: try again in a few seconds",
    "these keys are not on offer: make them anew": "These keys are no longer on offer: make them again",
    "removing the keys over the LAN takes an encrypted link": "Over the network encryption can be turned off only over an encrypted link",
    "the key store could not be written": "The instrument could not write its key store",
    "a key is missing": "A key is missing",
    "the FPGA gives no data since the start: restart the instrument": "The instrument gives no data since it started: restart it",
    "runt, window and dropout watch one input, not two in turn nor the external one": "Runt, window and dropout triggers watch one input: not two in turn, not the external one",
    "another viewer is reading the record memory": "Another viewer is reading the record memory",
    "another viewer has asked for auto set": "Another viewer has asked for an auto set",
    "another viewer runs a self calibration": "Another viewer runs a self calibration",
    "another viewer runs the factory bench calibration": "Another viewer runs the factory bench calibration",
    "another viewer is reading the flash": "Another viewer is reading the flash memory",
    "another viewer is updating the instrument": "Another viewer is updating the instrument",
    "address 0.0.0.0: choose dhcp instead": "The address 0.0.0.0 is not taken: switch DHCP on instead",
    "the instrument already serves as many viewers over the LAN as it can": "The instrument already serves as many viewers over the network as it can",
    "updates over the LAN need keys made over the USB cable": "Over the LAN an update needs keys made over the USB cable",
    "no image of that length fits": "The instrument has no room for an image of this length",
    "the pieces of the image are out of order": "The pieces of the image came out of order: send it again",
    "the image is not complete": "The image did not come whole: send it again",
    "the CRC of the image differs": "The image arrived damaged: send it again",
    "not an image of that kind": "The instrument does not take this file",
    "the flash write failed: keep the power on and send the image again": "Writing the firmware failed: keep the power on and send it again",
    "the flash write failed": "Writing the viewer page failed",
};
/* The update of the instrument ( firmware/src/adhoc/update.c ): UpdateBegin, the image in UpdateData pieces in order,
   UpdateWrite. It collects the image in RAM, checks it whole and only then writes it; the boot loader is never
   written. The receive path cannot hold the sender back ( the USB ring overflows and ends the session ), so every piece
   is answered with Done and at most UNANSWERED of them are on the way. Writing does not restart the instrument. */
const PIECE = 4096, UNANSWERED = 4;
/** The image of a firmware starts with its reset vector, `b 0x1b4`, and holds the factory part of the image at least; the
    boot loader takes no longer one than MOST. */
const FIRMWARE_FIRST = 0xea00006b, FIRMWARE_LEAST = 0x472c8, FIRMWARE_MOST = 0x180000 - 2;
/** The viewer page as tools/web_page.py packs it ( web_store.h ): a header of 32 bytes, then the page as gzip, in a
    region of PAGE_ROOM bytes of the flash. */
const PAGE_MAGIC = 0x47504557, PAGE_ROOM = 0x130000, PAGE_HEADER = 32;
/** From Restart until the instrument answers again: its boot loader waits 4.5 s for a key, the firmware starts in 1.4. */
const RESTART_MS = 8000;

/** What `image` is, checked as the instrument will check it; undefined - it takes neither. */
function imageKind(image: Uint8Array): "firmware" | "page" | undefined {
    if (image.length < PAGE_HEADER) return undefined;
    const v = new DataView(image.buffer, image.byteOffset, PAGE_HEADER), first = v.getUint32(0, true);
    if (first === FIRMWARE_FIRST) return image.length >= FIRMWARE_LEAST && image.length <= FIRMWARE_MOST ? "firmware" : undefined;
    if (first !== PAGE_MAGIC || image.length > PAGE_ROOM) return undefined;
    const length = v.getUint32(8, true);
    return v.getUint16(4, true) === PAGE_HEADER && v.getUint16(6, true) === 1 && length > 0 && length <= image.length - PAGE_HEADER
        && v.getUint32(28, true) === crc32(image.subarray(0, 28)) && v.getUint32(12, true) === crc32(image.subarray(PAGE_HEADER, PAGE_HEADER + length))
        ? "page" : undefined;
}
/** The same refusal of a setting comes for every step of a knob: it is said once in this time. */
const SAY_AGAIN_MS = 3000;
const SYNC_TAKEN = "The connector is the input of the external trigger: choose another trigger source to use it as an output.";

/** Between two levels, or at one: what each qualified trigger keeps in the instrument. */
interface Band { on?: boolean; upper?: number; lower?: number }
interface Runt extends Band { polarity?: number }
interface WindowBand extends Band { enter?: boolean }
interface Dropout { on?: boolean; stuckHigh?: boolean; time?: number; level?: number }
interface Qualified { runt: Runt; window: WindowBand; dropout: Dropout }
const unqualified = (): Qualified => ({ runt: {}, window: {}, dropout: {} });

/** The thresholds keep their distance, their middle is the level; {} while it already is, they stand as set. */
function around(upper: number | undefined, lower: number | undefined, level: number): { upper?: number; lower?: number } {
    if (upper !== undefined && lower !== undefined && Math.round((upper + lower) / 2) === level) return {};
    const half = Math.max(1, Math.round(((upper ?? 20) - (lower ?? -20)) / 2)), middle = clamp(level, half - LEVEL, LEVEL - half);
    return { upper: middle + half, lower: middle - half };
}

const PULSE_CONDITIONS = ["+ >", "+ =", "+ <", "− >", "− =", "− <"];
const SLOPE_CONDITIONS = ["↑ >", "↑ =", "↑ <", "↓ >", "↓ =", "↓ <"];

const clamp = (v: number, low: number, high: number) => Math.min(high, Math.max(low, Math.round(v)));
/** The first three conditions of pulse and slope are of a positive pulse or a rising slope ( edge 0 ), the last three of
    a negative or falling one: `condition` turned to the direction `edge`, nothing when it is so or not told. */
const turned = (field: "pulseCondition" | "slopeCondition", condition: number | undefined, edge: number): Numbers =>
    condition === undefined || (condition >= 3 ? 1 : 0) === edge ? {} : { [field]: condition % 3 + 3 * edge };

/** The groups as the instrument has them: what it told, and what was sent to it since. A field absent - not told. */
interface Vertical { on?: boolean; coupling?: number; voltsDiv?: number; zero?: number; invert?: boolean; limit?: boolean }
interface Horizontal { timeBase?: number; position?: number; acquire?: number; averages?: number; depth?: number; envelope?: boolean }
/** What one Trigger pack has for the whole instrument. `mode` is of a single source: alternate triggering is auto. */
interface Trigger { alternate?: boolean; source?: number; mode?: number; hysteresis?: number; tolerance?: number }
/** The numbers of one input: its copy while the trigger is alternate, else the two copies are the same. */
interface Numbers {
    kind?: number; holdoff?: number; slope?: number; level?: number;
    pulseCondition?: number; width?: number;
    slopeCondition?: number; time?: number; upper?: number; lower?: number;
    standard?: number; sync?: number; line?: number;
}

interface Memory {
    heads: D.MemoryStart[];
    codes: Int8Array[];
    got: number[];
    /** The inputs that were asked for. */
    asked?: number;
}

/** The least time between two frames of gathered records: about one drawing of the screen. */
const GATHER_MS = 15;

/** An array of its own with the lowest and the highest of each instant; `per` - how many `v` holds of one. */
function pairs(v: Float32Array, per: number): Float32Array {
    if (per === 2) return v.slice();
    const out = new Float32Array(v.length * 2);
    for (let i = 0; i < v.length; i++) out[2 * i] = out[2 * i + 1] = v[i];
    return out;
}

/** What Frame.capture gives when no single capture of the instrument is this frame: one made of its volts. `volt` - of
    one code, by input. */
function rebuilt(frame: Frame, volt: number[], shown: (Float32Array | undefined)[], peak: boolean): Frame["capture"] {
    const zero = frame.low.map((low, ch) => -127 - low / (volt[ch] || 1));
    const volts = shown.slice(), rate = frame.rate_hz, trigger = frame.triggerIndex;
    return probe => {
        const capture = new Viewer.Capture(), period = 1000, tick_hz = Math.round(rate / (peak ? 2 : 1) * period);
        capture.record = 0;
        capture.triggered = frame.triggered;
        const blocks: Viewer.Block[] = [];
        volts.forEach((v, ch) => {
            if (!v) return;
            const codes = new Uint16Array(v.length);
            for (let i = 0; i < v.length; i++) codes[i] = Math.round((v[i] / volt[ch] + zero[ch] + 128) * 256);
            blocks.push(block(tick_hz, {
                channel: ch, codes, nv_per_code: volt[ch] * 1e9, zero_q8: (zero[ch] + 128) * 256,
                probe_tenths: Math.round(probe(ch) * 10), first: -Math.round(trigger / (peak ? 2 : 1)) * period, period,
            }, peak ? 2 : 1, Viewer.SampleFormat.U16, 256));
        });
        const list = capture.blocks_new(blocks.length);
        blocks.forEach((b, i) => list[i] = b);
        return capture;
    };
}

/** The device of each connection: the handlers of the packs are one for all of them. */
const devices = new WeakMap<object, Vds3102>();

/** Whether a firmware of this name, "adhoc <version>, Mmm dd yyyy", knows GatewayAt: from 1.2 on. */
function takesGatewayAt(firmware: string | undefined): boolean {
    const m = /^adhoc (\d+)\.(\d+)\b/.exec(firmware ?? "");
    return !!m && (+m[1] > 1 || +m[1] === 1 && +m[2] >= 2);
}

export class Vds3102 extends LinkDevice<Conn> implements Device {
    readonly profile: Profile = profileOf(instrumentOf(new Link().id)!, {
        // as the factory software limits it: ±1 V at the input up to 100 mV a division, ±50 V above. The instrument
        // itself takes ±12500 units, which is the 2 mV range at its limit
        offsetLimit: voltsDiv => { const mv = this.profile.vdiv_mv[voltsDiv]; return UNITS_PER_DIV * (mv <= 100 ? 1000 : 50000) / mv; },
        positionSpan: [(MIDDLE - LATEST) * COLUMNS / SCREEN, (MIDDLE - EARLIEST) * COLUMNS / SCREEN],
        generators: [{ name: "Square", waveforms: ["Square"], min_hz: 0.1, max_hz: 50_000, min_vpp: 3.3, max_vpp: 3.3, offset: false, duty: true, table: 0, pin: "SYNC" }],
        notes: { generators: ["The square wave comes out of the sync connector, which is set to Pass/Fail for it."] },
        counterPerInput: true,
        keepsRecord: true,
        trigger_types: KINDS,
    });
    phase: "wait" | "cal" | undefined;
    running: boolean | undefined;
    readonly stream_hz = 0;
    record: { rate_hz: number; length: number } | undefined;
    firmware: string | undefined;
    gateway: number | undefined;
    /** This page's own line is a web page's: the instrument serves it. */
    private servedByIt = false;
    private gatewayAsked = false;
    serial: string | undefined;

    private hardware = "";
    private vertical: Vertical[] = [{}, {}];
    private horizontal: Horizontal = {};
    private triggering: Trigger = {};
    private numbers: Numbers[] = [{}, {}];
    /** Runt, window and dropout: one at most is on, and then it is the trigger. The instrument does not save them. */
    private qualified = unqualified();
    private hires: boolean | undefined;
    private spectrum: number | undefined;
    private sync: number | undefined;
    private passFail: boolean | undefined;
    private net: Network | undefined;
    private others: Network["others"];
    /** Some client has set something since the instrument started ( Clients ). */
    private setByAny = false;
    /** This page took the setup that stood: it writes only what its user asks for. */
    private guest = false;
    /** The noise reject this page may move: what it wrote last, or what its user handed to it. */
    private noiseOurs: number | undefined;
    private secured: LinkKeys | undefined;
    private calibrating = "";
    private spoken = "";
    private logo: number | undefined;
    /** What the frequency counter of the FPGA read of each record that is on the screen from the memory. */
    private recorded: string[] = [];
    private readonly counters: (Viewer.CounterReading | undefined)[] = [];
    private flash: { data: Uint8Array; got: number; progress: (share: number) => void } | undefined;
    /** An image on its way: pieces answered, the flash written, why it ended; `look` - whoever waits for the next. */
    private upload: { answered: number; written: boolean; why?: Error; look?: () => void } | undefined;
    private benchAsks: readonly string[] = [];
    private ready = false;
    /** The panel of the page has not gone to the instrument yet since the link came up. */
    private untouched = true;
    /** The inputs of the last capture, bit n - input n: of a stopped instrument, those its record memory holds. */
    private recordInputs = 0;
    /** The record of the last capture, and whether peak detect was asked for when it came: a stopped record comes
        again to whoever subscribes anew, and is then what it was. */
    private lastRecord: { number: number; peak: boolean } | undefined;
    private complained = { why: "", at: 0 };
    private calibrationShare: ((share: number) => void) | undefined;
    private memoryShare: ((share: number) => void) | undefined;
    private settings: Settings | undefined;
    private framesWanted = false;
    /** Device.unmerged: Envelope does not merge the records while the page judges them one by one. */
    unmerged = false;
    /** The trigger input of the instrument is the source; the page knows the two inputs alone. */
    private external = false;
    private pageSource = 0;
    /** Noise reject follows the swing of the signal; a value set by hand ends it. */
    private autoNoise = true;
    /** The noise reject this page last worked out from its own picture. */
    private followed: number | undefined;
    private readonly atKeys = new Follow(told => this.emit("panel", told), (told, code) => this.levelTold(told, code));
    private alive: ReturnType<typeof setInterval> | undefined;

    /** Packs on their way, a later wish of one kind is added to the earlier. */
    private readonly wishes = new Map<string, unknown>();

    private memory: Memory | undefined;
    /** A record of the memory is on the screen: captures wait for the next run. */
    private held = false;
    private gathered?: { key: string; frame: Frame };
    private gatheredShown = 0;
    private gatherTimer?: ReturnType<typeof setTimeout>;
    /** The capture on the screen, when it is one that came ( not of the record memory ). */
    private shownFrame: Frame | undefined;

    private readonly features: Features = new Features({
        connected: () => this.connected,
        send: (kind, make) => this.send(kind, make),
        wish: (kind, empty, change, send) => this.wish(kind, empty, change, send),
        done: (request, make, ms) => this.done(request, make, ms),
        emit: (event, ...args) => this.emit(event, ...args),
        running: () => this.running,
        run: on => { this.sendRun(on); this.emit("state"); },
        hold: on => { this.held = on; if (on) this.dropGathered(); },
        show: c => this.showCapture(c, true),
        peak: () => this.lastRecord?.peak ?? this.horizontal.acquire === 2,
        frame: () => this.held ? undefined : this.shownFrame,
        sync: () => this.sync,
        syncTaken: () => this.externalOn(),
        setSync: sync => this.sendSync(sync),
    }, SYNC_TAKEN);

    get details(): Device["details"] { return this.features.supported ? this.features.details : undefined; }

    /** The last captures of each input, for Average. */
    private history: { frames: (Float32Array | undefined)[][]; key: string } = { frames: [], key: "" };

    // no AdHoc frames: USB, TCP and the WebSocket of the gateway deliver every byte, the instrument speaks the plain stream
    constructor() { super(Link); }

    // ------------------------------------------------------------------------------------ the link

    protected override opened(): void {
        devices.set(this.conn!, this);
        this.askState();
        this.subscribe({ settings: true });
        // nothing set: it only says that the viewer is there
        this.said = performance.now();
        this.asked = 0;
        this.alive = setInterval(() => this.watch(), WATCH_MS);
    }

    /** When the last sign of life went to the instrument, and when its state was asked for because it was silent. */
    private said = 0;
    private asked = 0;

    watch(now = performance.now()): void {
        if (this.asked && this.heard > this.asked) this.asked = 0;
        if (this.asked && now - this.asked >= SILENT_MS) return this.drop("The instrument does not answer");
        if (!this.asked && now - this.heard >= SILENT_MS) {
            this.asked = this.said = now;
            this.askState();
        } else if (now - this.said >= KEEPALIVE_MS) {
            this.said = now;
            this.send("alive", c => api.send_VDS3102_Subscription(D.Subscription.EMPTY_PACK, c));
        }
    }

    protected override closed(): void {
        clearInterval(this.alive);
        this.wishes.clear();
        // the frequencies of the instrument that is gone leave the screen
        this.counters.forEach((_, input) => this.none(input));
        this.ready = false;
        this.untouched = true;
        this.recordInputs = 0;
        this.lastRecord = undefined;
        this.running = undefined;
        this.record = undefined;
        this.firmware = this.serial = undefined;
        this.hardware = this.calibrating = this.spoken = "";
        this.logo = this.phase = this.flash = undefined;
        this.failUpload("Disconnected");
        this.recorded = [];
        this.benchAsks = [];
        this.counters.length = 0;
        this.vertical = [{}, {}];
        this.horizontal = {};
        this.triggering = {};
        this.numbers = [{}, {}];
        this.qualified = unqualified();
        this.hires = undefined;
        this.spectrum = this.sync = this.passFail = this.net = this.secured = undefined;
        this.settings = this.followed = this.others = undefined;
        this.gateway = undefined;
        this.servedByIt = this.gatewayAsked = false;
        this.setByAny = this.guest = false;
        this.noiseOurs = undefined;
        this.atKeys.reset();
        this.framesWanted = this.external = this.held = false;
        this.dropGathered();
        this.memory = undefined;
        this.history = { frames: [], key: "" };
        this.shownFrame = undefined;
        this.features.closed();
    }

    override disconnect(): void {
        clearInterval(this.alive);
        super.disconnect();
    }

    info(): string[] {
        return ["OWON VDS3102", ...this.hardware ? [this.hardware] : [], ...this.serial ? [`S/N ${this.serial}`] : [],
            ...this.recorded, ...this.calibrating ? [this.calibrating] : []];
    }

    // ------------------------------------------------------------------------------------ sending

    /** All groups anew, then Done. */
    private askState(): void { this.send("state", c => api.send_GetState(c)); }

    private wish<P>(kind: string, empty: () => P, change: (p: P) => P, send: (p: P, c: Conn) => boolean): void {
        this.wishes.set(kind, change((this.wishes.get(kind) as P | undefined) ?? empty()));
        this.send(kind, c => {
            const p = this.wishes.get(kind) as P | undefined;
            if (p !== undefined && !send(p, c)) return false;
            this.wishes.delete(kind);
            return true;
        });
    }

    private sendVertical(ch: number, want: Vertical): void {
        Object.assign(this.vertical[ch], want);
        const set = D.Vertical.set;
        this.wish<D.Vertical>(`vertical${ch}`, () => D.Vertical.EMPTY_PACK, p => {
            p = set.channel(p, ch as Viewer.TwoChannels);
            if (want.on !== undefined) p = set.on(p, want.on);
            if (want.coupling !== undefined) p = set.coupling(p, COUPLINGS[want.coupling]);
            if (want.voltsDiv !== undefined) p = set.volts_div(p, want.voltsDiv as D.Range);
            if (want.zero !== undefined) p = set.zero(p, want.zero);
            if (want.invert !== undefined) p = set.invert(p, want.invert);
            if (want.limit !== undefined) p = set.bandwidth_limit(p, want.limit);
            return p;
        }, (p, c) => api.send_VDS3102_Vertical(p, c));
    }

    private sendHorizontal(want: Horizontal): void {
        Object.assign(this.horizontal, want);
        const set = D.Horizontal.set;
        this.wish<D.Horizontal>("horizontal", () => D.Horizontal.EMPTY_PACK, p => {
            if (want.timeBase !== undefined) p = set.time_base(p, want.timeBase);
            if (want.position !== undefined) p = set.position(p, want.position);
            if (want.acquire !== undefined) p = set.acquire(p, ACQUIRES[want.acquire]);
            if (want.averages !== undefined) p = set.averages(p, want.averages as D.Averages);
            if (want.depth !== undefined) p = set.depth(p, want.depth as D.Depth);
            if (want.envelope !== undefined) p = set.envelope(p, want.envelope);
            return p;
        }, (p, c) => api.send_VDS3102_Horizontal(p, c));
    }

    /** The kind of the trigger as the screen has it: the qualified one that is on, else that of the input edited. */
    private kind(): number | undefined { return this.qualifiedKind() ?? this.numbers[this.edited()].kind; }

    private qualifiedKind(): number | undefined {
        const q = this.qualified;
        return q.runt.on ? RUNT : q.window.on ? WINDOW : q.dropout.on ? DROPOUT : undefined;
    }

    /** The input whose copy of the numbers is meant: it matters when the trigger is alternate. */
    private edited(): number { return this.pageSource; }

    private remember(want: Numbers): void {
        for (const ch of this.triggering.alternate ? [this.edited()] : [0, 1]) Object.assign(this.numbers[ch], want);
    }

    /** The kind and the holdoff are of the input when alternate, the rest is of the instrument. */
    private sendTrigger(want: Trigger & Pick<Numbers, "kind" | "holdoff">): void {
        const { kind, holdoff, ...global } = want;
        // a kind of the FPGA's own, alternate triggering and the external input take the place of a qualified trigger
        if (kind !== undefined || want.alternate || want.source === D.TriggerSource.External) this.unqualify();
        Object.assign(this.triggering, global);
        if (kind !== undefined) this.remember({ kind });
        if (holdoff !== undefined) this.remember({ holdoff });
        const ch = this.edited(), set = D.Trigger.set;
        this.wish<D.Trigger>(`trigger${ch}`, () => new D.Trigger(), p => {
            set.channel(p, ch as Viewer.TwoChannels);
            if (want.alternate !== undefined) set.alternate(p, want.alternate);
            if (want.source !== undefined) set.source(p, want.source as D.TriggerSource);
            if (kind !== undefined) set.kind(p, kind as D.TriggerKind);
            if (want.mode !== undefined) set.mode(p, want.mode as Viewer.BasicTriggerMode);
            if (holdoff !== undefined) set.holdoff(p, holdoff);
            if (want.hysteresis !== undefined) set.hysteresis(p, want.hysteresis);
            if (want.tolerance !== undefined) set.tolerance(p, want.tolerance);
            return p;
        }, (p, c) => api.send_VDS3102_Trigger(p, c));
    }

    private sendEdge(want: Numbers): void {
        this.remember(want);
        const ch = this.edited(), set = D.EdgeTrigger.set;
        this.wish<D.EdgeTrigger>(`edge${ch}`, () => D.EdgeTrigger.EMPTY_PACK, p => {
            p = set.channel(p, ch as Viewer.TwoChannels);
            if (want.slope !== undefined) p = set.slope(p, want.slope as Viewer.Edge);
            if (want.level !== undefined) p = set.level(p, want.level);
            return p;
        }, (p, c) => api.send_VDS3102_EdgeTrigger(p, c));
    }

    private sendPulse(want: Numbers): void {
        this.remember(want);
        const ch = this.edited(), set = D.PulseTrigger.set;
        this.wish<D.PulseTrigger>(`pulse${ch}`, () => D.PulseTrigger.EMPTY_PACK, p => {
            p = set.channel(p, ch as Viewer.TwoChannels);
            if (want.pulseCondition !== undefined) p = set.condition(p, want.pulseCondition as D.TimeCondition);
            if (want.width !== undefined) p = set.width(p, want.width);
            if (want.level !== undefined) p = set.level(p, want.level);
            return p;
        }, (p, c) => api.send_VDS3102_PulseTrigger(p, c));
    }

    private sendSlope(want: Numbers): void {
        this.remember(want);
        const ch = this.edited(), set = D.SlopeTrigger.set;
        this.wish<D.SlopeTrigger>(`slope${ch}`, () => new D.SlopeTrigger(), p => {
            set.channel(p, ch as Viewer.TwoChannels);
            if (want.slopeCondition !== undefined) set.condition(p, want.slopeCondition as D.TimeCondition);
            if (want.time !== undefined) set.time(p, want.time);
            if (want.upper !== undefined) set.upper(p, want.upper);
            if (want.lower !== undefined) set.lower(p, want.lower);
            return p;
        }, (p, c) => api.send_VDS3102_SlopeTrigger(p, c));
    }

    private sendVideo(want: Numbers): void {
        this.remember(want);
        const ch = this.edited(), set = D.VideoTrigger.set;
        this.wish<D.VideoTrigger>(`video${ch}`, () => D.VideoTrigger.EMPTY_PACK, p => {
            p = set.channel(p, ch as Viewer.TwoChannels);
            if (want.standard !== undefined) p = set.standard(p, want.standard as D.VideoStandard);
            if (want.sync !== undefined) p = set.sync(p, want.sync as D.VideoSync);
            if (want.line !== undefined) p = set.line(p, want.line);
            return p;
        }, (p, c) => api.send_VDS3102_VideoTrigger(p, c));
    }

    /** Switches off the qualified trigger that is on: the instrument does so by itself with the Trigger pack, told here
        too so that a pack still in the queue does not turn it on again. */
    private unqualify(): void {
        if (this.qualified.runt.on) this.sendRunt({ on: false });
        if (this.qualified.window.on) this.sendWindow({ on: false });
        if (this.qualified.dropout.on) this.sendDropout({ on: false });
    }

    private sendRunt(want: Runt): void {
        if (want.on) this.qualified.window.on = this.qualified.dropout.on = false; // the instrument switches them off
        Object.assign(this.qualified.runt, want);
        const set = D.RuntTrigger.set;
        this.wish<D.RuntTrigger>("runt", () => D.RuntTrigger.EMPTY_PACK, p => {
            if (want.on !== undefined) p = set.on(p, want.on);
            if (want.polarity !== undefined) p = set.polarity(p, want.polarity as Viewer.Edge);
            if (want.upper !== undefined) p = set.upper(p, want.upper);
            if (want.lower !== undefined) p = set.lower(p, want.lower);
            return p;
        }, (p, c) => api.send_VDS3102_RuntTrigger(p, c));
    }

    private sendWindow(want: WindowBand): void {
        if (want.on) this.qualified.runt.on = this.qualified.dropout.on = false;
        Object.assign(this.qualified.window, want);
        const set = D.WindowTrigger.set;
        this.wish<D.WindowTrigger>("window", () => D.WindowTrigger.EMPTY_PACK, p => {
            if (want.on !== undefined) p = set.on(p, want.on);
            if (want.enter !== undefined) p = set.enter(p, want.enter);
            if (want.upper !== undefined) p = set.upper(p, want.upper);
            if (want.lower !== undefined) p = set.lower(p, want.lower);
            return p;
        }, (p, c) => api.send_VDS3102_WindowTrigger(p, c));
    }

    private sendDropout(want: Dropout): void {
        if (want.on) this.qualified.runt.on = this.qualified.window.on = false;
        Object.assign(this.qualified.dropout, want);
        const set = D.DropoutTrigger.set;
        this.wish<D.DropoutTrigger>("dropout", () => D.DropoutTrigger.EMPTY_PACK, p => {
            if (want.on !== undefined) p = set.on(p, want.on);
            if (want.stuckHigh !== undefined) p = set.stuck_high(p, want.stuckHigh);
            if (want.time !== undefined) p = set.time(p, want.time);
            if (want.level !== undefined) p = set.level(p, want.level);
            return p;
        }, (p, c) => api.send_VDS3102_DropoutTrigger(p, c));
    }

    private sendHiRes(on: boolean): void {
        this.hires = on;
        this.wish<D.HighResolution>("hires", () => D.HighResolution.EMPTY_PACK, () => D.HighResolution.set.on(on),
            (p, c) => api.send_VDS3102_HighResolution(p, c));
    }

    private sendRun(run: boolean): void {
        this.running = run;
        if (run) {
            this.held = false;
            this.features.resumed();
        }
        this.wish<D.Acquisition>("run", () => D.Acquisition.EMPTY_PACK, p => D.Acquisition.set.running(p, run),
            (p, c) => api.send_VDS3102_Acquisition(p, c));
    }

    // ------------------------------------------------------------------------------------ the panel of the page

    /** Volts of one code of the converter, and of a unit of the offset. */
    private unit(voltsDiv: number): number { return this.profile.vdiv_mv[voltsDiv] / 1000 / UNITS_PER_DIV; }
    private static positionOf(column: number): number { return Math.round(MIDDLE - column * SCREEN / COLUMNS); }
    private static columnOf(position: number): number { return Math.round((MIDDLE - position) * COLUMNS / SCREEN); }

    private levelCode(s: Settings): number {
        const c = s.channel[s.source];
        return clamp(s.level / this.unit(c.voltsDiv) + c.offset, -LEVEL, LEVEL);
    }

    levelSpan(s: Settings): [number, number] {
        const c = s.channel[s.source], unit = this.unit(c.voltsDiv);
        return [(-LEVEL - c.offset) * unit, (LEVEL - c.offset) * unit];
    }

    private vertically(s: Settings, ch: number): void {
        const c = s.channel[ch], on = ((s.inputs | s.lines) >>> ch & 1) !== 0, zero = clamp(c.offset, -OFFSET, OFFSET);
        this.atKeys.sent(`on${ch}`, on);
        this.atKeys.sent(`volts${ch}`, c.voltsDiv);
        this.atKeys.sent(`offset${ch}`, zero);
        this.atKeys.sent(`coupling${ch}`, c.coupling);
        const was = this.vertical[ch], want: Vertical = {};
        if (was.on !== on) want.on = on;
        if (was.voltsDiv !== c.voltsDiv) want.voltsDiv = c.voltsDiv;
        if (was.zero !== zero) want.zero = zero;
        if (was.coupling !== c.coupling) want.coupling = c.coupling;
        if (Object.keys(want).length) this.sendVertical(ch, want);
    }

    private horizontally(s: Settings): void {
        const position = Vds3102.positionOf(s.position), was = this.horizontal, want: Horizontal = {};
        this.atKeys.sent("timeDiv", s.timeDiv);
        this.atKeys.sent("position", Vds3102.columnOf(position));
        this.atKeys.sent("acquire", s.acquire);
        if (was.timeBase !== s.timeDiv) want.timeBase = s.timeDiv;
        if (was.position !== position) want.position = position;
        if (was.acquire !== s.acquire) want.acquire = s.acquire;
        if (Object.keys(want).length) this.sendHorizontal(want);
    }

    /** The level and the slope go with the kind that uses them. */
    private triggered(s: Settings, mode?: boolean): void {
        if (this.triggering.alternate && s.source !== this.pageSource) return this.turnTo(s);
        const level = this.levelCode(s), want: Trigger & Pick<Numbers, "kind"> = {};
        if (s.source !== this.pageSource) this.external = false;
        this.pageSource = s.source;
        // the external input triggers on an edge only
        const kind = this.externalOn() ? D.TriggerKind.Edge : s.triggerType;
        if (kind !== s.triggerType) this.emit("panel", { trigger: { triggerType: kind } });
        const source = this.external ? D.TriggerSource.External : s.source;
        if (this.triggering.source !== source) want.source = source;
        if (kind < RUNT) {
            if (this.kind() !== kind) want.kind = kind;
        } else if (this.triggering.alternate) want.alternate = false; // the qualified triggers watch one input
        if (mode && !(this.triggering.alternate && kind < RUNT)) {
            this.atKeys.sent("mode", s.triggerMode);
            want.mode = s.triggerMode;
        }
        if (Object.keys(want).length) this.sendTrigger(want);
        this.atKeys.sent("source", s.source);
        this.atKeys.sent("kind", kind);
        this.atKeys.sent("edge", s.edge);
        this.atKeys.sent("level", level);
        const n = this.numbers[this.edited()];
        if (kind === D.TriggerKind.Edge) this.sendEdge({ slope: s.edge, level });
        if (kind === D.TriggerKind.Pulse) this.sendPulse({ level, ...turned("pulseCondition", n.pulseCondition, s.edge) });
        if (kind === D.TriggerKind.Slope) {
            const want: Numbers = { ...turned("slopeCondition", n.slopeCondition, s.edge), ...around(n.upper, n.lower, level) };
            if (Object.keys(want).length) this.sendSlope(want);
        }
        const q = this.qualified;
        if (kind === RUNT) {
            const want: Runt = around(q.runt.upper, q.runt.lower, level);
            if (!q.runt.on) want.on = true;
            if (q.runt.polarity !== s.edge) want.polarity = s.edge;
            if (Object.keys(want).length) this.sendRunt(want);
        }
        if (kind === WINDOW) {
            const want: WindowBand = around(q.window.upper, q.window.lower, level);
            if (!q.window.on) want.on = true;
            if (Object.keys(want).length) this.sendWindow(want);
        }
        if (kind === DROPOUT) {
            const want: Dropout = q.dropout.level === level ? {} : { level };
            if (!q.dropout.on) want.on = true;
            if (Object.keys(want).length) this.sendDropout(want);
        }
    }

    /** Alternate triggering keeps the numbers of each input apart. Turning to the other input brings its own onto the
        screen and writes nothing: what the page showed so far was of the first, and sent now it would overwrite them.
        The source itself is not told: in this mode the instrument takes each input as its own source. */
    private turnTo(s: Settings): void {
        this.external = false;
        this.pageSource = s.source;
        this.atKeys.sent("source", s.source);
        const n = this.numbers[s.source], trigger: NonNullable<Told["trigger"]> = {}, kind = n.kind ?? s.triggerType;
        if (n.kind !== undefined) {
            trigger.triggerType = n.kind;
            this.atKeys.sent("kind", n.kind);
        }
        const condition = kind === D.TriggerKind.Pulse ? n.pulseCondition : kind === D.TriggerKind.Slope ? n.slopeCondition : undefined;
        const edge = kind === D.TriggerKind.Edge ? n.slope : condition === undefined ? undefined : condition >= 3 ? 1 : 0;
        if (edge !== undefined) {
            trigger.edge = edge;
            this.atKeys.sent("edge", edge);
        }
        const code = kind === D.TriggerKind.Slope && n.upper !== undefined && n.lower !== undefined ? Math.round((n.upper + n.lower) / 2) : n.level;
        if (code !== undefined) {
            const c = s.channel[s.source];
            trigger.level = (code - c.offset) * this.unit(c.voltsDiv);
            this.atKeys.sent("level", code);
        }
        this.emit("panel", { trigger });
    }

    /** The two thresholds of the trigger of kind `kind`; undefined - it has one level. */
    private band(kind: number | undefined): Band | undefined {
        return kind === D.TriggerKind.Slope ? this.numbers[this.edited()] : kind === RUNT ? this.qualified.runt
            : kind === WINDOW ? this.qualified.window : undefined;
    }

    /** The level the screen shows for the trigger of kind `kind`, a code: the middle of its thresholds, or its level. */
    private levelOf(kind: number | undefined): number | undefined {
        const b = this.band(kind);
        if (b) return b.upper === undefined || b.lower === undefined ? undefined : Math.round((b.upper + b.lower) / 2);
        return kind === DROPOUT ? this.qualified.dropout.level : this.numbers[this.edited()].level;
    }

    /** A threshold set by hand, 0 - the upper one: the other gives way where they would cross, and the level of the
        screen goes between the two, or the next turn of a knob would take them back around the old one. */
    private threshold(which: number, code: number): void {
        const kind = this.kind(), b = this.band(kind);
        if (!b) return;
        let { upper = code, lower = code } = b;
        if (which === 0) {
            upper = Math.max(code, 1 - LEVEL);
            lower = Math.min(lower, upper - 1);
        } else {
            lower = Math.min(code, LEVEL - 1);
            upper = Math.max(upper, lower + 1);
        }
        if (kind === RUNT) this.sendRunt({ upper, lower });
        else if (kind === WINDOW) this.sendWindow({ upper, lower });
        else this.sendSlope({ upper, lower });
        const middle = Math.round((upper + lower) / 2), told: Told = {};
        this.atKeys.sent("level", middle);
        this.levelTold(told, middle);
        this.emit("panel", told);
        this.emit("state");
    }

    triggerBand(s: Settings): [number, number] | undefined {
        if (this.externalOn()) return undefined;
        const b = this.band(s.triggerType), c = s.channel[s.source], unit = this.unit(c.voltsDiv);
        return b?.upper === undefined || b.lower === undefined ? undefined : [(b.upper - c.offset) * unit, (b.lower - c.offset) * unit];
    }

    setTriggerBand(s: Settings, which: number, volts: number): void {
        this.settings = s;
        const c = s.channel[s.source];
        this.threshold(which, clamp(volts / this.unit(c.voltsDiv) + c.offset, -LEVEL, LEVEL));
    }

    /** A window and a dropout have no slope: what they watch for is chosen apart. */
    get noSlope(): boolean { const kind = this.kind(); return kind === WINDOW || kind === DROPOUT; }

    get triggerNote(): string | undefined {
        return this.qualifiedKind() === undefined ? undefined : "Runt, window and dropout triggers wait as in Normal mode: no trigger, no picture.";
    }

    /** A condition of pulse or slope set from the settings: the slope keys of the page show its direction. */
    private conditioned(kind: number, condition: number): void {
        if (this.kind() === kind) this.emit("panel", { trigger: { edge: condition >= 3 ? 1 : 0 } });
    }

    /** Nobody else holds it: the panel a page has kept is put back, whatever has been set since it started - whoever set
        it has left. One that another page or program holds is shown as it stands, and the person is asked. A firmware
        that does not say who is there cannot be taken for one nobody else holds. */
    get fresh(): boolean { return this.others?.length === 0; }

    get standing(): Device["standing"] { return this.others && { others: this.others, set: this.setByAny }; }

    /** The screen takes what stands, and nothing is written. */
    adopt(s: Settings): void {
        this.untouched = false;
        this.guest = true;
        this.settings = s;
        this.pageSource = s.source;
        this.external = this.triggering.source === D.TriggerSource.External;
        this.atKeys.adopt();
        this.emit("state");
    }

    push(s: Settings, running: boolean): void {
        // one that stands stopped when the page comes to it is left so: its record is shown and can still be read
        const stopped = this.untouched && this.running === false;
        this.untouched = this.guest = false;
        this.settings = s;
        this.pageSource = s.source;
        this.external = this.triggering.source === D.TriggerSource.External;
        // the inputs that are turned on go first: the instrument keeps one of them
        for (const ch of [0, 1].sort((a, b) => ((s.inputs >>> b) & 1) - ((s.inputs >>> a) & 1))) this.vertically(s, ch);
        this.horizontally(s);
        this.triggered(s, true);
        this.sendRun(running && !stopped);
        if (stopped) this.emit("state");
    }

    /** The trigger takes the sync connector as its input; alternate triggering never does. */
    private externalOn(): boolean { return this.external && !this.triggering.alternate; }

    private setExternal(on: boolean): void {
        this.external = on;
        if (!on) this.sendTrigger({ source: this.pageSource });
        else {
            // the external input triggers on an edge only
            const kind = D.TriggerKind.Edge;
            this.sendTrigger({ source: D.TriggerSource.External, kind, ...this.triggering.alternate ? { alternate: false } : {} });
            if (this.settings) this.sendEdge({ slope: this.settings.edge });
            this.atKeys.sent("kind", kind);
            this.emit("panel", { trigger: { triggerType: kind } });
        }
        this.emit("state");
    }

    get externalTrigger(): NonNullable<Device["externalTrigger"]> {
        return { on: this.externalOn(), set: on => this.setExternal(on) };
    }

    time(s: Settings): void {
        this.settings = s;
        for (const ch of [0, 1]) this.vertically(s, ch);
        this.horizontally(s);
    }

    channel(s: Settings, input: number): void {
        this.settings = s;
        this.vertically(s, input);
        if (input === s.source) this.triggered(s); // the level stays at its voltage
    }

    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void {
        this.settings = s;
        this.triggered(s, o.mode);
        if (o.running !== undefined) this.sendRun(o.running);
    }

    /** The instrument keeps 14 codes, and a signal of less than about a division does not trigger then: an eighth of
        the swing of the watched input, 4 .. 14 codes. A swing of a few codes is noise: it changes nothing. */
    follow(input: number, swing_v: number): void {
        const s = this.settings, now = this.triggering.hysteresis;
        if (!this.autoNoise || this.guest || !s || now === undefined || input !== s.source || this.externalOn()) return;
        const swing = swing_v / this.unit(s.channel[input].voltsDiv);
        if (swing < 8) return;
        const next = clamp(swing / 8, 4, 14);
        // Told when this page's own picture asks for something else, not whenever the instrument holds another value:
        // the setting is shared, and two pages of one instrument that see the signal differently would overwrite each
        // other for ever ( 4 and 14 eight times a second was seen )
        if (this.followed !== undefined && Math.abs(next - this.followed) <= this.followed / 4) return;
        this.followed = next;
        // a value somebody else has set stays: this page moves only its own, or the one a start leaves
        if (now !== (this.noiseOurs ?? NOISE_AT_START) || Math.abs(next - now) <= now / 4) return;
        this.noiseOurs = next;
        this.sendTrigger({ hysteresis: next });
    }
    forceTrigger(): void { this.send("force", c => api.send_ForceTrigger(c)); }
    setMeter(_want: { on?: boolean; measures?: string; range?: number }): void { }
    generator(_output: number): GeneratorState | undefined { return this.features.generator(); }
    setGenerator(_output: number, want: Partial<GeneratorState>): void { this.features.setGenerator(want); }
    setTable(_output: number, _values: ArrayLike<number>): void { }
    streamRates(_s: Settings): { hz: number; eight: boolean }[] { return []; }

    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void {
        if (want.frames !== undefined) this.framesWanted = want.frames;
        const set = D.Subscription.set;
        this.wish<D.Subscription>("subscription", () => D.Subscription.EMPTY_PACK,
            p => set.state(set.settings(set.captures(p, this.framesWanted), true), true),
            (p, c) => api.send_VDS3102_Subscription(p, c));
    }

    restart(): void { this.send("restart", c => api.send_Restart(c)); }

    // ------------------------------------------------------------------------------------ what else it can do

    /** A command answered with Done, or with a Problem: both name the pack by its id. */
    private done(request: number, make: (c: Conn) => boolean, ms?: number): Promise<void> {
        return this.ask(`request${request}`, make, ms);
    }

    private option(name: string, options: readonly string[], value: number | undefined, set: (v: number) => void): Setting {
        return { name, options, value, set: v => { set(v); this.emit("state"); } };
    }
    private toggle(name: string, value: boolean | undefined, set: (v: boolean) => void): Setting {
        return { name, toggle: true, value: value === undefined ? undefined : +value, set: v => { set(!!v); this.emit("state"); } };
    }
    private range(name: string, min: number, max: number, value: number | undefined, set: (v: number) => void): Setting {
        return { name, min, max, value, set: v => { set(v); this.emit("state"); } };
    }

    /** A time the instrument takes in any whole number of `unit`: typed. */
    private duration(name: string, unit: number, units: number | undefined, set: (units: number) => void): Setting {
        return { name, entry: "s", value: units === undefined ? undefined : units * unit, set: v => { set(clamp(v / unit, 1, LONGEST)); this.emit("state"); } };
    }

    /** A threshold of the slope trigger as the user means it, volts at the tip; the instrument takes codes. */
    private levelSetting(name: string, code: number | undefined, set: (code: number) => void): Setting {
        const s = this.settings, c = s?.channel[s.source];
        if (!c) return { name, entry: "V", value: undefined, set: () => { } };
        const volt = this.unit(c.voltsDiv) * (this.profile.probes[c.probe] ?? 1);
        return {
            name, entry: "V", value: code === undefined ? undefined : (code - c.offset) * volt,
            set: v => set(clamp(v / volt + c.offset, -LEVEL, LEVEL)),
        };
    }

    private instrumentSettings(): Setting[] {
        const h = this.horizontal, t = this.triggering, n = this.numbers[this.edited()], kind = this.kind(), external = this.externalOn();
        const q = this.qualified, band = this.band(kind);
        /** Stands with the trigger, while that is of one of `kinds`. */
        const of = (kinds: readonly number[], s: Setting): Setting => ({ ...s, place: "trigger", hidden: kind === undefined || !kinds.includes(kind) });
        const Pulse = D.TriggerKind.Pulse, Slope = D.TriggerKind.Slope, Video = D.TriggerKind.Video;
        return [
            this.option("Record length", DEPTHS, h.depth, depth => this.sendHorizontal({ depth })),
            this.option("Averages", AVERAGES.map(String), h.averages, averages => this.sendHorizontal({ averages })),
            this.toggle("Envelope", h.envelope, envelope => this.sendHorizontal({ envelope })),
            { ...this.toggle("High resolution", this.hires, on => this.sendHiRes(on)),
                why: "Finer values of the same record: it takes a deep record ( 4 readings or more a screen column ), not with peak detect or FFT sampling" },
            ...[0, 1].flatMap(ch => [
                this.toggle(`CH${ch + 1} invert`, this.vertical[ch].invert, invert => this.sendVertical(ch, { invert })),
                this.toggle(`CH${ch + 1} 20 MHz limit`, this.vertical[ch].limit, limit => this.sendVertical(ch, { limit })),
            ]),
            this.toggle("Alternate trigger", t.alternate, alternate => this.sendTrigger({ alternate })),
            this.toggle("Auto noise reject", this.autoNoise, on => {
                this.autoNoise = on;
                this.followed = undefined;
                this.guest = false;              // the user asks this page for it, whoever set the value that stands
                this.noiseOurs = this.triggering.hysteresis;
            }),
            this.range("Noise reject", 1, 60, t.hysteresis, hysteresis => {
                this.autoNoise = false;
                this.sendTrigger({ hysteresis });
            }),
            this.duration("Holdoff", HOLDOFF_UNIT, n.holdoff, holdoff => this.sendTrigger({ holdoff })),
            of([Pulse, Slope], this.range("Time tolerance, %", 1, 50, t.tolerance, tolerance => this.sendTrigger({ tolerance }))),
            of([Pulse], this.option("Pulse condition", PULSE_CONDITIONS, n.pulseCondition, pulseCondition => {
                this.sendPulse({ pulseCondition });
                this.conditioned(Pulse, pulseCondition);
            })),
            of([Pulse], this.duration("Pulse width", TIME_UNIT, n.width, width => this.sendPulse({ width }))),
            of([Slope], this.option("Slope condition", SLOPE_CONDITIONS, n.slopeCondition, slopeCondition => {
                this.sendSlope({ slopeCondition });
                this.conditioned(Slope, slopeCondition);
            })),
            of([Slope], this.duration("Slope time", TIME_UNIT, n.time, time => this.sendSlope({ time }))),
            of([Slope, RUNT, WINDOW], this.levelSetting("Upper threshold", band?.upper, code => this.threshold(0, code))),
            of([Slope, RUNT, WINDOW], this.levelSetting("Lower threshold", band?.lower, code => this.threshold(1, code))),
            of([WINDOW], this.option("Window trigger on", ["Leaving the band", "Entering the band"],
                q.window.enter === undefined ? undefined : +q.window.enter, enter => this.sendWindow({ enter: !!enter }))),
            of([DROPOUT], this.option("Dropout side", ["Stuck below the level", "Stuck above the level"],
                q.dropout.stuckHigh === undefined ? undefined : +q.dropout.stuckHigh, high => this.sendDropout({ stuckHigh: !!high }))),
            of([DROPOUT], this.duration("Dropout time", TIME_UNIT, q.dropout.time, time => this.sendDropout({ time }))),
            of([Video], this.option("Video standard", ["NTSC", "PAL", "SECAM"], n.standard, standard => this.sendVideo({ standard }))),
            of([Video], this.option("Video sync", ["Line", "Field", "Odd field", "Even field", "Line number"], n.sync, sync => this.sendVideo({ sync }))),
            // the number of the line counts where the sync is of one line
            { ...this.range("Video line", 1, 625, n.line, line => this.sendVideo({ line })), place: "trigger", hidden: kind !== Video || n.sync !== D.VideoSync.LineNumber },
            this.option("FFT sampling", ["Off", "CH1", "CH2", "CH1 + CH2"], this.spectrum, source => {
                this.spectrum = source;
                this.wish<D.Spectrum>("spectrum", () => D.Spectrum.EMPTY_PACK, () => D.Spectrum.set.source(source as D.SpectrumSource),
                    (p, c) => api.send_VDS3102_Spectrum(p, c));
            }),
            // the instrument refuses an output while the connector is the trigger input: said before it is asked for
            { ...this.option("Sync connector", ["Trigger input", "Trigger output", "Pass/Fail"], this.sync, sync => this.sendSync(sync)), ...external ? { off: [1, 2], why: SYNC_TAKEN } : {} },
            this.toggle("Pass/Fail output", this.passFail, on => {
                this.passFail = on;
                this.wish<D.Outputs>("outputs", () => D.Outputs.EMPTY_PACK, p => D.Outputs.set.pass_fail(p, on),
                    (p, c) => api.send_VDS3102_Outputs(p, c));
            }),
        ];
    }

    private sendSync(sync: number): void {
        this.sync = sync;
        this.wish<D.Outputs>("outputs", () => D.Outputs.EMPTY_PACK, p => D.Outputs.set.sync(p, sync as D.SyncOutput),
            (p, c) => api.send_VDS3102_Outputs(p, c));
    }

    private setNetwork(want: Network): void {
        this.net = { ...this.net, ...want };
        const p = new D.Network();
        if (want.enabled !== undefined) p.enabled = want.enabled;
        if (want.address !== undefined) p.address = want.address;
        if (want.mask !== undefined) p.mask = want.mask;
        if (want.gateway !== undefined) p.gateway = want.gateway;
        if (want.port !== undefined) p.port = want.port;
        if (want.mac) p.mac = want.mac.slice();
        if (want.name !== undefined) p.name = want.name;
        if (want.dhcp !== undefined) p.dhcp = want.dhcp;
        if (want.web !== undefined) p.web = want.web;
        this.send("network", c => api.send_VDS3102_Network(p, c));
    }

    readonly service: Service = {
        history: this.features.history,
        mask: this.features.mask,
        security: {
            told: () => this.secured,
            offer: viewerPublic => {
                const p = new D.PairKeys();
                p.viewer_public = viewerPublic.slice();
                return this.ask<Uint8Array>(`request${D.PairKeys.__id}`, c => api.send_VDS3102_PairKeys(p, c));
            },
            commit: instrumentPublic => {
                const p = new D.PairCommit();
                p.instrument_public = instrumentPublic.slice();
                return this.done(D.PairCommit.__id, c => api.send_VDS3102_PairCommit(p, c));
            },
            clear: () => this.done(D.ClearKeys.__id, c => api.send_VDS3102_ClearKeys(c)),
        },
        // the instrument does not answer what it took as sent: what hangs on a setting is shown anew here
        settings: () => this.instrumentSettings().map(s => ({ ...s, set: (v: number) => { s.set(v); this.emit("state"); } })),
        network: { told: () => this.net && { ...this.net, others: this.others }, set: n => this.setNetwork(n) },
        firmware: {
            file: "os.bin, vds3102-page.bin",
            refuse: image => imageKind(image) ? undefined : "This is neither a firmware nor a viewer page of this instrument",
            kind: image => imageKind(image) === "page" ? "Viewer page" : "Firmware",
            writing: "Writing the flash: keep the power on",
            notes: () => {
                const page = this.net?.now?.webPageBytes;
                return [
                    { say: "A viewer page the instrument serves itself goes the same way: a file made by tools/web_page.py" },
                    { say: "Over the LAN an update needs keys made over the USB cable" },
                    ...page === undefined ? [] : [page ? { say: "Viewer page stored in the instrument", bytes: page }
                        : { say: "No viewer page is stored in the instrument" }],
                ];
            },
            send: (image, progress) => this.update(image, progress),
        },
        actions: [
            { name: "Auto set in the instrument", running: "Auto set is running in the instrument…", run: () => this.autoSet() },
            { name: "Read the record memory", note: "The record memory is read with the acquisition stopped; Save data keeps it.",
                running: "Reading the record memory…", run: progress => this.readMemory(progress) },
            { name: "Save settings", run: () => this.done(Viewer.SaveSettings.__id, c => api.send_SaveSettings(c)) },
            { name: "Self calibration", hold: true, note: "Take the probes off the inputs before a self calibration.",
                running: "Self calibration is running: it takes a few minutes", run: progress => this.selfCalibrate(progress) },
            { name: "Restore factory calibration", hold: true, run: () => this.done(D.RestoreFactoryCalibration.__id,
                c => api.send_VDS3102_RestoreFactoryCalibration(c), 60_000) },
        ],
        downloads: [
            { name: "Copy of the flash memory", file: "vds3102-flash.bin", run: progress => this.readFlash(progress),
                note: "4 MB: boot loader, firmware, FPGA, factory files and settings. The keys of the encrypted link are left out." },
            { name: "Calibration tables", file: "vds3102-calibration-tables.json", run: () => this.readTables() },
            { name: "Calibration script", file: "vds3102-calibration.txt", run: () => this.readScript() },
        ],
        factory: factory({
            send: (kind, make) => {
                if (!this.connected) throw new Error("Disconnected");
                this.send(kind, make);
            },
            done: (request, make, ms) => this.done(request, make, ms),
        }, () => this.benchAsks),
        report: async () => {
            if (!this.connected) throw new Error("The instrument does not answer");
            return [...this.info(), `Firmware ${this.firmware ?? "?"}`, `Menu languages ${this.spoken || "?"}`, `OEM logo ${this.logo ?? "?"}`, "",
                ...["vertical", "horizontal", "triggering", "numbers", "qualified", "hires", "spectrum", "sync", "net"].map(k =>
                    `${k}: ${JSON.stringify((this as unknown as Record<string, unknown>)[k], (_, v) => v instanceof Uint8Array ? [...v] : v)}`)].join("\n") + "\n";
        },
    };

    /** The flash comes as FlashData in order, then Done. */
    private async readFlash(progress: (share: number) => void): Promise<Uint8Array> {
        if (this.flash) throw new Error("The instrument is busy");
        const flash = this.flash = { data: new Uint8Array(FLASH_BYTES), got: 0, progress };
        try {
            await this.done(D.ReadFlash.__id, c => api.send_VDS3102_ReadFlash(D.ReadFlash.New.of(0, FLASH_BYTES), c), 600_000);
            if (flash.got !== FLASH_BYTES) throw new Error("A part of the flash was lost");
            return flash.data;
        } finally { this.flash = undefined; }
    }

    // ------------------------------------------------------------------------------------ the update of the instrument

    private failUpload(why: string): void {
        if (!this.upload) return;
        this.upload.why ??= new Error(why);
        this.upload.look?.();
    }

    /** Puts a pack into the send queue in its turn, waiting while there is no room: send() would let a later piece
        take the room an earlier one still waits for. */
    private async offer(make: (c: Conn) => boolean): Promise<void> {
        for (const end = performance.now() + 10_000; ;) {
            if (!this.conn) throw new Error("Disconnected");
            if (make(this.conn)) return;
            if (performance.now() > end) throw new Error("The instrument does not answer");
            await new Promise(r => setTimeout(r, 5));
        }
    }

    /** Waits until `there()`; a refusal or a lost link rejects, and so does `ms` without the next answer. */
    private heardBack(there: () => boolean, ms = 10_000): Promise<void> {
        const u = this.upload!;
        return new Promise((done, fail) => {
            let timer: ReturnType<typeof setTimeout> | undefined;
            const look = () => {
                clearTimeout(timer);
                if (u.why || there()) {
                    u.look = undefined;
                    if (u.why) fail(u.why);
                    else done();
                } else timer = setTimeout(() => { u.look = undefined; fail(new Error("The instrument does not answer")); }, ms);
            };
            u.look = look;
            look();
        });
    }

    /** Replaces the firmware, and restarts the instrument into it, or the stored viewer page. */
    private async update(image: Uint8Array, progress: (share: number) => void): Promise<{ keeps?: boolean; back?: number }> {
        const kind = imageKind(image);
        if (!kind) throw new Error("This is neither a firmware nor a viewer page of this instrument");
        if (this.upload) throw new Error("The instrument is busy");
        const u: NonNullable<Vds3102["upload"]> = this.upload = { answered: 0, written: false };
        try {
            const target = kind === "firmware" ? D.FlashTarget.Firmware : D.FlashTarget.ViewerPage;
            const begin = D.UpdateBegin.New.of(target, image.length, crc32(image));
            await this.offer(c => api.send_VDS3102_UpdateBegin(begin, c));
            let sent = 0;
            for (let at = 0; at < image.length; at += PIECE) {
                await this.heardBack(() => sent - u.answered < UNANSWERED);
                const piece = new D.UpdateData(), part = image.subarray(at, at + PIECE);
                piece.offset = at;
                piece.data_new(part.length).array().set(part);
                await this.offer(c => api.send_VDS3102_UpdateData(piece, c));
                sent++;
                progress(Math.min(0.99, u.answered * PIECE / image.length));
            }
            await this.heardBack(() => u.answered >= sent);
            progress(1);
            await this.offer(c => api.send_VDS3102_UpdateWrite(c));
            await this.heardBack(() => u.written, 60_000); // the erase and the programming: a few seconds
        } finally { this.upload = undefined; }
        if (kind === "page") {
            this.askState(); // how long the stored page is now
            return { keeps: true };
        }
        await this.offer(c => api.send_Restart(c));
        await new Promise(r => setTimeout(r, 300)); // it has left before the page lets go of the line
        return { back: RESTART_MS };
    }

    private async readTables(): Promise<string> {
        const p = await this.ask<D.CalibrationTables>(`request${D.ReadCalibration.__id}`, c => api.send_VDS3102_ReadCalibration(c));
        const list = (l: { array(): ArrayLike<number>; size: number } | undefined) => l ? Array.from(l.array()).slice(0, l.size) : [];
        return JSON.stringify({
            layout: "step_dual, zero_dual, gain_dual: [clock][set][range] of 2 x 6 x 11, CH1 is set 0, CH2 set 1; "
                + "gain_single: clock * 44 + channel * 11 + range; full_scales: 2ch, 1ch, 1ch of CH2, 4ch, each for the two clocks; "
                + "full_scales_one_channel: [clock][range]",
            serial: this.serial, step_dual: list(p.step_dual), zero_dual: list(p.zero_dual), gain_dual: list(p.gain_dual),
            gain_single: list(p.gain_single), full_scales: list(p.full_scales), full_scales_one_channel: list(p.full_scales_one_channel),
        }, undefined, 1) + "\n";
    }

    private async readScript(): Promise<Uint8Array> {
        const p = await this.ask<D.CalibrationScript>(`request${D.ReadCalibrationScript.__id}`,
            c => api.send_VDS3102_ReadCalibrationScript(c), 30_000);
        if (!p.text) throw new Error("The instrument does not answer");
        return p.text.array().slice(0, p.text.size);
    }

    /** Done when the instrument has finished, a Problem says why it gave up. What it has set comes before the answer;
        what was refused meanwhile is asked for again. */
    private async autoSet(): Promise<void> {
        try { await this.done(Viewer.AutoSet.__id, c => api.send_AutoSet(c), 40_000); }
        finally { if (this.connected) this.askState(); }
    }

    private async selfCalibrate(progress?: (share: number) => void): Promise<void> {
        this.calibrationShare = progress;
        try { await this.done(D.SelfCalibrate.__id, c => api.send_VDS3102_SelfCalibrate(c), 660_000); }
        finally { this.calibrating = ""; this.calibrationShare = undefined; this.emit("state"); }
    }

    /** Stops, takes the whole record memory of the inputs the stopped record holds and shows it: the time base and the
        position of the screen then look into it. */
    private async readMemory(progress?: (share: number) => void): Promise<void> {
        if (this.memory) throw new Error("The instrument is busy");
        if (this.running !== false) {
            this.sendRun(false);
            this.emit("state");
        }
        // the instrument must have stopped, and the frame it stopped in must have left
        await new Promise(r => setTimeout(r, 700));
        // those of the record, not those that are on now: one turned off since is still there, one turned on is not.
        // With no capture seen both are asked for, the instrument gives those it has
        const asked = this.recordInputs || 3;
        const memory: Memory = this.memory = { heads: [], codes: [], got: [], asked };
        this.memoryShare = progress;
        try {
            const set = D.ReadMemory.set;
            const pack = set.ch2(set.ch1(D.ReadMemory.EMPTY_PACK, !!(asked & 1)), !!(asked & 2));
            await this.done(D.ReadMemory.__id, c => api.send_VDS3102_ReadMemory(pack, c), 600_000);
            if (!memory.heads.length || memory.heads.some((h, i) => memory.got[i] !== h.samples)) throw new Error("A part of the record was lost");
            this.showMemory(memory);
        } finally { this.memory = this.memoryShare = undefined; }
    }

    private showMemory(m: Memory): void {
        const head = m.heads[0], n = head.samples, peak = head.pairs;
        const step = head.period / head.tick_hz;
        // the trigger may be before the record: a delayed sweep
        let trigger = Math.round(-head.start / head.period);
        if (peak) trigger &= ~1;
        this.recorded = m.heads.flatMap(h => h.frequency_hz ? [`CH${(h.channel as number) + 1} ${+h.frequency_hz.toPrecision(6)} Hz`] : []);
        const frame: Frame = {
            rate_hz: 1 / step, peak, triggerIndex: trigger, triggered: true, inputs: 0,
            volts: [undefined, undefined], step: [0, 0], low: [0, 0], high: [0, 0], logic: undefined, lines: 0, boxcar: 1,
            capture: probe => this.memoryCapture(m, probe, peak),
            captures: probe => this.memoryCaptures(m, probe, peak),
        };
        m.heads.forEach((h, i) => {
            const ch = h.channel as number, codes = m.codes[i], zero = h.zero_q8 / 256, volt = h.nv_per_code * 1e-9;
            const volts = new Float32Array(codes.length);
            for (let k = 0; k < codes.length; k++) volts[k] = (codes[k] - zero) * volt;
            frame.inputs |= 1 << ch;
            frame.volts[ch] = volts;
            frame.step[ch] = volt;
            frame.low[ch] = (-127 - zero) * volt;
            frame.high[ch] = (127 - zero) * volt;
        });
        this.held = true;
        this.record = { rate_hz: 1 / step / (peak ? 2 : 1), length: n };
        this.emit("state");
        this.emit("frame", frame);
    }

    /** The whole record as a data file keeps it: captures that continue one another, put together again when the file
        is read ( core/files.ts ). */
    private memoryCaptures(m: Memory, probe: (input: number) => number, peak: boolean): Viewer.Capture[] {
        const each = Math.floor(MOST_BLOCKS / m.heads.length) * BLOCK_SAMPLES, all: Viewer.Capture[] = [];
        const total = Math.max(...m.codes.map(c => c.length));
        for (let at = 0; at < total; at += each) all.push(this.memoryCapture(m, probe, peak, at));
        return all;
    }

    /** One capture of the record, several blocks an input: from sample `from` on, or around the trigger. */
    private memoryCapture(m: Memory, probe: (input: number) => number, pairs: boolean, from?: number): Viewer.Capture {
        const capture = new Viewer.Capture(), most = Math.floor(MOST_BLOCKS / m.heads.length);
        capture.record = 0;
        capture.triggered = true;
        const blocks: Viewer.Block[] = [];
        m.heads.forEach((h, i) => {
            const codes = m.codes[i], total = codes.length, kept = Math.min(total, most * BLOCK_SAMPLES);
            const around = from ?? clamp(-h.start / h.period - kept / 2, 0, total - kept), peak = pairs ? 2 : 1;
            const at = around - around % peak; // a pair is not cut
            const end = Math.min(total, at + kept);
            for (let from = at; from < end; from += BLOCK_SAMPLES) {
                const some = codes.subarray(from, Math.min(from + BLOCK_SAMPLES, end));
                const bytes = new Uint8Array(some.length);
                for (let k = 0; k < some.length; k++) bytes[k] = some[k] + 128;
                const first = h.start + from * h.period;
                const b = block(h.tick_hz, {
                    channel: h.channel as number, codes: bytes, nv_per_code: h.nv_per_code, zero_q8: h.zero_q8 + 128 * 256,
                    probe_tenths: Math.round(probe(h.channel as number) * 10), first, period: h.period * peak,
                }, peak, Viewer.SampleFormat.U8, 1);
                b.start = first; // block() centres a longer record on the trigger; a piece is where it is
                blocks.push(b);
            }
        });
        const list = capture.blocks_new(blocks.length);
        blocks.forEach((b, i) => list[i] = b);
        return capture;
    }

    // ------------------------------------------------------------------------------------ what the instrument tells

    onInfo(p: D.Info): void {
        this.serial = p.serial || undefined;
        this.hardware = p.hardware ?? "";
        this.firmware = p.firmware || undefined;
        this.spoken = LANGUAGES.filter((_, i) => p.languages >> i & 1).join(", ");
        this.logo = p.oem_logo;
        this.emit("state");
    }

    onVertical(p: D.Vertical): void {
        const has = D.Vertical.hasValue, get = D.Vertical.get, ch = get.channel(p) as number, v = this.vertical[ch];
        if (has.on(p)) {
            const on = v.on = get.on(p);
            this.atKeys.has(`on${ch}`, on, t => takenTo(t, ch, on));
        }
        if (has.coupling(p)) {
            const c = v.coupling = COUPLINGS.indexOf(get.coupling(p));
            this.atKeys.has(`coupling${ch}`, c, t => channelTo(t, ch, { coupling: c }));
        }
        if (has.volts_div(p)) {
            const r = v.voltsDiv = get.volts_div(p) as number;
            this.atKeys.has(`volts${ch}`, r, t => channelTo(t, ch, { voltsDiv: r }));
        }
        if (has.zero(p)) {
            const zero = v.zero = get.zero(p);
            this.atKeys.has(`offset${ch}`, zero, t => channelTo(t, ch, { offset: zero }));
        }
        if (has.invert(p)) v.invert = get.invert(p);
        if (has.bandwidth_limit(p)) v.limit = get.bandwidth_limit(p);
        this.emit("state");
        if (has.on(p)) this.counted(ch); // an input that is off counts nothing
    }

    onHorizontal(p: D.Horizontal): void {
        const has = D.Horizontal.hasValue, get = D.Horizontal.get, h = this.horizontal;
        if (has.time_base(p)) {
            const v = h.timeBase = get.time_base(p);
            this.atKeys.has("timeDiv", v, t => timeTo(t, { timeDiv: v }));
        }
        if (has.position(p)) {
            h.position = get.position(p);
            const column = Vds3102.columnOf(h.position);
            this.atKeys.has("position", column, t => timeTo(t, { position: column }));
        }
        if (has.acquire(p)) {
            const v = h.acquire = ACQUIRES.indexOf(get.acquire(p));
            this.atKeys.has("acquire", v, t => timeTo(t, { acquire: v }));
        }
        if (has.averages(p)) h.averages = get.averages(p) as number;
        if (has.depth(p)) h.depth = get.depth(p) as number;
        if (has.envelope(p)) h.envelope = get.envelope(p);
        this.emit("state");
    }

    onTrigger(p: D.Trigger): void {
        const has = D.Trigger.hasValue, get = D.Trigger.get, t = this.triggering, ch = get.channel(p) as number;
        const n: Numbers = {};
        if (has.alternate(p)) t.alternate = get.alternate(p)!;
        if (has.source(p)) {
            const v = t.source = get.source(p) as number;
            this.external = v === D.TriggerSource.External;
            if (!this.external) this.atKeys.has("source", v, told => { this.pageSource = v; triggerTo(told, { source: v }); });
        }
        if (has.mode(p)) {
            const v = t.mode = get.mode(p) as number;
            this.atKeys.has("mode", v, told => triggerTo(told, { triggerMode: v }));
        }
        if (has.hysteresis(p)) t.hysteresis = get.hysteresis(p);
        if (has.tolerance(p)) t.tolerance = get.tolerance(p);
        if (has.holdoff(p)) n.holdoff = get.holdoff(p);
        if (has.kind(p)) n.kind = get.kind(p) as number;
        this.taken(ch, n);
        if (n.kind !== undefined && this.qualifiedKind() === undefined && (!t.alternate || ch === this.edited())) {
            const v = n.kind;
            this.atKeys.has("kind", v, told => triggerTo(told, { triggerType: v }));
        }
    }

    onRunt(p: D.RuntTrigger): void {
        const has = D.RuntTrigger.hasValue, get = D.RuntTrigger.get, r = this.qualified.runt;
        if (has.on(p)) r.on = get.on(p);
        if (has.polarity(p)) r.polarity = get.polarity(p) as number;
        if (has.upper(p)) r.upper = get.upper(p);
        if (has.lower(p)) r.lower = get.lower(p);
        this.qualifiedTold();
        if (r.on && r.polarity !== undefined) {
            const edge = r.polarity;
            this.atKeys.has("edge", edge, t => triggerTo(t, { edge }));
        }
    }

    onWindow(p: D.WindowTrigger): void {
        const has = D.WindowTrigger.hasValue, get = D.WindowTrigger.get, w = this.qualified.window;
        if (has.on(p)) w.on = get.on(p);
        if (has.enter(p)) w.enter = get.enter(p);
        if (has.upper(p)) w.upper = get.upper(p);
        if (has.lower(p)) w.lower = get.lower(p);
        this.qualifiedTold();
    }

    onDropout(p: D.DropoutTrigger): void {
        const has = D.DropoutTrigger.hasValue, get = D.DropoutTrigger.get, d = this.qualified.dropout;
        if (has.on(p)) d.on = get.on(p);
        if (has.stuck_high(p)) d.stuckHigh = get.stuck_high(p);
        if (has.time(p)) d.time = get.time(p);
        if (has.level(p)) d.level = get.level(p);
        this.qualifiedTold();
    }

    /** The kind and the level of the screen follow the qualified triggers: one of them was switched or changed. */
    private qualifiedTold(): void {
        this.emit("state");
        const kind = this.kind();
        if (kind === undefined) return;
        this.atKeys.has("kind", kind, t => triggerTo(t, { triggerType: kind }));
        const level = this.levelOf(kind);
        if (level !== undefined) this.atKeys.has("level", level, t => this.levelTold(t, level));
    }

    onHighResolution(p: D.HighResolution): void {
        if (D.HighResolution.hasValue.on(p)) this.hires = D.HighResolution.get.on(p);
        this.emit("state");
    }

    /** The numbers of one input, of both while the trigger is not alternate. */
    private taken(channel: number, n: Numbers): void {
        for (const ch of this.triggering.alternate ? [channel] : [0, 1]) Object.assign(this.numbers[ch], n);
        this.emit("state");
    }

    onEdge(p: D.EdgeTrigger): void {
        const has = D.EdgeTrigger.hasValue, get = D.EdgeTrigger.get, ch = get.channel(p) as number, n: Numbers = {};
        if (has.slope(p)) n.slope = get.slope(p) as number;
        if (has.level(p)) n.level = get.level(p);
        this.taken(ch, n);
        if (ch === this.edited() && this.kind() === D.TriggerKind.Edge) {
            if (n.slope !== undefined) { const v = n.slope; this.atKeys.has("edge", v, t => triggerTo(t, { edge: v })); }
            if (n.level !== undefined) { const v = n.level; this.atKeys.has("level", v, t => this.levelTold(t, v)); }
        }
    }

    onPulse(p: D.PulseTrigger): void {
        const has = D.PulseTrigger.hasValue, get = D.PulseTrigger.get, ch = get.channel(p) as number, n: Numbers = {};
        if (has.condition(p)) n.pulseCondition = get.condition(p) as number;
        if (has.width(p)) n.width = get.width(p);
        this.taken(ch, n);
        if (n.pulseCondition !== undefined) this.toldDirection(ch, D.TriggerKind.Pulse, n.pulseCondition);
        if (has.level(p)) {
            const level = get.level(p);
            this.taken(ch, { level }); // an input has one level for edge and pulse
            if (ch === this.edited() && this.kind() === D.TriggerKind.Pulse) this.atKeys.has("level", level, t => this.levelTold(t, level));
        }
    }

    onSlope(p: D.SlopeTrigger): void {
        const has = D.SlopeTrigger.hasValue, get = D.SlopeTrigger.get, n: Numbers = {};
        if (has.condition(p)) n.slopeCondition = get.condition(p) as number;
        if (has.time(p)) n.time = get.time(p);
        if (has.upper(p)) n.upper = get.upper(p);
        if (has.lower(p)) n.lower = get.lower(p);
        const ch = get.channel(p) as number;
        this.taken(ch, n);
        if (n.slopeCondition !== undefined) this.toldDirection(ch, D.TriggerKind.Slope, n.slopeCondition);
        const { upper, lower } = this.numbers[ch];
        if (upper !== undefined && lower !== undefined && ch === this.edited() && this.kind() === D.TriggerKind.Slope) {
            const level = Math.round((upper + lower) / 2);
            this.atKeys.has("level", level, t => this.levelTold(t, level));
        }
    }

    /** The direction a condition of the pulse or slope trigger has is what the slope keys of the page show. */
    private toldDirection(channel: number, kind: number, condition: number): void {
        if (channel !== this.edited() || this.kind() !== kind) return;
        const edge = condition >= 3 ? 1 : 0;
        this.atKeys.has("edge", edge, t => triggerTo(t, { edge }));
    }

    onVideo(p: D.VideoTrigger): void {
        const has = D.VideoTrigger.hasValue, get = D.VideoTrigger.get, n: Numbers = {};
        if (has.standard(p)) n.standard = get.standard(p) as number;
        if (has.sync(p)) n.sync = get.sync(p) as number;
        if (has.line(p)) n.line = get.line(p);
        this.taken(get.channel(p) as number, n);
    }

    onSpectrum(p: D.Spectrum): void {
        if (D.Spectrum.hasValue.source(p)) this.spectrum = D.Spectrum.get.source(p) as number;
        this.emit("state");
    }

    onOutputs(p: D.Outputs): void {
        if (D.Outputs.hasValue.sync(p)) this.sync = D.Outputs.get.sync(p) as number;
        if (D.Outputs.hasValue.pass_fail(p)) this.passFail = D.Outputs.get.pass_fail(p);
        this.emit("state");
    }

    /** Who is connected to the instrument: it tells that with its state and whenever one comes or goes. This viewer's
        own line ( `you`; behind a gateway it is the gateway's ) is not one of the others. */
    onClients(p: D.Clients): void {
        const kinds = ["usb", "lan", "web"] as const; // the order of LinkKind
        this.setByAny = p.set_since_start;
        this.servedByIt = (p.list ?? []).some(c => c.you && c.kind === D.LinkKind.Web);
        if (this.ready) this.askGateway();
        this.others = (p.list ?? []).filter(c => !c.you)
            .map(c => ({ kind: kinds[c.kind]!, address: c.address || undefined, encrypted: c.encrypted, since: Date.now() - c.seconds * 1000 }));
        this.emit("state");
    }

    /** An instrument that serves this page itself can say whether a gateway of it runs on this computer ( GatewayAt ),
        and says so again when that changes. Asked once: only of a firmware that knows the pack, another would lose the
        stream on it. */
    private askGateway(): void {
        if (!this.servedByIt || this.gatewayAsked || !takesGatewayAt(this.firmware)) return;
        this.gatewayAsked = true;
        this.send("gateway", c => api.send_VDS3102_GatewayAt(new D.GatewayAt(), c));
    }

    onGatewayAt(p: D.GatewayAt): void {
        this.gateway = p.port;
        this.emit("state");
    }

    onNetwork(p: D.Network): void {
        const origins = ["none", "static", "dhcp", "fallback"] as const;
        this.net = {
            enabled: p.enabled_hasValue ? p.enabled : this.net?.enabled,
            address: p.address, mask: p.mask, gateway: p.gateway, port: p.port, mac: p.mac?.slice(),
            name: p.name ?? "",
            dhcp: p.dhcp_hasValue ? p.dhcp : this.net?.dhcp,
            web: p.web_hasValue ? p.web : this.net?.web,
            now: {
                address: p.current_address, mask: p.current_mask, gateway: p.current_gateway,
                origin: p.origin_hasValue ? origins[p.origin] : undefined, link: p.link_hasValue ? p.link : undefined,
                hostname: p.hostname, webPageBytes: p.web_page_bytes,
            },
        };
        this.emit("state");
    }

    onSecurity(p: D.Security): void {
        this.secured = {
            lan: p.lan === D.LanSecurity.Open ? "open" : p.lan === D.LanSecurity.Encrypted ? "encrypted" : "damaged",
            cable: p.over_cable, madeOverLan: p.lan_keys, instrument: p.device?.slice(), viewer: p.viewer?.slice(),
        };
        this.emit("state");
    }

    /** The answer to PairKeys: the instrument's public key of the pair it offers. */
    onPairOffer(p: D.PairOffer): void { this.answer(`request${D.PairKeys.__id}`, p.instrument_public!.slice()); }

    onAcquisition(p: D.Acquisition): void {
        if (D.Acquisition.hasValue.state(p)) {
            const state = D.Acquisition.get.state(p);
            const phase = state === D.TriggerState.Ready ? "wait" : state === D.TriggerState.Calibrating ? "cal" : undefined;
            if (phase !== this.phase) {
                this.phase = phase;
                this.emit("state");
            }
        }
        if (D.Acquisition.hasValue.running(p)) {
            const running = D.Acquisition.get.running(p);
            if (running) {
                this.features.resumed();
                this.held = false;
                this.recorded = []; // the record of the memory has left the screen
            }
            if (running !== this.running) {
                this.running = running;
                this.emit("state");
            }
        }
    }

    private levelTold(t: Told, code: number): void {
        const s = this.settings;
        if (!s) return;
        const source = t.trigger?.source ?? s.source, c = { ...s.channel[source], ...t.channels?.[source] };
        triggerTo(t, { level: (code - c.offset) * this.unit(c.voltsDiv) });
    }

    onCapture(c: Viewer.Capture): void {
        if (this.features.took(c)) return;
        let inputs = 0;
        for (const b of c.blocks ?? []) for (const s of b.slots ?? []) inputs |= 1 << (s.channel & 1);
        if (inputs) this.recordInputs = inputs;
        if (this.held || !this.framesWanted) return;
        this.showCapture(c, false);
    }

    /** A capture as a frame; `kept` - one of the history, shown as it is. */
    private showCapture(c: Viewer.Capture, kept: boolean): void {
        const frame = frameOfCapture(c, channel => channel & 1, 0);
        if (!frame.inputs) return;
        // the FPGA packs a record denser than its screen into pairs in every mode; what the link had no room for comes as
        // the pairs of several records
        const stopped = this.running === false, again = stopped && this.lastRecord?.number === c.record;
        if (!again) this.lastRecord = { number: c.record, peak: this.horizontal.acquire === 2 };
        frame.packed = frame.peak && !this.lastRecord!.peak;
        frame.recordNo = c.record;
        const length = frame.volts.find(v => v)!.length;
        const rate_hz = frame.rate_hz / (frame.peak ? 2 : 1);
        if (this.horizontal.acquire === 1 && !kept) {
            this.average(frame, again);
            frame.recordNo = undefined; // no single record: a part of one would differ from their mean
        } else {
            this.history = { frames: [], key: "" };
            frame.capture = probe => {
                for (const b of c.blocks ?? []) for (const s of b.slots ?? []) s.probe_tenths = Math.round(probe(s.channel & 1) * 10);
                return c;
            };
            if (this.horizontal.envelope && this.horizontal.acquire === 0 && !kept) {
                if (!stopped && !this.unmerged) return this.gather(frame);
                this.dropGathered(); // the record of a stopped instrument is shown as it is, and so is one judged alone
            }
        }
        this.show(frame, length, rate_hz);
    }

    private show(frame: Frame, length: number, rate_hz: number): void {
        const changed = !this.record || Math.abs(this.record.rate_hz / rate_hz - 1) > 0.001 || this.record.length !== length;
        this.record = { rate_hz, length };
        this.shownFrame = frame;
        if (changed) this.emit("state");
        this.emit("frame", frame);
    }

    /** With Envelope: the records come up to a thousand a second, far more than the screen is drawn. Those of one
        drawing become one frame, the lowest and the highest of every instant, so that what happened in only one of them
        is seen. Always as pairs, a lone record too: the picture must not change its kind with the rate. */
    private gather(frame: Frame): void {
        const per = frame.peak ? 2 : 1, n = frame.volts.find(v => v)!.length / per;
        const key = [n, frame.rate_hz / per, frame.triggerIndex / per, frame.inputs, ...frame.step, ...frame.low].join();
        if (this.gathered) this.gathered.frame.recordNo = frame.recordNo; // the parts in detail are of the latest
        if (this.gathered?.key !== key) {
            this.showGathered();
            this.gathered = { key, frame: { ...frame, peak: true, packed: true, rate_hz: frame.rate_hz / per * 2,
                triggerIndex: frame.triggerIndex / per * 2, volts: frame.volts.map(v => v && pairs(v, per)) } };
        } else {
            const to = this.gathered.frame;
            to.triggered = frame.triggered;
            frame.volts.forEach((v, ch) => {
                const all = to.volts[ch];
                if (!v || !all) return;
                for (let i = 0, k = 0; i < all.length; i += 2, k += per) {
                    const low = v[k], high = v[k + per - 1];
                    if (low < all[i]) all[i] = low;
                    if (high > all[i + 1]) all[i + 1] = high;
                }
            });
        }
        if (performance.now() - this.gatheredShown >= GATHER_MS) this.showGathered();
        else this.gatherTimer ??= setTimeout(() => this.showGathered(), GATHER_MS); // the last ones, when no more come
    }

    private dropGathered(): void {
        clearTimeout(this.gatherTimer);
        this.gatherTimer = undefined;
        this.gathered = undefined;
    }

    private showGathered(): void {
        const frame = this.gathered?.frame;
        this.dropGathered();
        if (!frame || this.held || !this.framesWanted) return;
        this.gatheredShown = performance.now();
        frame.capture = rebuilt(frame, frame.step, frame.volts, true);
        const length = frame.volts.find(v => v)!.length;
        this.show(frame, length, frame.rate_hz / 2);
    }

    /** The instrument does not average: the mean of its last captures, taken at the same settings. `again` - this one
        has been taken. */
    private average(frame: Frame, again: boolean): void {
        const count = AVERAGES[this.horizontal.averages ?? 0] ?? 4;
        const key = [frame.rate_hz, frame.triggerIndex, frame.inputs, ...frame.volts.map(v => v?.length), ...frame.step, ...frame.low].join();
        if (key !== this.history.key) this.history = { frames: [], key };
        const all = this.history.frames;
        if (!again || !all.length) all.push(frame.volts.slice());
        while (all.length > count) all.shift();
        frame.volts.forEach((v, ch) => {
            if (!v) return;
            const sum = new Float32Array(v.length);
            for (const f of all) { const one = f[ch]!; for (let i = 0; i < sum.length; i++) sum[i] += one[i]; }
            for (let i = 0; i < sum.length; i++) sum[i] /= all.length;
            frame.volts[ch] = sum;
            frame.step[ch] /= Math.min(all.length, 256);
        });
        frame.boxcar = all.length;
        frame.capture = rebuilt(frame, frame.step.map(s => s * Math.min(all.length, 256)), frame.volts, frame.peak);
    }

    onCounter(p: Viewer.CounterReading): void {
        this.counters[p.channel] = p;
        this.counted(p.channel);
    }

    /** The reading of an input as the page shows it. The instrument sends one only when it changes: the last is kept
        for when the input is taken again. */
    private counted(input: number): void {
        const last = this.counters[input];
        if (!last) return;
        if (this.vertical[input].on !== false) this.emit("counter", last);
        else this.none(input);
    }

    private none(input: number): void {
        const none = new Viewer.CounterReading();
        none.channel = input;
        none.hertz = 0;
        this.emit("counter", none);
    }

    onFlashData(p: D.FlashData): void {
        const flash = this.flash, list = p.data;
        if (!flash || !list || p.offset !== flash.got || p.offset + list.size > flash.data.length) return;
        flash.data.set(list.array().subarray(0, list.size), p.offset);
        flash.got += list.size;
        flash.progress(flash.got / flash.data.length);
    }

    onTables(p: D.CalibrationTables): void { this.answer(`request${D.ReadCalibration.__id}`, p); }
    onScript(p: D.CalibrationScript): void { this.answer(`request${D.ReadCalibrationScript.__id}`, p); }

    onBench(p: D.BenchRequest): void {
        const item = D.BenchRequest.get.item(p), value = D.BenchRequest.get.value(p);
        this.benchAsks = item === D.BenchRequest.Item.Done ? ["The bench calibration is over"]
            : ["The bench is asked for", BENCH_ITEMS[item], ...value ? [String(value)] : []];
        this.emit("state");
    }

    onMemoryStart(p: D.MemoryStart): void {
        const m = this.memory;
        if (!m) return;
        m.heads.push(p);
        m.codes.push(new Int8Array(p.samples));
        m.got.push(0);
    }

    onMemoryData(p: D.MemoryData): void {
        const m = this.memory, list = p.codes;
        if (!m || !m.heads.length || !list) return;
        const i = m.heads.length - 1, n = list.size, bytes = list.array().subarray(0, n);
        if (p.offset !== m.got[i] || p.offset + n > m.codes[i].length) return;
        m.codes[i].set(new Int8Array(bytes.buffer, bytes.byteOffset, n), p.offset);
        m.got[i] += n;
        const inputs = m.asked === 3 ? 2 : 1;
        this.memoryShare?.(Math.min(1, m.got.reduce((a, b) => a + b, 0) / (m.codes[i].length * inputs)));
    }

    onSelfCalibration(p: D.SelfCalibrationProgress): void {
        const step = D.SelfCalibrationProgress.get.step(p), steps = D.SelfCalibrationProgress.get.steps(p);
        this.calibrating = `Self calibration ${step} / ${steps}`;
        if (steps) this.calibrationShare?.(step / steps);
        this.emit("state");
    }

    onZoom(p: D.Zoom): void { this.features.onZoom(p); }
    onHistory(p: D.History): void { this.features.onHistory(p); }
    onHistoryEntry(p: D.HistoryEntry): void { this.features.onHistoryEntry(p); }
    onMaskTest(p: D.MaskTest): void { this.features.onMaskTest(p); }
    onGenerator(p: D.Generator): void { this.features.onGenerator(p); }

    onDone(request: number): void {
        const u = this.upload;
        if (u && (request === D.UpdateData.__id || request === D.UpdateWrite.__id)) {
            if (request === D.UpdateData.__id) u.answered++;
            else u.written = true;
            u.look?.();
        } else if (request !== Viewer.GetState.__id) this.answer(`request${request}`); // else the end of the answer to GetState
        else if (!this.ready) {
            this.ready = true;
            this.features.ready(this.firmware);
            this.askGateway();
            this.emit("ready");
        }
    }

    onProblem(p: Viewer.Problem, request: number): void {
        const why = p.text ? SAID[p.text] ?? p.text
            : ["Unsupported", "The instrument is busy", "Wrong screen", "Stop the acquisition first", "The instrument failed"][p.fault as number] || "Problem";
        // a setting that was refused: the page shows what the instrument has not, until it is told again
        // ( not the refusal of a viewer too many, on its Subscription: the instrument closes that link )
        if (p.fault === Viewer.Fault.Busy && request !== D.Subscription.__id) this.askState();
        if (this.upload && (request === D.UpdateBegin.__id || request === D.UpdateData.__id || request === D.UpdateWrite.__id)) {
            this.failUpload(why);
            return;
        }
        if (this.deny(`request${request}`, why)) return;
        const now = performance.now();
        if (why === this.complained.why && now - this.complained.at < SAY_AGAIN_MS) return;
        this.complained = { why, at: now };
        this.emit("problem", why);
    }
}

const on = api.OnReceived;
on.VDS3102_Info.handlers.subscribe((p, c) => devices.get(c)?.onInfo(p));
on.VDS3102_Vertical.handlers.subscribe((p, c) => devices.get(c)?.onVertical(p));
on.VDS3102_Horizontal.handlers.subscribe((p, c) => devices.get(c)?.onHorizontal(p));
on.VDS3102_Trigger.handlers.subscribe((p, c) => devices.get(c)?.onTrigger(p));
on.VDS3102_EdgeTrigger.handlers.subscribe((p, c) => devices.get(c)?.onEdge(p));
on.VDS3102_PulseTrigger.handlers.subscribe((p, c) => devices.get(c)?.onPulse(p));
on.VDS3102_SlopeTrigger.handlers.subscribe((p, c) => devices.get(c)?.onSlope(p));
on.VDS3102_VideoTrigger.handlers.subscribe((p, c) => devices.get(c)?.onVideo(p));
on.VDS3102_RuntTrigger.handlers.subscribe((p, c) => devices.get(c)?.onRunt(p));
on.VDS3102_WindowTrigger.handlers.subscribe((p, c) => devices.get(c)?.onWindow(p));
on.VDS3102_DropoutTrigger.handlers.subscribe((p, c) => devices.get(c)?.onDropout(p));
on.VDS3102_HighResolution.handlers.subscribe((p, c) => devices.get(c)?.onHighResolution(p));
on.VDS3102_Spectrum.handlers.subscribe((p, c) => devices.get(c)?.onSpectrum(p));
on.VDS3102_Outputs.handlers.subscribe((p, c) => devices.get(c)?.onOutputs(p));
on.VDS3102_Network.handlers.subscribe((p, c) => devices.get(c)?.onNetwork(p));
on.VDS3102_Clients.handlers.subscribe((p, c) => devices.get(c)?.onClients(p));
on.VDS3102_GatewayAt.handlers.subscribe((p, c) => devices.get(c)?.onGatewayAt(p));
on.VDS3102_Security.handlers.subscribe((p, c) => devices.get(c)?.onSecurity(p));
on.VDS3102_PairOffer.handlers.subscribe((p, c) => devices.get(c)?.onPairOffer(p));
on.VDS3102_Acquisition.handlers.subscribe((p, c) => devices.get(c)?.onAcquisition(p));
on.Capture.handlers.subscribe((p, c) => devices.get(c)?.onCapture(p));
on.CounterReading.handlers.subscribe((p, c) => devices.get(c)?.onCounter(p));
on.VDS3102_MemoryStart.handlers.subscribe((p, c) => devices.get(c)?.onMemoryStart(p));
on.VDS3102_MemoryData.handlers.subscribe((p, c) => devices.get(c)?.onMemoryData(p));
on.VDS3102_SelfCalibrationProgress.handlers.subscribe((p, c) => devices.get(c)?.onSelfCalibration(p));
on.VDS3102_FlashData.handlers.subscribe((p, c) => devices.get(c)?.onFlashData(p));
on.VDS3102_CalibrationTables.handlers.subscribe((p, c) => devices.get(c)?.onTables(p));
on.VDS3102_CalibrationScript.handlers.subscribe((p, c) => devices.get(c)?.onScript(p));
on.VDS3102_BenchRequest.handlers.subscribe((p, c) => devices.get(c)?.onBench(p));
on.VDS3102_Zoom.handlers.subscribe((p, c) => devices.get(c)?.onZoom(p));
on.VDS3102_History.handlers.subscribe((p, c) => devices.get(c)?.onHistory(p));
on.VDS3102_HistoryEntry.handlers.subscribe((p, c) => devices.get(c)?.onHistoryEntry(p));
on.VDS3102_MaskTest.handlers.subscribe((p, c) => devices.get(c)?.onMaskTest(p));
on.VDS3102_Generator.handlers.subscribe((p, c) => devices.get(c)?.onGenerator(p));
on.Done.handlers.subscribe((a, c) => devices.get(c)?.onDone(a.request));
on.Problem.handlers.subscribe((p, a, c) => devices.get(c)?.onProblem(p, a.request));

export const driver: Driver = {
    links: [new Link().id],
    create: () => new Vds3102(),
    // 0x1234: firmware older than the product id of its own ( and the boot loader, which has no screen to show )
    usb: [{ vendorId: 0x5345, productId: 0x3102, out: 3 }, { vendorId: 0x5345, productId: 0x1234, out: 3 }],
};
