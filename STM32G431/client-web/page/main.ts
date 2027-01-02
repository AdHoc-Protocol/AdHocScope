// The page: one instrument, everything it has on one screen. The instrument samples, triggers, switches its inputs and
// drives its generator; what else an oscilloscope does is done here.

import {
    Scope, bitsOf, takenLines, streamTop, items16, AVAILABLE, GAIN_INPUTS, INPUTS, INPUT_NAMES, MAX_RANGES, STREAM_16, STREAM_8, streamLogic,
    type Calibration, type Frame as Pack, type Info, type Samples, type StreamScale,
} from "../core/scope.ts";
import { writeFrames, writeStream, readFile, reader, type Recording, type StreamPart } from "../core/files.ts";
import { RecordingIndex, join, type Source as FileSource } from "../core/recording.ts";
import { Session } from "./session";
import { captureOf, inTurn, ladderOf, lineOf, measure, smoothKernel, trace, voltsOf, voltsOfHigh, analyse, Reused, MEASUREMENTS, MEASUREMENT_UNITS, type Capture, type Frame, type Trace } from "../core/dsp.ts";
import {
    Panel, defaults, boxcarOf, perDiv, tenfold, timeDivFor, settle, COUPLINGS, PROBES, SMOOTHING, ACQUIRE, TDIV_NS, VDIV_MV, UNITS_PER_DIV, COLUMNS,
    type ChannelSettings, type Settings,
} from "../core/panel.ts";
import { kind as cableKind, known, pick } from "../core/usb.web.ts";
import { gatewayAddress, gatewayPort } from "../core/gateway.ts";
import { viewers, type Viewers } from "../../../common/typescript/core/viewers.ts";
import Viewer from "../../../common/typescript/protocol/Viewer/gen/Viewer";
import { Lab, type Bench, type Line, type Seen, type Sink } from "./bench";
import { Watchdog } from "./watchdog";
import { Logger } from "./logger";
import { Bode } from "./bode";
import { Decoder } from "./decoder";
import { Reference } from "./reference";
import { Probe } from "./probing";
import { Speech, VoiceControl, type Acts } from "./voice";
import { Hints, type Places } from "./hints";
import { AppDialog, fromServer } from "./app";
import { firmwareUpdate } from "./update";
import { hertz, nothing, share, spoken, volt } from "./speak.ts";
import { DemoScope } from "./demo.ts";
import { Screen, css, samplesOf, seriesName, seriesPen, LINE0 } from "./screen";
import { StreamView, Spectrum, type Look } from "./views";
import { Calm } from "./calm";
import { Panel as Drawer } from "./panel"; // the panel of controls that can be put away, the same file on every page
import { VOICE } from "../lang/index.ts";
import { chooseUi, languageSelect, uiChosen, uiLang, kept, keep, h, t, si, knob, key, named, segmented, slider, digits, holdButton, sheet, symbolWord, download, Control, KnobOptions } from "./ui";
import { icon, IconName, MEASURE_ICONS, SMOOTH_ICONS } from "./icons";
import { loupe } from "./loupe";

let scope: Scope = new Scope();

// ------------------------------------------------------------------------------------------- the panel, kept in this browser

const SETTINGS = "g431.panel.1";
function restored(): Settings {
    const s = defaults();
    try {
        const saved = JSON.parse(kept(SETTINGS) ?? "null") as Partial<Settings> | null;
        if (saved) Object.assign(s, saved, { channel: s.channel.map((c, i) => ({ ...c, ...saved.channel?.[i] })) });
    } catch { /* what cannot be read is not taken */ }
    return s;
}
const panel = new Panel(() => scope, restored());
const set = () => panel.settings;
let saving: number | undefined;
function remember(): void { saving ??= window.setTimeout(() => { saving = undefined; keep(SETTINGS, JSON.stringify(set())); }, 500); }

/** What the knobs and the tools are of, as the screen numbers it: the active input, or the chosen digital line. */
const focus = () => set().digitalFocus ? LINE0 + set().logicBit : set().active;
/** The channel the knobs are of. */
const ch = (): ChannelSettings => set().channel[set().active];
/** Whether a capture is of what is taken now: one taken before a change is not. */
const fits = (p: Pack) => p.inputs === set().inputs && p.logic_pins === set().lines;

// ------------------------------------------------------------------------------------------- toasts

const toasts = h("div", { class: "toasts" });
function toast(text: string, bad = false): void {
    const el = h("div", { class: bad ? "toast bad" : "toast", textContent: text });
    toasts.append(el);
    setTimeout(() => el.remove(), bad ? 8000 : 4000);
}

// ------------------------------------------------------------------------------------------- words for values

const voltsText = (index: number, c: ChannelSettings) => si(VDIV_MV[index] / 1000 * tenfold(c), "V"); // at the tip of the probe
const timeText = (index: number) => si(TDIV_NS[index] * 1e-9, "s");
const offsetText = (units: number, c: ChannelSettings) => si(units / UNITS_PER_DIV * perDiv(c), "V");
const positionText = (columns: number) => `${Math.round(columns / COLUMNS * 100)} %`;
/** The trigger level at the tip of the probe. */
const levelTip = () => set().level * tenfold(set().channel[set().source]);
const levelText = () => set().digital ? `D${set().logicBit}` : si(levelTip(), "V", 3);

// ------------------------------------------------------------------------------------------- what the user sets

// captures come many times a second: their numbers are written twice a second, as the mean, and stand while only noise
const CALM_MS = 500;
const calm = new Calm((i, v) => MEASUREMENT_UNITS[i] === "%" ? 0.3 : MEASUREMENT_UNITS[i] === "V" ? Math.max(Math.abs(v) * 0.005, perDiv(ch()) / 50) : Math.abs(v) * 0.001);

function time(patch: Parameters<Panel["setTime"]>[0], told?: string): void {
    const { inputs, lines } = set();
    panel.setTime(patch);
    remember();
    if (inputs !== set().inputs || lines !== set().lines) { screen.annotate([]); screen.keepReference(false); lit(reference, false); if (!streamHost.hidden) startStream(); }
    if (told) screen.osd(told);
    calm.drop(); // the numbers of a stopped record are read anew
    refresh();
}
function channel(i: number, patch: Partial<ChannelSettings>, told?: string): void {
    panel.setChannel(i, patch);
    remember();
    if (told) screen.osd(told);
    reshow();
    refresh();
}
function trig(patch: Parameters<Panel["setTrigger"]>[0], told?: string): void {
    panel.setTrigger(patch);
    if (patch.running !== undefined && scope.trigger) scope.trigger.running = patch.running; // shows at once
    remember();
    if (told) screen.osd(told);
    refresh();
}

const timeDivTo = (i: number) => { const v = Math.min(TDIV_NS.length - 1, Math.max(0, i)); if (v !== set().timeDiv) time({ timeDiv: v }, `${timeText(v)}/div`); };
const voltsDivTo = (i: number) => {
    const v = Math.min(VDIV_MV.length - 1, Math.max(0, i)), c = ch();
    if (set().digitalFocus || v === c.voltsDiv) return;
    // the middle of the screen stays where it is
    const offset = Math.min(100, Math.max(-100, Math.round(c.offset * VDIV_MV[c.voltsDiv] / VDIV_MV[v])));
    channel(set().active, { voltsDiv: v, offset }, `${voltsText(v, c)}/div`);
};
const setOffset = (i: number, units: number) => {
    const v = Math.min(100, Math.max(-100, units)), c = set().channel[i];
    if (v !== c.offset) channel(i, { offset: v }, `↕ ${offsetText(v, c)}`);
};
/** `volts` at the tip of the probe. */
const setLevel = (volts: number) => {
    if (set().digital) return;
    const [low, high] = panel.levelSpan(), v = Math.min(high, Math.max(low, volts / tenfold(set().channel[set().source])));
    if (v !== set().level) { trig({ level: v }); screen.osd(`T ${levelText()}`); }
};
const setPosition = (columns: number) => { const p = Math.min(COLUMNS - 1, Math.max(0, columns)); if (p !== set().position) time({ position: p }, `↔ ${positionText(p)}`); };
let halfAt: number | undefined; // the middle of the last capture, volts at the tip
const halfLevel = () => { if (halfAt !== undefined) setLevel(halfAt); };
const centre = () => { setPosition(COLUMNS / 2); screen.recentre(); };
/** The knobs and the tools are of `series` from here on. */
function turnTo(series: number): void {
    if (series === focus()) return;
    const s = set();
    screen.annotate([]);
    if (series >= LINE0) {
        s.digitalFocus = true;
        trig({ logicBit: series - LINE0 }, seriesName(series));
    } else {
        s.digitalFocus = false;
        s.active = series;
        remember();
        screen.osd(seriesName(series));
        refresh();
    }
    reshow();
}
/** A key of the chooser of inputs: takes what is not taken and turns to it, turns to what is taken, and lets go of
    what the knobs are of already. */
function press(series: number): void {
    const s = set(), digital = series >= LINE0, bit = 1 << (digital ? series - LINE0 : series);
    const taken = !!((digital ? s.lines : s.inputs) & bit);
    if (taken && series !== focus()) { turnTo(series); return; }
    const inputs = digital ? s.inputs : s.inputs ^ bit, lines = digital ? s.lines ^ bit : s.lines;
    if (!inputs && !lines) return; // something is always taken
    if (!taken) {
        s.digitalFocus = digital;
        if (!digital) s.active = series;
    }
    time({ inputs, lines });
    if (!taken && digital) trig({ logicBit: series - LINE0 });
    reshow();
}

// ------------------------------------------------------------------------------------------- the screen

const screenHost = h("div", { class: "screen" });
const streamHost = h("div", { class: "stream", hidden: true });
const spectrumHost = h("div", { class: "spectrum", hidden: true });
const said = h("div", { class: "said" }); // what is on the probe
screenHost.append(said);
const lab = new Lab(); // the chart of a tool

const screen = new Screen(screenHost, {
    timeDiv: step => timeDivTo(set().timeDiv + step),
    voltsDiv: step => voltsDivTo(ch().voltsDiv + step),
    offset: setOffset,
    level: setLevel,
    position: setPosition,
    choose: turnTo,
    centre,
    half: halfLevel,
    full: () => document.body.classList.toggle("wide"),
});
let streamView: StreamView | undefined;
let spectrum: Spectrum | undefined;

// ------------------------------------------------------------------------------------------- captures into the screen

interface Source { info: Info | undefined; calibration: Calibration | undefined }
const uvOf = (from: Source, i: number, range: number) =>
    from.calibration?.raw_uv_per_code[i * MAX_RANGES + range] || (from.info?.range_mv.array()[range] ?? 3300) * 1000 / 4095;

/** The volts of captures that come: three sets filled in turn, so that the one on the screen and the one that waits for
    it are never written over. By input, made when an input is first taken. */
interface Volts { volts: Reused[]; shown: Reused[]; frame?: Frame }
const sets: Volts[] = [0, 1, 2].map(() => ({ volts: [], shown: [] }));
const freeSet = () => sets.find(s => !s.frame || !screen.holds(s.frame))!;
/** A digital line, or an input put in turn, of the capture at hand: read at once by whoever gets it. */
const lineRoom = new Reused();

/** A capture of the instrument as the screen takes it: volts at the probe tips, smoothed and coupled as set.
    `into` - arrays to write them to; without it the frame has its own. */
