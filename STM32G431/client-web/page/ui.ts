// Words, numbers and the few controls the page is made of.

import { icon, IconName } from "./icons";
import { detected, language, LANGS, UI, VOICE, type Lang } from "../lang/index.ts";

// the language of the page: chosen by the user, else what the browser asks for
const UI_CHOICE = "g431.ui", VOICE_CHOICE = "g431.lang", CARRIED = "g431-lang";

export const kept = (name: string): string | undefined => { try { return localStorage.getItem(name) ?? undefined; } catch { return undefined; } };
export const keep = (name: string, value: string) => { try { localStorage.setItem(name, value); } catch { /* storage may be closed */ } };

/** A choice of a language: the one made here ( "" - leave it to the browser ), else the one the saved app was given. */
function choice(name: string, carried: number): Lang | undefined {
    const here = kept(name);
    const given = typeof document !== "undefined" ? document.querySelector<HTMLMetaElement>(`meta[name="${CARRIED}"]`)?.content.split(",")[carried] : undefined;
    return language(here ?? given);
}
export const uiChosen = (): Lang | undefined => choice(UI_CHOICE, 0);
export const voiceChosen = (): Lang | undefined => choice(VOICE_CHOICE, 1);
export const chooseVoice = (lang: Lang | undefined) => keep(VOICE_CHOICE, lang ?? "");
/** The page is built in one language: another one is taken by loading it again. */
export function chooseUi(lang: Lang | undefined): void {
    keep(UI_CHOICE, lang ?? "");
    location.reload();
}
/** The choices as a saved app carries them: what its own storage does not know yet. */
export const carriedChoices = (): HTMLMetaElement => h("meta", { name: CARRIED, content: `${uiChosen() ?? ""},${voiceChosen() ?? ""}` });

export const uiLang: Lang = uiChosen() ?? detected();
const WORDS = UI[uiLang];
export function t(text: string): string { return WORDS[text] ?? text; }

/** A list of the languages, each by its own name; the first line leaves the choice to the browser. */
export function languageSelect(chosen: Lang | undefined, change: (lang: Lang | undefined) => void, title: string): HTMLSelectElement {
    const select = h("select", {}, h("option", { value: "", textContent: `${t("Auto")} · ${VOICE[detected()].name}` }),
        ...LANGS.map(l => h("option", { value: l, textContent: VOICE[l].name })));
    select.value = chosen ?? "";
    select.onchange = () => change(language(select.value));
    return named(select, title);
}

/** 0.0000123 → "12.3 µs" */
export function si(value: number, unit: string, digits = 4): string {
    if (!Number.isFinite(value)) return "—";
    if (value === 0) return `0 ${unit}`;
    const a = Math.abs(+value.toPrecision(digits)); // the prefix of what is written: 999.96 is 1 k
    const [k, p] = a >= 1e6 ? [1e-6, "M"] : a >= 1e3 ? [1e-3, "k"] : a >= 1 ? [1, ""] : a >= 1e-3 ? [1e3, "m"] : a >= 1e-6 ? [1e6, "µ"] : [1e9, "n"];
    return `${+(value * k).toPrecision(digits)} ${p}${unit}`;
}

type Child = Node | string | undefined | false;
export function h<K extends keyof HTMLElementTagNameMap>(tag: K, props: Partial<HTMLElementTagNameMap[K]> & { class?: string } = {}, ...children: Child[]): HTMLElementTagNameMap[K] {
    const el = document.createElement(tag);
    for (const [k, v] of Object.entries(props)) {
        if (k === "class") el.className = v as string;
        else (el as unknown as Record<string, unknown>)[k] = v;
    }
    for (const c of children) if (c !== undefined && c !== false) el.append(c);
    return el;
}

/** A control that shows a value of the instrument: `show` sets it, a change by the user calls `change`. */
export interface Control<T> { el: HTMLElement; show(value: T): void }

/** A short buzz under the finger, where the device has one: a detent of a knob. */
export function detent(): void { navigator.vibrate?.(4); }

/** Names an element for the pointer, a long press and a screen reader: a key with a symbol has no words on it. */
export function named<E extends HTMLElement>(el: E, title: string): E {
    el.title = title;
    el.setAttribute("aria-label", title);
    return el;
}

