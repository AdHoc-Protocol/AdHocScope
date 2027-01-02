// Words, numbers and the few controls the page is made of.

import { icon, IconName } from "./icons";
import { detected, language, LANGS, UI, VOICE, type Lang } from "../lang/index.ts";
import { change, load } from "../core/kept.ts";
import { typedValue } from "../core/panel.ts";
import { bare } from "../core/marks.ts";

// the choices a saved app carries with it, in this order: the language of the page, that of the voice, how dates and
// how times are written ( ./when.ts )
const CARRIED = "adhocscope-lang";

/** The `at`-th choice the saved app was given: it holds until one is made here. */
export const carried = (at: number): string | undefined =>
    typeof document !== "undefined" ? document.querySelector<HTMLMetaElement>(`meta[name="${CARRIED}"]`)?.content.split(",")[at] : undefined;

// the language of the page: chosen by the user, else what the browser asks for ( "" - leave it to the browser )
export const uiChosen = (): Lang | undefined => language(load("Page")?.language ?? carried(0));
export const voiceChosen = (): Lang | undefined => language(load("Page")?.voice_language ?? carried(1));
export const chooseVoice = (lang: Lang | undefined) => change("Page", "", page => page.voice_language = lang ?? "");
/** The page is built in one language: another one is taken by loading it again. */
export function chooseUi(lang: Lang | undefined): void {
    change("Page", "", page => page.language = lang ?? "");
    location.reload();
}
/** The choices as a saved app carries them: what its own storage does not know yet. `dates`: those of ./when.ts. */
export const carriedChoices = (dates: string): HTMLMetaElement => h("meta", { name: CARRIED, content: `${uiChosen() ?? ""},${voiceChosen() ?? ""},${dates}` });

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

/** 0.0000123 → "12.3 µs". Volts are a bare number of volts - ".2", ".002", "5" - with neither "V" nor "mV". Seconds
    and amperes are written whole from a tenth on: ".2 ms". No zero stands before the point. */
export function si(value: number, unit: string, digits = 4, named = false): string {
    if (!Number.isFinite(value)) return "—";
    const volts = unit === "V" && !named; // a meter measures more than voltage: its volts are named
    if (value === 0 || volts && Math.abs(value) < 1e-6) return volts ? "0" : `0 ${unit}`;
    const step = unit === "s" || unit === "A" ? 0.1 : 1;
    const a = Math.abs(+value.toPrecision(digits)); // the prefix of what is written: 999.96 is 1 k
    const [k, p] = volts ? [1, ""] : a >= 1e6 ? [1e-6, "M"] : a >= 1e3 ? [1e-3, "k"] : a >= step ? [1, ""] : a >= 1e-3 * step ? [1e3, "m"] : a >= 1e-6 * step ? [1e6, "µ"] : [1e9, "n"];
    const written = bare(String(+(value * k).toPrecision(digits)));
    return volts ? written : `${written} ${p}${unit}`;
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
    /** What the value is per, printed under it in the middle: "V/div", "s/div". Without it the symbol stands there. */
    unit?: string;
    /** `min` … `max` are a plain range, not a list of named values: labels stand at round multiples of this. */
    every?: number;
    /** The places that get a label, where a pick from the whole of `min` … `max` would say nothing. */
    marks?(): number[];
    /** What a label says, where that is not `format`. */
    label?(v: number): string;
}

const TICK_GAP = 1; // px between two neighbouring labels around a dial, at the least
const RING_GAP = 4; // px between the dial's edge and the nearest point of every label around it
const DIAL_MIN = 66; // px: a dial is never smaller
const END_GAP = 24; // px across between the first label and the last, at the foot: where the scale begins and ends
const MAX_SHOWN = 11; // labels around a dial: a longer list is shown as an even pick of it
const VALUE_FONT = [11, 40] as const; // px, the limits of the reading in the middle of a dial

/** How far from the middle a label of half sizes `w` and `h` has to stand, in the direction ( `x`, `y` ) of length 1,
    for its nearest point to be `near` from the middle: upright rectangles at one and the same gap from a circle. */