function convert(p: Pack, from: Source, into?: Volts, channels = set().channel): Frame {
    const s = set(), peak = p.acquire === 2;
    const rate = p.rate_hz * (peak ? 2 : 1);
    const boxcar = boxcarOf(p.acquire, p.inputs, p.rate_hz);
    const traces: (Trace | undefined)[] = new Array(INPUTS).fill(undefined);
    for (const i of bitsOf(p.inputs)) {
        const codes = items16(p.ch[i]);
        if (!codes) continue;
        const c = channels[i];
        const l = ladderOf(uvOf(from, i, p.range[i]), p.zero[i], c);
        const volts = voltsOf(codes, l, 1, 0, into && (into.volts[i] ??= new Reused()));
        traces[i] = trace(volts, l, c, peak ? 0 : smoothKernel(c.smoothing, boxcar), into && (into.shown[i] ??= new Reused()));
    }
    let logic = items16(p.logic);
    if (logic && peak && p.inputs) { // each instant of the inputs is two samples
        const twice = new Uint16Array(2 * logic.length);
        for (let i = 0; i < logic.length; i++) twice[2 * i] = twice[2 * i + 1] = logic[i];
        logic = twice;
    }
    const frame: Frame = {
        rate, peak, traces, logic, lines: p.logic_pins,
        triggerIndex: p.trigger_index * (peak ? 2 : 1), triggered: p.triggered, triggerMode: s.triggerMode,
    };
    if (into) into.frame = frame;
    return frame;
}

/** The line the tools read: the chosen input, or the chosen digital line. */
const capture = (f: Frame, into?: Reused, s: Settings = set()): Capture | undefined => captureOf(f, s.digitalFocus, s.active, s.logicBit, s.channel[s.active].coupling === 0, into);

/** The capture on the screen as the instrument sent it, where it came from, and as it was converted: a knob drops the
    last, and it is converted anew. */
let held: { pack: Pack; from: Source; frame?: Frame } | undefined;
let drawing = false;
let fileShown = false;

function draw(): void {
    drawing = false;
    // a capture on its way since before a change is not drawn; of an opened file is drawn what of it is taken now
    if (!held || !fileShown && !fits(held.pack)) return;
    const frame = held.frame ??= convert(held.pack, held.from, freeSet());
    screen.setFrame(frame, () => shown(frame));
}
function reshow(): void {
    calm.drop();
    if (held) held.frame = undefined;
    if (held && !drawing) { drawing = true; requestAnimationFrame(draw); }
}

/** The lowest and the highest of a trace. By index: `for of` over a typed array makes a number object for each sample. */
function extremes(v: Float32Array): [low: number, high: number] {
    let low = Infinity, high = -Infinity;
    for (let i = 0; i < v.length; i++) { const x = v[i]; if (x < low) low = x; if (x > high) high = x; }
    return [low, high];
}

/** What follows a capture that got onto the screen. */
function shown(frame: Frame): void {
    const s = set(), trace = s.digitalFocus ? undefined : frame.traces[s.active];
    if (trace) {
        const [low, high] = extremes(trace.volts);
        halfAt = (low + high) / 2;
        measured(measure(frame.peak ? inTurn(trace.shown, lineRoom) : trace.shown, frame.rate, 16 * trace.step));
    } else if (frame.logic) measured(measure(lineOf(frame.logic, s.logicBit, lineRoom), frame.rate, 3.3 / 256, true));
    const watched = s.digital ? undefined : frame.traces[s.source];
    if (watched && !fileShown && !tuning) {
        const [low, high] = extremes(watched.volts);
        panel.follow((high - low) / watched.step);
    }
    if (!spectrumHost.hidden) { const now = screen.current(); if (now) spectrum?.show(now); }
    const line = capture(frame, lineRoom);
    if (line) decoder.see(line, probing.on ? undefined : frame);
    hint.hidden = true;
    showTimeSub();
}

// ------------------------------------------------------------------------------------------- the deck and its sheets

// One sheet at a time. On a wide window the front panel ( vertical, horizontal, trigger ) is what shows while no other
// sheet is open; on a phone a sheet opens over the lower part of the page.
let menu = "";
const menuKeys: Record<string, HTMLElement[]> = {};
const opensMenu = (name: string, el: HTMLElement) => { (menuKeys[name] ??= []).push(el); return el; };
/** The panel itself can be put away, for the screen to have its place. */
const drawer = new Drawer(t("Show the panel"), t("Hide the panel"));

/** A key or a badge of a sheet: opens it, pressed again closes it. What opens a sheet brings the panel out. */
function open(name: string): void {
    const again = menu === name && !drawer.stowed;
    drawer.set(false);
    sheetUp(again ? "" : name);
}
const close = () => sheetUp("");
/** A badge or a chip under the screen: puts the panel away if its card is on the screen, else brings it out with it. */
const pressed = (name: string) => drawer.press(document.querySelector(`.sheet[data-sheet=${name}]`), () => sheetUp(name));
function sheetUp(name: string): void {
    menu = name;
    document.body.dataset.menu = menu;
    for (const [key, list] of Object.entries(menuKeys)) for (const el of list) el.classList.toggle("open", key === menu);
}

/** A knob with the name a front panel prints under it. */
const dialed = (control: Control<number | undefined>, name: string) => h("figure", { class: "ctl" }, control.el, h("figcaption", { textContent: name }));
const keys3 = (...content: HTMLElement[]) => h("div", { class: "keys" }, ...content);

// ------------------------------------------------------------------------------------------- the top line

const status = h("span", { class: "status", textContent: t("Not connected") });
const usbButton = key("usb", `${t("Cable")} USB`, () => void connectUsb(true), "USB");
const demoButton = key("demo", t("Demo"), () => startDemo(), t("Demo"));
const gatewayButton = key("gateway", t("Gateway"), () => void connectGateway(), t("Gateway"));
const gatewayHint = key("gateway", t("Gateway"), () => void connectGateway(), t("Gateway"));
gatewayButton.hidden = gatewayHint.hidden = !/^(localhost|127\.0\.0\.1)$/.test(location.hostname) || location.protocol !== "http:";
const offButton = key("unlink", t("Disconnect"), () => { drop(); scope.disconnect(); showLink(false); });
offButton.hidden = true;

// why the screen is empty, while there is neither an instrument nor an opened file: the ways out of it
const hint = h("div", { class: "hint" },
    key("usb", `${t("Cable")} USB`, () => void connectUsb(true), "USB"),
    gatewayHint,
    key("demo", t("Demo"), () => startDemo(), t("Demo")),
    key("open", t("Open file"), () => openFile.click(), t("Open")));

/** The state of the acquisition as an oscilloscope words it at the top of its screen. */
const trigState = named(h("span", { class: "state" }), t("Trigger status"));
const STATES = { trig: "Trig'd", wait: "Wait", stop: "STOP", roll: "Roll" } as const;
function mark(kind: keyof typeof STATES | ""): void {
    // told with every capture: the page is touched only when it changes
    if (trigState.dataset.state === kind) return;
    trigState.dataset.state = kind;
    trigState.textContent = kind ? t(STATES[kind]) : "";
}

const fullKey = key("full", t("Full screen"), () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void document.documentElement.requestFullscreen().catch(() => { });
});
fullKey.hidden = !document.fullscreenEnabled;

// on a phone a double tap magnifies, so the screen alone has a key, and a key back
const screenKey = key("yt", t("Screen only"), () => document.body.classList.add("wide"), undefined, "touch-only");
const narrowKey = key("close", t("Close"), () => document.body.classList.remove("wide"), undefined, "wide-exit");
const header = h("header", {},
    h("div", { class: "links" }, usbButton, gatewayButton, demoButton, offButton), status,
    h("span", { class: "gap" }), trigState, h("span", { class: "gap" }), screenKey, fullKey);

// ------------------------------------------------------------------------------------------- the keys of the front panel

const rolling = () => !streamHost.hidden;
const running = () => rolling() ? !!scope.subscription?.stream_hz : scope.trigger?.running;

const run = key("run", `${t("Run")} / ${t("Stop")}`, () => {
    if (!scope.connected) return;
    if (pinned) { unpin(); return; }
    if (sink) { endSink(); return; } // words are caught: Stop ends that
    if (rolling()) {
        if (running()) scope.subscribe({ stream_hz: 0, frames: false });
        else startStream();
        return;
    }
    const go = !running();
    if (go) { fileShown = false; scope.subscribe({ frames: true }); }
    trig({ running: go });
    mark(go ? "wait" : "stop");
}, "RUN", "run");
run.lastElementChild!.append(h("i", { class: "more", textContent: "/STOP" })); // a narrow key has room for RUN alone
const single = key("single", t("Single"), () => { if (scope.connected) { trig({ triggerMode: 2, running: true }); mark("wait"); } }, "SINGLE");
const auto = key("auto", t("Auto set"), () => void autoSet(), "AUTO");

const lit = (b: HTMLButtonElement, on: boolean) => { b.classList.toggle("on", on); b.setAttribute("aria-pressed", String(on)); };
const cursorButton = key("cursors", t("Cursor lines"), () => lit(cursorButton, screen.toggleCursors()));
const spectrumButton = key("fft", t("Spectrum"), () => {
    spectrumHost.hidden = !spectrumHost.hidden;
    if (!spectrumHost.hidden) {
        spectrum ??= new Spectrum(spectrumHost);
        const trace = screen.current();
        if (trace) spectrum.show(trace);
    }
    lit(spectrumButton, !spectrumHost.hidden);
});
const reference = key("reference", t("Keep reference"), () => {
    const taken = screen.keepReference(!reference.classList.contains("on"));
    lit(reference, taken);
    named(reference, t(taken ? "Drop reference" : "Keep reference"));
});

const measureKey = opensMenu("measure", key("measure", t("Measurements"), () => open("measure"), undefined, "wide-only"));
const generatorKey = opensMenu("generator", key("generator", t("Generator"), () => open("generator"), undefined, "wide-only"));
const filesKey = opensMenu("files", key("files", t("Files"), () => open("files")));
const toolsKey = opensMenu("tools", key("tools", t("Tools"), () => open("tools")));
const systemKey = opensMenu("system", key("system", t("System"), () => open("system")));

const tools = h("div", { class: "tools" }, cursorButton, spectrumButton, reference, h("i", { class: "sep" }), measureKey, generatorKey, filesKey, toolsKey, systemKey);
const actions = h("nav", { class: "actions stowable" },
    h("div", { class: "drive" }, run, single, auto),
    // what changes the picture, then what opens a panel
    tools, narrowKey);

// ------------------------------------------------------------------------------------------- vertical, horizontal, trigger

