// The page: the panel of the instrument and what it shows. The measuring is in ../core.
// The shell ( keys, sheets, badges, languages, voice, hints ) is that of the viewer of the DSO-510.

import { calibrateJoined, calibrateOpen } from "../core/calibrate.ts";
import { identify } from "../core/identify.ts";
import type { Found } from "../core/semi.ts";
import { Cancelled, Link, type Counter } from "../core/link.ts";
import { Meter } from "../core/meter.ts";
import { capacitance, esr, inductance, resistance } from "../core/passive.ts";
import { probe } from "../core/format.ts";
import { known, pick, kind } from "../core/usb.web.ts";
import { AppDialog, fromServer } from "./app.ts";
import { Hints, type Places } from "./hints.ts";
import { icon, type IconName } from "./icons.ts";
import { alike, deviation, load, save, type Measured, type Reference, type What } from "./reference.ts";
import { answer, amount, quantity } from "./speak.ts";
import { VOICE } from "./lang/index.ts";
import { chooseUi, h, holdButton, key, languageSelect, lit, segmented, sheet, t, tx, uiChosen, uiLang, write } from "./ui.ts";
import { card, CounterView, dutyText, frequencyText, measured, NAMES, valueOf } from "./view.ts";
import { Speech, VoiceControl, type Acts } from "./voice.ts";

const link = new Link();
const meter = new Meter(link);
const speech = new Speech();

// ------------------------------------------------------------------------------------------- what is going on

let busy = false, measuring = false;          // measuring: Stop has something to stop
let view: "none" | "part" | "measure" | "counter" = "none";
let found: Found[] | undefined;
let last: Measured | undefined;                     // the measurement on the screen
let asked: { what: What; a: number; b: number } = { what: "r", a: 0, b: 1 };
let reference: Reference | undefined = load(), comparing = false;
let counting = false, reading: Counter | undefined;

// ------------------------------------------------------------------------------------------- toasts

const toasts = h("div", { class: "toasts" });
function toast(text: string, bad = false): void {
    const el = h("div", { class: bad ? "toast bad" : "toast", textContent: text });
    el.setAttribute("role", "status");
    toasts.append(el);
    setTimeout(() => el.remove(), bad ? 8000 : 4000);
}

// ------------------------------------------------------------------------------------------- the deck and its sheets

// One sheet at a time. On a wide window the front panel ( between probes, counter ) is what shows while no other
// sheet is open; on a phone a sheet opens over the lower part of the page.
let menu = "";
const menuKeys: Record<string, HTMLElement[]> = {};
const opensMenu = (name: string, el: HTMLElement) => { (menuKeys[name] ??= []).push(el); return el; };

function open(name: string): void {
    menu = menu === name ? "" : name;
    document.body.dataset.menu = menu;
    for (const [key_, list] of Object.entries(menuKeys)) for (const el of list) el.classList.toggle("open", key_ === menu);
}
const close = () => open(menu);
const show = (name: string) => { if (menu !== name) open(name); };
const opener = (name: string, symbol: IconName, title: string, caption?: string) => opensMenu(name, key(symbol, title, () => open(name), caption)) as HTMLButtonElement;

// ------------------------------------------------------------------------------------------- the top line

const status = h("span", { class: "status", textContent: t("Not connected") });
status.setAttribute("aria-live", "polite");
function state(text: string, cls: "" | "on" | "bad" = "", more = ""): void {
    status.textContent = text;
    if (more) status.append(h("span", { class: "more", textContent: more }));   // a narrow screen has it on a badge
    status.title = status.textContent ?? text;
    status.className = "status " + cls;
}

const usbKey = key("usb", t("Connect"), () => link.connected ? void link.disconnect() : void connect(true), "USB", "connect");
const fullKey = key("full", t("Full screen"), () => {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void document.documentElement.requestFullscreen().catch(() => { });
});
fullKey.hidden = !document.fullscreenEnabled;
// on a phone the screen alone has a key, and a key back
const screenKey = key("screen", t("Screen only"), () => document.body.classList.add("wide"), undefined, "touch-only");
const narrowKey = key("close", t("Close"), () => document.body.classList.remove("wide"), undefined, "wide-exit");

// ------------------------------------------------------------------------------------------- the keys of the front panel

