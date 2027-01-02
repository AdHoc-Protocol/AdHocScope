// What the screen of the viewer needs of an instrument. The screen is one for all instruments: it is built from the
// Profile, and speaks to the instrument through a Device. A driver ( core/drivers/ ) makes the Device of its link:
// it turns the packs of that link into what is here and back. Nothing here knows of the DOM or of Node.

import type Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import type { Instrument } from "../../common/typescript/core/instrument.ts";

// ------------------------------------------------------------------------------------------------ what there is

export interface GeneratorProfile {
    name: string;                     // "Square", "Waveform", "Generator": shown when there are several
    waveforms: readonly string[];     // names as in Viewer.Waveform: "Sine", "Square", ...; "Custom" - a table
    min_hz: number; max_hz: number;
    min_vpp: number; max_vpp: number; // equal: the amplitude is fixed
    offset: boolean; duty: boolean;
    duty_range?: readonly [number, number]; // percent, the least and the most; absent: from 1 to 99
    duty_shapes?: readonly string[];  // the waveforms the duty shapes; absent: those that have a share
    step_v?: number;                  // the smallest change of the amplitude and the middle; absent: max_vpp / 100
    amplitudes_vpp?: readonly number[]; // the only amplitudes there are, where it is not a range
    offset_limit_v?: number;          // the offset goes from minus this to this; absent: from 0 to `max_vpp`
    level_limit_v?: number;           // the amplitude ( peak ) and the offset together are at most this; absent: no such limit
    table: number;                    // points of a custom waveform; 0 - none
    pin?: string;                     // where the signal comes out, as the board labels it: written on its picture
    always_on?: boolean;              // the output cannot be switched off: the screen shows no switch
}

/** What the instrument can, as the screen builds its controls: from the constants of the instrument
    ( common/typescript/core/instrument.ts ) and what its driver knows. */
export interface Profile {
    instrument: Instrument;
    /** The analog inputs by number; "" - no such input. */
    channels: readonly string[];
    /** The inputs that are there, bit n - input n. */
    available: number;
    /** The logic lines by number; [] - none. */
    lines: readonly string[];
    /** Analog inputs and logic lines at once. false: the logic lines are what the analog inputs read, above a threshold. */
    linesFromAnalog: boolean;
    /** Volts a division at the input ( probe x1 ) the screen offers, millivolts, ascending. */
    vdiv_mv: readonly number[];
    /** Time a division the screen offers, nanoseconds, ascending. */
    tdiv_ns: readonly number[];
    divisions_x: number; divisions_y: number;
    couplings: readonly string[];     // of "DC" | "AC" | "GND"; [] - nothing to choose
    probes: readonly number[];        // factors: 1, 10, ...
    acquires: readonly ("Sample" | "Average" | "Peak")[];
    trigger_modes: readonly string[]; // "Auto" | "Normal" | "Single" | "Free"
    trigger_types: readonly string[]; // "Edge" first
    slopes: readonly string[];        // "Rising" | "Falling" | "Either"
    /** Inputs that may trigger, bit n; 0 - all that are taken. */
    trigger_inputs: number;
    generators: readonly GeneratorProfile[];
    meter_functions: readonly string[];  // names as in Viewer.MeterFunction
    counter: boolean;
    /** The counter reads every input apart, each reading names its input: a line for each. */
    counterPerInput?: boolean;
    /** A stopped record stays in the instrument with the settings it was taken with: what comes of it is drawn though
        other inputs are taken since. */
    keepsRecord?: boolean;
    force_trigger: boolean;
    firmware_update: boolean;
    /** How far 0 V of an input may stand from the middle of the screen at Settings.channel.voltsDiv `voltsDiv`, in
        1/25 of a division; absent: 100 - the screen. More than the screen: the page lets a voltage be typed too. */
    offsetLimit?(voltsDiv: number): number;
    /** The columns the trigger may stand at, those off the screen too: a delayed sweep, a long way before the trigger.
        Absent: 0 .. COLUMNS - 1. */
    positionSpan?: readonly [number, number];
    /** The lines the taken inputs leave no pins for, a bit mask. */
    blocked?(inputs: number): number;
    /** The inputs with an amplifier. */
    gained?: number;
    /** What the screen says of this instrument, in the words of the files of the languages. */
    notes?: { analog?: string; inputs?: string; lines?: string; generators?: readonly string[]; instrument?: readonly string[] };
}

