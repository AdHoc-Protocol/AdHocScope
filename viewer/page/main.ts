// The page: one screen for every instrument. The instrument samples, triggers, switches its inputs and drives its
// generators; what else an oscilloscope does is done here. What the instrument can, its Profile says ( core/device.ts ),
// and the screen is built of it.

import { accessPanel } from "./access";
import { aiIdeas } from "./ai-ideas.ts";
import { first, chooser, create, switchTo, linkOfInstrument, sniffing, carried, usbOf, serialOf, usbBoards, current } from "./instruments.ts"; // first: what follows is made for its instrument
import {
    Panel, defaults, bitsOf, perDiv, tenfold, isAC, dcCoupling, timeDivFor, profile, all16, SMOOTHING, UNITS_PER_DIV, COLUMNS, INPUTS, nearest,
    type ChannelSettings, type Settings,
} from "../core/panel.ts";
import { writeFrames, writeStream, readFile, Refusal, type About, type Recording, type StreamPart } from "../core/files.ts";
import type { Device, Frame as Raw, GeneratorProfile, GeneratorState, Piece, Stream } from "../core/device.ts";
import { partOf, upload, uploadName, windowOf } from "../core/compute.ts";
import { Session } from "./session";
import { captureOf, inTurn, middles, halfDivision, PAIR_BEAT, tipOf, lineOf, measure, delayBetween, smoothKernel, trace, analyse, Reused, MEASUREMENTS, MEASUREMENT_UNITS, OF_VOLTS, DELAY_UP, DELAY_DOWN, type Edges, type Capture, type Frame, type Trace } from "../core/dsp.ts";
import { kind as usbKind, known as knownUsb, pick as pickUsb } from "../core/usb.web.ts";
import * as serial from "../core/serial.web.ts";
import { acceptClear, gatewayAddress, gatewayReach, linkChanged, LinkInClear, LinkSealed, ownGateway } from "../core/gateway.ts";
import { GatewayDialog, rememberGateway } from "./gateways.ts";
import { viewers, type Viewers } from "../../common/typescript/core/viewers.ts";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { instrumentNamed } from "../../common/typescript/core/instrument.ts";
import { DemoDevice } from "../core/demo.ts";
import { scenesOf } from "../core/demo-signals.ts";
import { Demoing } from "./demoing.ts";
import { RestoreCard } from "./restore.ts";
import { Lab, type Bench, type Line, type Seen, type Sink } from "./bench";
import { Watchdog } from "./watchdog";
import { Logger } from "./logger";
import { Bode } from "./bode";
import { Decoder } from "./decoder";
import { Program } from "./program.ts";
import { Reference } from "./reference";
import { Probe } from "./probing";
import { Speech, VoiceControl, type Acts } from "./voice";
import { Hints, type Places } from "./hints";
import { AppDialog, fromServer } from "./app";
import { instrumentService } from "./service.ts";
import { sequenceBlock } from "./sequence.ts";
import { historyBlock, maskBlock } from "./features.ts";
import { backupBlock } from "./backup.ts";
import { exposedNote, keyPicker, securityBlock } from "./security.ts";
import { firmwareUpdate } from "./update";
import { BOARDS } from "../core/firmware.ts";
import { hertz, nothing, share, spoken, volt } from "./speak.ts";
import { Screen, css, samplesOf, seriesName, seriesPen, LINE0 } from "./screen";
import { beamControl } from "./beams.ts";
import { StreamView, Spectrum, type Look } from "./views";
import { Calm } from "./calm";
import { Panel as Drawer } from "./panel"; // the panel of controls that can be put away, the same file on every page
import { VOICE } from "../lang/index.ts";
import { change, fresh, intoPanel, keptPanel, load, save } from "../core/kept.ts";
import Uint8List from "../../common/typescript/protocol/Viewer/lib/collections/Uint8List";
import { chooseUi, languageSelect, uiChosen, uiLang, h, t, si, knob, key, named, segmented, slider, digits, typed, holdButton, sheet, symbolWord, download, Control, KnobOptions } from "./ui";
import { DATES, HOURS, chooseDate, chooseHours, chosenDate, chosenHours, dateText, timeText as clockText } from "./when";
import { icon, IconName, MEASURE_ICONS, SMOOTH_ICONS, WAVE_ICONS } from "./icons";
import { loupe } from "./loupe";
import { meter } from "./meter";
import { Voltmeter } from "./voltmeter";
import { wavePlot } from "./waveplot";
import { MathTrace } from "./math.ts";
import { XyView } from "./xy.ts";
import { ZoneTool, zoneInput } from "./zones.ts";
import { Afterglow } from "./persist.ts";

let device: Device = first;
/** Whose data a file holds. */
const about = (): About => ({ profile, serial: device.serial, firmware: device.firmware });
const slug = profile.instrument.INSTRUMENT.toLowerCase().split(" ").join("-");

// ------------------------------------------------------------------------------------------- the panel, kept in this browser

/** What is kept of the screen of this instrument goes under its name. */
const HERE = profile.instrument.INSTRUMENT;
function restored(): Settings {
    const s = defaults(), pack = load("Panel", HERE);
    if (pack) intoPanel(pack, s);
    return s;
}
const panel = new Panel(() => device, restored());
const set = () => panel.settings;
let saving: number | undefined;
function remember(): void {
    if (device instanceof DemoDevice && device.connected) return; // the demo sets the panel its own way
    saving ??= window.setTimeout(keepNow, 500);
}
function keepNow(): void {
    clearTimeout(saving);
    saving = undefined;
    const pack = keptPanel(HERE, panel.toStore); // the one that waits for its answer stays
    pack.lines_before = keptLines;
    save("Panel", pack);
}
addEventListener("pagehide", () => { if (saving !== undefined) keepNow(); }); // a page that goes within the half second

/** What the knobs and the tools are of, as the screen numbers it: the active input, or the chosen digital line. */
const focus = () => set().digitalFocus ? LINE0 + set().logicBit : set().active;
/** The channel the knobs are of. */
const ch = (): ChannelSettings => set().channel[set().active];
/** Whether a capture holds what is taken now: one taken before a change does not. */
const fits = (p: Raw) => (p.inputs & set().inputs) === set().inputs && (p.lines & set().lines) === set().lines;
/** A stopped record the instrument keeps with its settings: it is drawn with the inputs it has, whatever is on now. */
const kept = () => !!profile.keepsRecord && device.running === false;

// ------------------------------------------------------------------------------------------- toasts

const toasts = h("div", { class: "toasts" });
function toast(text: string, bad = false): void {
    const el = h("div", { class: bad ? "toast bad" : "toast", textContent: text });
    toasts.append(el);
    setTimeout(() => el.remove(), bad ? 8000 : 4000);
}

// ------------------------------------------------------------------------------------------- the panel kept here

// An instrument others may use is shown as it stands, and whether the panel the person had goes into it is asked
const card = new RestoreCard({
    input: seriesName, line: n => profile.lines[n],
    answer: yes => {
        const { inputs, lines } = set();
        if (yes && device.connected) panel.restore(device.running ?? true);
        else panel.keep();
        keepNow(); // the answer holds even if the page is left at once
        offerUpdate();
        if (!yes) return;
        inputsTurned(inputs, lines);
        calm.drop();
        reshow();
        refresh();
    },
});
toasts.append(card.el);
/** Nothing differs on arriving: that long what the instrument tells may still be on its way. */
const TOLD_MS = 3000;
let toldBy: number | undefined;
/** The instrument of this link has told all of itself: only then is there a question to show. */
let arrived = false;

/** The question as things stand: gone once it is answered, or once what stands is what the person had. */
function offerUpdate(): void {
    if (card.shown && panel.asking?.length === 0) { panel.keep(); remember(); }
    card.show(arrived ? panel.asking : undefined, set(), panel.theirs);
}

/** Inputs or lines were taken or let go: what was drawn over the others goes. */
function inputsTurned(inputs: number, lines: number): void {
    if (inputs === set().inputs && lines === set().lines) return;
    screen.annotate([]);
    screen.keepReference(false);
    lit(reference, false);
    if (!streamHost.hidden) startStream();
}

// ------------------------------------------------------------------------------------------- words for values

const voltsText = (index: number, c: ChannelSettings) => si(profile.vdiv_mv[index] / 1000 * tenfold(c), "V"); // at the tip of the probe
const timeText = (index: number) => si(profile.tdiv_ns[index] * 1e-9, "s");
const offsetText = (units: number, c: ChannelSettings) => si(units / UNITS_PER_DIV * perDiv(c), "V");
/** Seconds from the trigger to the middle of the screen with the trigger at `columns`. */
const delayOf = (columns: number) => (COLUMNS / 2 - columns) / COLUMNS * profile.divisions_x * profile.tdiv_ns[set().timeDiv] * 1e-9;
// on the screen the trigger is told by its place, off it by how long after it the screen stands
const positionText = (columns: number) => columns >= 0 && columns < COLUMNS ? `${Math.round(columns / COLUMNS * 100)} %` : si(delayOf(columns), "s", 3);
/** How far 0 V may stand from the middle at `voltsDiv`, 1/25 of a division: the screen, or what the instrument takes. */
const offsetSpan = (voltsDiv: number) => profile.offsetLimit?.(voltsDiv) ?? 100;
const [FIRST_COLUMN, LAST_COLUMN] = profile.positionSpan ?? [0, COLUMNS - 1];
/** The trigger level at the tip of the probe. */
const levelTip = () => set().level * tenfold(set().channel[set().source]);
/** The trigger watches the external input: it has no level. */
const external = () => !!device.externalTrigger?.on;
const levelText = () => external() ? "EXT" : set().digital ? `D${set().logicBit}` : si(levelTip(), "V", 3);

// ------------------------------------------------------------------------------------------- what the user sets

const MODE_SHORT: Record<string, string> = { Auto: "AUTO", Normal: "NORM", Single: "SINGLE", Free: "FREE" };
const MODES = profile.trigger_modes.map(m => MODE_SHORT[m] ?? m.toUpperCase());
const SINGLE = profile.trigger_modes.indexOf("Single"), AUTO = Math.max(0, profile.trigger_modes.indexOf("Auto"));
const AC = profile.couplings.indexOf("AC"), DC = profile.couplings.indexOf("DC");

// captures come many times a second: their numbers are written twice a second, as the mean, and stand while only noise
const CALM_MS = 500;
const calm = new Calm((k, v) => {
    // `k` counts through the columns, see measureFrame()
    const i = k % MEASUREMENTS.length, series = columns[(k - i) / MEASUREMENTS.length];
    if (MEASUREMENT_UNITS[i] === "%") return 0.3;
    if (MEASUREMENT_UNITS[i] === "V") return Math.max(Math.abs(v) * 0.005, series < LINE0 ? perDiv(set().channel[series]) / 50 : 0.02);
    // a delay may stand at zero: it is steady to a thousandth of the screen
    if (i === DELAY_UP || i === DELAY_DOWN) return profile.divisions_x * profile.tdiv_ns[set().timeDiv] * 1e-12;
    return Math.abs(v) * 0.001;
});

function time(patch: Parameters<Panel["setTime"]>[0], told?: string): void {
    const { inputs, lines } = set();
    panel.setTime(patch);
    remember();
    offerUpdate();
    inputsTurned(inputs, lines);
    if (told) screen.osd(told);
    calm.drop(); // the numbers of a stopped record are read anew
    refresh();
}
function channel(i: number, patch: Partial<ChannelSettings>, told?: string): void {
    panel.setChannel(i, patch);
    remember();
    offerUpdate();
    if (told) screen.osd(told);
    reshow();
    refresh();
}
function trig(patch: Parameters<Panel["setTrigger"]>[0], told?: string): void {
    panel.setTrigger(patch);
    if (patch.running !== undefined) zoneTool.run(patch.running);
    remember();
    offerUpdate();
    if (told) screen.osd(told);
    refresh();
}

const timeDivTo = (i: number) => { const v = Math.min(profile.tdiv_ns.length - 1, Math.max(0, i)); if (v !== set().timeDiv) time({ timeDiv: v }, `${timeText(v)}/div`); };
const voltsDivTo = (i: number, at = 0) => {
    const v = Math.min(profile.vdiv_mv.length - 1, Math.max(0, i)), c = ch();
    if (set().digitalFocus || v === c.voltsDiv) return;
    // what stands `at` divisions from the middle stays where it is: the middle, or what the mouse points at
    const held = (at - (at - c.offset / UNITS_PER_DIV) * profile.vdiv_mv[c.voltsDiv] / profile.vdiv_mv[v]) * UNITS_PER_DIV;
    const span = offsetSpan(v), offset = Math.min(span, Math.max(-span, Math.round(held)));
    channel(set().active, { voltsDiv: v, offset }, `${voltsText(v, c)} V/div`);
};
const setOffset = (i: number, units: number) => {
    const c = set().channel[i], span = offsetSpan(c.voltsDiv), v = Math.min(span, Math.max(-span, units));
    if (v !== c.offset) channel(i, { offset: v }, `↕ ${offsetText(v, c)}`);
};
/** `volts` at the tip of the probe. */
const setLevel = (volts: number) => {
    if (set().digital || external()) return;
    const [low, high] = panel.levelSpan(), v = Math.min(high, Math.max(low, volts / tenfold(set().channel[set().source])));
    if (v !== set().level) { trig({ level: v }); screen.osd(`T ${levelText()}`); }
};
/** A threshold of a trigger between two, `volts` at the tip. */
const setThreshold2 = (which: number, volts: number) => {
    const s = set();
    if (s.digital || external() || !device.setTriggerBand) return;
    panel.keep(); // whoever turns something has chosen
    remember();
    offerUpdate();
    device.setTriggerBand(s, which, volts / tenfold(s.channel[s.source]));
    screen.osd(`${which ? "L" : "H"} ${si(volts, "V", 3)}`);
    refresh();
};
const setPosition = (columns: number) => { const p = Math.min(LAST_COLUMN, Math.max(FIRST_COLUMN, columns)); if (p !== set().position) time({ position: p }, `↔ ${positionText(p)}`); };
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
    scaleTrace: (input, step, at) => { turnTo(input); voltsDivTo(ch().voltsDiv + step, at); },
    moveTrace: (input, units) => { turnTo(input); setOffset(input, set().channel[input].offset + units); },
    offset: setOffset,
    level: setLevel,
    threshold: setThreshold2,
    mathMove: zero => mathTrace.move(zero),
    position: setPosition,
    choose: turnTo,
    centre,
    half: halfLevel,
});
const voltmeter = new Voltmeter(screenHost, input => void fitRange(input), () => { screen.redraw(); refresh(); });
screenHost.append(voltmeter.el);

// the math trace over the inputs ( math.ts ) and the XY view in place of the screen ( xy.ts )
/** Takes the analog inputs of `list` that are not taken. */
function takeInputs(list: number[]): void {
    const inputs = list.reduce((mask, i) => mask | 1 << i, set().inputs);
    if (inputs !== set().inputs) { time({ inputs }); reshow(); }
}
const mathTrace: MathTrace = new MathTrace({
    frame: () => screen.frame,
    take: takeInputs,
    perDiv: input => perDiv(set().channel[input]),
    active: () => set().active,
    screenSeconds: () => profile.tdiv_ns[set().timeDiv] * 1e-9 * profile.divisions_x,
    changed: () => {
        screen.redraw();
        if (screen.frame) mathTrace.see(screen.frame);
        showMath();
        xy.draw();
        if (!spectrumHost.hidden) showSpectrum();
    },
    spectrum: () => {
        if (mathTrace.spectrum && spectrumHost.hidden) spectrumButton.click();
        else if (!spectrumHost.hidden) showSpectrum();
    },
});
const xy: XyView = new XyView({
    frame: () => screen.frame,
    take: takeInputs,
    scale: input => ({ perDiv: perDiv(set().channel[input]), zero: set().channel[input].offset / UNITS_PER_DIV }),
    leave: () => chooseView(0),
}, mathTrace);
screen.math = frame => mathTrace.line(frame);
// persistence: the captures that came, under the traces ( persist.ts )
const afterglow = new Afterglow({
    settings: set, window: () => screen.timeRange(), running: () => device.connected && device.running !== false,
    band: () => device.triggerBand?.(set()), repaint: () => screen.repaint(),
    zones: () => zoneTool.judging ? zoneTool.trigger.zones : undefined,
});
screen.underlay = (g, left, top, width, height) => afterglow.paint(g, left, top, width, height);
// the zone trigger: rectangles the signal must pass through or must not ( zones.ts )
const zoneTool: ZoneTool = new ZoneTool({
    screen, host: screenHost, toast, uncover: () => close(),
    input: () => zoneInput(set().inputs, set().active), running: () => !!running(), single: () => set().triggerMode === SINGLE,
    arm: () => { if (device.connected) panel.setTrigger({ triggerMode: SINGLE, running: true }); },
});
/** The spectrum is of the math trace where that is asked for, else of the line that is read. */
function showSpectrum(): void {
    const now = mathTrace.spectrum ? mathTrace.trace() : screen.current(true);
    if (now) spectrum?.show(now, mathTrace.spectrum ? "--math" : seriesPen(focus()));
}
let streamView: StreamView | undefined;
let spectrum: Spectrum | undefined;