/** A key that asks the instrument: quiet while there is none, or while it is busy. */
const device = <E extends HTMLButtonElement>(b: E): E => { b.classList.add("device"); return b; };

const identifyKey = device(key("identify", t("Identify the part"), () => void look(), t("Identify"), "run"));
const stopKey = key("stop", t("Stop"), () => stop(), t("Stop"), "halt");

const actions = h("nav", { class: "actions" },
    h("div", { class: "drive" }, identifyKey, stopKey),
    h("div", { class: "tools" },
        opener("measure", "measure", t("Between probes")),
        opener("counter", "counter", t("Frequency counter")),
        opener("reference", "reference", t("Reference part")),
        opener("calibration", "calibration", t("Calibration")),
        opener("voice", "mic", t("Voice control")),
        opener("system", "system", t("Instrument"))),
    narrowKey);

// ------------------------------------------------------------------------------------------- between two probes

const PAIRS: [number, number][] = [[0, 1], [0, 2], [1, 2]];
let pair = 0;
const pairKeys = segmented(PAIRS.map(([a, b]) => `${probe(a)} – ${probe(b)}`), i => choosePair(i));
pairKeys.el.setAttribute("aria-label", t("Probes"));
pairKeys.show(pair);
function choosePair(i: number): void {
    pair = i;
    pairKeys.show(i);
    if (busy) return;
    const [a, b] = PAIRS[i];
    asked = { ...asked, a, b };
    if (view === "measure") render();
}

const measureKeys = {
    r: device(key("resistance", t("Resistance"), () => void measure("r"), t("Resistance"), "wide-key")),
    c: device(key("capacitance", t("Capacitance and ESR"), () => void measure("c"), t("Capacitance and ESR"), "wide-key")),
    l: device(key("inductance", t("Inductance"), () => void measure("l"), t("Inductance"), "wide-key")),
};
const repeatBox = h("input", { type: "checkbox", onchange: () => enable() });
const repeatLabel = h("label", { class: "check" }, repeatBox, h("span", { textContent: t("repeat") }));

const measureSheet = sheet("measure", "measure", t("Between probes"), close,
    pairKeys.el, h("div", { class: "pad" }, measureKeys.r, measureKeys.c, measureKeys.l), repeatLabel);
measureSheet.classList.add("front");

// ------------------------------------------------------------------------------------------- the frequency counter

const counterKey = device(key("counter", t("Turn on"), () => void count(!counting), t("Turn on")));
const counterFrequency = h("p", { class: "actual" }), counterDuty = h("p", { class: "note" });
const counterSheet = sheet("counter", "counter", t("Frequency counter"), close,
    h("div", { class: "split" }, h("div", { class: "sets" }, h("p", { class: "note", textContent: `${t("input PA0")}` }), counterFrequency, counterDuty),
        h("div", { class: "acts" }, counterKey)));
counterSheet.classList.add("front");
const counterView = new CounterView();

// ------------------------------------------------------------------------------------------- the reference part

const recordKey = key("record", t("Remember"), () => remember(), t("Remember"), "record");
const compareKey = key("compare", t("Compare"), () => compare(), t("Compare"));
const forgetKey = key("trash", t("Forget"), () => forget(), t("Forget"));
const referenceText = h("p", { class: "verdict" });
const referenceSheet = sheet("reference", "reference", t("Reference part"), close,
    referenceText, h("div", { class: "keys" }, recordKey, compareKey, forgetKey));

function referenceName(): string {
    if (reference?.found) return reference.found.map(f => tx.title(f)).join(", ");
    const m = reference?.measured;
    return m ? `${t(NAMES[m.what])} ${probe(m.a)} – ${probe(m.b)}: ${valueOf(m)}` : "";
}

function remember(): boolean {
    if (view === "part" && found && found[0]?.kind !== "none") reference = { found };
    else if (view === "measure" && last) reference = { measured: last };
    else { toast(t("Nothing to remember"), true); return false; }
    save(reference);
    render();
    toast(`${t("Reference part")}: ${referenceName()}`);
    return true;
}

function compare(on = !comparing): void {
    if (!reference) { toast(t("No reference yet"), true); return; }
    comparing = on;
    render();
}

function forget(): void {
    reference = undefined;
    comparing = false;
    save(undefined);
    render();
}