// ------------------------------------------------------------------------------------------------ the panel

export interface ChannelSettings {
    voltsDiv: number;   // place in Profile.vdiv_mv
    offset: number;     // where 0 V stands from the middle of the screen, in 1/25 of a division, up positive
    coupling: number;   // place in Profile.couplings
    probe: number;      // place in Profile.probes
    smoothing: number;  // 0 Off .. 3 High: done by the screen
    threshold?: number; // of the logic line made of this input, volts at the input; absent: found by itself
}

export interface Settings {
    /** The analog inputs taken, bit n - input n; the logic lines taken, bit n - line n. */
    inputs: number; lines: number;
    acquire: number;    // place in Profile.acquires
    timeDiv: number;    // place in Profile.tdiv_ns
    position: number;   // of the trigger, columns from the left edge: 0 .. COLUMNS - 1 on the screen, Profile.positionSpan
    channel: ChannelSettings[]; // by input
    active: number;     // the input the knobs are of
    digitalFocus: boolean;
    /** The trigger: volts at the input ( behind the probe ); `digital` - it watches line `logicBit`, else `source`. */
    level: number; source: number; digital: boolean;
    edge: number;       // place in Profile.slopes
    triggerType: number; // place in Profile.trigger_types
    triggerMode: number; // place in Profile.trigger_modes
    logicBit: number;
}

/** Columns of the screen: the trigger position is counted in them. */
export const COLUMNS = 300;
/** A vertical position is counted in these: 25 a division. */
export const UNITS_PER_DIV = 25;

// ------------------------------------------------------------------------------------------------ what comes

/** One capture around a trigger, in volts at the input ( probe x1 ). The arrays may be filled again by a later frame,
    not by the next one: whoever keeps them longer calls Device.keep() while being told of it, or copies them. */
export interface Frame {
    /** Samples of the arrays a second: with `peak` every instant holds two, the lowest and the highest. */
    rate_hz: number;
    peak: boolean;
    /** Peak pairs though peak detect was not asked for: the instrument packs a record denser than its screen into them,
        and the envelope of many records is pairs too. A smoothed input draws the middle of the pairs, with as much of the
        band around it as its level leaves; what is not noise stays ( core/dsp.ts ). */
    packed?: boolean;
    /** The sample of the trigger. */
    triggerIndex: number;
    triggered: boolean;
    inputs: number;                       // bit n - volts[n] is there
    volts: (Float32Array | undefined)[];  // by input, all of one length
    step: number[];                       // by input: volts of one code of the converter
    low: number[]; high: number[];        // by input: the span the input takes at these settings, volts
    /** The logic lines on the same samples, bit n - line n; the bits of `lines` mean something. */
    logic?: Uint16Array;
    lines: number;
    /** Readings behind each instant ( Average ): the screen smooths less. */
    boxcar: number;
    /** The number the instrument gave the record, where the frame is of one record ( or of the last of several ): a part
        of it cut finer ( Cut ) is told by it. Absent: of a file, of the record memory, averaged. */
    recordNo?: number;
    /** The capture as taken, for a data file and for the other viewers: codes, scales, ticks. `probe` - factors by input. */
    capture(probe: (input: number) => number): Viewer.Capture;
    /** A record too long for one capture, all of it: captures that continue one another, for a data file. */
    captures?(probe: (input: number) => number): Viewer.Capture[];
}

/** The stream of samples without gaps began or changed its scale. */
export interface Stream {
    rate_hz: number;                      // instants a second; 0 - the stream ended
    inputs: number[];                     // of an instant, in their order; [] - logic lines alone
    logic: number;                        // bit n - line n is in the pieces
    step: number[];                       // by place in `inputs`: volts of one code
    low: number[]; high: number[];        // by place: the span of the input, volts
    /** The StreamStart of a data file of this stream. */
    start(probe: (input: number) => number): Viewer.StreamStart;
}