/** A key of the chooser: an input or a digital line in its own pen. */
function pinKey(series: number, title: string): HTMLButtonElement {
    const b = named(h("button", { type: "button", textContent: seriesName(series), onclick: () => press(series) }), title);
    b.style.setProperty("--pen", `var(${seriesPen(series)})`);
    return b;
}
const inputKeys = INPUT_NAMES.map((name, i) => pinKey(i, GAIN_INPUTS >>> i & 1 ? `${name} · ${t("with an amplifier")}` : name));
const lineKeys = Array.from({ length: 16 }, (_, n) => pinKey(LINE0 + n, `D${n} · PB${n}`));
// a key for every input of the protocol, shown are those of this chip
const inputChooser = h("div", { class: "pins" }, ...inputKeys.filter((_, i) => AVAILABLE >>> i & 1));
const lineChooser = h("div", { class: "pins digital" }, ...lineKeys);
const allLines = h("button", { type: "button", class: "key", textContent: t("All"), onclick: () => time({ lines: 0xFFFF }) });
// The lines as one key beside the keys of the inputs: it lets all of them go, and brings back the ones that were taken.
let keptLines = 0xFFFF;
function toggleLines(): void {
    const s = set();
    if (s.lines) {
        if (!s.inputs) return; // something is always taken
        keptLines = s.lines;
        time({ lines: 0 });
    } else {
        const free = 0xFFFF & ~takenLines(s.inputs); // PB3 .. PB10 are never an analog input
        time({ lines: keptLines & free || free });
    }
    reshow();
}
const linesKey = named(h("button", { type: "button", class: "key", textContent: "D0–D15", onclick: toggleLines }), t("Digital lines"));
for (const b of [linesKey, allLines]) b.classList.add("local"); // a recording opened from a file needs no instrument
const voltsDiv = knob({
    min: 0, max: VDIV_MV.length - 1, format: i => voltsText(i, ch()), symbol: "vertical", title: t("Voltage scale"), invert: true, degrees: 30,
    change: voltsDivTo,
});
const offset = knob({
    min: -100, max: 100, format: v => offsetText(v, ch()), symbol: "zero", title: t("Vertical position"), degrees: 3,
    change: v => setOffset(set().active, v), push: { title: t("to zero"), act: () => setOffset(set().active, 0) },
});
const coupling = segmented([symbolWord("ac", COUPLINGS[0]), symbolWord("dc", COUPLINGS[1])], i => channel(set().active, { coupling: i }));
const probe = segmented([...PROBES], i => channel(set().active, { probe: i }), PROBES.map(p => `${t("Probe")} ${p}`));
const smoothing = slider([SMOOTH_ICONS[0], SMOOTH_ICONS[3]], t("Smoothing"), SMOOTHING.map(s => t(s)), i => channel(set().active, { smoothing: i }, `${t("Smoothing")}: ${t(SMOOTHING[i])}`));
const analogBox = h("div", {},
    h("div", { class: "knobs" }, dialed(voltsDiv, "V/div"), dialed(offset, "↕")),
    h("div", { class: "pair" }, coupling.el, probe.el), smoothing.el);

const verticalSheet = sheet("vertical", "vertical", t("Vertical"), close,
    h("h4", {}, t("Analog inputs")), inputChooser,
    h("p", { class: "note", textContent: t("A tap takes an input or turns the knobs to it, a tap on the chosen one lets it go.") }),
    h("h4", {}, t("Digital lines")), lineChooser, h("div", { class: "keys end" }, linesKey, allLines),
    h("p", { class: "note", textContent: t("PB0 … PB15, 0 … 3.3 V. A pin taken as an analog input is no digital line.") }),
    analogBox); // last: it comes and goes, and the keys above stay under the finger

const timeDiv = knob({
    min: 0, max: TDIV_NS.length - 1, format: timeText, symbol: "horizontal", title: t("Time scale"), invert: true, degrees: 30,
    change: timeDivTo,
});
const position = knob({
    min: 0, max: COLUMNS - 1, format: positionText, symbol: "horizontal", title: t("Horizontal position"), degrees: 2,
    change: setPosition, push: { title: t("to the middle"), act: centre },
});
const view = segmented([symbolWord("yt", "Y-T"), symbolWord("roll", "ROLL")], i => setView(i), [t("Frames view"), t("Stream view")]);
view.el.classList.add("local"); // a recording opened from a file needs no instrument
const acquire = segmented(ACQUIRE.map(a => t(a)), i => time({ acquire: i }, t(ACQUIRE[i])), ACQUIRE.map(a => `${t("Acquisition")}: ${t(a)}`));

// the stream: instants a second, one byte or two a value; of the analog inputs, or with none of the digital lines
const STREAM = [1000, 10_000, 50_000, 100_000, 200_000, 400_000, 600_000, 800_000, 900_000, 2_000_000, 5_000_000, 10_000_000];
const streamInputs = () => bitsOf(set().inputs).length;
const eightBit = (hz: number) => !!streamInputs() && hz * streamInputs() > STREAM_16;
const carried = (hz: number) => streamInputs() ? hz * streamInputs() <= STREAM_8 : hz <= streamLogic(bitsOf(scope.horizontal?.logic ?? 0).length);
/* every rate the instrument samples at: what the link does not carry comes with gaps, counted under the plot */
const streamTopNow = () => streamTop(set().inputs, scope.horizontal?.overclock ?? 0);
const offered = () => { const top = streamTopNow(); return [...STREAM.filter(hz => hz < top), top]; };
const rateSelect = named(h("select", { onchange: () => startStream() }), t("Sample rate"));
let rate = 100_000;
function showRates(): void {
    rate = +rateSelect.value || rate;
    const rates = offered();
    if (!rates.includes(rate)) rate = 200_000;
    rateSelect.replaceChildren(...rates.map(hz => h("option", { value: String(hz), textContent: si(hz, "S/s") + (eightBit(hz) ? " · 8 bit" : "") })));
    rateSelect.value = String(rate);
}
const windows = [0.1, 0.5, 1, 5, 20, 60, 0];
const windowSelect = named(h("select", { onchange: () => { if (streamView) streamView.window = windows[+windowSelect.value]; streamView?.live(); showBadges(); } },
    ...windows.map((s, i) => h("option", { value: String(i), textContent: s ? si(s, "s") : t("All") }))), t("Window"));
windowSelect.value = "3";
const record = key("record", t("Record"), () => {
    if (!streamView) return;
    streamView.recording = !streamView.recording;
    lit(record, streamView.recording);
    showBadges(); // the sheet may be closed: the badge says a recording runs
    named(record, t(streamView.recording ? "Stop recording" : "Record"));
}, undefined, "record");
const streamInfo = h("p", { class: "note" });
const liveButton = key("live", t("Live"), () => streamView?.live());
const streamSave = key("save", t("Save data"), () => { const part = streamView?.data(); if (part) download(`g431-stream-${stamp()}.adh`, writeStream(part, streamFrom.info, streamFrom.calibration, set())); });
const streamBox = h("div", { class: "local", hidden: true }, h("div", { class: "pair" }, rateSelect, windowSelect), keys3(liveButton, record, streamSave), streamInfo);

const horizontalSheet = sheet("horizontal", "horizontal", t("Horizontal"), close,
    h("div", { class: "knobs" }, dialed(timeDiv, "s/div"), dialed(position, "↔")), acquire.el, view.el, streamBox);

const levelRange: KnobOptions = {
    min: -100, max: 200, format: v => si(v * levelUnit(), "V", 3), symbol: "rising", title: t("Trigger level"), degrees: 2.5,
    change: v => setLevel(v * levelUnit()), push: { title: t("to 50 %"), act: halfLevel },
};
/** Volts of one step of the level knob: 1/25 of a division of its input. */
const levelUnit = () => perDiv(set().channel[set().source]) / UNITS_PER_DIV;
const level = knob(levelRange);
const edge = segmented([icon("rising"), icon("falling")], i => trig({ edge: i }), [t("Rising"), t("Falling")]);
const mode = segmented(["AUTO", "NORM", "SINGLE"], i => trig({ triggerMode: i, running: true }), [t("Auto"), t("Normal"), t("Single")]);
/** What the trigger watches: an input ( a3 ) or a digital line ( d3 ). */
const sourceSelect = named(h("select", { class: "long", onchange: () => chooseSource(sourceSelect.value) }), t("Trigger source"));
function chooseSource(value: string): void {
    const n = Number(value.slice(1));
    if (value[0] === "d") trig({ digital: true, logicBit: n }, `T ← D${n}`);
    else trig({ digital: false, source: n }, `T ← ${seriesName(n)}`);
}
let listed = -1; // what the list of sources holds
function showSources(): void {
    const s = set(), taken = s.inputs + s.lines * (1 << INPUTS);
    if (taken !== listed) {
        listed = taken;
        sourceSelect.replaceChildren(...bitsOf(s.inputs).map(i => h("option", { value: `a${i}`, textContent: INPUT_NAMES[i] })),
            ...bitsOf(s.lines).map(n => h("option", { value: `d${n}`, textContent: `D${n} · PB${n}` })));
    }
    sourceSelect.value = s.digital ? `d${s.logicBit}` : `a${s.source}`;
}
const middle = named(h("button", { type: "button", class: "key half", textContent: "50 %", onclick: halfLevel }), t("to 50 %"));
const force = named(h("button", { type: "button", class: "key", textContent: t("Force"), onclick: () => scope.forceTrigger() }), t("Take a capture now, without the trigger"));
const levelBox = dialed(level, "LEVEL");

const triggerSheet = sheet("trigger", "rising", t("Trigger"), close,
    h("div", { class: "keys" }, sourceSelect), h("div", { class: "knobs" }, levelBox, h("div", { class: "stack" }, edge.el, h("div", { class: "keys" }, middle, force))), mode.el);

for (const s of [verticalSheet, horizontalSheet, triggerSheet]) s.classList.add("front");

// ------------------------------------------------------------------------------------------- generator

let generator = scope.generator;
function wave(patch: Parameters<Scope["setGenerator"]>[0]): void {
    if (!generator) return;
    generator = { ...generator, ...patch };
    scope.setGenerator(patch);
    refresh();
}
const output = key("power", t("Output"), () => wave({ on: !generator?.on }), "OUTPUT", "output");
const frequency = digits(8, 1, 85_000_000, "Hz", v => wave({ frequency_hz: v }));
const duty = knob({ min: 1, max: 99, format: v => `${v} %`, symbol: "mDutyPos", title: t("Duty"), degrees: 4, change: v => wave({ duty_permille: v * 10 }) });
const actual = named(h("output", { class: "actual" }), t("Actual"));
const preview = h("canvas", { class: "preview", width: 280, height: 90 });
// the second output: any shape out of the converter from number to voltage
let waveform = scope.wave;
function shape(patch: Parameters<Scope["setWave"]>[0]): void {
    if (!waveform) return;
    waveform = { ...waveform, ...patch };
    scope.setWave(patch);
    refresh();
}
const waveOutput = key("power", t("Waveform"), () => shape({ on: !waveform?.on }), "WAVE", "output");
/** Shape.Table: the period drawn here. */
const TABLE = 6;
const waveShape = segmented(["SIN", "TRI", "SAW", "SQR", "RND", "DC", "ARB"], i => {
    if (i === TABLE) scope.setWaveTable(waveTable); // the instrument has none after power-on
    shape({ shape: i });
}, [t("Sine"), t("Triangle"), t("Sawtooth"), t("Square wave"), t("Noise"), "DC", t("Draw one period")]);