// ------------------------------------------------------------------------------------------- captures into the screen

/** The volts of captures that come: four sets filled in turn, so that the one on the screen, the one that waits for it
    and the last one that is to be shown ( the zone trigger turns others away ) are never written over. By input, made
    when an input is first taken. */
interface Volts { volts: Reused[]; shown: Reused[]; frame?: Frame }
const sets: Volts[] = [0, 1, 2, 3].map(() => ({ volts: [], shown: [] }));
const freeSet = () => sets.find(s => !s.frame || !screen.holds(s.frame) && s.frame !== held?.frame)!;
/** A digital line, or an input put in turn, of the capture at hand: read at once by whoever gets it. */
const lineRoom = new Reused();

/** A capture of the instrument as the screen takes it: volts at the probe tips, smoothed and coupled as set.
    `into` - arrays to write them to; without it the frame has its own. */
function convert(p: Raw, into?: Volts, channels = set().channel): Frame {
    const s = set(), peak = p.peak;
    const traces: (Trace | undefined)[] = new Array(INPUTS).fill(undefined);
    for (const i of bitsOf(p.inputs)) {
        const raw = p.volts[i], c = channels[i];
        if (!raw || !c) continue;
        const k = tenfold(c), volts = tipOf(raw, k, into && (into.volts[i] ??= new Reused()));
        // Pairs - peak detect, or a record the instrument packed - are not narrowed by averaging captures: the band is as
        // wide for the level to take as without it. Peak detect is smoothed the same way: the noise band narrows, what
        // reaches past the pairs beside it (the spike Peak is there for) stays as measured, and Off shows all of it.
        const kernel = smoothKernel(c.smoothing, peak ? 1 : p.boxcar);
        traces[i] = trace(volts, p.low[i] * k, p.high[i] * k, p.step[i] * k, c, kernel,
            into && (into.shown[i] ??= new Reused()), peak);
    }
    const frame: Frame = {
        rate: p.rate_hz, peak, packed: p.packed, traces, logic: p.logic, lines: p.lines,
        triggerIndex: p.triggerIndex, triggered: p.triggered, triggerMode: s.triggerMode, recordNo: p.recordNo,
    };
    if (into) into.frame = frame;
    return frame;
}

/** A part of a record that was cut finer for a zoom window, made into volts as the capture on the screen is: an AC
    input is lowered by what the capture is lowered by, not by the mean of the part. */
function convertCut(part: Raw): Frame {
    const channels = set().channel, f = convert(part, undefined, channels.map(c => c && isAC(c) ? { ...c, coupling: dcCoupling() } : c));
    channels.forEach((c, i) => {
        const t = f.traces[i], whole = held?.raw.volts[i];
        if (!t || !c || !whole?.length || !isAC(c)) return;
        let sum = 0;
        for (let k = 0; k < whole.length; k++) sum += whole[k];
        const mean = sum / whole.length * tenfold(c), shown = new Float32Array(t.shown.length);
        for (let k = 0; k < shown.length; k++) shown[k] = t.shown[k] - mean;
        t.shown = shown;
    });
    return f;
}

/** The line the tools read: the chosen input, or the chosen digital line. */
const capture = (f: Frame, into?: Reused, s: Settings = set()): Capture | undefined => captureOf(f, s.digitalFocus, s.active, s.logicBit, isAC(s.channel[s.active]), into);

/** The capture on the screen as the instrument sent it, where it came from, and as it was converted: a knob drops the
    last, and it is converted anew. */
let held: { raw: Raw; frame?: Frame } | undefined;
let drawing = false;
let fileShown = false;

let awaited: [Window, number][] = [];
/** Draws the capture at the next frame of the page or of a zoom window of the browser, whichever comes first: a page
    that is covered or in the background gets none, its zoom windows are to stay live all the same. */
function drawSoon(): void {
    drawing = true;
    const run = () => {
        for (const [w, id] of awaited) w.cancelAnimationFrame(id);
        awaited = [];
        if (drawing) draw();
    };
    awaited = [window, ...screen.zooms.popups()].map(w => [w, w.requestAnimationFrame(run)]);
}

function draw(): void {
    drawing = false;
    // a capture on its way since before a change is not drawn; of an opened file is drawn what of it is taken now
    if (!held || !fileShown && !kept() && !fits(held.raw)) return;
    const frame = held.frame ??= convert(held.raw, freeSet());
    screen.setFrame(frame, () => shown(frame));
}
function reshow(): void {
    calm.drop();
    if (held) held.frame = undefined;
    if (held && !drawing) drawSoon();
}

/** The lowest and the highest of a trace. By index: `for of` over a typed array makes a number object for each sample. */
function extremes(v: Float32Array): [low: number, high: number] {
    let low = Infinity, high = -Infinity;
    for (let i = 0; i < v.length; i++) { const x = v[i]; if (x < low) low = x; if (x > high) high = x; }
    return [low, high];
}

/** What follows a capture that got onto the screen. */
function shown(frame: Frame): void {
    const s = set();
    measureFrame(frame);
    // "50 %" is of the level, so of the input that triggers, whichever the knobs are of
    const watched = s.digital ? undefined : frame.traces[s.source];
    if (watched) {
        const [low, high] = extremes(watched.volts);
        halfAt = (low + high) / 2;
        if (!fileShown && !tuning) panel.follow(high - low);
    }
    if (!spectrumHost.hidden) showSpectrum();
    if (probing.on || tuning) voltmeter.clear(); // the probe mode tells its own, and a search changes the settings
    else voltmeter.see(bitsOf(s.inputs).flatMap(i => {
        const trace = frame.traces[i];
        return trace ? [{ input: i, name: profile.channels[i], trace, channel: s.channel[i] }] : [];
    }), fileShown || device.running === false);
    const line = capture(frame, lineRoom);
    if (line) decoder.see(line, probing.on ? undefined : frame);
    program.see(frame);
    mathTrace.see(frame);
    showMath();
    if (xy.on && probing.on) chooseView(0); // what the probe mode tells is on the screen
    else xy.draw(frame);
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
const drawer = new Drawer(t("Show the panel"), t("Hide the panel"), {
    read: () => { const page = load("Page"); return !!page?.panel_stowed_hasValue && page.panel_stowed; },
    keep: away => change("Page", "", page => page.panel_stowed = away),
});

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
    if (menu === "meter" && name !== "meter") meterSheet?.away(); // its card is put away
    menu = name;
    document.body.dataset.menu = menu;
    for (const [key, list] of Object.entries(menuKeys)) for (const el of list) el.classList.toggle("open", key === menu);
}

/** A knob with the name a front panel prints under it. */
const dialed = (control: Control<number | undefined>, name: string) => h("figure", { class: "ctl" }, control.el, h("figcaption", { textContent: name }));
const keys3 = (...content: HTMLElement[]) => h("div", { class: "keys" }, ...content);

// ------------------------------------------------------------------------------------------- the top line

const status = h("span", { class: "status", textContent: t("Not connected") });
const powered = h("span", { class: "powered" }, "powered by ",
    h("a", { href: "https://github.com/AdHoc-Protocol/AdHoc-protocol", target: "_blank", rel: "noopener", textContent: "AdHoc protocol" }));
const usbButton = key("usb", `${t("Cable")} USB`, () => void connectUsb(true), "USB");
const demoButton = key("demo", t("Demo"), () => startDemo(), t("Demo"));
const gatewayDialog = new GatewayDialog(at => void connectGateway(at), text => toast(text, true));
const gatewayButton = key("gateway", t("Gateway"), () => gatewayDialog.show(), t("Gateway"));
const gatewayHint = key("gateway", t("Gateway"), () => gatewayDialog.show(), t("Gateway"));
const noGateway = location.protocol === "content:"; // opened through a file manager of a phone
gatewayButton.hidden = gatewayHint.hidden = noGateway;
/** The address of the gateway in use, kept over a change of the screen. */
const BY_GATEWAY = "adhocscope.gateway";
const offButton = key("unlink", t("Disconnect"), () => { sessionStorage.removeItem(BY_GATEWAY); drop(); device.disconnect(); showLink(false); });
offButton.hidden = true;

// why the screen is empty, while there is neither an instrument nor an opened file: the ways out of it
const hint = h("div", { class: "hint" },
    key("usb", `${t("Cable")} USB`, () => void connectUsb(true), "USB"),
    gatewayHint,
    key("demo", t("Demo"), () => startDemo(), t("Demo")),
    key("open", t("Open file"), () => openFile.click(), t("Open")),
    chooser(t("Instrument")));

/** The state of the acquisition as an oscilloscope words it at the top of its screen. */
const trigState = named(h("span", { class: "state" }), t("Trigger status"));
const STATES = { trig: "Trig'd", wait: "Wait", stop: "STOP", roll: "Roll", cal: "Calibrating" } as const;
function mark(kind: keyof typeof STATES | ""): void {
    // told with every capture: the page is touched only when it changes
    if (trigState.dataset.state === kind) return;
    trigState.dataset.state = kind;
    trigState.textContent = kind ? t(STATES[kind]) : "";
}
/** "Trig'd" is a word about captures that come. When none has come for twice the time of a record and a few seconds
    more, the picture is an old one, and the word turns to what is true: a capture is waited for. */
let aging: ReturnType<typeof setTimeout> | undefined;
function age(seconds: number): void {
    clearTimeout(aging);
    aging = setTimeout(() => { if (trigState.dataset.state === "trig") mark("wait"); }, 3000 + 2000 * seconds);
}

const fullKey = key("full", t("Full screen"), () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void document.documentElement.requestFullscreen().catch(() => { });
});
fullKey.hidden = !document.fullscreenEnabled;

// the screen alone has a key, and a key back
const screenKey = key("yt", t("Screen only"), () => document.body.classList.add("wide"));
const narrowKey = key("close", t("Close"), () => document.body.classList.remove("wide"), undefined, "wide-exit");
const charge = h("i"), chargeText = h("span");
const battery = h("span", { class: "battery", hidden: true }, h("b", {}, charge), chargeText);
/** A scene of the demo set the panel as a whole: the screen starts anew with it, and the instrument is told. */
function demoApplied(): void {
    probing.stop(false);
    setView(0);
    held = undefined;
    fileShown = false;
    pinned = false;
    screen.annotate([]);
    screen.keepReference(false);
    lit(reference, false);
    screen.recentre();
    afterglow.clear(); // another signal, maybe on the same settings
    voltmeter.clear();
    decoder.renew();
    calm.drop();
    zoneTool.reset();
    if (device.connected) { panel.push(); device.subscribe({ frames: true }); }
    refresh();
}
const demoing = new Demoing({
    panel: () => panel, applied: demoApplied, read: id => decoder.choose(id),
    spectrum: on => { if (spectrumHost.hidden === on) spectrumButton.click(); },
});
// how an AI gets at the instrument: looked for at once, so it has a key of its own in the top line
const aiKey = key("ai", t("AI access"), () => showAi(), "AI", "ai-top");
const header = h("header", {},
    h("div", { class: "links" }, usbButton, gatewayButton, demoButton, offButton), demoing.el, status, powered,
    h("span", { class: "gap" }), trigState, h("span", { class: "gap" }), battery, aiKey, screenKey, fullKey);

// ------------------------------------------------------------------------------------------- the keys of the front panel

const rolling = () => !streamHost.hidden;
// between two shots of a Single with zones the acquisition goes on though the instrument stands
const running = (): boolean | undefined => rolling() ? !!device.stream_hz : zoneTool.waiting || device.running;

const run = key("run", `${t("Run")} / ${t("Stop")}`, () => {
    if (!device.connected) return;
    if (pinned) { unpin(); return; }
    if (sink) { endSink(); return; } // words are caught: Stop ends that
    if (rolling()) {
        if (running()) device.subscribe({ stream_hz: 0, frames: false });
        else startStream();
        return;
    }
    const go = !running();
    if (go) { fileShown = false; device.subscribe({ frames: true }); }
    trig({ running: go });
    mark(go ? "wait" : "stop");
}, "RUN", "run");
run.lastElementChild!.append(h("i", { class: "more", textContent: "/STOP" })); // a narrow key has room for RUN alone
const single = key("single", t("Single"), () => { if (device.connected) { trig({ triggerMode: SINGLE, running: true }); mark("wait"); } }, "SINGLE");
single.hidden = SINGLE < 0;
const auto = key("auto", t("Auto set"), () => void autoSet(), "AUTO");

const lit = (b: HTMLButtonElement, on: boolean) => { b.classList.toggle("on", on); b.setAttribute("aria-pressed", String(on)); };
const cursorButton = key("cursors", t("Cursor lines"), () => { lit(cursorButton, screen.toggleCursors()); keepView(); });
screen.cursorsMoved = () => keepViewSoon();
// ------------------------------------------------------------------------------------------- the zoom windows

/** A new zoom window on a part of the screen; the screen is brought up first where another view stands in its place. */
const zoomKey = key("zoomWindow", t("Zoom window"), () => {
    if (rolling() || xy.on) chooseView(0);
    if (!screen.zooms.openWaiting()) screen.addZoom();
});
screen.zooms.refused = () => toast(t("No more windows"));
screen.zooms.blocked = () => toast(t("The browser blocked the window: press Zoom again, or allow pop-ups for this page"), true);
screen.zooms.lapsed = () => toast(t("Click the numbered tag to open the zoom window"));

/** The parts of the record that are shown larger, and where their windows stand. */
function keepZoom(): void {
    clearTimeout(zoomSaving);
    zoomSaving = undefined;
    if (device instanceof DemoDevice && device.connected) return;
    const pack = fresh("Zoom");
    pack.instrument = HERE;
    pack.windows = screen.zooms.spans().map(s => {
        const w = new Viewer.Viewer_.ZoomWindow();
        Object.assign(w, {
            Number: s.n, from_s: s.from, to_s: s.to, view_from: s.a, view_to: s.b,
            x: s.box.x, y: s.box.y, width: s.box.width, height: s.box.height,
        });
        return w;
    });
    save("Zoom", pack);
}
let zoomSaving: number | undefined;
screen.zooms.changed = () => { zoomSaving ??= window.setTimeout(keepZoom, 500); };
addEventListener("pagehide", () => { if (zoomSaving !== undefined) keepZoom(); });
/** The windows kept of this instrument open again. */
function restoreZoom(): void {
    screen.zooms.restore((load("Zoom", HERE)?.windows ?? []).map(w => ({
        n: w.Number, from: w.from_s, to: w.to_s, a: w.view_from, b: w.view_to, box: { x: w.x, y: w.y, width: w.width, height: w.height },
    })));
}
// the record memory of the instrument, for a window finer than the capture: while it stands stopped and the screen holds
// one of its captures, not the memory already
screen.zooms.memory = () => {
    const read = device.service?.actions?.find(a => a.name === "Read the record memory");
    if (!read || !device.connected || device.running !== false || fileShown || !held || held.raw.captures) return undefined;
    return { read: async progress => { await read.run(progress); } };
};
screen.zooms.failed = e => toast(t(e.message), true);
// the instrument that cuts parts of its record finer than the capture: for the windows
screen.zooms.fine = { details: () => device.connected ? device.details : undefined, convert: convertCut, running: () => device.running !== false };