/** A piece of the stream: copy what is kept, the arrays are filled again by the next piece. */
export interface Piece {
    /** By place in Stream.inputs, volts at the input, one for each instant. */
    volts: Float32Array[];
    logic?: Uint16Array;
    /** The same piece as a data file holds it ( StreamData.codes of the format of start() ). */
    codes?: Uint8Array;
}

export interface GeneratorState {
    on: boolean;
    waveform: number;      // place in GeneratorProfile.waveforms
    frequency_hz: number;
    actual_hz?: number;    // what the hardware really makes, when it tells
    amplitude_v: number;   // peak to peak
    offset_v: number;
    duty: number;          // 0 .. 1
    symmetry?: number;     // 0 .. 1 of a period that a ramp rises for, where the instrument tells it ( 1: a sawtooth )
    table?: Float32Array;  // the custom waveform the instrument holds, 0 .. 1
}

/** What of the panel an instrument has told: the screen follows it, nothing is sent back. */
export interface Told {
    time?: Partial<Pick<Settings, "timeDiv" | "position" | "acquire" | "inputs" | "lines">>;
    /** By input. */
    channels?: Partial<ChannelSettings>[];
    /** By input: turned on or off at the instrument. */
    taken?: boolean[];
    trigger?: Partial<Pick<Settings, "level" | "source" | "digital" | "edge" | "triggerMode" | "triggerType" | "logicBit">>;
}

export interface Events {
    link: (up: boolean) => void;
    /** The line could not be opened or was lost: why. */
    failure: (why: string) => void;
    /** The instrument answered and told its state: from now on the panel is pushed to it. Once after each link. */
    ready: () => void;
    /** Something of what the instrument tells of itself changed ( running, generator, info ): the screen is refreshed. */
    state: () => void;
    /** The panel of the instrument was changed past this page - by its keys or wheel, or by another viewer. */
    panel: (told: Told) => void;
    frame: (frame: Frame) => void;
    stream: (stream: Stream) => void;
    /** `first` - the number of the first instant of the piece since the stream began. */
    piece: (piece: Piece, first: number) => void;
    lost: (instants: number, first: number) => void;
    meter: (reading: Viewer.MeterReading) => void;
    counter: (reading: Viewer.CounterReading) => void;
    health: (health: Viewer.Health) => void;
    /** A part of a record that was asked for in detail ( Device.details ). */
    cut: (cut: Cut) => void;
    /** A refusal of the instrument, in words. */
    problem: (text: string) => void;
}

/** An open way to the instrument: USB, a serial port, the gateway. */
export interface Line {
    send(bytes: Uint8Array): void;
    close(): void | Promise<void>;
    /** A cable only: nothing is read and nothing is asked of the instrument for `ms`; it works meanwhile. */
    rest?(ms: number): Promise<void>;
}

export interface Port {
    /** A gateway's: the session is the gateway's, begun already, and it names the link to whoever comes. */
    readonly greets?: boolean;
    open(receive: (bytes: Uint8Array) => void, gone: (why: string) => void): Promise<Line>;
}

// ------------------------------------------------------------------------------------------------ the rest it can do

/* What an instrument does besides measuring. A driver gives each part its instrument has, and no other: the page shows
   the same section for a part whatever the instrument is. A call that gets no answer, or a refusal, rejects with the
   words to show. */

/** The keys of the front panel, by the names written on the instrument. `long`: a key held down means something else. */
export interface Keys {
    names: readonly string[];
    long: boolean;
    repeats?: ReadonlySet<number>;    // the keys that the instrument repeats while they are held
    press(key: number, long: boolean): void;
}

/** A picture of the instrument's screen: a file the browser shows ( BMP, PNG ), or pixels of 16 bits, row by row. */
export type ScreenPicture = { file: Uint8Array; type: string } | { width: number; height: number; rgb565: Uint16Array };

/** A file on the drive of the instrument. `id` - by which the driver finds it again. */
export interface InstrumentFile { id: string; name: string; bytes: number }