// the arbitrary waveform: one period drawn with a finger, codes 0 .. 4095. The instrument does not tell it back: what is
// drawn here is what it was last given
const TABLE_POINTS = 256;
const waveTable = Uint16Array.from({ length: TABLE_POINTS }, (_, i) => Math.round(2048 + 2047 * Math.sin(2 * Math.PI * i / TABLE_POINTS)));
const tableCanvas = h("canvas", { class: "preview draw", width: 280, height: 180 });
let lastPoint: { i: number; v: number } | undefined;
function stroke(e: PointerEvent): void {
    const box = tableCanvas.getBoundingClientRect(), edge = 6 * box.height / tableCanvas.height;
    const i = Math.round(Math.min(1, Math.max(0, (e.clientX - box.left) / box.width)) * (TABLE_POINTS - 1));
    const v = Math.round(Math.min(1, Math.max(0, (box.bottom - edge - e.clientY) / (box.height - 2 * edge))) * 4095);
    const from = lastPoint ?? { i, v }, n = Math.abs(i - from.i);
    for (let k = 0; k <= n; k++) waveTable[from.i + Math.sign(i - from.i) * k] = Math.round(from.v + (v - from.v) * (n ? k / n : 1));
    lastPoint = { i, v };
    drawTable();
}
tableCanvas.onpointerdown = e => {
    e.preventDefault();
    lastPoint = undefined;
    tableCanvas.setPointerCapture(e.pointerId);
    stroke(e);
};
tableCanvas.onpointermove = e => { if (lastPoint) stroke(e); };
tableCanvas.onpointerup = tableCanvas.onpointercancel = () => {
    if (!lastPoint) return;
    lastPoint = undefined;
    scope.setWaveTable(waveTable);
};
/** A moving average around the period: takes the jitter of the finger away. */
const smoothShape = key("smooth2", t("Smooth"), () => {
    waveTable.set(Uint16Array.from(waveTable, (_, i) => Math.round([-3, -2, -1, 0, 1, 2, 3].reduce((sum, d) => sum + waveTable[(i + d + TABLE_POINTS) % TABLE_POINTS], 0) / 7)));
    scope.setWaveTable(waveTable);
    drawTable();
}, t("Smooth"));
const tableBox = h("div", { hidden: true }, h("div", { class: "draw-head" }, h("h4", {}, t("Draw one period")), smoothShape), tableCanvas);
function drawTable(): void {
    const c = tableCanvas.getContext("2d")!, w = tableCanvas.width, hgt = tableCanvas.height;
    const y = (v: number) => hgt - 6 - v / 4095 * (hgt - 12);
    c.clearRect(0, 0, w, hgt);
    c.strokeStyle = css("--axis");
    c.beginPath();
    c.moveTo(0, y(2048)); c.lineTo(w, y(2048));
    c.stroke();
    c.strokeStyle = waveform?.on ? css("--gen") : css("--scale");
    c.lineWidth = 1.5;
    c.beginPath();
    for (let i = 0; i < TABLE_POINTS; i++) {
        const x = i / (TABLE_POINTS - 1) * w;
        i ? c.lineTo(x, y(waveTable[i])) : c.moveTo(x, y(waveTable[i]));
    }
    c.stroke();
}
const waveFrequency = digits(7, 1, 7_000_000, "Hz", v => shape({ frequency_hz: v }));
/** The knobs of the levels count hundredths of the whole span of the output. */
const hundredth = (code: number) => Math.round(code / 40.95);
const levelText100 = (v: number) => si(v / 100 * (scope.info?.vdda_mv || 3300) / 1000, "V", 3);
const amplitude = knob({ min: 0, max: 100, format: levelText100, symbol: "vertical", title: t("Amplitude"), degrees: 3, change: v => shape({ amplitude: Math.round(v * 40.95) }) });
const middleLevel = knob({ min: 0, max: 100, format: levelText100, symbol: "zero", title: t("Middle level"), degrees: 3, change: v => shape({ offset: Math.round(v * 40.95) }) });
const symmetry = knob({ min: 1, max: 99, format: v => `${v} %`, symbol: "mDutyPos", title: t("Duty"), degrees: 4, change: v => shape({ duty_permille: v * 10 }) });
const waveActual = named(h("output", { class: "actual" }), t("Actual"));
const generatorSheet = sheet("generator", "generator", t("Generator"), close,
    h("div", { class: "keys" }, actual, output), frequency.el, h("div", { class: "knobs" }, dialed(duty, "DUTY")), preview,
    h("p", { class: "note", textContent: t("A square wave of 0 … 3.3 V on PB9.") }),
    h("div", { class: "keys" }, waveActual, waveOutput), waveShape.el, tableBox, waveFrequency.el,
    h("div", { class: "knobs" }, dialed(amplitude, "AMPL"), dialed(middleLevel, "MID")), h("div", { class: "knobs" }, dialed(symmetry, "DUTY")),
    h("p", { class: "note", textContent: t("A waveform of 0 … 3.3 V on PB1, up to 500 µA.") }));

function drawPreview(): void {
    const c = preview.getContext("2d")!, w = preview.width, hgt = preview.height;
    c.clearRect(0, 0, w, hgt);
    if (!generator) return;
    const y = (v: number) => hgt - 8 - v * (hgt - 16);
    c.strokeStyle = css("--axis");
    c.beginPath();
    c.moveTo(0, y(0)); c.lineTo(w, y(0));
    c.stroke();
    c.strokeStyle = generator.on ? css("--gen") : css("--scale");
    c.lineWidth = 1.5;
    c.beginPath();
    const share = generator.duty_permille / 1000;
    for (let x = 0; x <= w; x++) {
        const v = x / w * 2 % 1 < share ? 1 : 0;
        x ? c.lineTo(x, y(v)) : c.moveTo(x, y(v));
    }
    c.stroke();
}

// ------------------------------------------------------------------------------------------- measurements

let values: (number | undefined)[] = [];
let calmed = 0, calming: number | undefined;
function measured(v: readonly (number | undefined)[]): void {
    calm.add(v);
    calming ??= window.setTimeout(() => {
        calming = undefined;
        calmed = performance.now();
        values = calm.take();
        showMeasurements();
    }, Math.max(0, calmed + CALM_MS - performance.now()));
}
const valueText = (i: number) => values[i] === undefined ? "—" : MEASUREMENT_UNITS[i] === "%" ? `${values[i]!.toFixed(1)} %` : si(values[i]!, MEASUREMENT_UNITS[i], MEASUREMENT_UNITS[i] === "V" ? 3 : 4);

/** The three values shown under the screen. */
const SLOTS = "g431.slots";
let slots: number[] = (kept(SLOTS) ?? "0,2,8").split(",").map(Number).filter(i => i >= 0 && i < MEASUREMENTS.length);
let slotClock = 0;
function choose(index: number): void {
    if (slots.includes(index)) return;
    slots[slotClock++ % 3] = index;
    keep(SLOTS, slots.join(","));
    showMeasurements();
}
const measureRows = MEASUREMENTS.map((name, i) => {
    const out = h("output", { textContent: "—" });
    const b = named(h("button", { type: "button", class: "measure", onclick: () => choose(i) }, icon(MEASURE_ICONS[i]), h("span", { textContent: t(name) }), out), `${t(name)} · ${t("Add to the screen")}`);
    return { b, out };
});
const chips = Array.from({ length: 3 }, () => {
    const symbol = h("i"), out = h("output");
    const el = opensMenu("measure", h("button", { type: "button", class: "chip", onclick: () => pressed("measure") }, symbol, out));
    return { el, symbol, out, shown: -1 };
});
const chipRow = h("div", { class: "chips" }, ...chips.map(c => c.el));

function showMeasurements(): void {
    measureRows.forEach((r, i) => { r.out.textContent = valueText(i); r.b.classList.toggle("on", slots.includes(i)); });
    chipRow.hidden = !slots.length || rolling();
    slots.forEach((index, n) => {
        const chip = chips[n];
        if (chip.shown !== index) {
            chip.shown = index;
            chip.symbol.replaceChildren(icon(MEASURE_ICONS[index]));
            named(chip.el, t(MEASUREMENTS[index]));
        }
        chip.out.textContent = valueText(index);
    });
}

const measureGroup = (volts: boolean) => h("div", { class: "measures" }, ...measureRows.filter((_, i) => (MEASUREMENT_UNITS[i] === "V") === volts).map(r => r.b));
const measureSheet = sheet("measure", "measure", t("Measurements"), close,
    h("h4", {}, icon("clock"), t("Time")), measureGroup(false), h("h4", {}, icon("vertical"), t("Voltage")), measureGroup(true));

// ------------------------------------------------------------------------------------------- the channel badges

/** A badge under the screen: what a channel, the time base, the trigger or the generator is set to; a tap opens it. */
function badge(name: string, cls: string, title: string, act: (() => void) | undefined, ...tag: (Node | string)[]) {
    const tagged = h("b", {}, ...tag), main = h("strong", { textContent: "—" }), sub = h("small");
    const el = opensMenu(name, named(h("button", { type: "button", class: "badge " + cls, onclick: () => { act?.(); pressed(name); } }, tagged, main, sub), title));
    return { el, tag: tagged, main, sub };
}
const channelBadge = badge("vertical", "channel", t("Vertical"), undefined, "A1");
/** The others that are taken: how many, and which. */
const inputsBadge = badge("vertical", "inputs", t("Vertical"), undefined, "+");
const timeBadge = badge("horizontal", "time", t("Horizontal"), undefined, "H");
const triggerBadge = badge("trigger", "trigger", t("Trigger"), undefined, icon("rising"));
const generatorBadge = badge("generator", "generator", t("Generator"), undefined, icon("square"));
const badges = h("div", { class: "badges" }, channelBadge.el, inputsBadge.el, timeBadge.el, triggerBadge.el, generatorBadge.el, chipRow);

// the wheel over a badge turns its main knob
const turns = (el: HTMLElement, act: (way: number) => void) => el.addEventListener("wheel", e => { e.preventDefault(); act(Math.sign(e.deltaY)); }, { passive: false });
turns(channelBadge.el, way => voltsDivTo(ch().voltsDiv + way));
/** All that is taken, as the screen numbers it. */
const takenSeries = () => [...bitsOf(set().inputs), ...bitsOf(set().lines).map(n => LINE0 + n)];
turns(inputsBadge.el, way => { // the wheel goes from one to the next
    const all = takenSeries();
    turnTo(all[(all.indexOf(focus()) + way + all.length) % all.length]);
});
turns(timeBadge.el, way => timeDivTo(set().timeDiv + way));
turns(triggerBadge.el, way => setLevel(levelTip() - way * 2 * levelUnit()));

function showTimeSub(): void {
    const recording = !!streamView?.recording, f = screen.frame;
    timeBadge.el.classList.toggle("recording", recording);
    const text = recording ? "● REC" : rolling() ? rateSelect.selectedOptions[0]?.textContent ?? "" : f ? si(f.rate / (f.peak ? 2 : 1), "S/s", 3) : "";
    if (timeBadge.sub.textContent !== text) timeBadge.sub.textContent = text;
}

function showBadges(): void {
    const s = set(), on = focus(), c = s.channel[s.active];
    channelBadge.tag.textContent = seriesName(on);
    channelBadge.el.style.setProperty("--pen", `var(${seriesPen(on)})`);
    channelBadge.main.textContent = s.digitalFocus ? `PB${s.logicBit}` : voltsText(c.voltsDiv, c);
    channelBadge.sub.textContent = s.digitalFocus ? "0 … 3.3 V" : `${c.coupling ? "⎓" : "∿"} ${PROBES[c.probe]}`;
    const all = takenSeries(), others = all.filter(n => n !== on);
    inputsBadge.el.hidden = !others.length;
    inputsBadge.main.textContent = `${all.length}`;
    inputsBadge.sub.textContent = others.map(seriesName).join(" ");
    timeBadge.main.textContent = rolling() ? windowSelect.selectedOptions[0]?.textContent ?? "" : timeText(s.timeDiv);
    showTimeSub();
    triggerBadge.main.textContent = levelText();
    triggerBadge.sub.textContent = ["AUTO", "NORM", "SINGLE"][s.triggerMode] + (all.length > 1 && !s.digital ? ` · ${seriesName(s.source)}` : "");
    triggerBadge.tag.replaceChildren(icon(s.edge ? "falling" : "rising"));
    const g = generator, w = waveform;
    const waved = !g?.on && !!w?.on;
    generatorBadge.el.classList.toggle("off", !g?.on && !w?.on);
    generatorBadge.main.textContent = waved ? si(w.frequency_hz, "Hz") : g ? si(g.frequency_hz, "Hz") : "—";
    generatorBadge.sub.textContent = waved ? "WAVE" : !g ? "" : g.on ? `${Math.round(g.duty_permille / 10)} %` : t("Off");
}