const spectrumButton = key("fft", t("Spectrum"), () => {
    spectrumHost.hidden = !spectrumHost.hidden;
    if (!spectrumHost.hidden) {
        spectrum ??= new Spectrum(spectrumHost);
        showSpectrum();
    }
    lit(spectrumButton, !spectrumHost.hidden);
    keepView();
});
const reference = key("reference", t("Keep reference"), () => {
    const taken = screen.keepReference(!reference.classList.contains("on"));
    lit(reference, taken);
    named(reference, t(taken ? "Drop reference" : "Keep reference"));
});

const measureKey = opensMenu("measure", key("measure", t("Measurements"), () => open("measure"), undefined, "wide-only"));
const generatorKey = opensMenu("generator", key("generator", t("Generator"), () => open("generator"), undefined, "wide-only"));
const filesKey = opensMenu("files", key("files", t("Save and open"), () => open("files")));
const toolsKey = opensMenu("tools", key("tools", t("Tools"), () => open("tools")));
const systemKey = opensMenu("system", key("system", t("System"), () => open("system")));

const tools = h("div", { class: "tools" }, cursorButton, zoomKey, spectrumButton, reference, h("i", { class: "sep" }), measureKey, generatorKey, filesKey, toolsKey, systemKey);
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
const inputKeys = profile.channels.map((name, i) => pinKey(i, (profile.gained ?? 0) >>> i & 1 ? `${name} · ${t("with an amplifier")}` : name));
/** A line's key: D3, and the pin where the instrument names it otherwise. */
const lineTitle = (n: number) => profile.lines[n] === `D${n}` ? `D${n}` : `D${n} · ${profile.lines[n]}`;
const lineKeys = profile.lines.map((_, n) => pinKey(LINE0 + n, lineTitle(n)));
// a key for every input of the protocol, shown are those of this instrument
const inputChooser = h("div", { class: "pins" }, ...inputKeys.filter((_, i) => profile.available >>> i & 1));
const lineChooser = h("div", { class: "pins digital" }, ...lineKeys);
const allLines = h("button", { type: "button", class: "key", textContent: t("All"), onclick: () => time({ lines: all16() }) });
// The lines as one key beside the keys of the inputs: it lets all of them go, and brings back the ones that were taken.
let keptLines = load("Panel", HERE)?.lines_before ?? all16();
function toggleLines(): void {
    const s = set();
    if (s.lines) {
        if (!s.inputs) return; // something is always taken
        keptLines = s.lines;
        time({ lines: 0 });
    } else {
        const free = all16() & ~(profile.blocked?.(s.inputs) ?? 0); // a pin of an analog input is no digital line
        time({ lines: keptLines & free || free });
    }
    reshow();
}
const linesKey = named(h("button", { type: "button", class: "key", textContent: `D0–D${profile.lines.length - 1}`, onclick: toggleLines }), t("Digital lines"));
for (const b of [linesKey, allLines]) b.classList.add("local"); // a recording opened from a file needs no instrument
const voltsDiv = knob({
    min: 0, max: profile.vdiv_mv.length - 1, format: i => voltsText(i, ch()), symbol: "vertical", title: t("Voltage scale"), invert: true, degrees: 30, unit: "V/div",
    change: voltsDivTo, push: { title: t("Max"), act: () => voltsDivTo(profile.vdiv_mv.length - 1) }, // the whole signal on the screen
});
const offsetRange: KnobOptions = {
    min: -100, max: 100, format: v => offsetText(v, ch()), symbol: "zero", title: t("Vertical position"), degrees: 3, every: UNITS_PER_DIV,
    change: v => setOffset(set().active, v), push: { title: t("to zero"), act: () => setOffset(set().active, 0) },
};
const offset = knob(offsetRange);
// where the instrument moves a trace far past the screen, the knob is too fine to get there: the voltage is typed
const middleVolts = typed(t("Voltage at the middle"), "V", v => setOffset(set().active, Math.round(-v / perDiv(ch()) * UNITS_PER_DIV)));
middleVolts.el.hidden = !profile.offsetLimit;
const coupling = segmented(profile.couplings.map(c => c === "GND" ? c : symbolWord(c === "AC" ? "ac" : "dc", c)), i => channel(set().active, { coupling: i }));
const PROBES = profile.probes.map(f => `×${f}`);
const probe = segmented(PROBES, i => channel(set().active, { probe: i }), PROBES.map(p => `${t("Probe")} ${p}`));
coupling.el.hidden = profile.couplings.length < 2;
probe.el.hidden = profile.probes.length < 2;
const smoothing = slider([SMOOTH_ICONS[0], SMOOTH_ICONS[3]], t("Smoothing"), SMOOTHING.map(s => t(s)), i => channel(set().active, { smoothing: i }, `${t("Smoothing")}: ${t(SMOOTHING[i])}`));
// the colour of the beam of the input the knobs are on ( beams.ts ): what keeps a picture of it is drawn anew
const beam = beamControl(() => set().active, () => {
    screen.recolor();
    afterglow.recolor();
    streamView?.resize();
    if (!spectrumHost.hidden) showSpectrum();
    xy.draw();
    logger.recolor();
    refresh();
});
// the big digits of a steady voltage, for the input the knobs are on
const bigDigits = h("input", { type: "checkbox", class: "local", onchange: () => voltmeter.setBig(set().active, bigDigits.checked) });
const analogBox = h("div", {},
    h("div", { class: "knobs" }, voltsDiv.el, dialed(offset, "↕")),
    middleVolts.el, h("div", { class: "pair" }, coupling.el, probe.el), smoothing.el, beam.el,
    h("label", { class: "check" }, bigDigits, h("span", { textContent: t("Big digits when steady") })));

// The threshold of a logic line made of an analog input: found by itself until turned, then the user's.
/** Volts at the input of one step of its knob: 1/25 of a division. */
const thresholdStep = (c: ChannelSettings) => profile.vdiv_mv[c.voltsDiv] / UNITS_PER_DIV / 1000;
/** Where a found threshold stands, about: the middle of the last capture of the input, volts at it. */
function middleOf(input: number): number {
    const volts = screen.frame?.traces[input]?.volts;
    if (!volts?.length) return 1.65; // of 3.3 V logic
    const [low, high] = extremes(volts);
    return (low + high) / 2 / tenfold(set().channel[input]);
}
const lineChannel = () => set().channel[set().logicBit] ?? ch();
const threshold = knob({
    min: -2500, max: 2500, symbol: "rising", title: t("Threshold"), degrees: 3, every: UNITS_PER_DIV, // a hundred divisions: beyond what any screen shows
    label: v => si(v * thresholdStep(lineChannel()) * tenfold(lineChannel()), "V", 3),
    format: () => { const c = lineChannel(); return c.threshold === undefined ? t("Auto") : si(c.threshold * tenfold(c), "V", 3); },
    change: v => setThreshold(v * thresholdStep(lineChannel())), push: { title: t("Auto"), act: () => setThreshold(undefined) },
});
function setThreshold(volts: number | undefined): void {
    const c = lineChannel();
    channel(set().logicBit, { threshold: volts }, `${t("Threshold")}: ${volts === undefined ? t("Auto") : si(volts * tenfold(c), "V", 3)}`);
}
const lineBox = h("div", { class: "knobs", hidden: true }, dialed(threshold, t("Threshold")));

const note = (text: string | undefined) => text ? [h("p", { class: "note", textContent: t(text) })] : [];
const verticalSheet = sheet("vertical", "vertical", t("Vertical"), close,
    h("h4", {}, t("Analog inputs")), inputChooser, ...note(profile.notes?.analog), // which pins they are
    h("p", { class: "note", textContent: t("A tap takes an input or turns the knobs to it, a tap on the chosen one lets it go.") }),
    ...(profile.lines.length ? [h("h4", {}, t("Digital lines")), lineChooser, ...(profile.lines.length > 1 ? [h("div", { class: "keys end" }, linesKey, allLines)] : []), ...note(profile.notes?.lines)] : []),
    analogBox, lineBox, ...mathTrace.content); // last: they come and go, and the keys above stay under the finger

const timeDiv = knob({
    min: 0, max: profile.tdiv_ns.length - 1, format: timeText, symbol: "horizontal", title: t("Time scale"), invert: true, degrees: 30, unit: "s/div",
    change: timeDivTo,
});
const positionRange: KnobOptions = {
    min: 0, max: COLUMNS - 1, format: positionText, symbol: "horizontal", title: t("Horizontal position"), degrees: 2, every: COLUMNS / 10, // a label every tenth of the screen
    label: columns => positionText(columns).replace(" %", ""),
    change: setPosition, push: { title: t("to the middle"), act: centre },
};
const position = knob(positionRange);
// a delayed sweep: the screen any time after the trigger, typed
const delay = typed(t("Delay"), "s", s => setPosition(Math.round(COLUMNS / 2 - s / (profile.divisions_x * profile.tdiv_ns[set().timeDiv] * 1e-9) * COLUMNS)));
delay.el.hidden = !profile.positionSpan;
const view = segmented([symbolWord("yt", "Y-T"), symbolWord("roll", "ROLL"), symbolWord("xy", "XY")], i => chooseView(i), [t("Frames view"), t("Stream view"), t("XY view")]);
view.el.classList.add("local"); // a recording opened from a file needs no instrument
view.el.querySelectorAll("button")[1].hidden = !profile.instrument.MAX_STREAM_HZ;
view.show(0);
const acquire = segmented(profile.acquires.map(a => t(a)), i => time({ acquire: i }, t(profile.acquires[i])), profile.acquires.map(a => `${t("Acquisition")}: ${t(a)}`));

// the stream: the rates the instrument has for what is taken; what the line does not carry comes with gaps, counted
// under the plot
const offered = () => device.streamRates(set());
const eightBit = (hz: number) => !!offered().find(r => r.hz === hz)?.eight;
const viewKept = load("View", HERE);
const rateSelect = named(h("select", { onchange: () => { startStream(); keepView(); } }), t("Sample rate"));
let rate = viewKept?.stream_hz ?? 100_000;
function showRates(): void {
    rate = +rateSelect.value || rate;
    const rates = offered();
    if (!rates.some(r => r.hz === rate)) rate = rates.find(r => r.hz === 200_000)?.hz ?? rates[rates.length - 1]?.hz ?? 0;
    rateSelect.replaceChildren(...rates.map(r => h("option", { value: String(r.hz), textContent: si(r.hz, "S/s") + (r.eight ? " · 8 bit" : "") })));
    rateSelect.value = String(rate);
}
const windows = [0.1, 0.5, 1, 5, 20, 60, 0];
const windowSelect = named(h("select", { onchange: () => { if (streamView) streamView.window = windows[+windowSelect.value]; streamView?.live(); showBadges(); keepView(); } },
    ...windows.map((s, i) => h("option", { value: String(i), textContent: s ? si(s, "s") : t("All") }))), t("Time window"));
const windowKept = windows.findIndex(s => Math.abs(s - (viewKept?.window_s ?? 5)) < 0.001);
windowSelect.value = String(windowKept < 0 ? 3 : windowKept);
const record = key("record", t("Record"), () => {
    if (!streamView) return;
    streamView.recording = !streamView.recording;
    lit(record, streamView.recording);
    showBadges(); // the sheet may be closed: the badge says a recording runs
    named(record, t(streamView.recording ? "Stop recording" : "Record"));
}, undefined, "record");
const streamInfo = h("p", { class: "note" });
const liveButton = key("live", t("Live"), () => streamView?.live());
const streamSave = key("save", t("Save data"), () => { const part = streamView?.data(); if (part) download(`${slug}-stream-${stamp()}.adh`, writeStream(part, about())); });
const streamBox = h("div", { class: "local", hidden: true }, h("div", { class: "pair" }, rateSelect, windowSelect), keys3(liveButton, record, streamSave), streamInfo);

// segments and averaging in the instrument, see sequence.ts: their records come to the captures
/** The screen is made ready for a record the instrument holds: the captures, not the stream or an opened file. */
const forRecord = () => { setView(0); pinned = false; fileShown = false; probing.stop(); zoneTool.asked(); };
const sequences = sequenceBlock(() => device, forRecord, toast);
const captureHistory = historyBlock(() => device, forRecord, toast);
// the modes of the highest rates: turbo is the person's to allow, what is at work is said
const turboCheck = h("input", { type: "checkbox", onchange: () => device.boost?.setTurbo(turboCheck.checked) });
const turboNote = h("p", { class: "note" }), inTurnNote = h("p", { class: "note" });
const boostBox = h("div", { hidden: !device.boost },
    h("label", { class: "check" }, turboCheck, h("span", { textContent: t("Turbo: the highest rates, with the chip overclocked") })), turboNote, inTurnNote);
function showBoost(): void {
    const boost = device.boost;
    boostBox.hidden = !boost;
    if (!boost) return;
    const { now, from } = boost, from_ = (words: string, i: number) => t(words).replace("{time}", timeText(i));
    turboCheck.checked = boost.turbo;
    turboNote.textContent = !boost.turbo || from.turbo === undefined ? t("Off: the converters stay within the normal clock of the chip.") :
        now.turbo ? t("Turbo is at work: volts are less exact than at normal rates.") : from_("Turbo works at {time}/div and faster.", from.turbo);
    inTurnNote.textContent = now.inTurn ? t("Both converters read the input in turn ( interleave ).") :
        from.inTurn !== undefined ? from_("At {time}/div and faster both converters read the input in turn ( interleave ).", from.inTurn) :
            t("Interleave: with one analog input and no digital lines both converters read it in turn.");
}
const horizontalSheet = sheet("horizontal", "horizontal", t("Horizontal"), close,
    h("div", { class: "knobs" }, timeDiv.el, dialed(position, "↔")), delay.el, acquire.el, boostBox, view.el, afterglow.el, xy.content, streamBox, sequences.el, captureHistory.el);

const levelRange: KnobOptions = {
    min: -100, max: 200, format: v => si(v * levelUnit(), "V", 3), symbol: "rising", title: t("Trigger level"), degrees: 2.5, every: UNITS_PER_DIV,
    change: v => setLevel(v * levelUnit()), push: { title: t("to 50 %"), act: halfLevel },
};
/** Volts of one step of the level knob: 1/25 of a division of its input. */
const levelUnit = () => perDiv(set().channel[set().source]) / UNITS_PER_DIV;
const level = knob(levelRange);
const edge = segmented(profile.slopes.map(s => s === "Rising" ? icon("rising") : s === "Falling" ? icon("falling") : "↕"), i => trig({ edge: i }), profile.slopes.map(s => t(s)));
const mode = segmented(MODES, i => trig({ triggerMode: i, running: true }), profile.trigger_modes.map(m => t(m)));
const kind = segmented(profile.trigger_types.map(k => t(k)), i => trig({ triggerType: i }), profile.trigger_types.map(k => t(k)));
kind.el.hidden = profile.trigger_types.length < 2;
// more kinds than a row holds: in rows of four
if (profile.trigger_types.length > 4) { kind.el.classList.add("waves"); kind.el.style.setProperty("--columns", "4"); }
/** What the instrument says of its trigger as it is, under the keys. */
const triggerNote = h("p", { class: "note", hidden: true });
/** What the trigger watches: an input ( a3 ) or a digital line ( d3 ). */
const sourceSelect = named(h("select", { class: "long", onchange: () => chooseSource(sourceSelect.value) }), t("Trigger source"));
function chooseSource(value: string): void {
    const n = Number(value.slice(1)), input = device.externalTrigger;
    if (value === "x") { input?.set(true); screen.osd("T ← EXT"); refresh(); return; }
    if (input?.on) input.set(false);
    if (value[0] === "d") trig({ digital: true, logicBit: n }, `T ← D${n}`);
    else trig({ digital: false, source: n }, `T ← ${seriesName(n)}`);
}
let listed = ""; // what the list of sources holds
function showSources(): void {
    const s = set(), input = device.externalTrigger, taken = `${s.inputs},${s.lines},${!!input}`;
    if (taken !== listed) {
        listed = taken;
        sourceSelect.replaceChildren(...bitsOf(s.inputs & (profile.trigger_inputs || -1)).map(i => h("option", { value: `a${i}`, textContent: profile.channels[i] })),
            ...bitsOf(s.lines).map(n => h("option", { value: `d${n}`, textContent: lineTitle(n) })),
            ...input ? [h("option", { value: "x", textContent: "EXT" })] : []);
    }
    sourceSelect.value = input?.on ? "x" : s.digital ? `d${s.logicBit}` : `a${s.source}`;
}
const middle = named(h("button", { type: "button", class: "key half", textContent: "50 %", onclick: halfLevel }), t("to 50 %"));
const force = named(h("button", { type: "button", class: "key", textContent: t("Force"), onclick: () => device.forceTrigger() }), t("Take a capture now, without the trigger"));
force.hidden = !profile.force_trigger;
const levelBox = dialed(level, "LEVEL");