export interface Files {
    /** The newest first; `older` - there are more that were not listed. */
    list(): Promise<{ files: InstrumentFile[]; free?: number; older?: boolean }>;
    /** Absent: the instrument only keeps its files, a computer reads them over its update or storage drive. */
    read?(file: InstrumentFile): Promise<Uint8Array>;
    remove(file: InstrumentFile): Promise<void>;
    /** What of the screen can be saved to the drive, in the words of the page: "Capture", "Picture", "Waveform". */
    save?: readonly { name: string; run(): Promise<void> }[];
}

/** A command of the instrument, in the words of the page. `hold`: it loses something, so the key is held. `running`:
    it takes a while, this is said meanwhile; `progress` may then be told the share that is done, 0 .. 1. */
export interface Action {
    name: string;
    hold?: boolean;
    /** A line said under the keys while there is such an action. */
    note?: string;
    running?: string;
    run(progress?: (share: number) => void): Promise<void> | void;
}

/** A setting of the instrument's own screen, sound and power; `value` undefined: not told yet. `entry`: a quantity of
    that unit with too many values to choose among, it is typed. `place`: it stands on the sheet of the trigger, not
    with the other settings; `hidden`: it says nothing as the instrument stands now. `off`: the options that can not be
    taken now, `why` - said under them. */
export type Setting = { name: string; value: number | undefined; set(value: number): void;
    place?: "trigger"; hidden?: boolean; off?: readonly number[]; why?: string } &
    ({ options: readonly string[] } | { min: number; max: number; unit?: string } | { toggle: true } | { entry: string });

/** A new firmware over the link: the instrument takes the image, checks it, installs it and restarts. */
export interface FirmwareOverLink {
    /** The file, as it is named. */
    file: string;
    /** Why this is not a firmware for the instrument; undefined - it may be. */
    refuse(image: Uint8Array): string | undefined;
    /** What an image that is not refused is, in the words of the page, where the instrument takes more than one kind. */
    kind?(image: Uint8Array): string;
    /** Lines said in the section, in the words of the page; `bytes` - a size said after it. */
    notes?(): readonly { say: string; bytes?: number }[];
    /** Said when the image has left and the instrument writes it. */
    writing?: string;
    /** `progress` - the share that has left, 0 .. 1. Resolves when the instrument has taken the image. What follows:
        nothing - it restarts by itself; `keeps` - it goes on running; `back` - ms until it is on the bus again. */
    send(image: Uint8Array, progress: (share: number) => void): Promise<{ keeps?: boolean; back?: number } | void>;
}

/** The LAN of an instrument as it keeps it; addresses with the first octet in the high byte. A field absent: not told,
    or, when set, not changed. `name` - the owner's name of the instrument in network lists, "" removes it. */
export interface Network {
    enabled?: boolean; address?: number; mask?: number; gateway?: number; port?: number; mac?: Uint8Array;
    name?: string;
    dhcp?: boolean;     // the address from the DHCP server, `address`... when none answers
    web?: boolean;      // the instrument serves the viewer page itself, on port 80
    /** Told by the instrument only: what is in effect now. */
    now?: { address?: number; mask?: number; gateway?: number; origin?: "none" | "static" | "dhcp" | "fallback"; link?: boolean; hostname?: string; webPageBytes?: number };
    /** Told by the instrument only: whom it holds a line to besides this viewer - or besides the gateway this viewer is
        behind. `since`: the time of this computer ( ms ) the line stands from. An empty list: nobody else; absent: the
        instrument does not tell. */
    others?: { kind: "usb" | "lan" | "web"; address?: number; encrypted: boolean; since: number }[];
}

/** The encryption of the LAN link, as the instrument tells it. `cable` - this session is the USB cable, which alone sets
    and removes keys. `instrument`, `viewer` - fingerprints of the public keys; absent: there are none. */
export interface LinkKeys {
    lan: "open" | "encrypted" | "damaged";
    cable: boolean;                 // this viewer is on the USB cable
    madeOverLan: boolean;           // the keys were made over an open network: no updates over it until made over the cable
    instrument?: Uint8Array;        // the fingerprints of the public keys; absent: there are no keys
    viewer?: Uint8Array;
}