// ------------------------------------------------------------------------------------------- files

const stamp = () => new Date(Date.now() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 19).replace(/[:T]/g, "-"); // local time
function saveCapture(): void {
    if (held) download(`g431-${stamp()}.adh`, writeFrames([held.pack], held.from.info, held.from.calibration, set()));
    else toast(t("No capture to save"), true);
}
const saveData = key("save", t("Save data"), saveCapture, ".adh");
const savePng = key("camera", t("Save PNG"), async () => download(`g431-${stamp()}.png`, await screen.png(), "image/png"), "PNG");

let opened: Pack[] = [];
let openedFrom: Source = { info: undefined, calibration: undefined };
let openedAt = 0;
const openedText = h("output");
function showOpened(by: number): void {
    openedAt = Math.min(opened.length - 1, Math.max(0, openedAt + by));
    openedText.textContent = `${openedAt + 1} / ${opened.length}`;
    const pack = opened[openedAt];
    held = { pack, from: openedFrom };
    fileShown = true;
    // what was only pointed at changes nothing of the instrument
    if (!fits(pack) && !(pinned && scope.connected)) time({ inputs: pack.inputs, lines: pack.logic_pins });
    if (!scope.connected) {
        // how the screen has to be set to show it when no instrument says it: a quarter of the record
        const first = bitsOf(pack.inputs)[0];
        const instants = first === undefined ? pack.logic?.size ?? 0 : (pack.ch[first]?.size ?? 0) / (pack.acquire === 2 ? 2 : 1);
        set().timeDiv = timeDivFor(instants / pack.rate_hz / 4);
        set().position = Math.min(COLUMNS - 1, Math.round(pack.trigger_index / pack.rate_hz / (TDIV_NS[set().timeDiv] * 1e-8) * COLUMNS));
    }
    refresh();
    screen.setFrame(held.frame = convert(pack, openedFrom), () => shown(screen.frame!));
}
const openedRow = h("div", { class: "keys", hidden: true },
    key("prev", t("Previous frame"), () => showOpened(-1)), openedText, key("next", t("Next frame"), () => showOpened(1)));

/** Shows what a data file holds: its captures, or its part of the sample stream. */
function openData(bytes: Uint8Array): void {
    let r: Recording;
    try { r = readFile(bytes); }
    catch (e) { toast(t((e as Error).message), true); return; }
    if (r.log) { logger.load(r.log); hint.hidden = true; return; }
    // the probe each input was taken with: the volts of the file are those at its tip
    r.probe.forEach((factor, i) => { const p = factor === 10 ? 1 : 0; if (factor && set().channel[i].probe !== p) channel(i, { probe: p }); });
    pinned = false;
    openedFrom = { info: r.info, calibration: r.calibration };
    opened = r.frames;
    openedRow.hidden = opened.length < 2;
    if (opened.length) {
        if (scope.connected && running()) trig({ running: false });
        setView(0);
        mark("stop");
        openedAt = 0;
        showOpened(0);
    } else {
        if (scope.connected) scope.subscribe({ frames: false, stream_hz: 0 });
        // without an instrument the keys and the badges are set as the file is, before the view is shown: a change of
        // what is taken clears it. With one they stay the instrument's - a change of them would start its stream anew
        const of = r.stream.find(part => "scale" in part)?.scale;
        if (of && !scope.connected) time({ inputs: of.inputs.reduce((mask, i) => mask | 1 << i, 0), lines: of.logic });
        setView(1, false);
        hint.hidden = true;
        streamFrom = openedFrom;
        streamView!.clear();
        for (const part of r.stream) feed(part);
        streamView!.window = 0;
        windowSelect.value = String(windows.indexOf(0));
        showBadges();
    }
}

const openFile = h("input", { type: "file", accept: ".adh,.ADH", hidden: true });
openFile.onchange = async () => {
    const file = openFile.files?.[0];
    openFile.value = ""; // the same file opens again
    if (file) await openFileData(file).catch(e => toast((e as Error).message, true));
};

// ------------------------------------------------------------------------------------------- long files

const session = new Session(openData, toast);
/** A file of this size is looked at in time, whatever it holds. */
const LONG_FILE = 4 << 20;
/** The most of a long file one window puts into the views of the instrument. */
const WINDOW_SAMPLES = 1_500_000, WINDOW_BYTES = 16 << 20;

/** A file of the computer: a long one, and one that knows when it was made, is looked at in time. */
async function openFileData(file: File): Promise<void> {
    const source: FileSource = { read: async (at, length) => new Uint8Array(await file.slice(at, at + length).arrayBuffer()) };
    let shown = 0;
    const index = await RecordingIndex.of(source, file.size, reader, done => {
        if (file.size > LONG_FILE && done * 4 >= shown + 1) toast(`${t("Reading")} ${Math.round((shown = Math.floor(done * 4)) * 25)} %`);
    });
    if (!index.seconds || (file.size <= LONG_FILE && !index.startMs)) { openData(new Uint8Array(await file.arrayBuffer())); return; }
    close();
    await session.show({
        name: file.name,
        view: (from, to, columns) => index.view(source, from, to, columns),
        part: (from, to) => join(source, index.slice(from, to, WINDOW_SAMPLES, WINDOW_BYTES)),
    });
}

// ------------------------------------------------------------------------------------------- the gateway and the other viewers

/** A gateway serves this page: it is of this computer. */
const fromGateway = location.protocol === "http:" && (location.hostname === "localhost" || location.hostname === "127.0.0.1");
let through = false; // the instrument of `scope` is reached through the gateway
let meeting: Viewers | undefined;
let recordingName: string | undefined;
let unanswered: number | undefined;
let pointed: { from: number; to: number; text: string }[] = [];
let pinned = false; // a capture another viewer pointed at stays on the screen, while the instrument runs on
let forget: number | undefined;

const recordingText = h("p", { class: "note" });
const recordKey = key("drive", t("Record to disk"), () => {
    if (!meeting) return;
    if (recordingName) meeting.stop();
    else meeting.record();
    window.clearTimeout(unanswered);
    unanswered = window.setTimeout(() => toast(t("No viewer that records answers: start adhocscope record"), true), 3000);
}, t("Record to disk"));
const words = named(h("input", { type: "text", class: "wanted", placeholder: t("What to look at") }), t("What to look at"));
const showKey = key("eye", t("Show to AI"), showToOthers, t("Show to AI"));
const meetingBox = h("div", { hidden: true }, h("h4", {}, t("Gateway")), keys3(recordKey), recordingText, keys3(words, showKey));

/** Shows the other viewers the capture of the screen, with a word on it. */
function showToOthers(): void {
    if (!meeting) return;
    if (!held) { toast(t("No capture to show"), true); return; }
    const note = new Viewer.Note();
    note.by = "person";
    note.unix_ms = Date.now();
    note.text = words.value.trim() || "look";
    const marked = screen.cursorTimes();
    if (marked) [note.from_s, note.to_s] = marked;
    meeting.show(writeFrames([held.pack], held.from.info, held.from.calibration, set()), note);
    toast(t("Shown"));
}

/** A place or a word of another viewer. A note that says nothing and points nowhere takes the marks away. */
function noted(note: Viewer.Note): void {
    const by = note.by ?? "?", text = note.text ?? "";
    if (note.from_s === undefined && !text) { pointed = []; pinned = false; }
    else {
        if (note.from_s !== undefined) pointed = [...pointed.slice(-7), { from: note.from_s, to: note.to_s ?? note.from_s, text: text || by }];
        else if (text) toast(`${by}: ${text}`); // the word of a place stands at the place
    }
    screen.point(pointed);
    window.clearTimeout(forget);
    forget = window.setTimeout(() => { if (!pinned) { pointed = []; screen.point(pointed); } }, 120_000);
}

/** The capture the notes that follow are about, on the screen and held there: Run goes on with the live ones. */
function showPointed(file: Uint8Array): void {
    pointed = []; // the marks before were of another capture
    let r: Recording;
    try { r = readFile(file); }
    catch (e) { toast(t((e as Error).message), true); return; }
    if (!r.frames.length) return; // of a stream: its words are shown, its samples are not
    openedFrom = { info: r.info, calibration: r.calibration };
    opened = r.frames;
    openedRow.hidden = opened.length < 2;
    openedAt = 0;
    setView(0);
    pinned = true;
    showOpened(0);
    mark("stop");
}

/** Back to the captures of the instrument after one that was pointed at. */
function unpin(): void {
    pinned = false;
    fileShown = false;
    pointed = [];
    screen.point(pointed);
}

/** Joins or leaves the viewers of the gateway. */
function meet(join: boolean): void {
    if (join === !!meeting) return;
    if (!join) {
        meeting!.close();
        meeting = undefined;
        recordingName = undefined;
        recordingText.textContent = "";
        lit(recordKey, false);
        meetingBox.hidden = true;
        unpin();
        return;
    }
    meeting = viewers(gatewayAddress(), {
        link: up => { meetingBox.hidden = !up; if (up) meeting?.list(); }, // the recorder answers with its state
        recording: state => {
            window.clearTimeout(unanswered);
            const done = recordingName;
            recordingName = state.name;
            const name = state.name ?? done, what = `${name} · ${si(state.seconds, "s", 3)} · ${si(Number(state.bytes), "B", 3)}`;
            recordingText.textContent = name ? `${state.name ? "●" : "✓"} ${what}` : "";
            lit(recordKey, !!state.name);
        },
        problem: text => { window.clearTimeout(unanswered); toast(text, true); },
        note: note => noted(note),
        shown: file => showPointed(file),
    });
}

async function connectGateway(): Promise<void> {
    use(new Scope());
    through = true;
    await dial(() => scope.connect(gatewayPort()));
}

const filesSheet = sheet("files", "files", t("Files"), close,
    h("div", { class: "keys local" }, key("open", t("Open file"), () => openFile.click(), t("Open")), h("span", { class: "gap" }), saveData, savePng), openFile,
    h("div", { class: "local" }, openedRow),
    meetingBox);

// ------------------------------------------------------------------------------------------- the sample stream

let streamScale: StreamScale | undefined;
let streamFrom: Source = { info: undefined, calibration: undefined };
/** What the stream view takes from the panel: the volts of an input from the bottom of the plot to its top, and what
    the height `div` of the chosen input is. */
const streamLook: Look = {
    window: input => {
        const c = set().channel[input], per = perDiv(c), middle = -c.offset / UNITS_PER_DIV * per;
        return [middle - 4 * per, middle + 4 * per];
    },
    label: div => { const c = ch(); return si((div - c.offset / UNITS_PER_DIV) * perDiv(c), "V", 3); },
};

function startStream(): void {
    showRates();
    streamView?.clear();
    scope.subscribe({ stream_hz: rate, stream_8_bit: eightBit(rate), frames: false });
    showBadges();
}

/** The ladder of the input at place `k` of the running stream. */
function ladder(k: number) {
    const sc = streamScale!, i = sc.inputs[k];
    // a stream of a file says itself what its codes are
    return ladderOf(sc.uv?.[k] ?? uvOf(streamFrom, i, sc.range[k]), sc.zero?.[k] ?? streamFrom.calibration?.zero[i] ?? 0, set().channel[i]);
}
// the volts of a piece of the stream, in arrays that the next piece fills again: whoever keeps them copies them
const pieces: Reused[] = [];
/** The input at place `k` of a piece of the stream, volts at the tip. */
function inputOf(k: number, p: Samples): Float32Array {
    const stride = streamScale!.inputs.length, into = pieces[k] ??= new Reused();
    return p.codes ? voltsOf(p.codes, ladder(k), stride, k, into) : voltsOfHigh(p.high!, ladder(k), stride, k, into);
}
/** The volts of every input of a piece; none of a piece of the digital lines. */
const piecesOf = (p: Samples): Float32Array[] => streamScale!.inputs.map((_, k) => inputOf(k, p));

