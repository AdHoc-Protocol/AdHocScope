// Learning the voice commands: while this mode is on, a balloon at every control tells what to say instead of touching
// it, drawn by hand ( Rough.js ). A command whose control is not on the screen is told at the key or badge that opens
// it. The controls go on working.
// A mouse resting on the microphone shows the same balloons for a look, at the controls that are on the screen only.

import rough from "../vendor/roughjs/rough.esm.js";
import { Command, GROUPS } from "../lang/commands.ts";
import { VOICE } from "../lang/index.ts";
import { Speech } from "./voice";
import { h, key, t } from "./ui";

/** Where a command may be told: the first of these that is seen takes it. */
export type Places = Partial<Record<Command, readonly (Element | null | undefined)[]>>;

interface Box { left: number; top: number; right: number; bottom: number }

const SVG = "http://www.w3.org/2000/svg", GAP = 12, EDGE = 4, NEAR = 30;
const PAPER = "#1d222c";
/** The pen of a group: the colour of the panel its controls are in. */
const PENS: Record<string, string> = {
    "Run": "#4ade80", "Vertical": "#fde047", "Horizontal": "#f1f5f9", "Trigger": "#38bdf8",
    "Readings": "#f1f5f9", "Tools": "#fb923c", "Voice": "#e879f9",
};
const PEN_OF = new Map<Command, string>(Object.entries(GROUPS).flatMap(([group, commands]) => commands.map(c => [c, PENS[group]] as const)));

const overlap = (a: Box, b: Box) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
const within = (x: number, from: number, to: number) => Math.min(to, Math.max(from, x));

/** The box of an element that is on the screen and not under something else. */
function seen(el: Element): DOMRect | undefined {
    const r = el.getBoundingClientRect(), x = r.left + r.width / 2, y = r.top + r.height / 2;
    if (!r.width || !r.height || x < 0 || y < 0 || x > innerWidth || y > innerHeight) return undefined;
    const at = document.elementFromPoint(x, y); // the balloons let it through
    return at && (el === at || el.contains(at)) ? r : undefined;
}

/** More than two phrases stand in two columns: a balloon stays low. */
function written(words: readonly string[], wide: boolean): string {
    if (wide) return words.join(" · ");
    if (words.length < 3) return words.join("\n");
    return words.map((w, i) => i === 0 ? w : (i % 2 ? " · " : "\n") + w).join("");
}

/** The outline of a balloon; `tip` - where its tail points at, above or below. */
function balloon(at: Box, tip?: { x: number; y: number }): string {
    const { left: l, top: u, right: r, bottom: b } = at, c = Math.min(9, (b - u) / 2);
    let top = `M ${l + c} ${u} `, bottom = "";
    if (tip && tip.y < u) {
        const x = within(tip.x, l + c + 7, r - c - 7);
        top += `L ${x - 7} ${u} L ${tip.x} ${tip.y} L ${x + 7} ${u} `;
    }
    if (tip && tip.y > b) {
        const x = within(tip.x, l + c + 7, r - c - 7);
        bottom = `L ${x + 7} ${b} L ${tip.x} ${tip.y} L ${x - 7} ${b} `;
    }
    return `${top}L ${r - c} ${u} Q ${r} ${u} ${r} ${u + c} L ${r} ${b - c} Q ${r} ${b} ${r - c} ${b} ${bottom}L ${l + c} ${b} Q ${l} ${b} ${l} ${b - c} L ${l} ${u + c} Q ${l} ${u} ${l + c} ${u} Z`;
}

/** A bent arrow from the balloon to its control, its head at the control. */
function arrow(x1: number, y1: number, x2: number, y2: number): string {
    const dx = x2 - x1, dy = y2 - y1, length = Math.hypot(dx, dy) || 1, bend = Math.min(22, length * 0.18);
    const mx = (x1 + x2) / 2 - dy / length * bend, my = (y1 + y2) / 2 + dx / length * bend;
    const angle = Math.atan2(y2 - my, x2 - mx), wing = (side: number) => `M ${x2} ${y2} L ${x2 - 9 * Math.cos(angle + side)} ${y2 - 9 * Math.sin(angle + side)} `;
    return `M ${x1} ${y1} Q ${mx} ${my} ${x2} ${y2} ${wing(0.45)}${wing(-0.45)}`;
}

export class Hints {
    private readonly drawing = document.createElementNS(SVG, "svg");
    private readonly pen = rough.svg(this.drawing);
    private readonly labels = h("div");
    private readonly off = key("close", t("Close"), () => this.show(false), t("Hints"));
    readonly el = h("div", { class: "hints", hidden: true });
    private readonly speech: Speech;
    private readonly places: (onScreen: boolean) => Places;
    private peeking = false; // up only while the mouse rests on a microphone
    private waiting: number | undefined;
    private readonly changed: (on: boolean) => void;
    private timer: number | undefined;
    private drawn = ""; // what the balloons on the screen were laid out for
    private lettered = ""; // the language whose hand was asked for