export interface LinkSecurity {
    told(): LinkKeys | undefined;
    /** New keys, the first step: the instrument makes its pair for a viewer of this public key and tells its own public
        key. Nothing changes until commit. */
    offer(viewerPublic: Uint8Array): Promise<Uint8Array>;
    /** The instrument takes the pair it offered: from then on its network lets in only that viewer. */
    commit(instrumentPublic: Uint8Array): Promise<void>;
    clear(): Promise<void>;
}

// ------------------------------------------------------------------------------------------------ parts in detail

/** The samples of one part of a record, which the instrument sends for a zoom window beside its captures and finer than
    they are. */
export interface Cut {
    record: number;                 // as Frame.recordNo
    from: number; to: number;       // the part as it was asked for, seconds from the trigger
    frame: Frame;                   // what of it the record holds, like a capture
}

export interface Details {
    /** Parts the instrument cuts at once. */
    readonly most: number;
    /** The parts to cut from now on, seconds from the trigger; [] - none. Forgotten when the link is lost. */
    ask(parts: readonly (readonly [from: number, to: number])[]): void;
}

// ------------------------------------------------------------------------------------------------ history and mask

/** The captures the instrument keeps as they pass. */
export interface History {
    /** undefined: the instrument connected keeps none, or has not told yet. */
    told(): { on?: boolean; records?: number } | undefined;
    set(on: boolean): void;
    /** Stops the acquisition and puts on the screen the capture `back` records before the newest kept, 0 - the newest;
        the age of it behind the newest, ms. */
    show(back: number): Promise<number>;
    /** Back to the captures that come: the instrument runs again, if it ran. */
    live(): void;
    /** The one on the screen, as show() was asked; undefined: the screen is live. */
    readonly shown: number | undefined;
}

/** The limits a record is held to, codes of the converter in columns across the screen, as the screen shows them:
    code / 25 divisions from the middle. */
export interface Limits { low: Int8Array; high: Int8Array }

/** A test of every record against limits, done by the instrument. */
export interface MaskTest {
    /** undefined: the instrument connected tests none, or has not told yet. */
    told(): { on?: boolean; stopOnFail?: boolean; tested?: number; failed?: number } | undefined;
    /** By input: the limits this page has given the instrument ( it does not tell them back ). */
    limits(input: number): Limits | undefined;
    /** Limits of every input of the capture on the screen, that far above and below it and left and right of it, in
        divisions. */
    make(vertical_div: number, horizontal_div: number): void;
    clear(): void;
    set(want: { on?: boolean; stopOnFail?: boolean }): void;
}

export interface Service {
    history?: History;
    mask?: MaskTest;
    security?: LinkSecurity;
    keys?: Keys;
    /** The LAN settings; the instrument takes them after a restart. */
    network?: { told(): Network | undefined; set(want: Network): void };
    screen?(): Promise<ScreenPicture>;
    files?: Files;
    actions?: readonly Action[];
    settings?(): readonly Setting[];
    /** The diagnostics report of the instrument, text. */
    report?(): Promise<string>;
    firmware?: FirmwareOverLink;
    /** Files the instrument gives of what it holds, to be kept on this computer. */
    downloads?: readonly Download[];
    /** The factory adjustment: what changes the calibration. The page shows it apart from the rest. */
    factory?: Factory;
}

/** A file made of what the instrument holds. `progress` is told the share that has come, 0 .. 1. */
export interface Download { name: string; file: string; note?: string; run(progress: (share: number) => void): Promise<Uint8Array | string> }

/** What a factory command asks for before it is sent: one of a list, a number, a line of text, a file. */
export type Field = { name: string } & ({ options: readonly string[] } | { min: number; max: number } | { text: number } | { file: string });

export interface Command {
    name: string;
    fields?: readonly Field[];
    /** What it changes: said, with the values, and asked about before it is sent; absent: it changes nothing. */
    changes?: string;
    /** `values` by field: the place in the list, the number, the text ( "" - not typed ), the bytes of the file. */
    run(values: readonly (number | string | Uint8Array | undefined)[]): Promise<void> | void;
}