/** A piece of a recording of a file. */
function feed(part: StreamPart): void {
    if ("scale" in part) { streamScale = part.scale; streamView!.start(part.scale); }
    else if ("lost" in part) streamView!.lost(part.first, part.lost);
    else if (streamScale) streamView!.add(part.first, piecesOf(part), part.logic);
}

/** 0: captures on the screen, 1: the stream. */
function setView(index: number, live = true): void {
    endSink();
    view.show(index);
    const streaming = index === 1;
    if (streaming) probing.stop();
    if (streaming === rolling()) return;
    screen.show(!streaming);
    streamHost.hidden = !streaming;
    streamBox.hidden = !streaming;
    mark(streaming ? "roll" : "");
    showMeasurements();
    if (streaming) {
        showRates();
        streamView ??= new StreamView(streamHost, streamLook);
        streamView.window = windows[+windowSelect.value];
        streamView.resize();
    }
    showBadges();
    if (!scope.connected || !live) return;
    if (!streaming) scope.subscribe({ stream_hz: 0, frames: true });
    else startStream();
}

setInterval(() => {
    if (!streamView || !rolling()) return;
    streamInfo.textContent = `${t("lost")}: ${streamView.lostCount} · ${t("recorded")}: ${streamView.recordedCount}`;
}, 500);

// ------------------------------------------------------------------------------------------- auto set

let tuning = false;
const waiting: ((frame: Frame | undefined) => void)[] = [];
/** The next capture that arrives, or undefined after `ms`. */
const nextFrame = (ms: number) => new Promise<Frame | undefined>(resolve => {
    const done = (frame: Frame | undefined) => { clearTimeout(timer); const i = waiting.indexOf(done); if (i >= 0) waiting.splice(i, 1); resolve(frame); };
    const timer = window.setTimeout(() => done(undefined), ms);
    waiting.push(done);
});

/** A capture taken at the time base that is set now. */
async function frameNow(): Promise<Frame | undefined> {
    const h = panel.horizontal(), wait = 1500 + h.length / h.rate_hz * 2000;
    await nextFrame(wait); // the one that may have been taken before the change
    for (let i = 0; i < 6; i++) {
        const f = await nextFrame(wait);
        if (!f) return undefined;
        if (Math.abs(f.rate / (f.peak ? 2 : 1) / h.rate_hz - 1) < 0.15) return f;
    }
    return undefined;
}

/** The shortest run of one level, samples; 0: none that is whole. */
function shortest(v: Float32Array): number {
    let best = 0, from = -1;
    for (let i = 1; i < v.length; i++)
        if (v[i] > 1.6 !== v[i - 1] > 1.6) {
            if (from >= 0 && (!best || i - from < best)) best = i - from;
            from = i;
        }
    return best;
}

/* The auto set of the DSO-510 ( its firmware, core/autoset.c ): the signal within six divisions and centred, on the
   finest scale that holds it; where the input clips, three scales coarser; the finest time base that shows two periods
   or more; the trigger in the middle. */
const CLIP_JUMP = 3, MOST_STEPS = 12;

/** One vertical step: true while another capture is needed. */
function fitVertical(i: number, tr: Trace): boolean {
    const c = set().channel[i];
    let min = Infinity, max = -Infinity;
    for (const v of tr.volts) { if (v < min) min = v; if (v > max) max = v; }
    const coarsest = VDIV_MV.length - 1;
    // a scale is a gain of the input: what clips at the top says nothing about the signal
    const gain = panel.range(i);
    if (gain > 0 && max >= tr.high - 8 * tr.step && (c.voltsDiv < coarsest || c.offset)) {
        channel(i, { voltsDiv: Math.min(coarsest, c.voltsDiv + CLIP_JUMP), offset: 0 });
        return true;
    }
    for (let v = 0; v <= coarsest; v++) {
        const per = VDIV_MV[v] / 1000 * tenfold(c);
        if (max - min > 6 * per) continue;
        const offset = Math.min(100, Math.max(-100, Math.round(-(max + min) / 2 / per * UNITS_PER_DIV)));
        const top = max / per + offset / UNITS_PER_DIV, bottom = min / per + offset / UNITS_PER_DIV;
        if (v < coarsest && (top > 4 || bottom < -4)) continue;
        const again = v !== c.voltsDiv || Math.abs(offset - c.offset) > 2;
        channel(i, { voltsDiv: v, offset });
        return again && panel.range(i) !== gain; // at one gain the input is the same at every scale
    }
    channel(i, { voltsDiv: coarsest });
    return false;
}

/** Finds the scale, the position, the time base and the trigger level for what is on the inputs. */
async function autoSet(): Promise<boolean> {
    if (!scope.connected || tuning) return false;
    tuning = true;
    auto.classList.add("on");
    // the chosen input is looked at first; the probe mode looks at the probed one alone
    const active = set().active, taken = bitsOf(set().inputs), lines = bitsOf(set().lines);
    const inputs = !taken.length ? [] : probing.on ? [active] : [active, ...taken.filter(i => i !== active)];
    const smoothing = inputs.map(i => set().channel[i].smoothing);
    try {
        setView(0);
        fileShown = false;
        scope.subscribe({ frames: true });
        // the widest view of the inputs, as they are read
        for (const i of inputs)
            channel(i, { voltsDiv: VDIV_MV.indexOf(500), offset: -75, coupling: 1, smoothing: 0 });
        trig({ triggerMode: 0, running: true, digital: !inputs.length });
        time({ timeDiv: TDIV_NS.indexOf(1e6), position: COLUMNS / 2, acquire: 0 });
        let last = await frameNow();
        if (!last) { toast(t("No capture came from the instrument"), true); return false; }
        for (let step = 0; step < MOST_STEPS && inputs.length; step++) {
            let again = false;
            for (const i of inputs) { const tr: Trace | undefined = last.traces[i]; if (tr && fitVertical(i, tr)) again = true; }
            if (!again) break;
            last = await frameNow() ?? last;
        }
        // the period: fast first, so that a fast signal is not taken for a slow one that the sampling makes of it; the
        // analog inputs first, then the digital lines
        let found: { period: number; series: number; pulse: number } | undefined;
        const sought = [...inputs, ...(probing.on && inputs.length ? [] : lines.map(n => LINE0 + n))];
        for (const div of [1e4, 1e6, 2e7]) {
            time({ timeDiv: TDIV_NS.indexOf(div as typeof TDIV_NS[number]) });
            const f = await frameNow();
            if (!f) break;
            last = f;
            for (const s of sought) {
                const line = s >= LINE0;
                const raw = line ? f.logic && lineOf(f.logic, s - LINE0) : f.traces[s]?.volts, v = raw && f.peak ? inTurn(raw as Float32Array) : raw;
                if (!v) continue;
                const a = analyse(v, f.rate, line ? 3.3 / 256 : 16 * f.traces[s]!.step);
                if (a.period === undefined) continue;
                found = { period: a.period, series: s, pulse: line ? shortest(v as Float32Array) / f.rate : 0 };
                break;
            }
            if (found) break;
        }
        if (found) {
            turnTo(found.series);
            if (found.series >= LINE0) trig({ digital: true, logicBit: found.series - LINE0 });
            else trig({ digital: false, source: found.series });
            // two periods or more; of a line that talks in bursts, no more than some sixty of its bits
            time({ timeDiv: timeDivFor(found.pulse ? Math.min(2 * found.period, 60 * found.pulse) : 2 * found.period) });
        } else time({ timeDiv: TDIV_NS.indexOf(1e6) });
        const last2 = await frameNow() ?? last, main = set().digital ? undefined : last2.traces[set().source];
        if (main) {
            const a = analyse(main.volts, 1, 16 * main.step);
            panel.follow((a.max - a.min) / main.step);
            trig({ level: (a.max + a.min) / 2 / tenfold(set().channel[set().source]) });
        }
        return true;
    } finally {
        inputs.forEach((i, n) => { if (smoothing[n]) channel(i, { smoothing: smoothing[n] }); });
        tuning = false;
        auto.classList.remove("on");
    }
}

// ------------------------------------------------------------------------------------------- the tools of the page

// whoever waits for the next capture of the line that is read
let listening: ((line: Capture | undefined) => void)[] = [];

/** The lowest, the mean and the highest voltage of a run of samples go to those who watch. */
function observe(samples: Float32Array): void {
    if (!samples.length) return;
    let lo = Infinity, hi = -Infinity, sum = 0;
    for (let i = 0; i < samples.length; i++) { const v = samples[i]; if (v < lo) lo = v; if (v > hi) hi = v; sum += v; } // by index, as extremes()
    const seen: Seen = { min: lo, avg: sum / samples.length, max: hi };
    watchdog.see(seen);
    logger.see(seen);
}

/** Who takes the stream in place of the captures, and at what rate it was asked. */
let sink: { to: Sink; asked: number; flowing: boolean } | undefined;

/** Ends what the sink takes; the captures come again. */
function endSink(): void {
    if (!sink) return;
    const { to } = sink;
    sink = undefined;
    if (scope.connected) scope.subscribe({ stream_hz: 0, frames: true });
    to.ended();
}

/** A piece of the stream of the line that is read, volts, and what it is of. `drawn` - the inputs, converted already. */
function lineNow(p: Samples, drawn?: Float32Array[]): [Float32Array, Line] | undefined {
    const sc = streamScale!;
    if (!sc.inputs.length) return p.logic && [lineOf(p.logic, set().logicBit, lineRoom), { rate: sc.rate_hz, low: -1, high: 4.3, step: 3.3 / 4095, ac: false }];
    const k = Math.max(0, sc.inputs.indexOf(set().active)), l = ladder(k);
    return [drawn?.[k] ?? inputOf(k, p), { rate: sc.rate_hz, low: -l.zero * l.step, high: (4095 - l.zero) * l.step, step: l.step, ac: set().channel[sc.inputs[k]].coupling === 0 }];
}

const bench: Bench = {
    scope: () => scope,
    panel: () => panel,
    input: () => set().active,
    toast,
    nextCapture: ms => new Promise(resolve => {
        const done = (line: Capture | undefined) => { clearTimeout(timer); listening = listening.filter(w => w !== done); resolve(line); };
        const timer = window.setTimeout(() => done(undefined), ms);
        listening.push(done);
    }),
    annotate: notes => screen.annotate(notes),
    reread: reshow,
    say: text => { if (said.textContent !== text) said.textContent = text; },
    stream: (wanted, to) => {
        probing.stop(); // the probe mode lives on captures
        endSink();
        setView(0, false); // out of the stream view, if that was on
        if (!scope.connected) { to.ended(); return; }
        const rates = offered().filter(carried), asked = rates.find(hz => hz >= wanted) ?? rates[rates.length - 1];
        sink = { to, asked, flowing: false };
        scope.subscribe({ stream_hz: asked, stream_8_bit: eightBit(asked), frames: false });
        mark("wait");
    },
    unstream: () => endSink(), // the tool needs the captures on the screen
    autoSet: () => autoSet(),
    apply: () => { panel.push(scope.trigger?.running ?? true); refresh(); },
    lab,
    uncover: () => { if (menu && matchMedia("(max-width: 760px), (max-height: 520px)").matches) close(); },
};
const watchdog = new Watchdog(bench);
const logger = new Logger(bench);
const bode = new Bode(bench);
const decoder = new Decoder(bench);
const versus = new Reference(bench);
const speech = new Speech();
const probing = new Probe(bench, decoder, speech);
screenHost.append(probing.el);