/** The outcome of the comparison, said. */
function verdict(): string {
    const words = VOICE[speech.lang].words;
    if (view === "part" && found && reference?.found) {
        const same = found.length === reference.found.length && found.every((f, i) => alike(f, reference!.found![i]));
        return same ? words.same : words.differs;
    }
    const m = reference?.measured;
    if (view === "measure" && last && m && m.what === last.what) {
        const d = deviation(last.value, m.value);
        return d === undefined ? words.differs : `${words.deviation} ${amount(Math.round(d * 10) / 10, "percent", speech.lang)}`;
    }
    return words.differs;
}

// ------------------------------------------------------------------------------------------- calibration

const calibrationText = h("p", { class: "verdict" });
calibrationText.setAttribute("aria-live", "polite");
const step = (number: string, what: string, b: HTMLButtonElement) => h("div", { class: "step" }, h("b", { textContent: number }), h("span", { textContent: what }), b);
const calibrationSheet = sheet("calibration", "calibration", t("Calibration"), close,
    step("1", t("Join the three probes."), device(key("calibration", t("Calibrate joined"), () => void calibrate(calibrateJoined), t("Calibrate joined"), "wide-key"))),
    step("2", t("Take everything off the probes."), device(key("calibration", t("Calibrate empty"), () => void calibrate(calibrateOpen), t("Calibrate empty"), "wide-key"))),
    calibrationText);

const calibrated = () => t(meter.calibrated ? "Calibration is stored in the instrument" : "No calibration: nominal values");

const calibrate = (run: typeof calibrateOpen) => act(async () => {
    measuring = true;
    enable();
    await run(meter, what => write(calibrationText, `${t("Measuring")}: ${tx.doing(what)}…`));
    write(calibrationText, t("Calibration is stored in the instrument"));
    showBadges();
}, text => write(calibrationText, text));

// ------------------------------------------------------------------------------------------- the instrument itself

const infoText = h("p", { class: "note info", textContent: "—" });
const appDialog = new AppDialog(toast);
const appKey = key("download", t("Save this page as an app"), () => void appDialog.save(toast).catch(e => toast((e as Error).message, true)), t("Save this page as an app"), "wide-key");
const interfaceSelect = languageSelect(uiChosen(), chooseUi, t("Interface language"));

// ------------------------------------------------------------------------------------------- the voice

const acts: Acts = {
    identify: () => { if (ready()) void look(true); },
    what: () => found && view === "part" ? answer(found, speech.lang) : view === "measure" && last ? spokenMeasure(last) : view === "counter" ? spokenCounter() : VOICE[speech.lang].words.none,
    stop: () => stop(),
    resistance: () => { if (ready()) void measure("r", true); },
    capacitance: () => { if (ready()) void measure("c", true); },
    inductance: () => { if (ready()) void measure("l", true); },
    pair12: () => choosePair(0),
    pair13: () => choosePair(1),
    pair23: () => choosePair(2),
    repeat: () => { repeatBox.checked = true; enable(); if (ready() && view === "measure") void measure(asked.what); },
    counterOn: () => { if (ready()) void count(true); },
    counterOff: () => { if (ready()) void count(false); },
    frequency: () => {
        if (counting || !ready()) return spokenCounter();
        // asked of a counter that is off: it is turned on and answers after the first gate
        void count(true).then(() => setTimeout(() => { const text = spokenCounter(); toast(text); speech.say(text); }, 600));
    },
    record: () => { show("reference"); remember(); },
    compare: () => { if (!reference) { compare(); return; } compare(true); return verdict(); },
};

/** Whether the instrument can be asked now; otherwise it is said why not. */
function ready(): boolean {
    if (!link.connected) toast(t("Not connected"), true);
    else if (busy) toast(t("the tester is busy"), true);
    else return true;
    return false;
}

function spokenMeasure(m: Measured): string {
    const words = VOICE[speech.lang].words;
    if (m.what === "r") return Number.isFinite(m.value) ? quantity({ x: m.value, unit: "ohm", digits: 4 }, speech.lang) : words.open;
    if (m.what === "l") return m.value ? quantity({ x: m.value, unit: "H" }, speech.lang) : words.noCoil;
    return quantity({ x: m.value, unit: "F" }, speech.lang)
        + (m.esr !== undefined ? `${VOICE[speech.lang].comma}ESR ${quantity({ x: m.esr, unit: "ohm", digits: 2 }, speech.lang)}` : "");
}