const triggerSheet = sheet("trigger", "rising", t("Trigger"), close,
    h("div", { class: "keys" }, sourceSelect), kind.el, h("div", { class: "knobs" }, levelBox, h("div", { class: "stack" }, edge.el, h("div", { class: "keys" }, middle, force))), mode.el, h("div", { class: "keys" }, zoneTool.key), triggerNote);
zoneTool.key.hidden = !profile.available; // zones are drawn on an analog input

for (const s of [verticalSheet, horizontalSheet, triggerSheet]) s.classList.add("front");

// ------------------------------------------------------------------------------------------- generators

const WAVE_SHORT: Record<string, string> = { Pulse: "PULSE", HalfSine: "HALF", PositiveSine: "POS", FullWaveSine: "FULL", Trapezoid: "TRAP", Sine: "SIN", Triangle: "TRI", Sawtooth: "SAW", Square: "SQR", Noise: "RND", DC: "DC", Custom: "ARB", ExpRise: "EXP↑", ExpFall: "EXP↓", PositiveStep: "STEP↑", ReverseStep: "STEP↓", MultiAudio: "AUDIO", SinkerPulse: "SINC", Lorentz: "LOR" };
const waveIcon = (name: string) => icon(WAVE_ICONS[name] ?? "custom");
const WAVE_WORDS: Record<string, string> = { Square: "Square wave", Custom: "Draw one period" };
/** The points of the waveform drawn here: the instrument does not tell it back, what is drawn is what it was last given. */
const TABLE_POINTS = 256;
/** The waveforms a duty cycle shapes, where a generator does not name them itself. */
const DUTY_SHAPES: readonly string[] = ["Square", "Pulse", "Triangle", "Sawtooth", "Trapezoid"];

/** The controls of generator `n` of the instrument. */
function generatorControls(n: number, spec: GeneratorProfile) {
    const now = (): GeneratorState | undefined => device.generator(n);
    const wave = (patch: Partial<GeneratorState>) => { if (!now()) return; device.setGenerator(n, patch); refresh(); };
    const output = key("power", t(spec.name === "Square" ? "Output" : spec.name), () => wave({ on: !now()?.on }), spec.name === "Square" ? "OUTPUT" : "WAVE", "output");
    output.hidden = !!spec.always_on; // a switch that turns nothing off is no switch
    const frequency = digits(Math.max(2, String(Math.round(spec.max_hz)).length), spec.min_hz, spec.max_hz, "Hz", v => wave({ frequency_hz: v }));
    const [least, most] = spec.duty_range ?? [1, 99];
    const duty = knob({ min: least, max: most, format: v => `${v} %`, symbol: "mDutyPos", title: t("Duty"), degrees: 4, every: 1, label: v => String(v), change: v => wave({ duty: v / 100 }) });
    // a click of a level knob is what the output can tell apart: a smaller one would be rounded back by the instrument
    const step = spec.step_v ?? spec.max_vpp / 100;
    const clicks = (v: number) => Math.floor(v / step + 1e-6);
    const volts = (v: number) => si(v * step, "V", 3);
    const turnOf = (n: number) => Math.min(30, Math.max(3, Math.round(270 / Math.max(1, n)))); // the whole range in one turn
    const list = spec.amplitudes_vpp;
    const low = list ? 0 : Math.ceil(spec.min_vpp / step - 1e-6), high = list ? list.length - 1 : clicks(spec.max_vpp);
    const amplitude = knob({
        min: low, max: high, format: list ? i => si(list[i], "V", 3) : volts, symbol: "vertical", title: t("Amplitude"), degrees: turnOf(high - low), every: list ? undefined : 1,
        change: v => wave({ amplitude_v: list ? list[v] : v * step }),
    });
    const amplitudeAt = (v: number) => list ? list.reduce((best, x, i) => Math.abs(x - v) < Math.abs(list[best] - v) ? i : best, 0) : Math.round(v / step);
    const limit = spec.offset_limit_v === undefined ? undefined : clicks(spec.offset_limit_v);
    const floor = limit === undefined ? 0 : -limit, ceiling = limit ?? clicks(spec.max_vpp);
    const middle = knob({ min: floor, max: ceiling, format: volts, symbol: "zero", title: t("Middle level"), degrees: turnOf(ceiling - floor), every: 1, change: v => wave({ offset_v: v * step }) });
    const actual = named(h("output", { class: "actual" }), t("Actual"));
    const custom = spec.waveforms.indexOf("Custom");
    const table = new Float32Array(TABLE_POINTS), drawnKept = load("Wave", `${HERE}:${n}`)?.period;
    for (let i = 0; i < TABLE_POINTS; i++) table[i] = drawnKept ? drawnKept[i] / 255 : 0.5 + 0.5 * Math.sin(2 * Math.PI * i / TABLE_POINTS);
    const send = () => {
        device.setTable(n, table);
        const pack = fresh("Wave");
        pack.instrument = HERE;
        pack.generator = n;
        pack.period = Uint8Array.from(table, v => Math.round(v * 255));
        save("Wave", pack);
    };
    const shape = segmented(spec.waveforms.map(w => h("span", { class: "wave" }, waveIcon(w), h("small", { textContent: WAVE_SHORT[w] ?? w }))), i => {
        if (i === custom && !now()?.table) send(); // the instrument has none yet
        wave({ waveform: i });
    }, spec.waveforms.map(w => t(WAVE_WORDS[w] ?? w)));
    shape.el.hidden = spec.waveforms.length < 2;
    shape.el.classList.add("waves"); // in rows: each shape with its picture
    shape.el.style.setProperty("--columns", `${[1, 1, 2, 3, 4, 5, 3, 4, 4][spec.waveforms.length] ?? 5}`);

    // one period drawn with a finger
    const canvas = h("canvas", { class: "preview draw", width: 280, height: 180 });
    let last: { i: number; v: number } | undefined;
    const stroke = (e: PointerEvent): void => {
        const box = canvas.getBoundingClientRect(), edge = 6 * box.height / canvas.height;
        const i = Math.round(Math.min(1, Math.max(0, (e.clientX - box.left) / box.width)) * (TABLE_POINTS - 1));
        const v = Math.min(1, Math.max(0, (box.bottom - edge - e.clientY) / (box.height - 2 * edge)));
        const from = last ?? { i, v }, steps = Math.abs(i - from.i);
        for (let k = 0; k <= steps; k++) table[from.i + Math.sign(i - from.i) * k] = from.v + (v - from.v) * (steps ? k / steps : 1);
        last = { i, v };
        drawTable();
        picture();
    };
    canvas.onpointerdown = e => {
        e.preventDefault();
        last = undefined;
        canvas.setPointerCapture(e.pointerId);
        stroke(e);
    };
    canvas.onpointermove = e => { if (last) stroke(e); };
    canvas.onpointerup = canvas.onpointercancel = () => {
        if (!last) return;
        last = undefined;
        send();
    };
    /** A moving average around the period: takes the jitter of the finger away. */
    const smooth = key("smooth2", t("Smooth"), () => {
        table.set(Float32Array.from(table, (_, i) => [-3, -2, -1, 0, 1, 2, 3].reduce((sum, d) => sum + table[(i + d + TABLE_POINTS) % TABLE_POINTS], 0) / 7));
        send();
        drawTable();
        picture();
    }, t("Smooth"));
    const drawn = h("div", { hidden: true }, h("div", { class: "draw-head" }, h("h4", {}, t("Draw one period")), smooth), canvas);
    function drawTable(): void {
        const c = canvas.getContext("2d")!, w = canvas.width, hgt = canvas.height;
        const y = (v: number) => hgt - 6 - v * (hgt - 12);
        c.clearRect(0, 0, w, hgt);
        c.strokeStyle = css("--axis");
        c.beginPath();
        c.moveTo(0, y(0.5)); c.lineTo(w, y(0.5));
        c.stroke();
        c.strokeStyle = now()?.on ? css("--gen") : css("--scale");
        c.lineWidth = 1.5;
        c.beginPath();
        for (let i = 0; i < TABLE_POINTS; i++) {
            const x = i / (TABLE_POINTS - 1) * w;
            i ? c.lineTo(x, y(table[i])) : c.moveTo(x, y(table[i]));
        }
        c.stroke();
    }

    // the signal as a picture, with an arrow over what each control changes
    const plot = wavePlot({ amplitude: "AMPL", offset: "MID", duty: "DUTY" }, spec.max_vpp, spec.pin);
    const ampl = dialed(amplitude, "AMPL"), mid = dialed(middle, "MID"), dutied = dialed(duty, "DUTY");
    ampl.classList.add("amplitude");
    mid.classList.add("offset");
    dutied.classList.add("duty");
    function picture(): void {
        const g = now(), name = spec.waveforms[g?.waveform ?? 0] ?? "Square";
        const has = {
            amplitude: spec.min_vpp < spec.max_vpp && (name !== "DC" || !spec.offset), // without a middle level the amplitude is what sets DC
            offset: spec.offset,
            duty: spec.duty && (spec.duty_shapes ?? DUTY_SHAPES).includes(name),
        };
        ampl.hidden = !has.amplitude;
        mid.hidden = !has.offset;
        dutied.hidden = !has.duty;
        if (g) plot.show({ ...g, shape: name, table: name === "Custom" ? table : undefined }, has);
    }

    const nodes = [
        ...note(profile.notes?.generators?.[n]), // first: which pin the settings below come out of
        h("div", { class: "keys" }, actual, output), shape.el, drawn, plot.el,
        h("div", { class: "knobs wave-knobs" }, ampl, dutied, mid), // each under its arrow
        frequency.el,
    ];
    let taken: Float32Array | undefined;
    function show(): void {
        const g = now();
        lit(output, !!g?.on);
        frequency.show(g?.frequency_hz);
        duty.show(g && Math.round(g.duty * 100));
        amplitude.show(g && amplitudeAt(g.amplitude_v));
        middle.show(g && Math.round(g.offset_v / step));
        shape.show(g?.waveform ?? 0);
        if (g?.table && g.table !== taken && !last) { // the instrument's own waveform, unless a finger draws one
            taken = g.table;
            for (let i = 0; i < TABLE_POINTS; i++) table[i] = taken[Math.floor(i * taken.length / TABLE_POINTS)];
        }
        drawn.hidden = custom < 0 || g?.waveform !== custom;
        if (!drawn.hidden) drawTable();
        actual.textContent = g?.on && g.actual_hz ? si(g.actual_hz, "Hz", 6) : "—";
        picture();
    }
    return { nodes, show, output };
}
let generators: ReturnType<typeof generatorControls>[] = [];
const generatorSheet = sheet("generator", "generator", t("Generator"), close);
/** What the controls were made for. */
let madeFor = "[]";
/** An instrument may tell only when it has connected that it lacks an output, or a part of one: its controls are made
    for what it says of itself, and again when that changes. */
function fitGenerators(): void {
    const specs = device.profile.generators, now = JSON.stringify(specs);
    if (now === madeFor) return;
    madeFor = now;
    generators = specs.map((spec, n) => generatorControls(n, spec));
    generatorSheet.replaceChildren(generatorSheet.firstElementChild!, ...generators.flatMap(g => g.nodes)); // under its title
    generatorKey.hidden = !specs.length;
    // a sweep is made with a square wave of the generator
    bodeFold.hidden = !specs.some(g => g.waveforms.includes("Square"));
    if (menu === "generator" && !specs.length) close();
}
/** The output the badge and the voice are of: the first that is on. */
const shownGenerator = () => { const n = device.profile.generators.findIndex((_, i) => device.generator(i)?.on); return Math.max(0, n); };

// ------------------------------------------------------------------------------------------- measurements

/** The most inputs measured at once: of an instrument with more, the chosen one and the first of the others. */
const MOST_MEASURED = 4;
/** What is measured, a column of `values` for each: analog inputs, and the chosen logic line while the knobs are on it. */
let columns: number[] = [];
let values: (number | undefined)[][] = [];
let calmed = 0, calming: number | undefined;

function measureFrame(frame: Frame): void {
    const s = set(), on = focus();
    let list = bitsOf(s.inputs).filter(i => frame.traces[i]);
    if (s.digitalFocus && frame.logic) list.push(on);
    if (list.length > MOST_MEASURED) {
        const first = list.filter(x => x !== on).slice(0, list.includes(on) ? MOST_MEASURED - 1 : MOST_MEASURED);
        list = list.includes(on) ? [...first, on].sort((a, b) => a - b) : first;
    }
    // a capture with nothing of what is taken leaves the numbers; a stopped record that holds none of it has none
    if (!list.length && !kept()) return;
    if (list.join() !== columns.join()) {
        columns = list;
        values = [];
        calm.drop();
    }
    if (!list.length) return showMeasurements();
    let first: Edges | undefined; // of the first column: the delays are from it to each of the others
    measured(list.flatMap(series => {
        const edges: Edges = { rises: [], falls: [], period: undefined };
        let row: (number | undefined)[];
        if (series >= LINE0) row = measure(lineOf(frame.logic!, series - LINE0, lineRoom), frame.rate, 3.3 / 256, true, 0, edges);
        else {
            const trace = frame.traces[series]!;
            row = measure(frame.peak ? inTurn(trace.shown, lineRoom) : trace.shown, frame.rate, (trace.high - trace.low) / 256, false,
                frame.peak ? PAIR_BEAT : 0, edges);
        }
        if (!first) first = edges;
        else {
            row[DELAY_UP] = delayBetween(first.rises, edges.rises, frame.rate, first.period);
            row[DELAY_DOWN] = delayBetween(first.falls, edges.falls, frame.rate, first.period);
        }
        return row;
    }));
}

function measured(v: readonly (number | undefined)[]): void {
    calm.add(v);
    calming ??= window.setTimeout(() => {
        calming = undefined;
        calmed = performance.now();
        const all = calm.take(), n = MEASUREMENTS.length;
        values = columns.map((_, c) => all.slice(c * n, (c + 1) * n));
        showMeasurements();
    }, Math.max(0, calmed + CALM_MS - performance.now()));
}

/** A measurement of the input the knobs are on, of the first measured one where that is not among them. */
const chosenValue = (name: typeof MEASUREMENTS[number]) => values[Math.max(0, columns.indexOf(focus()))]?.[MEASUREMENTS.indexOf(name)];

/** Writes a measurement into `out`: a value for each column, in the pen of its input. */
function writeValues(out: HTMLElement, i: number): void {
    // the first input has no delay to itself
    const delayed = i === DELAY_UP || i === DELAY_DOWN, from = delayed ? 1 : 0, count = Math.max(1, columns.length - from);
    while (out.childElementCount > count) out.lastElementChild!.remove();
    while (out.childElementCount < count) out.append(h("b"));
    out.classList.toggle("many", count > 2);
    for (let n = 0; n < count; n++) {
        const b = out.children[n] as HTMLElement, series = columns[n + from], v = values[n + from]?.[i];
        const text = v === undefined ? "—" : MEASUREMENT_UNITS[i] === "%" ? `${v.toFixed(1)} %` : si(v, MEASUREMENT_UNITS[i], MEASUREMENT_UNITS[i] === "V" ? 3 : 4);
        if (b.textContent !== text) b.textContent = text;
        b.style.color = series === undefined ? "" : `var(${seriesPen(series)})`;
    }
}