/** A key of the panel: a symbol, under it at most a word an oscilloscope prints there. */
export function key(symbol: IconName, title: string, act?: () => void, caption?: string, cls = ""): HTMLButtonElement {
    const b = h("button", { type: "button", class: "key " + cls, onclick: act ?? null }, icon(symbol), caption !== undefined && h("span", { textContent: caption }));
    return named(b, title);
}

/** Soft keys, one of them lit. A label is a word or a symbol; a symbol has its title. */
export function segmented(labels: readonly (string | Node)[], change: (index: number) => void, titles?: readonly string[]): Control<number | undefined> {
    const buttons = labels.map((label, i) => {
        const b = h("button", { type: "button", onclick: () => { show(i); change(i); } }, label);
        return titles ? named(b, titles[i]) : b;
    });
    const el = h("div", { class: "segmented" }, ...buttons);
    const show = (value: number | undefined) => buttons.forEach((b, i) => b.classList.toggle("on", i === value));
    return { el, show };
}

export interface KnobOptions {
    min: number;
    max: number;
    format(v: number): string;
    change(v: number): void;
    /** What the knob turns, on its cap and as its name. */
    symbol: IconName;
    title: string;
    /** The knob pushed in, as on an oscilloscope: back to zero, to the middle, to 50 %. */
    push?: { title: string; act(): void };
    /** Clockwise lowers the value: a scale knob turned clockwise zooms in. */
    invert?: boolean;
    /** Degrees the finger travels around the knob for one step. */
    degrees?: number;
}

/**
 * A knob of the panel. A finger ( or the mouse ) turns it by going around it, the further from the knob the finer; it is
 * also turned by the wheel and the arrow keys, stepped by the two small keys beside it ( held: repeats ) and pushed by a tap.
 */