function ringRadius(x: number, y: number, w: number, h: number, near: number): number {
    const s = Math.abs(x), c = Math.abs(y);
    if (c && (near + h) / c * s <= w) return (near + h) / c; // the middle of its top or bottom edge is the nearest
    if (s && (near + w) / s * c <= h) return (near + w) / s; // of its left or right edge
    const along = s * w + c * h; // one of its corners
    return along + Math.sqrt(along * along - w * w - h * h + near * near);
}

type Box = { x: number; y: number; w: number; h: number }; // its middle and half sizes

const between = (a: Box, b: Box) => Math.hypot(Math.max(Math.abs(a.x - b.x) - a.w - b.w, 0), Math.max(Math.abs(a.y - b.y) - a.h - b.h, 0));

/** Where between `no` and `yes` the answer of `fits` turns: the side of `yes`. */
function edge(no: number, yes: number, fits: (v: number) => boolean): number {
    while (Math.abs(yes - no) > 1e-3) {
        const mid = (no + yes) / 2;
        if (fits(mid)) yes = mid; else no = mid;
    }
    return yes;
}

/** Labels of the half sizes `size` clockwise from the bottom left, each one's nearest point `near` from the middle and
    each `gap` from the one before: equal spaces, not equal angles, so a ring is no wider than its labels need. The first
    and the last keep `END_GAP` between them at the foot. Undefined: the last one would run past its end of the scale. */
function around(size: { w: number; h: number }[], near: number, gap: number): Box[] | undefined {
    const spot = ({ w, h }: { w: number; h: number }, turn: number): Box => {
        const x = Math.sin(turn), y = -Math.cos(turn), r = ringRadius(x, y, w, h, near);
        return { x: x * r, y: y * r, w, h };
    };
    /** Where a label stands at the foot, its near side `END_GAP / 2` left of the middle; mirrored, where the last does. */
    const foot = (label: { w: number; h: number }) => edge(Math.PI, 1.5 * Math.PI, to => { const p = spot(label, to); return p.x + p.w <= -END_GAP / 2; });
    let turn = foot(size[0]!);
    const at = [spot(size[0]!, turn)];
    for (const label of size.slice(1)) {
        const clear = (to: number) => between(at[at.length - 1]!, spot(label, to)) >= gap;
        if (!clear(turn + Math.PI)) return;
        turn = edge(turn, turn + Math.PI, clear);
        at.push(spot(label, turn));
    }
    return turn <= 4 * Math.PI - foot(size[size.length - 1]!) + 1e-3 ? at : undefined;
}

/** The places of a plain range that get a label: both ends and, between them, the round multiples of `every`. */
function rounds(min: number, max: number, every: number): number[] {
    if (max - min < MAX_SHOWN) return Array.from({ length: max - min + 1 }, (_, k) => min + k);
    for (let tens = every; ; tens *= 10)
        for (const step of [tens, 2 * tens, 2.5 * tens, 5 * tens]) {
            if (step % 1) continue;
            const inner: number[] = [];
            for (let v = Math.ceil(min / step) * step; v <= max; v += step) if (v - min >= step / 2 && max - v >= step / 2) inner.push(v);
            if (inner.length + 2 <= MAX_SHOWN) return [min, ...inner, max];
        }
}

/** An even pick of a list of named values, all of them where they are few; both ends are always among them. */
function picked(min: number, max: number): number[] {
    const total = max - min + 1, count = Math.min(total, MAX_SHOWN);
    return Array.from({ length: count }, (_, k) => k === count - 1 ? max : min + Math.round(k * total / count));
}

/**
 * A knob of the panel: its values as a clock face, the one that stands in the middle, nothing else drawn. A tap on a
 * label goes to it; a finger ( or the mouse ) going around the middle turns it, the further out the finer; so do the
 * wheel and the arrow keys, step by step, also to the values that have no label; a tap in the middle pushes it.
 */