/** The three values shown under the screen. */
const slotsKept = load("Page")?.measurements;
let slots: number[] = (slotsKept ? Array.from(slotsKept.array().subarray(0, slotsKept.size)) : [0, 2, 8]).filter(i => i < MEASUREMENTS.length);
let slotClock = 0;
function choose(index: number): void {
    if (slots.includes(index)) return;
    slots[slotClock++ % 3] = index;
    change("Page", "", page => page.measurements = Uint8List.RW.from(slots));
    showMeasurements();
}
const measureRows = MEASUREMENTS.map((name, i) => {
    const out = h("output");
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
    measureRows.forEach((r, i) => { writeValues(r.out, i); r.b.classList.toggle("on", slots.includes(i)); });
    chipRow.hidden = !slots.length || rolling();
    slots.forEach((index, n) => {
        const chip = chips[n];
        if (chip.shown !== index) {
            chip.shown = index;
            chip.symbol.replaceChildren(icon(MEASURE_ICONS[index]));
            named(chip.el, t(MEASUREMENTS[index]));
        }
        writeValues(chip.out, index);
    });
}

// a delay is between two inputs: an instrument with one has none
if (bitsOf(profile.available).length + profile.lines.length < 2) for (const i of [DELAY_UP, DELAY_DOWN]) measureRows[i].b.hidden = true;
const measureGroup = (volts: boolean) => h("div", { class: "measures" }, ...measureRows.filter((_, i) => OF_VOLTS[i] === volts).map(r => r.b));
const measureSheet = sheet("measure", "measure", t("Measurements"), close,
    h("h4", {}, icon("clock"), t("Time")), measureGroup(false), h("h4", {}, icon("vertical"), t("Voltage")), measureGroup(true),
    h("h4", {}, t("Voltmeter")), ...voltmeter.content);

// ------------------------------------------------------------------------------------------- the multimeter

const meterSheet = profile.meter_functions.length || profile.counter ? meter(profile, () => device, close) : undefined;
const meterKey = meterSheet && opensMenu("meter", key("chart", t(meterSheet.title), () => open("meter")));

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
let badgeWave = "Square";
/** The badge of the generator shows the waveform that is on it. */
function pictureGenerator(wave: string): void {
    if (wave !== badgeWave) generatorBadge.tag.replaceChildren(waveIcon(badgeWave = wave));
}
const mathBadge = badge("vertical", "math", t("Math"), () => setTimeout(() => mathTrace.content[0].scrollIntoView({ block: "nearest" })), "M");
const badges = h("div", { class: "badges" }, channelBadge.el, inputsBadge.el, timeBadge.el, triggerBadge.el, generatorBadge.el, mathBadge.el, chipRow);
/** The badge of the math trace: its scale a division and what it is of. */
function showMath(): void {
    mathBadge.el.hidden = !mathTrace.on || rolling();
    if (mathBadge.el.hidden) return;
    const scale = mathTrace.told;
    if (mathBadge.main.textContent !== scale) mathBadge.main.textContent = scale;
    if (mathBadge.sub.textContent !== mathTrace.text) mathBadge.sub.textContent = mathTrace.text;
}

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
    const text = recording ? "● REC" : rolling() ? rateSelect.selectedOptions[0]?.textContent ?? "" : f ? (xy.on ? "XY · " : "") + si(f.rate / (f.peak ? 2 : 1), "S/s", 3) : "";
    if (timeBadge.sub.textContent !== text) timeBadge.sub.textContent = text;
}

function showBadges(): void {
    const s = set(), on = focus(), c = s.channel[s.active];
    channelBadge.tag.textContent = seriesName(on);
    channelBadge.el.style.setProperty("--pen", `var(${seriesPen(on)})`);
    verticalSheet.style.setProperty("--beam", `var(${seriesPen(on)})`);
    middleVolts.el.classList.add("beam");
    channelBadge.main.textContent = s.digitalFocus ? profile.lines[s.logicBit] : voltsText(c.voltsDiv, c);
    // an instrument that offers no couplings does not tell which one its switch is on: no sign of it
    const coupled = profile.couplings.length ? `${isAC(c) ? "∿" : "⎓"} ` : "";
    channelBadge.sub.textContent = s.digitalFocus ? "0 … 3.3" : coupled + PROBES[c.probe];
    const all = takenSeries(), others = all.filter(n => n !== on);
    inputsBadge.el.hidden = !others.length;
    inputsBadge.main.textContent = `${all.length}`;
    inputsBadge.sub.textContent = others.map(seriesName).join(" ");
    timeBadge.main.textContent = rolling() ? windowSelect.selectedOptions[0]?.textContent ?? "" : timeText(s.timeDiv);
    showTimeSub();
    triggerBadge.main.textContent = levelText();
    triggerBadge.sub.textContent = MODES[s.triggerMode] + (all.length > 1 && !s.digital && !external() ? ` · ${seriesName(s.source)}` : "");
    triggerBadge.tag.replaceChildren(icon(!s.digital && device.noSlope ? "dcLevel" : s.edge ? "falling" : "rising"));
    if (generators.length) {
        const n = shownGenerator(), g = device.generator(n), { waveforms } = device.profile.generators[n], waved = waveforms.length > 1;
        generatorBadge.el.classList.toggle("off", !g?.on);
        pictureGenerator((g && waveforms[g.waveform]) || "Square");
        generatorBadge.main.textContent = g ? si(g.frequency_hz, "Hz") : "—";
        generatorBadge.sub.textContent = !g ? "" : !g.on ? t("Off") : waved ? WAVE_SHORT[waveforms[g.waveform]] ?? "" : `${Math.round(g.duty * 100)} %`;
    }
    generatorBadge.el.hidden = !generators.length;
    showMath();
}

// ------------------------------------------------------------------------------------------- files

const stamp = () => new Date(Date.now() - new Date().getTimezoneOffset() * 60000).toISOString().slice(0, 19).replace(/[:T]/g, "-"); // local time
function saveCapture(): void {
    if (held) download(`${slug}-${stamp()}.adh`, writeFrames([held.raw], about(), set(), true));
    else toast(t("No capture to save"), true);
}
const saveData = key("save", t("Save data"), saveCapture, t("Save"));
const savePng = key("camera", t("Save PNG"), async () => download(`${slug}-${stamp()}.png`, await screen.png(), "image/png"), t("Picture"));

let opened: Raw[] = [];
let openedAt = 0;
const openedText = h("output");
function showOpened(by: number): void {
    openedAt = Math.min(opened.length - 1, Math.max(0, openedAt + by));
    openedText.textContent = `${openedAt + 1} / ${opened.length}`;
    const raw = opened[openedAt];
    held = { raw };
    fileShown = true;
    afterglow.clear(); // that of the live captures would lie behind a file
    // what was only pointed at changes nothing of the instrument
    if (!fits(raw) && !(pinned && device.connected)) time({ inputs: raw.inputs, lines: raw.lines });
    if (!device.connected) {
        // how the screen has to be set to show it when no instrument says it: a quarter of the record
        const at = bitsOf(raw.inputs)[0], per = raw.peak ? 2 : 1;
        const instants = at === undefined ? raw.logic?.length ?? 0 : (raw.volts[at]?.length ?? 0) / per;
        const rate = raw.rate_hz / per;
        set().timeDiv = timeDivFor(instants / rate / 4);
        set().position = Math.min(COLUMNS - 1, Math.round(raw.triggerIndex / per / rate / (profile.tdiv_ns[set().timeDiv] * 1e-9 * profile.divisions_x) * COLUMNS));
    }
    refresh();
    screen.setFrame(held.frame = convert(raw), () => shown(screen.frame!));
}
const openedRow = h("div", { class: "keys", hidden: true },
    key("prev", t("Previous frame"), () => showOpened(-1)), openedText, key("next", t("Next frame"), () => showOpened(1)));