    constructor(speech: Speech, places: (onScreen: boolean) => Places, changed: (on: boolean) => void) {
        this.speech = speech;
        this.places = places;
        this.changed = changed;
        this.off.classList.add("hints-off");
        this.el.append(this.drawing, this.labels, this.off);
    }

    /** The mode is on; a look from a microphone is not the mode. */
    get on(): boolean { return !this.el.hidden && !this.peeking; }

    show(on: boolean): void {
        if (on === this.on) return;
        clearTimeout(this.waiting);
        this.stand(on, false);
    }

    /** A mouse resting on `key` shows the balloons until it leaves. A finger has no rest: it presses the key. */
    peekAt(key: HTMLElement): void {
        key.addEventListener("pointerenter", e => {
            clearTimeout(this.waiting);
            if (e.pointerType === "mouse" && !this.on) this.waiting = window.setTimeout(() => this.stand(true, true), 200);
        });
        key.addEventListener("pointerleave", () => {
            clearTimeout(this.waiting);
            if (this.peeking) this.stand(false, false);
        });
    }

    private stand(up: boolean, peeking: boolean): void {
        this.peeking = peeking;
        this.el.lang = VOICE[this.speech.lang].locale;
        this.el.hidden = !up;
        this.off.hidden = peeking; // the look ends by leaving
        clearInterval(this.timer);
        this.drawn = "";
        if (!peeking) this.changed(up); // a look changes nothing on the page
        if (!up) return;
        this.timer = window.setInterval(() => this.lay(), 300); // sheets open and close, the window changes
        this.lay();
    }

    /** The balloons are measured by their words: they are laid out again when the hand of the language has come. */
    private letter(): void {
        if (this.lettered === this.speech.lang) return;
        this.lettered = this.speech.lang;
        const words = Object.values(VOICE[this.speech.lang].commands).flat().join("");
        void document.fonts.load(`14px ${getComputedStyle(this.el).getPropertyValue("--hand")}`, words).then(() => { this.drawn = ""; if (!this.el.hidden) this.lay(); });
    }

    private lay(): void {
        this.el.lang = VOICE[this.speech.lang].locale; // the language may be chosen while the balloons are up
        this.letter();
        // On a narrow screen an open sheet is what is being looked at: only what is in it is told, and nothing covers it.
        const phrases = VOICE[this.speech.lang].commands, places = this.places(this.peeking), narrow = innerWidth < 700;
        const sheet = narrow ? [...document.querySelectorAll(".sheet")].find(s => s.getClientRects().length > 0) : undefined;
        const told = new Map<Element, { box: DOMRect; words: string[]; pen: string }>();
        for (const command of Object.keys(phrases) as Command[])
            for (const el of places[command] ?? []) {
                const box = el && seen(el);
                if (!box || sheet && !sheet.contains(el!)) continue;
                const at = told.get(el!) ?? { box, words: [], pen: PEN_OF.get(command)! };
                at.words.push(phrases[command][0]);
                told.set(el!, at);
                break;
            }
        const state = `${innerWidth}×${innerHeight}|` + [...told.values()].map(a => `${Math.round(a.box.left)},${Math.round(a.box.top)},${Math.round(a.box.width)},${Math.round(a.box.height)}:${a.words}`).join("|");
        if (state === this.drawn) return;
        this.drawn = state;

        // the lowest first: a row of keys at the bottom builds its balloons upwards, level over level
        const all = [...told.values()].sort((a, b) => b.box.top - a.box.top || a.box.left - b.box.left);
        const texts = all.map(a => h("span", { textContent: written(a.words, a.box.width > 200) }));
        this.labels.replaceChildren(...texts);
        // On a narrow screen all the keys are in a few rows at the bottom, and the screen above them is free: there
        // every key stays in sight, told or not, and a balloon goes up to the screen.
        const hidden = narrow ? 700 : 100;
        const taken: Box[] = [this.off.getBoundingClientRect()], controls: Box[] = narrow
            ? [...[...document.querySelectorAll("button, .knob")].filter(b => !this.el.contains(b)).map(seen).filter(b => b !== undefined), ...(sheet ? [sheet.getBoundingClientRect()] : [])]
            : all.map(a => a.box).filter(b => b.height < 150);
        const at = all.map(({ box }, i) => {
            const w = texts[i].offsetWidth, height = texts[i].offsetHeight;
            const place = box.height >= 150 ? this.over(box, w, height, taken) : this.place(box, w, height, taken, controls, hidden);
            texts[i].style.left = `${place.left}px`;
            texts[i].style.top = `${place.top}px`;
            taken.push(place);
            return place;
        });
        const balloons = all.map(({ box, pen }, i) => this.draw(box, at[i], pen, i + 1));
        const off = this.off.getBoundingClientRect();
        this.drawing.replaceChildren(
            ...balloons.flatMap(b => b.arrow ? [b.arrow] : []), // under the balloons
            ...balloons.map(b => b.balloon),
            ...(this.peeking ? [] : [this.pen.path(balloon(off), { seed: 7, stroke: "#4ade80", strokeWidth: 2, roughness: 1.3, fill: PAPER, fillStyle: "solid" })]));
    }