export function knob(o: KnobOptions): Control<number | undefined> {
    let value: number | undefined;
    const out = h("output", { textContent: "—", class: "value" });
    const unit = h("small", {}, o.unit ?? icon(o.symbol));
    const cap = h("div", { class: "dial", tabIndex: 0 }, h("div", { class: "value-block" }, out, unit));
    cap.setAttribute("role", "slider");
    named(cap, o.push ? `${o.title} · ${o.push.title}` : o.title);
    const show = (v: number | undefined) => {
        value = v;
        out.textContent = v === undefined ? "—" : o.format(v);
        cap.setAttribute("aria-valuetext", out.textContent);
        retick();
    };
    const set = (v: number) => {
        v = Math.min(o.max, Math.max(o.min, v));
        if (value === undefined || v === value) return;
        show(v);
        detent();
        o.change(v);
    };
    const degrees = o.degrees ?? 15;
    const turn = (clockwise: number) => { if (value !== undefined) set(value + (o.invert ? -clockwise : clockwise)); };

    // every label at the same gap from the middle's edge and from its neighbours, the ring as narrow as they allow;
    // the reading is as large as that leaves
    const ink = document.createElement("canvas").getContext("2d")!, baseline = h("span", { class: "baseline" });
    const arc = h("b", { class: "between", hidden: true }); // lit where a value without a label stands
    const measured = h("b", { class: "tick probe", textContent: "0" });
    const face = h("div", { class: "dial-ticks" }, arc, measured);
    const bezel = h("div", { class: "dial-bezel" }, cap, face);
    let marks: { i: number; b: HTMLButtonElement }[] = [], made = "";
    /** The labels of the range as it stands: a range that follows the instrument gets new ones. */
    const label = () => {
        const places = o.max <= o.min ? [] : o.marks?.() ?? (o.every ? rounds(o.min, o.max, o.every) : picked(o.min, o.max));
        if (places.join() !== made) {
            made = places.join();
            for (const m of marks) m.b.remove();
            marks = places.map(i => ({ i, b: h("button", { type: "button", class: "tick", onclick: () => set(i) }) }));
            face.append(...marks.map(m => m.b));
        }
        for (const { i, b } of marks) {
            const text = (o.label ?? o.format)(i);
            if (b.textContent !== text) b.textContent = text;
        }
    };
    function retick(): void {
        label();
        const own = marks.map(({ b }) => ({ w: b.offsetWidth / 2, h: b.offsetHeight / 2 }));
        if (!own[0]?.w) return; // nothing to turn, or not on the screen: measured when it comes there
        // a label and the one across from it take places of one size, so the ring is a mirror of itself and its middle
        // label stands right at the top, however unlike the texts are ( "-10" and "10" )
        const size = own.map((a, k) => { const b = own[own.length - 1 - k]!; return { w: Math.max(a.w, b.w), h: Math.max(a.h, b.h) }; });
        const least = DIAL_MIN / 2 + RING_GAP;
        const near = around(size, least, TICK_GAP) ? least : edge(least, least * 8, v => !!around(size, v, TICK_GAP));
        // what the ring has to spare is shared out between all the neighbours alike
        const at = around(size, near, edge(near * 2, TICK_GAP, g => !!around(size, near, g)))!;
        const diameter = 2 * (near - RING_GAP);
        at.forEach((p, k) => marks[k]!.b.style.transform = `translate(-50%, -50%) translate(${p.x}px, ${p.y}px)`);
        cap.style.width = cap.style.height = `${diameter}px`;
        bezel.style.width = `${2 * Math.max(...at.map(p => Math.abs(p.x) + p.w))}px`;
        bezel.style.height = `${2 * Math.max(...at.map(p => Math.abs(p.y) + p.h))}px`;

        // the label of the value glows. A value that has none lights the arc between its two neighbours, just inside
        // them, brightest where it stands: on the labels themselves a light would read as one of their values
        const after = value === undefined ? -1 : marks.findIndex(m => m.i >= value!), exact = marks[after]?.i === value;
        marks.forEach((m, k) => m.b.classList.toggle("on", exact && k === after));
        arc.hidden = exact || after < 1;
        if (!arc.hidden) {
            const a = at[after - 1]!, b = at[after]!, part = (value! - marks[after - 1]!.i) / (marks[after]!.i - marks[after - 1]!.i);
            const start = Math.atan2(a.x, -a.y), span = (Math.atan2(b.x, -b.y) - start + 2 * Math.PI) % (2 * Math.PI);
            arc.style.width = arc.style.height = `${2 * near}px`;
            arc.style.background = `conic-gradient(from ${start}rad, var(--dim) 0, var(--lit) ${span * part}rad, var(--dim) ${span}rad, transparent 0)`;
        }

        // the reading by what is drawn of it, not by its line box: the digits and letters stand in the very middle,
        // as large as the circle holds; the unit halfway between their foot and the circle's, sized to that room
        const REFERENCE = 200, R = diameter / 2, style = getComputedStyle(out); // large: metrics come in whole pixels
        ink.font = `${style.fontWeight} ${REFERENCE}px ${style.fontFamily}`;
        const word = ink.measureText(out.textContent!), digit = ink.measureText("0");
        const wide = (word.actualBoundingBoxLeft + word.actualBoundingBoxRight) / REFERENCE;
        const high = (digit.actualBoundingBoxAscent + digit.actualBoundingBoxDescent) / REFERENCE;
        const px = Math.min(VALUE_FONT[1], Math.max(VALUE_FONT[0], (R - 2) / Math.hypot(wide / 2, high / 2)));
        const right = (word.width + word.actualBoundingBoxLeft - word.actualBoundingBoxRight) / 2;
        out.style.fontSize = `${px}px`;
        out.style.transform = "";
        out.append(baseline); // where the browser really put it: it snaps the line to whole pixels
        const box = out.getBoundingClientRect(), rise = (digit.actualBoundingBoxAscent - digit.actualBoundingBoxDescent) / 2;
        const down = box.top + box.height / 2 - (baseline.getBoundingClientRect().top - rise * px / REFERENCE);
        baseline.remove();
        out.style.transform = `translate(${right * px / REFERENCE}px, ${down}px)`;

        unit.style.fontSize = `${REFERENCE}px`;
        const long = unit.offsetWidth / REFERENCE, tall = o.unit ? 0.38 : 0.6, foot = px * high / 2, y = (foot + R) / 2;
        let small = 13;
        while (small > 7 && (Math.hypot(long * small / 2, y + tall * small) > R - 1 || 2 * tall * small > R - foot - 4)) small -= 0.5;
        unit.style.fontSize = `${small}px`;
        unit.style.top = `calc(50% + ${y}px)`;
    }
    new ResizeObserver(retick).observe(measured); // comes on the screen, or the font of the ring changes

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
        const asked = from.value + Math.trunc(from.sum / degrees + Math.sign(from.sum) * 1e-6); // the way the labels run
        const next = Math.min(o.max, Math.max(o.min, asked));
        if (next !== asked) from.sum = (next - from.value) * degrees; // at the stop: turning back acts at once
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

    const el = h("div", { class: "knob" }, bezel);
    el.addEventListener("wheel", e => { e.preventDefault(); turn(-Math.sign(e.deltaY)); }, { passive: false });
    return { el, show };
}

/** A number typed with its unit and shown with it, for what has too many values to turn or slide through. Enter, or
    leaving the field, sets it; what is no number of the unit puts back what stood. */
export function typed(title: string, unit: string, change: (v: number) => void): Control<number | undefined> {
    let value: number | undefined;
    const input = h("input", { type: "text", class: "volts hz", spellcheck: false });
    // seven digits: 2.0004 s of delay must not read "2 s", and what a finer unit adds below that is noise
    const write = () => { input.value = value === undefined ? "" : si(value, unit, 7); };
    named(input, title);
    input.onchange = () => {
        const v = typedValue(input.value, unit);
        if (Number.isFinite(v)) change(v);
        write(); // what was taken, not what was typed
    };
    input.onblur = write;
    const el = h("label", { class: "keys" }, h("span", { textContent: title }), input);
    const show = (v: number | undefined) => {
        value = v;
        input.disabled = v === undefined;
        if (document.activeElement !== input) write(); // what is being typed is left alone
    };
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