export interface Factory {
    commands: readonly Command[];
    /** Where the adjustment stands, in words the page puts one after another; [] - nothing to say. */
    told?(): readonly string[];
}

// ------------------------------------------------------------------------------------------------ many captures

/** A record the instrument holds of its last acquisition: what show() asks for it by, seconds since the acquisition
    began and whether a trigger began it; of a mean neither is told. */
export interface Segment { number: number; seconds?: number; triggered?: boolean }

/** What an acquisition takes: many captures one after another ( segments ), or the mean of many, at one or several
    positions along the signal. `samples` - the length of one record, absent: as it is now. */
export type SequenceWant = { samples?: number; holdoff_s: number } &
    ({ segments: number; circular: boolean } | { average: number; positions: number });

/** The memory of the instrument for many captures. A record of it comes as an ordinary "frame"; "state" tells that
    what is here changed. */
export interface Sequences {
    /** The segments there is room for, with records of `samples`, absent: of the present length; undefined: not told yet. */
    most(samples?: number): number | undefined;
    /** An acquisition is under way. */
    readonly taking: boolean;
    /** The records held, in the order they were taken; [] - none. */
    readonly captures: readonly Segment[];
    /** Takes them and shows the first. The instrument's own acquisition stops. */
    acquire(want: SequenceWant): Promise<void>;
    /** The record of that number comes as a "frame". */
    show(number: number): Promise<void>;
    /** Ends the acquisition under way with what it holds. */
    stop(): void;
}

// ------------------------------------------------------------------------------------------------ the highest rates

/** Modes of the converters that give an instrument its highest rates. */
export interface Boost {
    /** The person lets the rates above the ratings of the chip be used: turbo. */
    readonly turbo: boolean;
    setTurbo(on: boolean): void;
    /** What the captures are made with at present: turbo; one input read by two converters in turn. */
    readonly now: { turbo: boolean; inTurn: boolean };
    /** The slowest time base, a place in Profile.tdiv_ns, at which each works with the inputs as they are; absent: not
        with these. */
    readonly from: { turbo?: number; inTurn?: number };
}

// ------------------------------------------------------------------------------------------------ the device

export interface Device {
    readonly profile: Profile;
    readonly connected: boolean;
    on<E extends keyof Events>(event: E, listener: Events[E]): () => void;
    /** Opens the line: the instrument says its link with one byte, then both sides speak in packs, one after another. */
    connect(port: Port): Promise<void>;
    disconnect(): void;
    keep(): void;

    // ---- the panel: the instrument is told what of it concerns the sampling; the rest is the screen's

    /** The whole panel: at `ready` into a `fresh` instrument, or whenever the user sets all of it. */
    push(s: Settings, running: boolean): void;
    /** At `ready`: whether the panel the page has stored may be put into the instrument - nobody else uses it. An
        instrument that can not tell who else is there: it is as it started. false too where neither can be told: an
        instrument with keys of its own has what they set, and keeps it. */
    readonly fresh: boolean;
    /** Instead of push() where it is not: nothing is sent; the screen takes what the instrument has ( the `panel` event,
        during this call ). Until something is set from the screen the driver sends nothing of its own accord either. */
    adopt(s: Settings): void;
    /** For the question the page asks, as far as the instrument can say: the others that hold it (`others` absent: it
        can not name them), and whether it has been set since it started. Absent: it can tell neither. */
    readonly standing?: { others?: Network["others"]; set: boolean };
    /** The port of the page of a gateway that runs on this computer, told by an instrument that serves this page: the
        page offers to go there. Absent: none is known. */
    readonly gateway?: number;
    /** A subscription to captures starts a stopped instrument: the page does not subscribe before it runs. */
    readonly framesStart?: boolean;
    /** Set by the page while it judges captures one by one ( the zone trigger ): a driver that merges the records of one
        drawing into one frame gives each as a frame of its own meanwhile. */
    unmerged?: boolean;
    /** inputs, lines, time base, position or acquisition changed. */
    time(s: Settings): void;
    /** The range, offset, coupling, probe or smoothing of an input changed. */
    channel(s: Settings, input: number): void;
    /** The trigger changed; `running` - start or stop; `mode` - the mode was chosen ( the instrument arms anew ). */
    trigger(s: Settings, o: { running?: boolean; mode?: boolean }): void;
    /** The lowest and the highest level the trigger can be set to, volts at the input. */
    levelSpan(s: Settings): [number, number];
    /** A trigger between two thresholds ( runt, window, slope ): both, volts at the input, the upper one first;
        undefined - it has one level. */
    triggerBand?(s: Settings): [number, number] | undefined;
    /** Moves one of them, 0 - the upper one, to `volts` at the input. */
    setTriggerBand?(s: Settings, which: number, volts: number): void;
    /** The trigger as it is has no slope: the page offers none. */
    readonly noSlope?: boolean;
    /** A line said under the trigger keys, in the words of the page. */
    readonly triggerNote?: string;
    /** A trigger input besides the inputs of the screen: whether the trigger watches it now. */
    readonly externalTrigger?: { readonly on: boolean; set(on: boolean): void };
    /** The swing of the watched input in the last capture, volts at the input: for a hysteresis. */
    follow(input: number, swing_v: number): void;
    forceTrigger(): void;