// ------------------------------------------------------------------------------------------- what a voice may command

/** Moves the trace up or down by a division. */
const nudge = (way: number) => setOffset(set().active, ch().offset + way * UNITS_PER_DIV);
/** What is read now: in the probe mode what stands on its card, else what the decoder told of the last capture. */
const reading = () => probing.on ? probing.answer : decoder.latest;
const answerOf = (tell: (r: NonNullable<ReturnType<typeof reading>>) => string | undefined): string => {
    const r = reading();
    return (r && tell(r)) ?? nothing(speech.lang);
};
const acts: Acts = {
    stop: () => { if (running()) run.click(); },
    run: () => {
        if (set().triggerMode === 2) trig({ triggerMode: 0, running: true }); // "run" after a single shot means: go on
        else if (running() === false) run.click();
    },
    single: () => single.click(),
    auto: () => void autoSet(),
    bigger: () => voltsDivTo(ch().voltsDiv - 1),
    smaller: () => voltsDivTo(ch().voltsDiv + 1),
    up: () => nudge(1),
    down: () => nudge(-1),
    center: () => { setOffset(set().active, 0); centre(); },
    dc: () => channel(set().active, { coupling: 1 }),
    ac: () => channel(set().active, { coupling: 0 }),
    x1: () => channel(set().active, { probe: 0 }),
    x10: () => channel(set().active, { probe: 1 }),
    stretch: () => timeDivTo(set().timeDiv - 1),
    squeeze: () => timeDivTo(set().timeDiv + 1),
    rising: () => trig({ edge: 0 }),
    falling: () => trig({ edge: 1 }),
    half: halfLevel,
    what: () => answerOf(r => spoken(r.id, r.setting, speech.lang)),
    // what the signal does not tell itself, the measurements do
    frequency: () => {
        const f = reading()?.id.hz ?? values[MEASUREMENTS.indexOf("Frequency")];
        return f ? hertz(f, speech.lang) : nothing(speech.lang);
    },
    voltage: () => answerOf(r => r.id.logic ? undefined : r.id.kind === "steady" ? volt(r.id.level, speech.lang) : volt(r.id.high - r.id.low, speech.lang)),
    duty: () => {
        const measured = values[MEASUREMENTS.indexOf("Duty +")], d = reading()?.id.duty ?? (measured === undefined ? undefined : measured / 100);
        return d === undefined ? nothing(speech.lang) : share(d, speech.lang);
    },
    probeOn: () => probing.start(),
    probeOff: () => probing.stop(),
    record: () => { reveal(versus.content); versus.press("record"); },
    compare: () => { reveal(versus.content); versus.press("compare"); },
    spectrum: () => spectrumButton.click(),
    save: () => saveCapture(),
    genOn: () => wave({ on: true }),
    genOff: () => wave({ on: false }),
    panelOn: () => drawer.set(false),
    panelOff: () => drawer.set(true),
};
/** Opens the tools at the section of `content`. */
function reveal(content: readonly Node[]): void {
    drawer.set(false);
    if (menu !== "tools") open("tools");
    const section = content[0].parentElement as HTMLDetailsElement;
    section.open = true;
    section.scrollIntoView({ block: "nearest" });
}
const appDialog = new AppDialog(toast);
const voice: VoiceControl = new VoiceControl(bench, speech, acts, () => reveal(voice.content), () => appDialog.show());
// a page of a server saves itself as a file. A phone's header has no room for one key more, and on a page over http no
// microphone either: there the key of the app stands in the microphone's place.
const appKey = (name?: string) => key("download", t("Save this page as an app"), () => appDialog.show(), name);
const touch = matchMedia("(pointer: coarse)").matches;
header.insertBefore(fromServer() && touch && !isSecureContext ? appKey() : voice.key, screenKey);
if (fromServer() && !touch) header.insertBefore(appKey(), voice.key);

// ------------------------------------------------------------------------------------------- learning the commands

/** Where each command is told: at its control, or else at what opens the sheet the control is in. `onScreen` - a look
 *  from the microphone: nothing is told at the Tools key for the controls hidden behind it. */
function places(onScreen: boolean): Places {
    const nth = (control: { el: HTMLElement }, i: number) => control.el.querySelectorAll("button")[i];
    const channel = channelBadge.el, time = timeBadge.el, trigger = triggerBadge.el, source = generatorBadge.el;
    const tools = onScreen ? [] : [toolsKey], mic = [voice.key, voice.startKey];
    return {
        stop: [run], run: [run], single: [nth(mode, 2), single], auto: [auto],
        bigger: [voltsDiv.el, channel], smaller: [voltsDiv.el, channel],
        up: [offset.el, channel], down: [offset.el, channel], center: [offset.el, channel],
        dc: [nth(coupling, 1), channel], ac: [nth(coupling, 0), channel], x1: [nth(probe, 0), channel], x10: [nth(probe, 1), channel],
        stretch: [timeDiv.el, time], squeeze: [timeDiv.el, time],
        rising: [nth(edge, 0), trigger], falling: [nth(edge, 1), trigger], half: [middle, trigger],
        what: [screenHost], frequency: [chipRow, screenHost], voltage: [chipRow, screenHost], duty: [chipRow, screenHost],
        probeOn: [probing.startKey, ...tools], probeOff: [probing.startKey, ...tools],
        record: [versus.recordKey, ...tools], compare: [versus.compareKey, ...tools],
        spectrum: [spectrumButton], save: [saveData, filesKey], genOn: [output, source], genOff: [output, source],
        panelOn: drawer.stowed ? [drawer.handle] : [], panelOff: drawer.stowed ? [] : [drawer.handle],
        help: mic, hintsOn: mic, hintsOff: mic, quiet: mic, aloud: mic, micOff: mic,
    };
}
const hints = new Hints(speech, places, on => { lit(hintsKey, on); if (on && menu) close(); }); // the controls are what is to be seen
const hintsKey = key("search", t("Hints on the controls"), () => hints.show(!hints.on), t("Hints"));
voice.hints = on => hints.show(on);
for (const mic of [voice.key, voice.startKey]) hints.peekAt(mic);

// ------------------------------------------------------------------------------------------- the instrument itself

/** A part of the system sheet that folds; how it was left is kept. */
function fold(name: string, symbol: IconName, title: string, ...content: (Node | string)[]): HTMLDetailsElement {
    const d = h("details", { class: "fold", open: kept("panel." + name) === "1" }, h("summary", {}, icon(symbol), title), ...content);
    d.ontoggle = () => keep("panel." + name, d.open ? "1" : "0");
    return d;
}

const infoText = h("p", { class: "note" });
// the pins joined by wires on this assembly, kept by the instrument: a2+a4,a3+a5 ( a pin of each converter )
const wires = named(h("input", { type: "text", class: "wanted", placeholder: "a2+a4,a3+a5", onchange: () => setWires(wires.value) }), t("Wired pins"));
const shortPin = (i: number) => INPUT_NAMES[i].slice(1).toLowerCase();
function setWires(text: string): void {
    const groups: number[] = [];
    for (const group of text.split(",")) {
        if (!group.trim()) continue;
        let mask = 0;
        for (const word of group.split("+")) {
            const name = word.trim().toLowerCase(), i = INPUT_NAMES.findIndex((n, k) => shortPin(k) === name || n.toLowerCase() === name);
            if (i < 0) { toast(`${t("No such pin")}: ${word}`, true); return; }
            mask |= 1 << i;
        }
        if (bitsOf(mask).length > 1) groups.push(mask);
    }
    scope.setWiring(groups);
}
const rates = h("p", { class: "note" });
function showWiring(): void {
    const info = scope.info;
    if (document.activeElement !== wires) wires.value = (scope.wiring?.joined ?? []).map(mask => bitsOf(mask).map(shortPin).join("+")).join(",");
    rates.textContent = info ? `${bitsOf(set().inputs).map(shortPin).join(" ")} · ${si(info.max_rate_hz, "S/s", 3)} · ${si(info.turbo_rate_hz, "S/s", 3)} ↑` : "";
}
const instrumentFold = fold("instrument", "system", t("Instrument"),
    h("p", { class: "note", textContent: t("The inputs take 0 … 3.3 V. A finer scale of an input with an amplifier raises its gain inside the chip, and then one converter samples it.") }),
    h("p", { class: "note", textContent: t("Pins joined by wires let more converters take one input in turn. Empty: no wires.") }),
    h("div", { class: "keys" }, wires), rates,
    h("div", { class: "keys end" }, holdButton("reset", t("Restart"), () => scope.restart(), t("Restart"))),
    infoText);

// the language of the page: at the top, found even by one who cannot read it
const languages = h("div", { class: "languages" },
    h("label", {}, icon("globe"), h("span", { textContent: t("Interface language") }), languageSelect(uiChosen(), chooseUi, t("Interface language"))));
languages.append(h("label", {}, icon("mic"), h("span", { textContent: t("Voice language") }), voice.picker()));
const toolsSheet = sheet("tools", "tools", t("Tools"), close,
    fold("probe", "probe", t("Probe mode"), ...probing.content),
    fold("voice", "mic", t("Voice control"), h("div", { class: "keys end" }, hintsKey), ...voice.content, ...(fromServer() ? [h("div", { class: "keys end" }, appKey(t("Save this page as an app")))] : [])),
    fold("decoder", "search", t("Signal"), ...decoder.content),
    fold("compare", "reference", t("Compare with a reference"), ...versus.content),
    fold("watchdog", "bell", t("Voltage watchdog"), ...watchdog.content),
    fold("logger", "record", t("Long recorder"), ...logger.content),
    fold("bode", "bode", t("Frequency response"), ...bode.content));
const firmwareFold = fold("firmware", "chip", t("Firmware"), ...firmwareUpdate({ release: releaseCable, reconnect: () => void retakeCable() }, toast));
const systemSheet = sheet("system", "system", t("System"), close, languages, instrumentFold, firmwareFold);
document.documentElement.lang = VOICE[uiLang].locale; // which shapes the Chinese characters take

const deck = h("aside", { class: "deck stowable" }, verticalSheet, horizontalSheet, triggerSheet, generatorSheet, measureSheet, filesSheet, toolsSheet, systemSheet);

// ------------------------------------------------------------------------------------------- state → page