function spokenCounter(): string {
    const words = VOICE[speech.lang].words, r = reading;
    if (!counting || !r?.periods) return words.silent;
    const hz = quantity({ x: r.periods * r.timer_hz / r.span_ticks, unit: "Hz", digits: 4 }, speech.lang);
    return r.cycle_ticks ? `${hz}${VOICE[speech.lang].comma}${words.duty} ${amount(Math.round(100 * r.high_ticks / r.cycle_ticks), "percent", speech.lang)}` : hz;
}

const voice: VoiceControl = new VoiceControl(speech, acts, () => show("voice"), toast);

/** Where each command is told: at its control, or else at what opens the sheet the control is in. */
function places(): Places {
    const at = (name: string) => menuKeys[name] ?? [];
    const between = at("measure"), counter_ = [...at("counter"), counterBadge], reference_ = at("reference"), mic = [voice.key, voice.startKey, ...at("voice")];
    return {
        identify: [identifyKey], what: [screen], stop: [stopKey],
        resistance: [measureKeys.r, ...between], capacitance: [measureKeys.c, ...between], inductance: [measureKeys.l, ...between],
        pair12: [pairKeys.buttons[0], ...between], pair13: [pairKeys.buttons[1], ...between], pair23: [pairKeys.buttons[2], ...between],
        repeat: [repeatLabel, ...between],
        counterOn: [counterKey, ...counter_], counterOff: [counterKey, ...counter_], frequency: [counterBadge, screen],
        record: [recordKey, ...reference_], compare: [compareKey, ...reference_],
        help: mic, hintsOn: mic, hintsOff: mic, quiet: mic, aloud: mic, micOff: mic,
    };
}
const hints: Hints = new Hints(speech, places, on => { lit(hintsKey, on); if (on && menu) close(); }); // the controls are what is to be seen
const hintsKey = key("hints", t("Hints on the controls"), () => hints.show(!hints.on), t("Hints"));
voice.hints = on => hints.show(on);
for (const mic of [voice.key, voice.startKey]) hints.peekAt(mic);

const voiceSheet = sheet("voice", "mic", t("Voice control"), close, h("div", { class: "keys end" }, hintsKey), ...voice.content);

const systemSheet = sheet("system", "system", t("Instrument"), close,
    infoText,
    h("div", { class: "keys" },
        device(holdButton("reset", t("Restart"), () => link.restart(), t("Restart"))),
        device(holdButton("chip", t("Bootloader (DFU)"), () => link.bootloader(), t("Bootloader (DFU)")))),
    h("div", { class: "languages" },
        h("label", {}, h("span", { textContent: t("Interface language") }), interfaceSelect),
        h("label", {}, h("span", { textContent: t("Voice language") }), voice.picker())),
    fromServer() && h("div", { class: "keys" }, appKey));

const deck = h("aside", { class: "deck" }, measureSheet, counterSheet, referenceSheet, calibrationSheet, voiceSheet, systemSheet);

const header = h("header", {},
    usbKey, h("h1", { textContent: t("Component tester") }), status, h("span", { class: "gap" }), voice.key, screenKey, fullKey);

// ------------------------------------------------------------------------------------------- the screen

const progress = h("p", { class: "progress" });
progress.setAttribute("aria-live", "polite");
const stage = h("div", { class: "stage" });
const screen = h("div", { class: "screen" }, progress, stage);
const connectHint = key("usb", t("Connect"), () => void connect(true), "USB");
const identifyHint = device(key("identify", t("Identify the part"), () => void look(), t("Identify the part")));

function render(): void {
    if (view === "part" && found) stage.replaceChildren(...found.map((f, i) => card(f, comparing ? reference?.found?.[i] ?? reference?.found?.[0] : undefined)));
    else if (view === "part") stage.replaceChildren();
    else if (view === "measure") stage.replaceChildren(measured(last, asked.what, asked.a, asked.b, comparing ? reference?.measured : undefined));
    else if (view === "counter") { counterView.show(reading); stage.replaceChildren(counterView.el); }
    else stage.replaceChildren(h("div", { class: "hint" }, link.connected ? identifyHint : connectHint));
    referenceText.textContent = referenceName() || t("No reference yet");
    lit(compareKey, comparing);
    forgetKey.disabled = compareKey.disabled = !reference;
    showBadges();
    enable();
}