/** Shows what a data file holds: its captures, or its part of the sample stream. */
function openData(bytes: Uint8Array): void {
    let r: Recording;
    try { r = readFile(bytes, profile); }
    catch (e) {
        // a file of another instrument: the screen becomes that one's and opens it
        const other = e instanceof Refusal && instrumentNamed(e.signature?.instrument ?? "");
        if (other && other !== profile.instrument) switchTo(linkOfInstrument(other), bytes);
        else toast(t((e as Error).message), true);
        return;
    }
    if (r.log) { logger.load(r.log); hint.hidden = true; return; }
    // the probe each input was taken with: the volts of the file are those at its tip
    r.probe.forEach((factor, i) => { const p = factor ? profile.probes.indexOf(factor) : -1; if (p >= 0 && set().channel[i].probe !== p) channel(i, { probe: p }); });
    pinned = false;
    opened = r.frames;
    openedRow.hidden = opened.length < 2;
    if (opened.length) {
        if (device.connected && running()) trig({ running: false });
        setView(0);
        mark("stop");
        openedAt = 0;
        showOpened(0);
    } else {
        if (device.connected) device.subscribe({ frames: false, stream_hz: 0 });
        // without an instrument the keys and the badges are set as the file is, before the view is shown: a change of
        // what is taken clears it. With one they stay the instrument's - a change of them would start its stream anew
        const of = r.stream.find(part => "stream" in part)?.stream;
        if (of && !device.connected) time({ inputs: of.inputs.reduce((mask, i) => mask | 1 << i, 0), lines: of.logic });
        setView(1, false);
        ofFile = true;
        hint.hidden = true;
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
/** The most of a file that is read here whole, where there is no program to look through it. */
const WHOLE_FILE = 64 << 20;
/** The data file that is looked through in time, by its name at the gateway. */
let longFile: string | undefined;

/** A file of the computer: a long one, and one that knows when it was made, is looked at in time - by the program behind
    the gateway, which reads and counts it ( core/compute.ts ). Without one it is put on the screen whole. */
async function openFileData(file: File): Promise<void> {
    const at = await program.look();
    if (at) {
        const name = "open-" + uploadName(file.name.replace(/(\.adh)?$/i, ".adh"));
        let shown = 0;
        await upload(at, name, file, done => {
            if (file.size > LONG_FILE && done * 4 >= shown + 1) toast(`${t("Reading")} ${Math.round((shown = Math.floor(done * 4)) * 25)} %`);
        });
        if (await lookThrough(at, name, file.name, file.size)) return;
    } else if (file.size > WHOLE_FILE) {
        toast(t("A file this long is looked through by the program behind the gateway: connect through it"), true);
        return;
    }
    openData(new Uint8Array(await file.arrayBuffer()));
}

/** Looks through a data file of the gateway in time; false: it is one to put on the screen as it is. */
async function lookThrough(at: string, there: string, title: string, size: number): Promise<boolean> {
    const whole = await windowOf(at, there, 0, 0, 16).catch(() => undefined);
    if (!whole?.seconds || (size <= LONG_FILE && !whole.startMs)) return false;
    close();
    longFile = there;
    await session.show({
        name: title,
        view: (from, to, columns) => windowOf(at, there, from, to, columns),
        part: (from, to) => partOf(at, there, from, to),
    });
    program.changed();
    return true;
}

// ------------------------------------------------------------------------------------------- the gateway and the other viewers

let through = false; // the instrument is reached through the gateway
let gatewayNow = gatewayAddress(); // the one reached
let meeting: Viewers | undefined;
let recordingName: string | undefined;
let unanswered: number | undefined;
let pointed: { from: number; to: number; text: string }[] = [];
let pinned = false; // a capture another viewer pointed at stays on the screen, while the instrument runs on
let forget: number | undefined;

const recordingText = h("p", { class: "note" });
/** The recordings the recorder keeps: a tap plays one, the keys beside it take it to Excel. */
const recordList = h("div", { class: "records" });
let recordsPort = 0;
let records: Viewer.Viewer_.Stored[] = [];
const recordKey = key("drive", t("Record to disk"), () => {
    if (!meeting) return;
    if (recordingName) meeting.stop();
    else meeting.record();
    window.clearTimeout(unanswered);
    unanswered = window.setTimeout(() => toast(t("No recorder answers: update the gateway"), true), 3000);
}, t("Record to disk"));
const words = named(h("input", { type: "text", class: "wanted", placeholder: t("What to look at") }), t("What to look at"));
const showKey = key("eye", t("Show to AI"), showToOthers, t("Show to AI"));

/** An address at the recorder: at the gateway's computer, on a port of its own, behind the same key. */
function recorderUrl(path: string, asked: Record<string, string> = {}): string {
    const slash = gatewayNow.indexOf("/");
    const host = (slash < 0 ? gatewayNow : gatewayNow.slice(0, slash)).replace(/:\d+$/, ""), key = slash < 0 ? "" : gatewayNow.slice(slash);
    const query = new URLSearchParams(Object.entries(asked).filter(([, value]) => value)).toString(); // what is not chosen is left out
    return `http://${host}:${recordsPort}${key}/${path}${query && "?" + query}`;
}
/** what: "r" - the data file, "x" - its workbook, "q" - its query of Power Query. */
const recordUrl = (name: string, what: "r" | "x" | "q", asked?: Record<string, string>) => recorderUrl(`${what}/${encodeURIComponent(name)}`, asked);
/** How a workbook writes dates and times: as chosen for the page. */
const written = () => ({ date: chosenDate(), hours: chosenHours() });

/** What the recorder answers; what it refuses is thrown in its words. */
async function fromRecorder(url: string): Promise<Response> {
    const answer = await fetch(url);
    if (!answer.ok) throw new Error(await answer.text());
    return answer;
}

/** Fetched, then saved: a link to another port would lose the file's name, and show a refusal in place of the page. */
async function saveBook(url: string, name: string): Promise<void> {
    const book = await (await fromRecorder(url)).blob();
    download(name, book, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
}

/** For a workbook of one's own: the query of Power Query, which the recorder writes. */
async function copyQuery(url: string): Promise<void> {
    await navigator.clipboard.writeText(await (await fromRecorder(url)).text());
    toast(t("Copied: in Excel choose Data, Get Data, Blank Query, Advanced Editor and paste"));
}

/** The two ways to Excel: the ready workbook, and the quieter query beside it. */
function excelKeys(book: () => string, name: string, query: () => string): HTMLButtonElement[] {
    const excel = h("button", { type: "button", class: "excel", title: t("Download the Excel workbook") }, "Excel");
    const pq = h("button", { type: "button", class: "pq", title: t("Copy the query for Excel") }, "Power Query");
    const failed = (e: unknown) => toast((e as Error).message, true);
    excel.onclick = () => {
        excel.disabled = true; // a long recording takes a while to be made into a workbook
        void saveBook(book(), name).catch(failed).finally(() => excel.disabled = false);
    };
    pq.onclick = () => void copyQuery(query()).catch(failed);
    return [excel, pq];
}

// Live data for Excel: a workbook that asks the recorder again by itself. What it gives is kept in this browser.
const LIVE_WHATS = ["signal", "trend"] as const, LIVE_ROWS = [100, 500, 1000, 5000, 10000], LIVE_EVERY = [1, 2, 5, 10]; // minutes: Excel goes no lower than one
const among = <T>(list: readonly T[], value: string | undefined, else_: T): T => list.find(x => String(x) === value) ?? else_;
const Live = Viewer.Viewer_.KeptLive, liveKept = load("Live");
const live = {
    what: liveKept === undefined ? LIVE_WHATS[0] : LIVE_WHATS[Live.get.what(liveKept)] ?? LIVE_WHATS[0],
    rows: among(LIVE_ROWS, liveKept === undefined ? undefined : String(Live.get.rows(liveKept)), 1000),
    every: among(LIVE_EVERY, liveKept === undefined ? undefined : String(Live.get.minutes(liveKept)), 1),
};
const keepLive = () => save("Live", Live.New.of(LIVE_WHATS.indexOf(live.what), live.rows, live.every));
const liveWhat = segmented([t("Signal now"), t("Measurements over time")], i => { live.what = LIVE_WHATS[i]; keepLive(); });
liveWhat.show(LIVE_WHATS.indexOf(live.what));
function liveChoice(title: string, list: readonly number[], value: number, text: (v: number) => string, change: (v: number) => void): HTMLLabelElement {
    const select = named(h("select", { onchange: () => { change(+select.value); keepLive(); } }, ...list.map(v => h("option", { value: String(v), textContent: text(v) }))), title);
    select.value = String(value);
    return h("label", {}, h("span", { textContent: title }), select);
}
const liveAsked = () => ({ what: live.what, rows: `${live.rows}` });
const liveBox = h("div", { class: "live-excel", hidden: true }, h("h4", {}, t("Live data in Excel")), liveWhat.el,
    h("div", { class: "pair" },
        liveChoice(t("Rows"), LIVE_ROWS, live.rows, v => `${v}`, v => live.rows = v),
        liveChoice(t("Refresh every"), LIVE_EVERY, live.every, v => `${v} ${t("min")}`, v => live.every = v)),
    h("div", { class: "keys" }, ...excelKeys(() => recorderUrl("w", { ...liveAsked(), every: `${live.every}`, ...written() }), "live.xlsx",
        () => recorderUrl("p", liveAsked()))),
    h("p", { class: "note", textContent: t("In Excel press Enable Editing, then Enable Content") }));
const access = accessPanel(toast, open => lit(aiKey, open)); // the gateway's secret link for a chat in a browser ( MCP )
const ideas = aiIdeas(() => device.profile, () => meeting ? gatewayNow : undefined, toast); // what the person can ask an AI for
const meetingBox = h("div", { hidden: true }, h("h4", {}, t("Gateway")), keys3(recordKey), recordingText, recordList, keys3(words, showKey), liveBox);

// The card of the AI. Its settings belong to a gateway, which takes them only from a page of its own computer ( access.ts ).
// Over any other connection the card says that and how to get there, and holds nothing else ( style.css ).
// An instrument that serves this page itself tells when a gateway of it runs on this computer ( Device.gateway ): the
// card then offers to go to the page of that gateway, where the AI is set up. The person goes, the page does not.
// The address names the instrument: a page that has to switch its screen to it loads anew and would lose the card.
const aiGo = key("ai", t("Open AI settings"), () => location.href = `http://127.0.0.1:${device.gateway}/?instrument=${encodeURIComponent(profile.instrument.INSTRUMENT)}#ai`, t("Open AI settings"));
aiGo.hidden = true;
const aiHow = h("div", { class: "ai-how" }, h("p", { class: "note", textContent: t("AI cannot be set up over this connection.") }),
    h("p", { class: "note", textContent: t("To set it up, start the program adhocscope as a gateway on the computer the instrument is connected to, by cable or by network, and open the page there at its loopback address: http://127.0.0.1:8510/") }),
    keys3(aiGo));
const aiFold = fold("ai", "ai", t("AI access"), access.el, aiHow, keys3(ideas.key()));

/** The AI card, from wherever it is asked for; asked for again while it shows, it is put away. */
function showAi(): void {
    if (menu === "system" && aiFold.open && !drawer.stowed) { close(); return; }
    drawer.set(false);
    sheetUp("system");
    aiFold.open = true;
    aiFold.scrollIntoView({ block: "nearest" });
}

async function playRecording(name: string): Promise<void> {
    // the gateway on the recorder's computer reads the recording where it lies: nothing is carried here and back
    const at = await program.look();
    if (at && await lookThrough(at, name + ".adh", name, Infinity)) return;
    const answer = await fromRecorder(recordUrl(name, "r"));
    await openFileData(new File([await answer.arrayBuffer()], name + ".adh"));
}

/** What the recorder gives: its recordings and live data for Excel. Nothing while no recorder answered. */
function listRecords(): void {
    liveBox.hidden = !recordsPort;
    recordList.replaceChildren(...(recordsPort ? records : []).map(r => {
        const name = r.name!;
        const open = h("button", { type: "button", class: "record", title: `${t("Open")} · ${name}` }, // a long name is cut on the key
            h("span", {}, name), h("small", {}, si(Number(r.bytes), "B", 3)));
        open.onclick = () => void playRecording(name).catch(e => toast((e as Error).message, true));
        return h("div", {}, open, ...excelKeys(() => recordUrl(name, "x", written()), name + ".xlsx", () => recordUrl(name, "q")));
    }));
    program.changed();
}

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
    meeting.show(writeFrames([held.raw], about(), set()), note);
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
    try { r = readFile(file, profile); }
    catch (e) { toast(t((e as Error).message), true); return; }
    if (!r.frames.length) return; // of a stream: its words are shown, its samples are not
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
        access.of(undefined);
        records = [];
        recordsPort = 0;
        listRecords();
        unpin();
        return;
    }
    meeting = viewers(gatewayNow, {
        link: up => { meetingBox.hidden = !up; access.of(up ? gatewayNow : undefined); if (up) meeting?.list(); }, // the recorder answers with its state
        recording: state => {
            window.clearTimeout(unanswered);
            const done = recordingName;
            recordingName = state.name;
            if (state.port !== recordsPort) { recordsPort = state.port; listRecords(); }
            if (done && !state.name) meeting?.list(); // ended: it is among the kept ones now
            const name = state.name ?? done, what = `${name} · ${si(state.seconds, "s", 3)} · ${si(Number(state.bytes), "B", 3)}`;
            recordingText.textContent = name ? `${state.name ? "●" : "✓"} ${what}` : "";
            lit(recordKey, !!state.name);
        },
        recordings: list => { records = list.files ?? []; listRecords(); },
        problem: text => { window.clearTimeout(unanswered); toast(text, true); },
        note: note => noted(note),
        shown: file => showPointed(file),
    });
}

async function connectGateway(at: string): Promise<void> {
    use(create());
    through = true;
    gatewayNow = at;
    sessionStorage.setItem(BY_GATEWAY, at);
    void program.look(); // its commands, and the files it looks through
    const port = gatewayReach(at);
    const kept = () => { if (at !== ownGateway()) rememberGateway(at); }; // it answers: kept, with a board or without one now
    await dial(() => device.connect(sniffing({
        async open(receive, gone) {
            try {
                const line = await port.open(receive, gone);
                kept();
                return line;
            } catch (e) {
                if (!(e instanceof LinkSealed || e instanceof LinkInClear)) throw e;
                kept();
                drop(); // no dialing again until the person has answered
                showLink(false);
                const again = () => void connectGateway(at);
                if (e instanceof LinkSealed) askKey(t(e.message), again);
                else askClear(t(e.message), () => { acceptClear(at); again(); });
                throw new Error(t(e.message));
            }
        },
    })));
}

/** An instrument that answers in the clear although this browser holds a key: `take` - the person accepts that. */
function askClear(why: string, take: () => void): void {
    const box = h("dialog", {}, h("h4", {}, t("Encryption of the LAN link")), h("p", { class: "note", textContent: why }),
        h("div", { class: "keys" },
            h("button", { type: "button", class: "key", textContent: t("Connect without encryption"), onclick: () => { box.close(); take(); } }),
            h("button", { type: "button", class: "key", textContent: t("Close"), onclick: () => box.close() })));
    box.onclose = () => box.remove();
    document.body.append(box);
    box.showModal();
}

/** An instrument that wants a key this browser has not: it can be given here, and `again` follows. */
function askKey(why: string, again: () => void): void {
    const picker = keyPicker(toast, () => { box.close(); again(); });
    const box = h("dialog", {}, h("h4", {}, t("Encryption of the LAN link")), h("p", { class: "note", textContent: why }), exposedNote(),
        h("div", { class: "keys" },
            h("button", { type: "button", class: "key", textContent: t("Import a key"), onclick: () => picker.pick() }),
            h("button", { type: "button", class: "key", textContent: t("Close"), onclick: () => box.close() })),
        picker.el);
    box.onclose = () => box.remove();
    document.body.append(box);
    box.showModal();
}

/** A key of this sheet with what it does beside it: a symbol alone does not say what file is meant. */
const does = (button: HTMLButtonElement, what: string) => h("div", { class: "does" }, button, h("p", { class: "note", textContent: what }));
const filesSheet = sheet("files", "files", t("Save and open"), close,
    h("div", { class: "local" },
        does(saveData, t("The signal on the screen, with all its samples, into a file that opens here again")),
        does(savePng, t("A picture of the screen (PNG), to send or print")),
        does(key("open", t("Open file"), () => openFile.click(), t("Open")), t("A capture saved before is shown on the screen again")),
        h("p", { class: "note", textContent: t("Saved files go to the downloads of the browser") })), openFile,
    h("div", { class: "local" }, openedRow),
    meetingBox);

// ------------------------------------------------------------------------------------------- the sample stream

let stream: Stream | undefined; // of the running stream, or of the file shown
let ofFile = false; // the stream view shows a file: what still comes from the instrument is not of it
/** What the stream view takes from the panel: the volts of an input from the bottom of the plot to its top, and what
    the height `div` of the chosen input is. */
const streamLook: Look = {
    window: input => {
        const c = set().channel[input], per = perDiv(c), middle = -c.offset / UNITS_PER_DIV * per;
        return [middle - profile.divisions_y / 2 * per, middle + profile.divisions_y / 2 * per];
    },
    label: div => { const c = ch(); return si((div - c.offset / UNITS_PER_DIV) * perDiv(c), "V", 3); },
};

/** The stream as a data file says it, with the probes of the panel. */
const startOf = (s: Stream) => () => s.start(input => profile.probes[set().channel[input]?.probe ?? 0] ?? 1);

function startStream(): void {
    ofFile = false;
    streamAsked = true;
    showRates();
    streamView?.clear();
    device.subscribe({ stream_hz: rate, stream_8_bit: eightBit(rate), frames: false });
    showBadges();
}
// a page that goes takes its stream along: the instrument would go on with it, and send the next page no captures
addEventListener("pagehide", () => { if (rolling() && streamAsked && device.connected) device.subscribe({ stream_hz: 0, frames: true }); });

// the volts of a piece of the stream, in arrays that the next piece fills again: whoever keeps them copies them
const pieces: Reused[] = [];
/** The input at place `k` of a piece of the stream, volts at the tip. */
function inputOf(k: number, p: Piece): Float32Array {
    return tipOf(p.volts[k], tenfold(set().channel[stream!.inputs[k]]), pieces[k] ??= new Reused());
}
/** The volts of every input of a piece; none of a piece of the digital lines. */
const piecesOf = (p: Piece): Float32Array[] => stream!.inputs.map((_, k) => inputOf(k, p));

/** A step of a recording of a file. */
function feed(part: StreamPart): void {
    if ("stream" in part) { stream = part.stream; streamView!.start(part.stream, startOf(part.stream)); }
    else if ("lost" in part) streamView!.lost(part.first, part.lost);
    else if (stream) streamView!.add(part.first, piecesOf(part.piece), part.piece.logic);
}

/** 0: captures on the screen, 1: the stream. */
function setView(index: number, live = true): void {
    endSink();
    const streaming = index === 1;
    if (streaming) { probing.stop(); xy.set(false); }
    view.show(streaming ? 1 : xy.on ? 2 : 0);
    // the XY view stands in place of the screen, whose captures go on as before
    xy.el.hidden = streaming || !xy.on;
    if (screenHost.hidden === (!streaming && !xy.on)) screen.show(!streaming && !xy.on);
    afterglow.el.hidden = streaming || xy.on; // the XY view has its own
    if (streaming) afterglow.clear(); // no captures come: what was gathered grows old unseen
    if (streaming === rolling()) return;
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
    if (!device.connected || !live) return;
    if (!streaming) device.subscribe({ stream_hz: 0, frames: true });
    else startStream();
}

/** A key of the views: 0 - time, 1 - the stream, 2 - XY. */
function chooseView(index: number): void {
    if (index === 2) probing.stop();
    xy.set(index === 2);
    setView(index === 1 ? 1 : 0);
    showBadges();
    xy.draw();
    keepView();
}

/** What of the screen is shown, as the user left it: the view, the spectrum, the cursor lines, the stream. */
function keepView(): void {
    clearTimeout(viewSaving);
    viewSaving = undefined;
    if (device instanceof DemoDevice && device.connected) return;
    const pack = fresh("View"), places = screen.cursorPlaces;
    pack.instrument = HERE;
    pack.shown = rolling() ? Viewer.Viewer_.Shown.Stream : xy.on ? Viewer.Viewer_.Shown.XY : Viewer.Viewer_.Shown.Frames;
    pack.spectrum = !spectrumHost.hidden;
    pack.cursors = places && Float64Array.from(places);
    pack.stream_hz = +rateSelect.value || rate;
    pack.window_s = windows[+windowSelect.value];
    save("View", pack);
}
let viewSaving: number | undefined;
/** As keepView, once a dragged line has come to rest. */
function keepViewSoon(): void { viewSaving ??= window.setTimeout(keepView, 500); }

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
    const asked = device.record;
    if (!asked) return nextFrame(2000);
    const wait = 1500 + asked.length / asked.rate_hz * 2000, since = performance.now();
    await nextFrame(wait); // the one that may have been taken before the change
    // by time, not by count: fast captures come by the dozen before the change reaches the instrument
    while (performance.now() - since < 3 * wait) {
        const f = await nextFrame(wait);
        if (!f) return undefined;
        // read anew: a driver tells of the time base as it was asked, or as the captures come with it
        const h = device.record;
        if (h && performance.now() - since >= SETTLED && Math.abs(f.rate / (f.peak ? 2 : 1) / h.rate_hz - 1) < 0.15) return f;
    }
    return undefined;
}
/** A change has reached the instrument and a capture of it has come back, ms. */
const SETTLED = 250;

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

/** Spans of the inputs before a coarser scale was tried: an input whose span stays does not clip less there. */
const spans: (number | undefined)[] = [];
/** One vertical step: true while another capture is needed. */
function fitVertical(i: number, tr: Trace): boolean {
    const c = set().channel[i];
    let min = Infinity, max = -Infinity;
    for (const v of tr.volts) { if (v < min) min = v; if (v > max) max = v; }
    const coarsest = profile.vdiv_mv.length - 1;
    // what clips at the top says nothing about the signal
    if (max >= tr.high - 8 * tr.step && spans[i] !== tr.high && (c.voltsDiv < coarsest || c.offset)) {
        spans[i] = tr.high;
        channel(i, { voltsDiv: Math.min(coarsest, c.voltsDiv + CLIP_JUMP), offset: 0 });
        return true;
    }
    for (let v = 0; v <= coarsest; v++) {
        const per = profile.vdiv_mv[v] / 1000 * tenfold(c);
        if (max - min > (profile.divisions_y - 2) * per) continue;
        const span = offsetSpan(v), offset = Math.min(span, Math.max(-span, Math.round(-(max + min) / 2 / per * UNITS_PER_DIV)));
        const top = max / per + offset / UNITS_PER_DIV, bottom = min / per + offset / UNITS_PER_DIV;
        if (v < coarsest && (top > profile.divisions_y / 2 || bottom < -profile.divisions_y / 2)) continue;
        const again = v !== c.voltsDiv || Math.abs(offset - c.offset) > 2;
        channel(i, { voltsDiv: v, offset });
        return again;
    }
    channel(i, { voltsDiv: coarsest });
    return false;
}

/** Finds the range and the position of an input whose level is past them; the rest stays as it is. */
async function fitRange(input: number): Promise<void> {
    if (!device.connected || tuning) return;
    tuning = true;
    spans.length = 0;
    try {
        channel(input, { voltsDiv: nearest(profile.vdiv_mv, 500), offset: -75 });
        for (let step = 0; step < MOST_STEPS; step++) {
            const tr = (await frameNow())?.traces[input];
            if (!tr || !fitVertical(input, tr)) break;
        }
    } finally { tuning = false; }
}