export function knob(o: KnobOptions): Control<number | undefined> {
    let value: number | undefined;
    const cap = h("div", { class: "dial", tabIndex: 0 }, h("i"), icon(o.symbol));
    cap.setAttribute("role", "slider");
    named(cap, o.push ? `${o.title} · ${o.push.title}` : o.title);
    const out = h("output", { textContent: "—" });
    const show = (v: number | undefined) => {
        value = v;
        out.textContent = v === undefined ? "—" : o.format(v);
        if (v !== undefined) {
            const share = (v - o.min) / (o.max - o.min);
            cap.style.setProperty("--turn", `${-135 + 270 * (o.invert ? 1 - share : share)}deg`);
        }
        cap.setAttribute("aria-valuetext", out.textContent);
    };
    const set = (v: number) => {
        v = Math.min(o.max, Math.max(o.min, v));
        if (value === undefined || v === value) return;
        show(v);
        detent();
        o.change(v);
    };
    const degrees = o.degrees ?? 15;
    let spin = 0; // how far the knurled ring is turned
    const ring = (by: number) => cap.style.setProperty("--spin", `${spin += by}deg`);
    const turn = (clockwise: number) => { if (value !== undefined) { ring(clockwise * 15); set(value + (o.invert ? -clockwise : clockwise)); } };

    const nudge = (clockwise: number) => {
        const scale = o.invert;
        const b = h("button", { type: "button", class: "nudge", tabIndex: -1 }, icon(clockwise > 0 ? "plus" : "minus"));
        named(b, `${o.title}: ${scale ? t(clockwise > 0 ? "zoom in" : "zoom out") : clockwise > 0 ? "+" : "−"}`);
        let timer: number | undefined, repeated = false;
        const stop = () => { clearTimeout(timer); timer = undefined; };
        const again = (ms: number) => { timer = window.setTimeout(() => { repeated = true; turn(clockwise); again(90); }, ms); };
        b.onpointerdown = () => { stop(); repeated = false; again(450); };
        b.onpointerup = b.onpointerleave = b.onpointercancel = stop;
        b.oncontextmenu = e => e.preventDefault(); // a long press repeats
        b.onclick = () => { if (!repeated) turn(clockwise); repeated = false; }; // on release: a swipe steps nothing
        return b;
    };

    let from: { x: number; y: number; value: number; at: number; turned: boolean; angle: number | undefined; sum: number } | undefined;
    /** Where the pointer is around the knob, clockwise in degrees; none too close to the middle, where it means nothing. */
    const angleOf = (e: PointerEvent) => {
        const r = cap.getBoundingClientRect(), x = e.clientX - r.left - r.width / 2, y = e.clientY - r.top - r.height / 2;
        return Math.hypot(x, y) < r.width / 7 ? undefined : Math.atan2(y, x) * 180 / Math.PI;
    };
    const release = () => { from = undefined; cap.classList.remove("turning"); };
    cap.onpointerdown = e => {
        e.preventDefault();
        cap.setPointerCapture(e.pointerId);
        from = value === undefined ? undefined : { x: e.clientX, y: e.clientY, value, at: e.timeStamp, turned: false, angle: angleOf(e), sum: 0 };
    };
    cap.onpointermove = e => {
        if (!from) return;
        const angle = angleOf(e);
        let by = angle === undefined || from.angle === undefined ? 0 : angle - from.angle;
        by -= 360 * Math.round(by / 360);
        from.angle = angle;
        if (Math.abs(by) >= 90) by = 0; // a jump across the middle, not a turn
        from.sum += by;
        if (Math.hypot(e.clientX - from.x, e.clientY - from.y) > 6) from.turned = true;
        if (!from.turned) return;
        cap.classList.add("turning");
        ring(by);
        const way = o.invert ? -1 : 1, asked = from.value + way * Math.trunc(from.sum / degrees + Math.sign(from.sum) * 1e-6);
        const next = Math.min(o.max, Math.max(o.min, asked));
        if (next !== asked) from.sum = way * (next - from.value) * degrees; // at the stop: turning back acts at once
        set(next);
    };
    cap.onpointerup = e => {
        if (from && !from.turned && e.timeStamp - from.at < 500) { detent(); o.push?.act(); }
        release();
    };
    cap.onpointercancel = release;
    cap.onkeydown = e => {
        const way = e.key === "ArrowUp" || e.key === "ArrowRight" ? 1 : e.key === "ArrowDown" || e.key === "ArrowLeft" ? -1 : 0;
        if (way) turn(way);
        else if (e.key === "Enter" && o.push) o.push.act();
        else return;
        e.preventDefault();
        e.stopPropagation();
    };

    const el = h("div", { class: "knob" }, nudge(-1), cap, nudge(1), out);
    el.addEventListener("wheel", e => { e.preventDefault(); turn(-Math.sign(e.deltaY)); }, { passive: false });
    return { el, show };
}

/** A number turned digit by digit, as on a signal generator. */
export function digits(count: number, min: number, max: number, unit: string, change: (v: number) => void): Control<number | undefined> {
    let value: number | undefined;
    const set = (v: number) => { v = Math.min(max, Math.max(min, v)); if (v !== value) { show(v); change(v); } };
    const cells = Array.from({ length: count }, (_, i) => {
        const weight = 10 ** (count - 1 - i);
        const digit = h("output", { tabIndex: 0 });
        const cell = h("div", { class: "digit" },
            h("button", { type: "button", textContent: "▲", tabIndex: -1, onclick: () => set((value ?? min) + weight) }), digit,
            h("button", { type: "button", textContent: "▼", tabIndex: -1, onclick: () => set((value ?? min) - weight) }));
        cell.addEventListener("wheel", e => { e.preventDefault(); set((value ?? min) - Math.sign(e.deltaY) * weight); }, { passive: false });
        digit.onkeydown = e => {
            if (e.key === "ArrowUp") set((value ?? min) + weight);
            else if (e.key === "ArrowDown") set((value ?? min) - weight);
            else if (e.key >= "0" && e.key <= "9") {
                const old = Math.floor((value ?? 0) / weight) % 10;
                set((value ?? 0) + (+e.key - old) * weight);
                (cell.nextElementSibling?.querySelector("output") as HTMLElement | null)?.focus();
            } else return;
            e.preventDefault();
            e.stopPropagation();
        };
        return { cell, digit, weight };
    });
    const el = h("div", { class: "digits" }, ...cells.map(c => c.cell), h("span", { textContent: unit }));
    const show = (v: number | undefined) => {
        value = v;
        for (const c of cells) {
            c.digit.textContent = v === undefined ? "–" : String(Math.floor(v / c.weight) % 10);
            c.digit.classList.toggle("lead", v !== undefined && v < c.weight && c.weight > 1);
        }
    };
    show(undefined);
    return { el, show };
}