// ------------------------------------------------------------------------------------------- the badges under the screen

function badge(cls: string, symbol: IconName, name: string, act_: () => void) {
    const value = h("strong", { textContent: "—" }), label = h("small", { textContent: name });
    const el = h("button", { type: "button", class: "badge " + cls, onclick: act_ }, h("b", {}, icon(symbol) as unknown as Node), value, label);
    return { el, show: (text: string, note = name) => { write(value, text); write(label, note); } };
}
const supply = badge("supply", "supply", t("supply"), () => show("system"));
const calibrationBadge = badge("calibration", "calibration", t("Calibration"), () => show("calibration"));
const counterBadgeParts = badge("counter", "counter", "PA0", () => show("counter"));
const counterBadge = counterBadgeParts.el;
const referenceBadge = badge("reference", "reference", t("Reference part"), () => show("reference"));
const badges = h("div", { class: "badges" }, supply.el, calibrationBadge.el, counterBadge, referenceBadge.el);

function showBadges(): void {
    const info = link.connected ? link.info : undefined;
    supply.show(info ? tx.fixed(info.vdda_mv / 1000, 2, "V") : "—");
    calibrationBadge.show(!link.connected ? "—" : meter.calibrated ? "✓" : t("nom."));
    calibrationBadge.el.title = link.connected ? calibrated() : t("Calibration");
    counterBadgeParts.show(counting ? frequencyText(reading) : "—", counting && reading?.periods && reading.cycle_ticks ? dutyText(reading) : "PA0");
    referenceBadge.show(reference?.found ? tx.title(reference.found[0]) : reference?.measured ? valueOf(reference.measured) : "—");
}

// ------------------------------------------------------------------------------------------- doing

function enable(): void {
    for (const b of document.querySelectorAll<HTMLButtonElement>("button.device")) b.disabled = !link.connected || busy;
    stopKey.disabled = !measuring;
}

/** One thing at a time: the others wait for their keys. */
async function act(job: () => Promise<void>, failed: (text: string) => void = text => write(progress, text)): Promise<void> {
    if (busy || !link.connected) return;
    busy = true;
    enable();
    try {
        await job();
    } catch (e) {
        const text = tx.error(e as Error);
        failed(text);
        if (!(e instanceof Cancelled)) toast(text, true); // Stop was asked for
    } finally {
        busy = false;
        measuring = false;
        enable();
    }
}

/** Ends the measurement under way: the instrument stops and discharges the probes. */
function stop(): void {
    repeatBox.checked = false;
    if (measuring) link.cancel().catch(e => toast(tx.error(e as Error), true));
    enable();
}

function look(aloud = false): Promise<void> {
    return act(async () => {
        found = undefined;
        view = "part";
        measuring = true;
        render();
        const started = performance.now();
        try {
            found = await identify(meter, (what, a, b) => write(progress, tx.doing(what, a, b) + "…"));
        } catch (e) {
            view = "none";
            render();
            throw e;
        }
        render();
        write(progress, tx.fixed((performance.now() - started) / 1000, 1, "s"));
        if (aloud || voice.listening) speech.say(answer(found, speech.lang));
    });
}

async function one(what: What, a: number, b: number): Promise<Measured> {
    if (what === "r") return { what, a, b, value: await resistance(meter, a, b) };
    if (what === "l") return { what, a, b, value: await inductance(meter, a, b) };
    const c = await capacitance(meter, a, b);
    return { what, a, b, value: c.farads, esr: c.farads > 0.5e-6 ? await esr(meter, a, b) : undefined };
}

function measure(what: What, aloud = false): Promise<void> {
    return act(async () => {
        const [a, b] = PAIRS[pair];
        asked = { what, a, b };
        view = "measure";
        measuring = true;
        render();
        write(progress, "");
        do {
            last = await one(what, a, b);
            if (view === "measure") render(); // the counter may have been asked for meanwhile
            if (aloud) { speech.say(spokenMeasure(last)); aloud = false; }
            if (!repeatBox.checked) break;
            await new Promise(r => setTimeout(r, 100));
        } while (repeatBox.checked && link.connected);
    });
}