/** Finds the scale, the position, the time base and the trigger level for what is on the inputs. */
async function autoSet(): Promise<boolean> {
    if (!device.connected || tuning) return false;
    tuning = true;
    spans.length = 0;
    auto.classList.add("on");
    // the chosen input is looked at first; the probe mode looks at the probed one alone
    const active = set().active, taken = bitsOf(set().inputs), lines = bitsOf(set().lines);
    const inputs = !taken.length ? [] : probing.on ? [active] : [active, ...taken.filter(i => i !== active)];
    const smoothing = inputs.map(i => set().channel[i].smoothing);
    try {
        setView(0);
        fileShown = false;
        device.subscribe({ frames: true });
        if (device.externalTrigger?.on) device.externalTrigger.set(false); // it triggers on what it finds at the inputs
        // the widest view of the inputs, as they are read
        for (const i of inputs)
            channel(i, { voltsDiv: nearest(profile.vdiv_mv, 500), offset: -75, coupling: Math.max(0, DC), smoothing: 0 });
        trig({ triggerMode: AUTO, running: true, digital: !inputs.length });
        time({ timeDiv: nearest(profile.tdiv_ns, 1e6), position: COLUMNS / 2, acquire: 0 });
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
            time({ timeDiv: nearest(profile.tdiv_ns, div) });
            const f = await frameNow();
            if (!f) break;
            last = f;
            for (const s of sought) {
                const line = s >= LINE0;
                const raw = line ? f.logic && lineOf(f.logic, s - LINE0) : f.traces[s]?.volts;
                const v = !raw || !f.peak ? raw : f.packed && !line ? middles(raw, halfDivision(f.traces[s]!)) : inTurn(raw as Float32Array);
                if (!v) continue;
                const a = analyse(v, f.rate, line ? 3.3 / 256 : (f.traces[s]!.high - f.traces[s]!.low) / 256, f.peak ? PAIR_BEAT : 0);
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
        } else time({ timeDiv: nearest(profile.tdiv_ns, 1e6) });
        const last2 = await frameNow() ?? last, main = set().digital ? undefined : last2.traces[set().source];
        if (main) {
            const a = analyse(main.volts, 1, (main.high - main.low) / 256);
            panel.follow(a.max - a.min);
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
    if (device.connected) device.subscribe({ stream_hz: 0, frames: true });
    to.ended();
}

/** A piece of the stream of the line that is read, volts, and what it is of. `drawn` - the inputs, converted already. */
function lineNow(p: Piece, drawn?: Float32Array[]): [Float32Array, Line] | undefined {
    const sc = stream!;
    if (!sc.inputs.length) return p.logic && [lineOf(p.logic, set().logicBit, lineRoom), { rate: sc.rate_hz, low: -1, high: 4.3, step: 3.3 / 4095, ac: false }];
    const k = Math.max(0, sc.inputs.indexOf(set().active)), c = set().channel[sc.inputs[k]], f = tenfold(c);
    return [drawn?.[k] ?? inputOf(k, p), { rate: sc.rate_hz, low: sc.low[k] * f, high: sc.high[k] * f, step: sc.step[k] * f, ac: isAC(c) }];
}

const bench: Bench = {
    device: () => device,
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
        const rates = offered().filter(r => !r.gaps);
        if (!device.connected || !rates.length) { to.ended(); return; }
        const asked = (rates.find(r => r.hz >= wanted) ?? rates[rates.length - 1]).hz;
        sink = { to, asked, flowing: false };
        device.subscribe({ stream_hz: asked, stream_8_bit: eightBit(asked), frames: false });
        mark("wait");
    },
    unstream: () => endSink(), // the tool needs the captures on the screen
    autoSet: () => autoSet(),
    apply: () => { panel.push(device.running ?? true); offerUpdate(); refresh(); },
    lab,
    uncover: () => { if (menu && matchMedia("(max-width: 760px), (max-height: 520px)").matches) close(); },
};
const watchdog = new Watchdog(bench);
const logger = new Logger(bench);
const bode = new Bode(bench);
const decoder = new Decoder(bench);
const program = new Program({
    frame: () => screen.frame,
    capture: () => held && writeFrames([held.raw], about(), set()),
    at: () => through ? gatewayNow : undefined,
    recordings: () => recordsPort ? records.map(r => r.name!) : [],
    opened: () => session.el.hidden ? undefined : longFile,
    open: openData,
    running: () => !!running() && !pinned,
    stop: () => run.click(),
    found: notes => screen.found(notes),
    showAt: (from, to) => { if (xy.on) chooseView(0); screen.showAt(from, to); },
});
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
        if (set().triggerMode === SINGLE) trig({ triggerMode: AUTO, running: true }); // "run" after a single shot means: go on
        else if (running() === false) run.click();
    },
    single: () => single.click(),
    auto: () => void autoSet(),
    bigger: () => voltsDivTo(ch().voltsDiv - 1),
    smaller: () => voltsDivTo(ch().voltsDiv + 1),
    up: () => nudge(1),
    down: () => nudge(-1),
    center: () => { setOffset(set().active, 0); centre(); },
    dc: () => { if (DC >= 0) channel(set().active, { coupling: DC }); },
    ac: () => { if (AC >= 0) channel(set().active, { coupling: AC }); },
    x1: () => channel(set().active, { probe: 0 }),
    x10: () => { if (profile.probes.length > 1) channel(set().active, { probe: 1 }); },
    stretch: () => timeDivTo(set().timeDiv - 1),
    squeeze: () => timeDivTo(set().timeDiv + 1),
    rising: () => trig({ edge: 0 }),
    falling: () => trig({ edge: 1 }),
    half: halfLevel,
    what: () => answerOf(r => spoken(r.id, r.setting, speech.lang)),
    // what the signal does not tell itself, the measurements do
    frequency: () => {
        const f = reading()?.id.hz ?? chosenValue("Frequency");
        return f ? hertz(f, speech.lang) : nothing(speech.lang);
    },
    voltage: () => answerOf(r => r.id.logic ? undefined : r.id.kind === "steady" ? volt(r.id.level, speech.lang) : volt(r.id.high - r.id.low, speech.lang)),
    duty: () => {
        const measured = chosenValue("Duty +"), d = reading()?.id.duty ?? (measured === undefined ? undefined : measured / 100);
        return d === undefined ? nothing(speech.lang) : share(d, speech.lang);
    },
    probeOn: () => probing.start(),
    probeOff: () => probing.stop(),
    record: () => { reveal(versus.content); versus.press("record"); },
    compare: () => { reveal(versus.content); versus.press("compare"); },
    spectrum: () => spectrumButton.click(),
    save: () => saveCapture(),
    genOn: () => { if (generators.length) { device.setGenerator(0, { on: true }); refresh(); } },
    genOff: () => { device.profile.generators.forEach((g, n) => { if (!g.always_on) device.setGenerator(n, { on: false }); }); refresh(); },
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
        stop: [run], run: [run], single: [nth(mode, SINGLE), single], auto: [auto],
        bigger: [voltsDiv.el, channel], smaller: [voltsDiv.el, channel],
        up: [offset.el, channel], down: [offset.el, channel], center: [offset.el, channel],
        dc: [nth(coupling, DC), channel], ac: [nth(coupling, AC), channel], x1: [nth(probe, 0), channel], x10: [nth(probe, 1), channel],
        stretch: [timeDiv.el, time], squeeze: [timeDiv.el, time],
        rising: [nth(edge, 0), trigger], falling: [nth(edge, 1), trigger], half: [middle, trigger],
        what: [screenHost], frequency: [chipRow, screenHost], voltage: [chipRow, screenHost], duty: [chipRow, screenHost],
        probeOn: [probing.startKey, ...tools], probeOff: [probing.startKey, ...tools],
        record: [versus.recordKey, ...tools], compare: [versus.compareKey, ...tools],
        spectrum: [spectrumButton], save: [saveData, filesKey], genOn: generators.length ? [generators[0].output, source] : [], genOff: device.profile.generators.some(g => !g.always_on) ? [generators[0].output, source] : [],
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
    const d = h("details", { class: "fold", open: !!load("Page")?.open_folds?.includes(name) }, h("summary", {}, icon(symbol), title), ...content);
    d.ontoggle = () => change("Page", "", page => {
        const others = (page.open_folds ?? []).filter(f => f !== name);
        page.open_folds = d.open ? [...others, name] : others;
    });
    return d;
}

/** The functions of the program: a gateway is looked for when they are asked for. */
function programFold(): HTMLDetailsElement {
    const d = fold("analysis", "chart", t("Analysis"), ...program.content);
    d.addEventListener("toggle", () => { if (d.open) void program.look(); });
    return d;
}

const infoText = h("p", { class: "note" });
// what else this instrument can, see service.ts
// a page that came through a gateway goes on through it: only a cable is taken again
const service = instrumentService(() => device, { release: releaseCable, reconnect: () => { if (cabled) void retakeCable(); } }, toast);
triggerSheet.append(...service.trigger);
// the inputs joined by wires on this assembly, kept by the instrument
const wires = named(h("input", { type: "text", class: "wanted", placeholder: "a2+a4,a3+a5", onchange: () => setWires(wires.value) }), t("Wired pins"));
const shortPin = (i: number) => profile.channels[i].toLowerCase();
function setWires(text: string): void {
    const groups: number[] = [];
    for (const group of text.split(",")) {
        if (!group.trim()) continue;
        let mask = 0;
        for (const word of group.split("+")) {
            const name = word.trim().toLowerCase(), i = profile.channels.findIndex((n, k) => n && (shortPin(k) === name || `p${shortPin(k)}` === name));
            if (i < 0) { toast(`${t("No such pin")}: ${word}`, true); return; }
            mask |= 1 << i;
        }
        if (bitsOf(mask).length > 1) groups.push(mask);
    }
    device.wiring?.set(groups);
}
function showWiring(): void {
    frontEnd.checked = !!device.frontEnd?.fitted;
    frontEnd.disabled = device.frontEnd?.fitted === undefined;
    if (device.wiring && document.activeElement !== wires) wires.value = device.wiring.joined().map(mask => bitsOf(mask).map(shortPin).join("+")).join(",");
}
const frontEnd = h("input", { type: "checkbox", onchange: () => device.frontEnd?.set(frontEnd.checked) });
const instrumentFold = fold("instrument", "system", t("Instrument"),
    h("p", { class: "note", textContent: profile.instrument.INSTRUMENT }),
    ...(device.frontEnd ? [h("label", { class: "check" }, frontEnd, h("span", { textContent: t("Analog front end fitted") })),
        h("p", { class: "note", textContent: t("Without it PA1 and PA3 take 0 … 3.3 V directly. The choice is kept in the instrument.") })] : []),
    ...note(profile.notes?.inputs),
    ...(device.wiring ? [...(profile.notes?.instrument ?? []).flatMap(note), h("div", { class: "keys" }, wires)] : []),
    ...(device.restart ? [h("div", { class: "keys end" }, holdButton("reset", t("Restart"), () => device.restart?.(), t("Restart")))] : []),
    ...service.commands,
    infoText);

// the language of the page: at the top, found even by one who cannot read it
const languages = h("div", { class: "languages" },
    h("label", {}, icon("globe"), h("span", { textContent: t("Interface language") }), languageSelect(uiChosen(), chooseUi, t("Interface language"))));
languages.append(h("label", {}, icon("mic"), h("span", { textContent: t("Voice language") }), voice.picker()));
// how dates and times are written: each choice shows this moment in its form
{
    const now = Date.now();
    const choice = <T extends string>(symbol: IconName, title: string, forms: readonly T[], chosen: string, text: (form: T | "") => string, choose: (value: string) => void) => {
        const select = h("select", {}, h("option", { value: "", textContent: `${t("Auto")} · ${text("")}` }), ...forms.map(f => h("option", { value: f, textContent: text(f) })));
        select.value = chosen;
        select.onchange = () => { choose(select.value); logger.redraw(); };
        languages.append(h("label", {}, icon(symbol), h("span", { textContent: title }), named(select, title)));
    };
    choice("calendar", t("Date format"), DATES, chosenDate(), f => dateText(now, f), chooseDate);
    choice("clock", t("Time format"), HOURS, chosenHours(), f => clockText(now, f), chooseHours);
}
const masks = maskBlock(() => device, HERE, toast);
const maskFold = fold("mask", "limitAbove", t("Mask test"), masks.el);
const bodeFold = fold("bode", "bode", t("Frequency response"), ...bode.content);
// the demo's signals from inside a live instrument: it is let go while one plays, the top line has the way back
const demoSignal = named(h("select", { class: "long local" }, h("option", { value: "", textContent: t("Choose a signal") }),
    ...scenesOf(profile).map(s => h("option", { value: s.id, textContent: t(s.name) }))), t("Demo signal"));
demoSignal.onchange = () => {
    const signal = demoSignal.value, gateway = through, at = gatewayNow;
    demoSignal.value = "";
    if (!signal) return;
    close();
    // back: the demo ends first, so that an instrument that is gone meanwhile leaves the page offline, not in the demo
    const back = () => { offButton.click(); void (gateway ? connectGateway(at) : connectUsb(false)); };
    startDemo(signal, { symbol: gateway ? "gateway" : "usb", back });
};
const demoFold = fold("demosignals", "demo", t("Demo signals"),
    h("p", { class: "note", textContent: t("The instrument is let go while a demo signal plays; “Back” in the top line returns to it.") }), demoSignal);
demoFold.hidden = true; // shown on a live instrument
const toolsSheet = sheet("tools", "tools", t("Tools"), close,
    keys3(ideas.key()),
    fold("probe", "probe", t("Probe mode"), ...probing.content),
    fold("voice", "mic", t("Voice control"), h("div", { class: "keys end" }, hintsKey), ...voice.content, ...(fromServer() ? [h("div", { class: "keys end" }, appKey(t("Save this page as an app")))] : [])),
    fold("decoder", "search", t("Signal"), ...decoder.content),
    programFold(),
    // the records are taken off the sample stream
    ...(profile.instrument.MAX_STREAM_HZ ? [fold("compare", "reference", t("Compare with a reference"), ...versus.content)] : []),
    fold("watchdog", "bell", t("Voltage watchdog"), ...watchdog.content),
    maskFold,
    fold("logger", "record", t("Long recorder"), ...logger.content),
    bodeFold,
    demoFold);
const board = profile.firmware_update ? BOARDS[profile.instrument.INSTRUMENT] : undefined; // the boards that take a firmware from the page
const firmwareFold = board ? [fold("firmware", "chip", t("Firmware"), ...firmwareUpdate(board, { release: releaseCable, reconnect: () => void retakeCable() }, toast))] : [];
const sectionFold = (s: (typeof service.sections)[number]) => fold(s.name, s.symbol, s.title, ...s.content);
const lanFold = service.sections.filter(s => s.name === "network").map(sectionFold);
const serviceFolds = service.sections.filter(s => s.name !== "network").map(sectionFold);
const backupFold = fold("backup", "files", t("Settings of this viewer"), ...backupBlock(toast));
// the encryption of the LAN link, for an instrument that has it
// keys changed over the network drop this viewer's line: it is dialed again at once, the new way
const security = first.service?.security ? securityBlock(() => device.service?.security, toast,
    encrypted => { linkChanged(encrypted); device.disconnect(); }) : undefined;
const securityFold = security ? [fold("security", "lock", t("Encryption and key"), ...security.content)] : [];
// who reaches the instrument and how comes first: the network, its encryption, the AI
const systemSheet = sheet("system", "system", t("System"), close,
    languages, ...lanFold, ...securityFold, aiFold, instrumentFold, ...serviceFolds, ...firmwareFold, backupFold);
document.documentElement.lang = VOICE[uiLang].locale; // which shapes the Chinese characters take

if (meterSheet) tools.insertBefore(meterKey!, filesKey);
const deck = h("aside", { class: "deck stowable" }, verticalSheet, horizontalSheet, triggerSheet, generatorSheet, measureSheet, ...(meterSheet ? [meterSheet.el] : []), filesSheet, toolsSheet, systemSheet);

// ------------------------------------------------------------------------------------------- state → page