function refresh(): void {
    const s = set(), c = ch(), chosen = focus(), closed = takenLines(s.inputs);
    inputKeys.forEach((b, i) => { b.classList.toggle("on", !!(s.inputs >>> i & 1)); b.classList.toggle("focus", chosen === i); });
    lineKeys.forEach((b, n) => {
        b.classList.toggle("on", !!(s.lines >>> n & 1));
        b.classList.toggle("focus", chosen === LINE0 + n);
        b.disabled = !!(closed >>> n & 1);
    });
    lit(linesKey, !!s.lines);
    analogBox.hidden = s.digitalFocus;
    voltsDiv.show(c.voltsDiv);
    offset.show(c.offset);
    coupling.show(c.coupling);
    probe.show(c.probe);
    smoothing.show(c.smoothing);
    timeDiv.show(s.timeDiv);
    position.show(s.position);
    acquire.show(s.acquire);
    acquire.el.hidden = !s.inputs;
    showSources();
    levelBox.hidden = middle.hidden = s.digital;
    edge.show(s.edge);
    mode.show(s.triggerMode);
    const [low, high] = panel.levelSpan(), tenth = tenfold(s.channel[s.source]);
    levelRange.min = Math.floor(low * tenth / levelUnit());
    levelRange.max = Math.ceil(high * tenth / levelUnit());
    level.show(Math.round(levelTip() / levelUnit()));
    const on = running();
    run.classList.toggle("on", !!on);
    run.classList.toggle("halted", on === false);
    const sign = on === false ? "stop" : "run";
    if (run.dataset.sign !== sign) { run.dataset.sign = sign; run.querySelector(".icon")!.replaceWith(icon(sign)); }
    lit(output, !!generator?.on);
    frequency.show(generator?.frequency_hz);
    duty.show(generator && Math.round(generator.duty_permille / 10));
    actual.textContent = scope.actual_mhz && generator?.on ? si(scope.actual_mhz / 1000, "Hz", 6) : "—";
    drawPreview();
    lit(waveOutput, !!waveform?.on);
    waveShape.show(waveform?.shape ?? 0);
    tableBox.hidden = waveform?.shape !== TABLE;
    if (!tableBox.hidden) drawTable();
    waveFrequency.show(waveform?.frequency_hz);
    amplitude.show(waveform && hundredth(waveform.amplitude));
    middleLevel.show(waveform && hundredth(waveform.offset));
    symmetry.show(waveform && Math.round(waveform.duty_permille / 10));
    waveActual.textContent = scope.wave_mhz && waveform?.on ? si(scope.wave_mhz / 1000, "Hz", 6) : "—";
    showWiring();
    const info = scope.info;
    infoText.textContent = info && scope.connected ? `${t("Firmware")} ${info.major}.${info.minor}.${info.patch} · ${si(info.hse_hz, "Hz", 6)} · ${si(info.vdda_mv / 1000, "V", 4)}` : "";
    streamView?.rescale();
    screen.setView({
        timeDiv: s.timeDiv, triggerPosition: s.position, inputs: s.inputs, lines: s.lines,
        channels: s.channel.map(c => ({ perDiv: perDiv(c), offset: c.offset })),
        focus: chosen, level: levelTip(), source: s.source, digital: s.digital, edge: s.edge, logicBit: s.logicBit,
        running: scope.connected ? scope.trigger?.running : false,
    });
    showMeasurements();
    showBadges();
}

// a phone must not fall asleep over a running oscilloscope
type WakeLock = { request(type: "screen"): Promise<unknown> };
function stayAwake(): void { void (navigator as unknown as { wakeLock?: WakeLock }).wakeLock?.request("screen").catch(() => { }); }
document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible" && scope.connected) stayAwake(); });

function showLink(up: boolean): void {
    // the port is not yet the instrument: "Connected" is what its first answer says
    status.textContent = t(up ? "Connecting…" : redial ? "Reconnecting…" : "Not connected");
    status.classList.remove("on");
    offButton.hidden = !up && !redial; // it also gives up reconnecting
    usbButton.hidden = demoButton.hidden = up;
    gatewayButton.hidden = up || !fromGateway;
    document.body.classList.toggle("offline", !up);
}

/** What the problems are called, by their codes. */
const PROBLEM_WORDS = ["Writing to the memory of the instrument failed", "The instrument is busy", "The waveform is too short"];

/** The instrument has told all of itself: from here on it is set as the panel stands. */
let ready = false;

function bind(s: Scope): void {
    s.on("link", up => {
        ready = false;
        meet(up && through);
        if (!up && s === scope) later();
        if (!up) { mark(""); endSink(); probing.stop(false); said.textContent = ""; }
        showLink(up);
        if (up) {
            stayAwake();
            fileShown = false;
            // through a gateway another viewer may be taking a stream or recording: what runs is left running
            s.subscribe(through ? { settings: true } : { settings: true, frames: false, stream_hz: 0 });
        }
        refresh();
    });
    s.on("failure", text => { if (!redialDelay) toast(text, true); }); // the retries are silent
    s.on("subscription", sub => {
        redialDelay = 0; // the instrument answers: the next loss is dialed again at once
        status.textContent = t("Connected");
        status.classList.add("on");
        if (!ready) {
            ready = true;
            streamFrom = s;
            generator = s.generator;
            waveform = s.wave;
            panel.push();
            if (rolling()) startStream();
            else s.subscribe({ frames: true });
        } else if (rolling()) mark(sub.stream_hz ? "roll" : "stop");
        refresh();
    });
    s.on("info", refresh);
    s.on("calibration", () => { if (ready) panel.push(!!s.trigger?.running); refresh(); });
    s.on("generator", g => { generator = g; refresh(); });
    s.on("wave", w => { waveform = w; refresh(); });
    s.on("horizontal", () => refresh());
    s.on("wiring", () => { if (ready) panel.push(!!s.trigger?.running); refresh(); });
    s.on("trigger", tr => {
        if (ready && !tr.running && !rolling()) mark("stop");
        refresh();
    });
    s.on("frame", pack => {
        const mine = set();
        if (!ready || pinned || rolling() || pack.inputs !== mine.inputs || pack.logic_pins !== mine.lines) return;
        if (fileShown && !s.trigger?.running) return;
        fileShown = false;
        s.keep(); // a knob converts this capture again, and it can be saved
        // what watches the signal takes every capture as it comes: the screen is not drawn in a tab that is hidden.
        // Whoever waits for a capture may hold on to it: what is made for them has arrays of its own
        const waited = waiting.length > 0 || listening.length > 0;
        const f = convert(pack, s, waited ? undefined : freeSet(), mine.channel), line = capture(f, waited ? undefined : lineRoom, mine);
        held = { pack, from: s, frame: f };
        // a slow capture shows what there is while it gathers: whoever measures is given whole ones
        const whole = pack.triggered || samplesOf(f) >= 0.4 * (s.horizontal?.length ?? 0);
        if (waiting.length && whole) for (const done of [...waiting]) done(f);
        if (listening.length && whole) for (const done of [...listening]) done(line);
        if (line) { probing.see(line); if (!line.logic) observe(line.samples); } // the watchdog and the recorder are of volts
        if (!drawing) { drawing = true; requestAnimationFrame(draw); }
        if (!sink) mark(s.trigger && !s.trigger.running ? "stop" : pack.triggered ? "trig" : "wait"); // not by a capture on its way while words are caught
    });
    s.on("stream", scale => {
        streamScale = scale;
        streamFrom = s;
        if (sink) {
            if (scale.rate_hz) sink.flowing = true;
            else if (sink.flowing) endSink();
            return;
        }
        if (!rolling() || !scale.rate_hz) { if (rolling()) mark("stop"); return; }
        streamView?.start(scale);
        mark("roll");
    });
    s.on("samples", (samples, first) => {
        if (!streamScale?.rate_hz) return;
        const drawn = !sink && rolling() ? piecesOf(samples) : undefined;
        const line = lineNow(samples, drawn);
        if (sink) { if (sink.flowing && line) sink.to.samples(line[0], line[1]); }
        else if (drawn) streamView?.add(first, drawn, samples.logic, samples);
        if (line && streamScale.inputs.length) observe(line[0]); // of digital lines alone there are no volts to watch
    });
    s.on("lost", (count, first) => { if (sink) sink.to.lost(count); else streamView?.lost(first, count); });
    s.on("problem", code => toast(t(PROBLEM_WORDS[code] ?? `Problem ${code}`), true));
}

// ------------------------------------------------------------------------------------------- connecting

// The link the user chose is kept: a lost one is dialed again - a restarted instrument, a sleeping browser - until
// Disconnect.
let redial: (() => Promise<void>) | undefined;
let redialTimer: number | undefined;
let redialDelay = 0; // 0: no retry since the link was last up

function drop(dial?: () => Promise<void>): void {
    redial = dial;
    window.clearTimeout(redialTimer);
    redialTimer = undefined;
    redialDelay = 0;
}

function later(): void {
    if (!redial || redialTimer !== undefined) return;
    redialDelay = Math.min(redialDelay * 2 || 500, 5000);
    redialTimer = window.setTimeout(() => {
        redialTimer = undefined;
        void redial?.();
    }, redialDelay);
}

/** Dials, and keeps dialing until it is up. */
async function dial(connect: () => Promise<void>): Promise<void> {
    const once = async () => {
        status.textContent = t("Connecting…");
        try { await connect(); }
        catch (e) { if (!redialDelay) toast((e as Error).message, true); }
        if (redial !== once || scope.connected) return;
        later();
        showLink(false);
    };
    drop(once);
    offButton.hidden = false;
    await once();
}

/** Whether the board of `scope` is on the USB cable of this computer. */
let cabled = false;

/** For a new firmware: the board is let go, and nothing dials it meanwhile. */
async function releaseCable(): Promise<void> {
    if (!cabled) return;
    drop();
    scope.disconnect();
    showLink(false);
    await new Promise(r => setTimeout(r, 300)); // the port is closed behind disconnect()
}

/** The board is back on the bus some time after its boot loader started it. */
async function retakeCable(): Promise<void> {
    for (let i = 0; i < 40; i++) {
        await new Promise(r => setTimeout(r, 250));
        if (await known()) return connectUsb(false);
    }
}

function use(next: Scope): void {
    drop();
    scope.disconnect();
    cabled = false;
    through = false;
    meet(false);
    scope = next;
    generator = undefined;
    waveform = undefined;
    held = undefined;
    bind(scope);
}

async function connectUsb(ask: boolean): Promise<void> {
    if (!cableKind()) { if (ask) toast(t("This browser has no WebUSB: use Chrome or Edge"), true); return; }
    try {
        if (ask) await pick();
        else if (!(await known())) return;
    } catch (e) {
        if ((e as Error).name !== "NotFoundError") toast((e as Error).message, true); // NotFoundError: the list was closed
        return;
    }
    use(new Scope());
    cabled = true;
    await dial(async () => {
        const port = await known();
        if (!port) return; // unplugged, or restarting
        await scope.connect(port);
    });
}

function startDemo(): void {
    const next = new DemoScope();
    use(next);
    next.start();
}

// ------------------------------------------------------------------------------------------- keys of the keyboard

document.addEventListener("keydown", e => {
    const target = e.target as HTMLElement;
    if (e.ctrlKey || e.metaKey || e.altKey || target.matches("input, select, textarea")) return;
    const actions: Record<string, () => void> = {
        " ": () => run.click(),
        ArrowLeft: () => timeDivTo(set().timeDiv - 1),
        ArrowRight: () => timeDivTo(set().timeDiv + 1),
        ArrowUp: () => voltsDivTo(ch().voltsDiv - 1), // of the chosen input
        ArrowDown: () => voltsDivTo(ch().voltsDiv + 1),
        a: () => void autoSet(),
        Escape: () => { if (!session.el.hidden) session.close(); else if (menu) close(); else document.body.classList.remove("wide"); },
        s: () => saveCapture(),
        c: () => cursorButton.click(),
        f: () => spectrumButton.click(),
    };
    const act = actions[e.key];
    if (act && !(e.key === " " && target.matches("button"))) { e.preventDefault(); act(); }
});

// ------------------------------------------------------------------------------------------- the page

document.body.classList.add("offline");
document.body.dataset.menu = "";
document.body.append(header, h("main", {}, screenHost, streamHost, spectrumHost, lab.el, hint, session.el), drawer.handle, badges, actions, deck, hints.el, toasts);
loupe(document.body, at => screen.probe(at));
matchMedia("(prefers-color-scheme: light)").addEventListener("change", () => { screen.resize(); streamView?.resize(); refresh(); });
bind(scope);
refresh();
if (location.search.includes("demo")) startDemo();
else if (location.protocol === "content:") appDialog.show(); // no cable from here
else if (fromGateway) void connectGateway();
else void connectUsb(false); // a board the user has allowed before