function showCounter(): void {
    write(counterFrequency, counting ? frequencyText(reading) : "");
    write(counterDuty, counting ? dutyText(reading) : "");
    counterKey.querySelector("span")!.textContent = t(counting ? "Turn off" : "Turn on");
    counterKey.title = t(counting ? "Turn off" : "Turn on");
    counterKey.setAttribute("aria-label", counterKey.title);
    lit(counterKey, counting);
    showBadges();
}

function count(on: boolean): Promise<void> {
    return act(async () => {
        await link.counter(on, 200);
        counting = on;
        reading = undefined;
        showCounter();
        if (on) view = "counter";
        else if (view === "counter") view = found ? "part" : "none";
        write(progress, "");
        render();
    });
}

// a phone must not fall asleep over a connected instrument
type WakeLock = { request(type: "screen"): Promise<unknown> };
function stayAwake(): void { void (navigator as unknown as { wakeLock?: WakeLock }).wakeLock?.request("screen").catch(() => { }); }
document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible" && link.connected) stayAwake(); });

async function connect(ask: boolean): Promise<void> {
    if (!kind()) { state(t("This browser has no WebUSB: use Chrome or Edge"), "bad"); return; }
    try {
        let port = await known();
        if (!port && ask) { await pick(); port = await known(); }
        if (!port) return;
        state(t("Connecting…"));
        await link.connect(port);
        const i = link.info!;
        state(t("connected"), "on", `, ${t("supply")} ${tx.fixed(i.vdda_mv / 1000, 2, "V")}`);
        write(infoText, `${t("Firmware")} ${i.major}.${i.minor}.${i.patch} · ${t("Number")} ${i.uid} · ${t("Crystal")} ${i.hse_hz ? tx.quantity({ x: i.hse_hz, unit: "Hz" }) : t("not found")}`);
        write(calibrationText, calibrated());
        stayAwake();
    } catch (e) {
        if ((e as Error).name !== "NotFoundError") state(tx.error(e as Error), "bad"); // NotFoundError: the list was closed
        else if (!link.connected) state(t("Not connected"));
    }
    render();
}

link.onLink = up => {
    if (!up) {
        counting = false;
        reading = undefined;
        showCounter();
        if (view === "counter") view = "none";
        if (!status.classList.contains("bad")) state(t("Not connected"));
    }
    usbKey.title = t(up ? "Disconnect" : "Connect");
    usbKey.setAttribute("aria-label", usbKey.title);
    lit(usbKey, up);
    document.body.classList.toggle("offline", !up);
    render();
};
link.onFailure = why => { state(tx.error(why), "bad"); toast(tx.error(why), true); };
link.onCounter = r => {
    reading = r;
    showCounter();
    if (view === "counter") counterView.show(r);
};
link.onButton = () => void look();

// ------------------------------------------------------------------------------------------- keys of the keyboard

document.addEventListener("keydown", e => {
    const target = e.target as HTMLElement;
    if (e.ctrlKey || e.metaKey || e.altKey || appDialog.el.open || target.matches("input, select, textarea")) return;
    const keys: Record<string, () => void> = {
        " ": () => void look(),
        r: () => void measure("r"),
        c: () => void measure("c"),
        l: () => void measure("l"),
        f: () => void count(!counting),
        s: () => stop(),
        "1": () => choosePair(0),
        "2": () => choosePair(1),
        "3": () => choosePair(2),
        Escape: () => { if (hints.on) hints.show(false); else if (menu) close(); else document.body.classList.remove("wide"); },
    };
    const run = keys[e.key];
    if (run && !(e.key === " " && target.matches("button, summary"))) { e.preventDefault(); run(); }
});

// ------------------------------------------------------------------------------------------- the page

document.title = t("Component tester");
document.documentElement.lang = VOICE[uiLang].locale;
document.body.classList.add("offline");
document.body.dataset.menu = "";
document.body.append(header, h("main", {}, screen), badges, actions, deck, hints.el, toasts, appDialog.el);
showCounter();
render();
if (location.protocol === "content:") appDialog.show(); // neither the cable nor the microphone from here
else void connect(false);