function refresh(): void {
    const s = set(), c = ch(), chosen = focus(), closed = profile.blocked?.(s.inputs) ?? 0;
    aiGo.hidden = !device.gateway;
    inputKeys.forEach((b, i) => { b.classList.toggle("on", !!(s.inputs >>> i & 1)); b.classList.toggle("focus", chosen === i); });
    lineKeys.forEach((b, n) => {
        b.classList.toggle("on", !!(s.lines >>> n & 1));
        b.classList.toggle("focus", chosen === LINE0 + n);
        b.disabled = !!(closed >>> n & 1);
    });
    lit(linesKey, !!s.lines);
    zoneTool.sync();
    analogBox.hidden = s.digitalFocus;
    lineBox.hidden = !s.digitalFocus || !profile.linesFromAnalog;
    if (!lineBox.hidden) threshold.show(Math.round((lineChannel().threshold ?? middleOf(s.logicBit)) / thresholdStep(lineChannel())));
    voltsDiv.show(c.voltsDiv);
    offsetRange.max = offsetSpan(c.voltsDiv);
    offsetRange.min = -offsetRange.max;
    offset.show(c.offset);
    middleVolts.show(-c.offset / UNITS_PER_DIV * perDiv(c));
    coupling.show(c.coupling);
    probe.show(c.probe);
    smoothing.show(c.smoothing);
    beam.show();
    bigDigits.checked = voltmeter.big(s.active);
    bigDigits.disabled = !voltmeter.enabled;
    timeDiv.show(s.timeDiv);
    // the knob shows its turn over the screen and takes a step past either end of it, where the instrument goes there
    positionRange.min = Math.max(FIRST_COLUMN, Math.min(0, s.position - 1));
    positionRange.max = Math.min(LAST_COLUMN, Math.max(COLUMNS - 1, s.position + 1));
    position.show(s.position);
    delay.show(delayOf(s.position));
    acquire.show(s.acquire);
    acquire.el.hidden = !s.inputs || profile.acquires.length < 2;
    showBoost();
    showSources();
    levelBox.hidden = middle.hidden = s.digital || external();
    edge.show(s.edge);
    edge.el.hidden = !s.digital && !!device.noSlope;
    triggerNote.hidden = !device.triggerNote;
    triggerNote.textContent = device.triggerNote ? t(device.triggerNote) : "";
    mode.show(s.triggerMode);
    kind.show(s.triggerType);
    kind.el.hidden = profile.trigger_types.length < 2 || external(); // that input has one kind
    const [low, high] = panel.levelSpan(), tenth = tenfold(s.channel[s.source]);
    levelRange.min = Math.floor(low * tenth / levelUnit());
    levelRange.max = Math.ceil(high * tenth / levelUnit());
    level.show(Math.round(levelTip() / levelUnit()));
    const on = running();
    run.classList.toggle("on", !!on);
    run.classList.toggle("halted", on === false);
    const sign = on === false ? "stop" : "run";
    if (run.dataset.sign !== sign) { run.dataset.sign = sign; run.querySelector(".icon")!.replaceWith(icon(sign)); }
    fitGenerators();
    for (const g of generators) g.show();
    showWiring();
    service.refresh();
    security?.refresh();
    sequences.refresh();
    captureHistory.refresh();
    masks.refresh();
    const mask = device.service?.mask;
    maskFold.hidden = !mask?.told();
    // over the live captures: a file and the record memory have other columns
    screen.setMask(mask?.told() && !fileShown && !held?.raw.captures ? [mask.limits(0), mask.limits(1)] : []);
    infoText.textContent = device.connected && device.firmware ? [`${t("Firmware")} ${device.firmware}`, ...device.info().map(t)].join(" · ") : "";
    streamView?.rescale();
    screen.setView({
        timeDiv: s.timeDiv, triggerPosition: s.position, inputs: s.inputs, lines: s.lines,
        channels: s.channel.map(c => ({ perDiv: perDiv(c), offset: c.offset })),
        focus: chosen, level: levelTip(), source: s.source, digital: s.digital, external: external(), edge: s.edge, logicBit: s.logicBit,
        thresholds: device.triggerBand?.(s)?.map(v => v * tenfold(s.channel[s.source])) as [number, number] | undefined,
        noSlope: !s.digital && device.noSlope,
        running: device.connected ? device.running : false,
    });
    showMeasurements();
    showBadges();
}

// a phone must not fall asleep over a running oscilloscope
type WakeLock = { request(type: "screen"): Promise<unknown> };
function stayAwake(): void { void (navigator as unknown as { wakeLock?: WakeLock }).wakeLock?.request("screen").catch(() => { }); }
document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible" && device.connected) stayAwake(); });

function showLink(up: boolean): void {
    // the port is not yet the instrument: its name is shown once it has answered
    status.textContent = t(up ? "Connecting…" : redial ? "Reconnecting…" : "Not connected");
    status.classList.remove("on");
    offButton.hidden = !up && !redial; // it also gives up reconnecting
    usbButton.hidden = demoButton.hidden = up;
    demoFold.hidden = !up || device instanceof DemoDevice;
    gatewayButton.hidden = up || noGateway;
    document.body.classList.toggle("offline", !up);
}

/** The instrument has told all of itself: from here on it is set as the panel stands. */
let ready = false;
/** Captures are not subscribed to yet: that would start an instrument that was found stopped ( Device.framesStart ). */
let framesDue = false;
/** This page has asked for the stream of this link: only then is it the page's to end. */
let streamAsked = false;

function bind(d: Device): void {
    d.on("link", up => {
        ready = framesDue = streamAsked = false;
        zoneTool.reset();
        meet(up && through);
        if (!up && d === device) later();
        if (!up) { mark(""); endSink(); probing.stop(false); said.textContent = ""; voltmeter.clear(); battery.hidden = true; }
        clearTimeout(toldBy);
        arrived = false;
        offerUpdate(); // no link, no question: the panel that waits is asked about again
        showLink(up);
        if (up) {
            stayAwake();
            fileShown = false;
            // through a gateway another viewer may be taking a stream or recording: what runs is left running
            d.subscribe(through ? { settings: true } : { settings: true, frames: false, stream_hz: 0 });
        }
        refresh();
    });
    d.on("failure", text => { if (!redialDelay) toast(t(text), true); }); // the retries are silent
    d.on("ready", () => {
        redialDelay = 0; // the instrument answers: the next loss is dialed again at once
        status.textContent = profile.instrument.INSTRUMENT;
        status.classList.add("on");
        ready = true;
        screen.zooms.forget();
        afterglow.clear();
        // the stored panel goes into an instrument nobody else uses; one that others may use is shown as it stands, and
        // the person is asked
        const own = panel.arrive(load("Panel", HERE) !== undefined, through), stands = d.running !== false;
        arrived = true;
        if (panel.asking) {
            card.explain(d.standing, through);
            clearTimeout(toldBy);
            toldBy = window.setTimeout(() => { if (panel.asking?.length === 0) panel.keep(); }, TOLD_MS);
        }
        offerUpdate();
        // ( a stream through a gateway may take the captures of another viewer away: it is asked for by the user )
        if (rolling() && (own || !through && stands)) startStream();
        else if (own || stands || !d.framesStart) d.subscribe({ frames: true });
        else framesDue = true;
        if (d.running === false) mark("stop"); // it stood stopped and was left so
        refresh();
    });
    d.on("panel", told => {
        if (d !== device) return;
        const s = set(), { inputs, lines } = s;
        panel.take(told);
        inputsTurned(inputs, lines);
        remember();
        offerUpdate();
        calm.drop();
        reshow();
        refresh();
    });
    d.on("state", () => {
        if (ready && framesDue && d.running) { framesDue = false; d.subscribe({ frames: true }); } // it was started
        zoneTool.state(d.running);
        if (ready) {
            if (d.phase === "cal") mark("cal");
            else if (rolling()) mark(d.stream_hz ? "roll" : "stop");
            else if (d.running === false) mark(zoneTool.waiting ? "wait" : "stop");
            else if (d.phase) mark(d.phase); // armed: no capture comes to say so
        }
        refresh();
    });
    d.on("cut", c => { if (d === device) screen.zooms.cut(c); });
    d.on("frame", raw => {
        const mine = set();
        if (!ready || pinned || rolling() || !fits(raw) && !kept()) return;
        if (fileShown && !d.running) return;
        d.unmerged = zoneTool.judging && !screenHost.hidden; // zones judge records one by one
        // what watches the signal takes every capture as it comes: the screen is not drawn in a tab that is hidden.
        // Whoever waits for a capture may hold on to it: what is made for them has arrays of its own
        const waited = waiting.length > 0 || listening.length > 0;
        const f = convert(raw, waited ? undefined : freeSet(), mine.channel), line = capture(f, waited ? undefined : lineRoom, mine);
        // a slow capture shows what there is while it gathers: whoever measures is given whole ones
        const whole = raw.triggered || samplesOf(f) >= 0.4 * (d.record?.length ?? 0);
        // the zone trigger: a capture that does not meet the zones is seen by whoever watches the signal, and not shown
        const show = zoneTool.see(f, d.running, !!raw.captures, whole);
        if (show) {
            fileShown = false;
            d.keep(); // a knob converts this capture again, and it can be saved
            held = { raw, frame: f };
            if (whole) afterglow.take(f); // every capture that is shown, drawn or not
        }
        if (waiting.length && whole) for (const done of [...waiting]) done(f);
        if (listening.length && whole) for (const done of [...listening]) done(line);
        if (line) { probing.see(line); if (!line.logic) observe(line.samples); } // the watchdog and the recorder are of volts
        if (!show) {
            if (zoneTool.waiting && !sink) mark("wait");
            return;
        }
        if (!drawing) drawSoon();
        if (!sink) mark(d.running === false ? "stop" : raw.triggered ? "trig" : "wait"); // not by a capture on its way while words are caught
        age(samplesOf(f) / f.rate);
    });
    d.on("stream", s => {
        if (ofFile) return;
        stream = s;
        if (sink) {
            if (s.rate_hz) sink.flowing = true;
            else if (sink.flowing) endSink();
            return;
        }
        if (!rolling() || !s.rate_hz) { if (rolling()) mark("stop"); return; }
        streamView?.start(s, startOf(s));
        mark("roll");
    });
    d.on("piece", (piece, first) => {
        if (ofFile || !stream?.rate_hz) return;
        const drawn = !sink && rolling() ? piecesOf(piece) : undefined;
        const line = lineNow(piece, drawn);
        if (sink) { if (sink.flowing && line) sink.to.samples(line[0], line[1]); }
        else if (drawn) streamView?.add(first, drawn, piece.logic, piece);
        if (line && stream.inputs.length) observe(line[0]); // of digital lines alone there are no volts to watch
    });
    d.on("lost", (count, first) => { if (sink) sink.to.lost(count); else if (!ofFile) streamView?.lost(first, count); });
    d.on("health", health => {
        // an instrument tells the charge, its voltage or both; a field it did not set must not be read
        const { get, hasValue } = Viewer.Health;
        const percent = hasValue.battery_percent(health) ? get.battery_percent(health) : undefined;
        battery.hidden = percent === undefined && !hasValue.battery_mv(health);
        battery.classList.toggle("volts", percent === undefined); // no bar without a percent
        battery.classList.toggle("low", percent !== undefined && percent < 20);
        if (battery.hidden) return;
        if (percent !== undefined) charge.style.width = `${percent}%`;
        chargeText.textContent = percent === undefined ? `${(get.battery_mv(health) / 1000).toFixed(2)} V` : `${percent} %`;
    });
    d.on("meter", r => meterSheet?.meter(r));
    d.on("counter", r => meterSheet?.counter(r));
    d.on("problem", text => toast(t(text), true));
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
        if (redial !== once || device.connected) return;
        later();
        showLink(false);
    };
    drop(once);
    offButton.hidden = false;
    await once();
}

/** Whether the instrument is on the USB cable of this computer. */
let cabled = false;

/** For a new firmware: the board is let go, and nothing dials it meanwhile. */
async function releaseCable(): Promise<void> {
    if (!cabled) return;
    drop();
    device.disconnect();
    showLink(false);
    await new Promise(r => setTimeout(r, 300)); // the port is closed behind disconnect()
}

/** The board is back on the bus some time after its boot loader started it. */
async function retakeCable(): Promise<void> {
    const usb = usbOf(), line = serialOf();
    for (let i = 0; i < 40; i++) {
        await new Promise(r => setTimeout(r, 250));
        if (usb ? await knownUsb(usb) : line && await serial.known(line.usb)) return connectUsb(false);
    }
}

function use(next: Device): void {
    sessionStorage.removeItem(BY_GATEWAY);
    drop();
    device.disconnect();
    cabled = false;
    through = false;
    meet(false);
    device = next;
    held = undefined;
    bind(device);
}

/** The cable of the screen's instrument: a USB device of its own, or a serial port. */
/** Set over a change of the screen: the instrument was chosen in the browser's USB window. */
const BY_CABLE = "adhocscope.cable";

async function connectUsb(ask: boolean): Promise<void> {
    const usb = usbOf(), line = serialOf();
    if (!usb && !line) { if (ask) toast(t("This instrument has no USB cable in the browser: use the gateway"), true); return; }
    if (usb ? !usbKind() : !serial.available()) { if (ask) toast(t(usb ? "This browser has no WebUSB: use Chrome or Edge" : "This browser has no Web Serial: use Chrome or Edge"), true); return; }
    try {
        if (ask && usb) { // every board that is plugged in is offered, not only the one of this screen
            const chosen = await pickUsb(usbBoards);
            const link = usbBoards.find(b => b.vendorId === chosen.vendorId && b.productId === chosen.productId)?.link;
            if (link !== undefined && link !== current) {
                sessionStorage.setItem(BY_CABLE, "1"); // the screen of that board comes, and takes it over the cable
                switchTo(link);
                return;
            }
        }
        else if (ask) await serial.pick(line!.usb);
        else if (!(usb ? await knownUsb(usb) : await serial.known(line!.usb))) return;
    } catch (e) {
        // NotFoundError: the list was closed - or this browser shows none and says the same at once, which must not be silent
        if ((e as Error).name !== "NotFoundError") toast((e as Error).message, true);
        else if (ask) toast(t("No device was chosen. If no list appeared, open the page in Chrome or Edge, or use the gateway"), true);
        return;
    }
    use(create());
    cabled = true;
    await dial(async () => {
        const port = usb ? await knownUsb(usb) : await serial.serialPort(line!.baudRate, line!.usb);
        if (!port) return; // unplugged, or restarting
        await device.connect(sniffing(port));
    });
}

function startDemo(signal?: string, from?: Parameters<Demoing["start"]>[2]): void {
    const next = new DemoDevice(profile, first);
    use(next);
    demoing.start(next, signal, from);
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
        Escape: () => { if (zoneTool.leave() || screen.zooms.leaveFull()) return; if (!session.el.hidden) session.close(); else if (menu) close(); else if (xy.on) chooseView(0); else document.body.classList.remove("wide"); },
        s: () => saveCapture(),
        c: () => cursorButton.click(),
        f: () => spectrumButton.click(),
        z: () => zoomKey.click(),
    };
    const act = actions[e.key];
    if (act && !(e.key === " " && target.matches("button"))) { e.preventDefault(); act(); }
});

// ------------------------------------------------------------------------------------------- the page

document.body.classList.add("offline");
document.body.dataset.menu = "";
document.body.append(header, h("main", {}, screenHost, xy.el, streamHost, spectrumHost, lab.el, hint, session.el), drawer.handle, badges, actions, deck, hints.el, toasts);
loupe(document.body, at => screen.probe(at));
matchMedia("(prefers-color-scheme: light)").addEventListener("change", () => { screen.resize(); streamView?.resize(); refresh(); });
bind(device);
refresh();
// what was shown is shown again
if (viewKept) {
    const { spectrum, cursors, shown } = viewKept;
    if (cursors) { screen.cursorPlaces = cursors; lit(cursorButton, true); }
    if (shown === Viewer.Viewer_.Shown.XY) chooseView(2);
    else if (shown === Viewer.Viewer_.Shown.Stream && profile.instrument.MAX_STREAM_HZ) chooseView(1);
    if (spectrum) spectrumButton.click();
}
restoreZoom();
// where the "Open AI settings" of an instrument's own page leads: to the card of the AI
if (location.hash === "#ai") { history.replaceState(history.state, "", location.pathname + location.search); showAi(); }
// a browser opens a window only at a press of the user
if (screen.zooms.waiting) toast(t("Zoom windows are closed: press Zoom or a numbered tag to open them"));
// the zoom windows float over the page: they stand aside while a long file or a report covers the screen
new MutationObserver(() => screen.zooms.show(session.el.hidden && !screenHost.hidden)).observe(session.el, { attributes: true, attributeFilter: ["hidden"] });

void carried().then(file => {
    if (file) openData(file); // a file of this instrument the screen was switched for
    if (location.search.includes("demo")) startDemo();
    else if (location.protocol === "content:") appDialog.show(); // no cable from here
    else if (sessionStorage.getItem(BY_CABLE)) { sessionStorage.removeItem(BY_CABLE); void connectUsb(false); }
    else if (sessionStorage.getItem(BY_GATEWAY) ?? ownGateway()) void connectGateway((sessionStorage.getItem(BY_GATEWAY) ?? ownGateway())!);
    else if (!file) void connectUsb(false); // a board the user has allowed before
});