    /** The balloon of one control: a tail if the control is next to it, else an arrow. The same `seed` draws the same
     *  strokes: nothing trembles when the screen is laid out again. */
    private draw(box: Box, at: Box, stroke: string, seed: number): { balloon: SVGGElement; arrow?: SVGGElement } {
        const x = (box.left + box.right) / 2, above = at.bottom <= box.top, below = at.top >= box.bottom;
        const far = above ? box.top - at.bottom : below ? at.top - box.bottom : 0;
        const short = far > 2 && far <= NEAR && x > at.left - NEAR && x < at.right + NEAR;
        const tip = short ? { x: within(x, box.left + 6, box.right - 6), y: above ? box.top + 2 : box.bottom - 2 } : undefined;
        const shape = this.pen.path(balloon(at, tip), { seed, stroke, strokeWidth: 1.8, roughness: 1.2, bowing: 1.1, fill: PAPER, fillStyle: "solid" });
        // the nearest points of the two boxes
        const from = { x: within(x, at.left + 8, at.right - 8), y: within((box.top + box.bottom) / 2, at.top, at.bottom) };
        const to = { x: within(from.x, box.left + 6, box.right - 6), y: within(from.y, box.top, box.bottom) };
        if (tip || (box.bottom - box.top) >= 150 || Math.hypot(to.x - from.x, to.y - from.y) < 8) return { balloon: shape };
        return { balloon: shape, arrow: this.pen.path(arrow(from.x, from.y, to.x, to.y), { seed, stroke, strokeWidth: 1.6, roughness: 0.9 }) };
    }

    /** The screen: the balloon stands inside it. */
    private over(box: DOMRect, w: number, height: number, taken: readonly Box[]): Box {
        const left = box.left + box.width / 2 - w / 2;
        let top = box.top + box.height * 0.3;
        while (taken.some(o => overlap(o, { left, top, right: left + w, bottom: top + height })) && top + height < box.bottom) top += height + GAP;
        return { left, top, right: left + w, bottom: top + height };
    }

    /** As near the control as the other balloons leave room, covering as little of the other controls as it can. */
    private place(box: DOMRect, w: number, height: number, taken: readonly Box[], controls: readonly Box[], hidden: number): Box {
        const clamp = (x: number) => within(x, EDGE, innerWidth - w - EDGE);
        const middle = box.left + box.width / 2, centred = clamp(middle - w / 2);
        const lefts = [centred, clamp(centred - w / 2), clamp(centred + w / 2), clamp(centred - w), clamp(centred + w), clamp(box.left - w - GAP), clamp(box.right + GAP)];
        const tops = [box.top + (box.height - height) / 2, box.top + box.height - height * 0.7, box.top - height * 0.3];
        for (let k = 0; k < 24; k++) tops.push(box.bottom + GAP + k * (height / 2 + 4), box.top - GAP - height - k * (height / 2 + 4));
        let best: Box | undefined, least = Infinity;
        for (const top of tops) {
            if (top < EDGE || top + height > innerHeight - EDGE) continue;
            for (const left of lefts) {
                const at = { left, top, right: left + w, bottom: top + height };
                if (taken.some(o => overlap(o, { left: left - 3, top: top - 3, right: at.right + 3, bottom: at.bottom + 3 }))) continue;
                // the way from the control, and what is hidden: of the own control the most
                const way = Math.hypot(Math.max(0, box.left - at.right, at.left - box.right), Math.max(0, box.top - at.bottom, at.top - box.bottom));
                let cost = Math.abs(way - GAP) + Math.abs(left + w / 2 - middle) / 8;
                for (const c of controls) {
                    const covered = Math.max(0, Math.min(c.right, at.right) - Math.max(c.left, at.left)) * Math.max(0, Math.min(c.bottom, at.bottom) - Math.max(c.top, at.top));
                    cost += covered / (w * height) * (c.left === box.left && c.top === box.top ? hidden * 1.8 : hidden);
                }
                if (cost < least) { least = cost; best = at; }
            }
        }
        return best ?? { left: centred, top: Math.max(EDGE, box.top - height - GAP), right: centred + w, bottom: box.top - GAP };
    }
}