    /** What the instrument sends by itself: captures, the stream, its settings. Only what is given changes. */
    subscribe(want: { frames?: boolean; stream_hz?: number; stream_8_bit?: boolean; settings?: boolean }): void;
    /** true - running; false - stopped; undefined - not told yet. */
    readonly running: boolean | undefined;
    /** Instants a second of the running stream; 0 - none. */
    readonly stream_hz: number;
    /** The rates a stream of the panel may have, ascending; [] - no stream. `eight` - the values are of 8 bits there. */
    streamRates(s: Settings): { hz: number; eight: boolean; gaps?: boolean }[]; // gaps - the line does not carry it all
    /** The record the instrument takes: samples and rate, once it told them. */
    readonly record: { rate_hz: number; length: number } | undefined;
    /** What the instrument says of its acquisition where its captures do not tell it: armed and waiting for a trigger,
        or calibrating itself. */
    readonly phase?: "wait" | "cal";

    generator(output: number): GeneratorState | undefined;
    setGenerator(output: number, want: Partial<GeneratorState>): void;
    /** One period of a custom waveform, 0 .. 1. */
    setTable(output: number, values: ArrayLike<number>): void;

    setMeter(want: { on?: boolean; measures?: string; range?: number }): void;

    restart?(): void;
    /** What else the instrument can do; it emits "state" when something of it changes. */
    readonly service?: Service;
    /** Segmented memory and averaging in the instrument. */
    readonly sequences?: Sequences;
    /** Parts of a record finer than its capture, for zoom windows. */
    readonly details?: Details;
    /** The modes of the highest rates. */
    readonly boost?: Boost;
    /** An analog front end that the user fits or not; `fitted` undefined: the instrument has not told yet. */
    readonly frontEnd?: { readonly fitted: boolean | undefined; set(fitted: boolean): void };
    /** A few lines about the instrument: firmware, serial number, supply. */
    info(): string[];
    /** The serial number of the instrument, if it told one: for data files. */
    readonly serial?: string;
    readonly firmware?: string;
    /** Inputs joined by wires on this assembly, groups of them as bit masks, kept by the instrument. */
    readonly wiring?: { joined(): readonly number[]; set(groups: readonly number[]): void };
    /** Into the boot loader, for a new firmware over USB. */
    bootloader?(): void;
}

/** A driver: the Device of the links it knows. */
export interface Driver {
    /** The bytes of ViewerPort it serves. */
    links: readonly number[];
    create(link: number): Device;
    /** How this instrument is reached besides the gateway. */
    usb?: readonly { vendorId: number; productId: number; link?: number; out?: number }[]; // link: of that one of `links` alone; out: the bulk OUT endpoint
    serial?: { baudRate: number; usb?: readonly { vendorId: number; productId: number }[] }; // `usb`: whose ports are offered
}