/**
 * A few levels on a slider between the symbols of its two ends; a tap on a symbol steps one level towards it.
 * `names` says what each level is.
 */
export function slider(ends: readonly [IconName, IconName], title: string, names: readonly string[], change: (index: number) => void): Control<number | undefined> {
    const last = names.length - 1;
    const input = h("input", { type: "range", min: "0", max: String(last), step: "1", value: "0" });
    const show = (v: number | undefined) => {
        input.value = String(v ?? 0);
        const name = v === undefined ? "—" : names[v];
        input.setAttribute("aria-valuetext", name);
        input.title = `${title}: ${name}`;
    };
    const set = (v: number) => { detent(); show(v); change(v); };
    input.oninput = () => set(+input.value);
    const end = (symbol: IconName, way: number) => {
        const b = h("button", { type: "button", class: "end", onclick: () => { const v = +input.value + way; if (v >= 0 && v <= last) set(v); } }, icon(symbol));
        return named(b, `${title}: ${names[way < 0 ? 0 : last]}`);
    };
    named(input, title);
    const stops = names.map((_, i) => h("i", { style: `--at: ${i / last}` } as object));
    const el = h("div", { class: "slide" }, end(ends[0], -1), h("div", { class: "track" }, ...stops, input), end(ends[1], 1));
    return { el, show };
}

/** Does `act` only when held: nothing destructive happens by a stray touch. */
export function holdButton(symbol: IconName, title: string, act: () => void, caption?: string, ms = 700): HTMLButtonElement {
    const b = key(symbol, `${title} · ${t("Hold")}`, undefined, caption, "hold");
    b.style.setProperty("--hold", `${ms}ms`);
    let timer: number | undefined;
    const stop = () => { clearTimeout(timer); timer = undefined; b.classList.remove("holding"); };
    const start = () => {
        if (timer !== undefined) return;
        b.classList.add("holding");
        timer = window.setTimeout(() => { stop(); act(); }, ms);
    };
    b.onpointerdown = start;
    b.onpointerup = b.onpointerleave = b.onpointercancel = stop;
    b.onkeydown = e => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); e.stopPropagation(); if (!e.repeat) start(); } };
    b.onkeyup = stop;
    return b;
}

export function row(label: string, ...content: Child[]): HTMLElement {
    return h("div", { class: "row" }, h("label", { textContent: label }), ...content);
}

/** A block of a tool: what is set on the left, what is done on the right. */
export function split(sets: Child[], acts: Child[]): HTMLElement {
    return h("div", { class: "split" }, h("div", { class: "sets" }, ...sets), h("div", { class: "acts" }, ...acts));
}

/** A field with its name before it and its unit after it, in line with the fields over and under it. */
export function field(name: string | Node, control: HTMLElement, unit = ""): HTMLLabelElement {
    return h("label", { class: "field" }, h("span", {}, name), control, h("span", { textContent: unit }));
}

/** A symbol and its word side by side. */
export function symbolWord(symbol: IconName, word: string): HTMLSpanElement {
    return h("span", { class: "symbol-word" }, icon(symbol), h("span", { textContent: word }));
}

/** A part of the control deck: its name as printed on a front panel, its controls. */
export function sheet(name: string, symbol: IconName, title: string, close: () => void, ...content: Child[]): HTMLElement {
    const s = h("section", { class: "sheet" },
        h("h2", {}, icon(symbol), h("span", { textContent: title }), key("close", t("Close"), close, undefined, "shut")), ...content);
    s.dataset.sheet = name;
    return s;
}

export function download(name: string, data: BlobPart, type = "application/octet-stream"): void {
    const url = URL.createObjectURL(new Blob([data], { type }));
    h("a", { href: url, download: name }).click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
