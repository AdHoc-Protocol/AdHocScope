// The zone trigger on the page ( core/zones.ts ): the zones over the traces, the bar above the screen with the count,
// and the mode in which they are drawn, moved and removed. Only that mode takes the pointer from the screen; outside it a
// zone is a picture, and every gesture of the screen works through it. The wheel works in both.
//
// A zone is held in seconds from the trigger and in volts, and placed in shares of the screen at every drawing, so a turn
// of a knob, a drag of a trace or a move along the record takes it along with the signal.

import type { Frame } from "../core/dsp.ts";
import { profile, bitsOf } from "../core/panel.ts";
import { ZoneTrigger, SingleHunt, zoneOf, MOST_ZONES, type Zone } from "../core/zones.ts";
import { seriesName, seriesPen, type Screen } from "./screen";
import { h, key, segmented, t } from "./ui";

const DY = profile.divisions_y;
/** A drag shorter than this in both directions draws nothing, pixels. */
const LEAST = 6;
/** The count is written no oftener than this, ms: captures come far faster than a number is read. */
const WRITE_MS = 200;
/** No capture has passed for this long: the page says it waits. */
const WAITING_MS = 1000;

export interface ZoneDeps {
    screen: Screen;
    /** The part of the page the screen is in: the bar stands above the traces. Hidden, nothing is judged. */
    host: HTMLElement;
    /** The analog input a new zone is drawn for; undefined: none is taken. */
    input(): number | undefined;
    /** The acquisition runs, as the page says it. */
    running(): boolean;
    /** The trigger mode is Single. */
    single(): boolean;
    /** Single: arm the instrument once more. */
    arm(): void;
    toast(text: string, bad?: boolean): void;
    /** The mode of drawing begins: a sheet that lies over the screen is put away. */
    uncover(): void;
}

interface Drag {
    id: number;
    kind: "new" | "move" | "size";
    zone: Zone;
    was: Zone;
    /** Where it began: on the glass, and as the time and the voltage there. */
    x: number; y: number; time: number; volts: number;
    moved: boolean;
}

export class ZoneTool {
    readonly trigger = new ZoneTrigger();
    private readonly hunt: SingleHunt;
    private readonly deps: ZoneDeps;
    /** A record was asked for ( history, segments ): it is shown whatever the zones say, until the instrument runs. */
    private requested = false;
    private drawing = false;
    private not = false; // what the next zone is
    private drag: Drag | undefined;
    private timer: ReturnType<typeof setTimeout> | undefined;

    private readonly pad = h("div", { class: "zone-pad" });
    private readonly check = h("input", { type: "checkbox", checked: true, onchange: () => { this.trigger.on = this.check.checked; this.trigger.reset(); this.sync(); } });
    private readonly count = h("output");
    private readonly mode = h("button", { type: "button", class: "key", onclick: () => this.toggle() });
    private readonly kind = segmented([t("Must pass"), t("Must not pass")], i => this.not = i === 1);
    private readonly clear = h("button", { type: "button", class: "key", textContent: t("Clear"), onclick: () => { this.trigger.clear(); this.sync(); } });
    private readonly hint = h("p", { class: "note" });
    private readonly bar = h("div", { class: "zones-bar", hidden: true },
        h("label", { class: "check" }, this.check, h("span", { textContent: t("Zone trigger") })), this.count,
        this.kind.el, this.clear, this.mode, this.hint);
    /** The key that begins and ends the drawing, for the sheet of the trigger. */
    readonly key = key("zones", t("Zone trigger"), () => this.toggle(), t("Zone trigger"));

    constructor(deps: ZoneDeps) {
        this.deps = deps;
        this.hunt = new SingleHunt(() => deps.arm());
        this.kind.show(0);
        deps.host.prepend(this.bar);
        // what lies over the top of the screen moves down with the bar, whose height depends on the width
        new ResizeObserver(() => deps.host.style.setProperty("--zones-bar", `${this.bar.offsetHeight}px`)).observe(this.bar);
        deps.screen.space.cover(this.pad);
        deps.screen.onPlaced = () => this.place();
        this.gestures();
        this.sync();
    }

    // ------------------------------------------------------------------------------------ the captures

    /** For every capture of the instrument: whether the screen is to show it. `running` - as the instrument says now;
        `record` - it is a record read out of its memory; `whole` - not a part of one that is still being gathered. */
    see(frame: Frame, running: boolean | undefined, record: boolean, whole: boolean): boolean {
        const judged = !this.deps.host.hidden && !record && !(this.requested && running !== true) && this.trigger.judges(frame.traces);
        if (judged) {
            if (!whole) return false;
            const passed = this.trigger.judge(frame.traces, frame.rate, frame.triggerIndex, frame.peak, performance.now());
            this.tell();
            if (!passed) {
                if (this.deps.single()) this.hunt.reject(running === false);
                return false;
            }
        }
        if (whole && this.deps.single()) this.hunt.accept();
        return true;
    }

    /** Whether captures are judged now: an instrument that merges records for the drawing is to give each apart. */
    get judging(): boolean { return this.trigger.on && this.trigger.zones.length > 0; }

    /** Single: the next arming is on its way, the acquisition goes on though the instrument may stand. */
    get waiting(): boolean { return this.hunt.pending; }

    /** The page asks the instrument to run or to stop. */
    run(go: boolean): void {
        this.hunt.run(go);
        if (!go) return;
        this.requested = false;
        this.trigger.reset();
        this.tell();
    }

    /** What the instrument says of itself. */
    state(running: boolean | undefined): void {
        if (running) this.requested = false;
        else if (running === false) this.hunt.stood();
        this.tell();
    }

    /** The user asks for a record the instrument keeps. */
    asked(): void {
        this.requested = true;
        this.hunt.run(false);
    }

    /** Another line or instrument: the zones stay, what they have counted does not. */
    reset(): void {
        this.hunt.run(false);
        this.requested = false;
        this.trigger.reset();
        this.tell();
    }

    // ------------------------------------------------------------------------------------ the bar

    private toggle(): void {
        if (this.leave()) return;
        if (this.deps.input() === undefined) { this.deps.toast(t("Zones are drawn on an analog input")); return; }
        this.drawing = true;
        this.deps.uncover();
        this.sync();
    }

    /** Ends the mode of drawing; false: it was not in it. */
    leave(): boolean {
        if (!this.drawing) return false;
        this.end(false);
        this.drawing = false;
        this.sync();
        return true;
    }

    /** The zones, the mode or the taken inputs are others now. */
    sync(): void {
        const zones = this.trigger.zones, input = this.deps.input();
        this.bar.hidden = !this.drawing && !zones.length;
        this.pad.classList.toggle("drawing", this.drawing);
        this.pad.classList.toggle("off", !this.trigger.on);
        this.key.classList.toggle("on", this.drawing);
        this.kind.el.hidden = this.clear.hidden = this.hint.hidden = !this.drawing;
        this.clear.disabled = !zones.length;
        const word = this.drawing ? t("Done") : t("Draw zones");
        if (this.mode.textContent !== word) this.mode.textContent = word;
        if (this.drawing) {
            const text = `${t("Drag a rectangle on the traces")}${input === undefined ? "" : ` · ${seriesName(input)}`}. ${t("Only captures that reach this page are checked: the instrument does not trigger on zones")}`;
            if (this.hint.textContent !== text) this.hint.textContent = text;
        }
        this.boxes();
        this.tell();
    }

    /** Writes the count, soon. */
    private tell(): void {
        this.timer ??= setTimeout(() => this.write(), WRITE_MS);
    }

    private write(): void {
        this.timer = undefined;
        const z = this.trigger, live = z.on && z.zones.length > 0;
        this.count.hidden = !live;
        if (!live) return;
        const running = this.deps.running(), since = performance.now() - z.passedAt, waits = running && since >= WAITING_MS;
        const text = `${t("Passed")}: ${z.passed} / ${z.taken}${waits ? ` · ${t("waiting")}` : ""}`;
        if (this.count.textContent !== text) this.count.textContent = text;
        this.count.classList.toggle("waits", waits);
        // captures may stop coming: the word is written all the same
        if (running && !waits) this.timer = setTimeout(() => this.write(), WAITING_MS - since + 10);
    }

    // ------------------------------------------------------------------------------------ the zones over the traces

    /** What is drawn: the zones, and the one that is being drawn. */
    private list(): readonly Zone[] {
        return this.drag?.kind === "new" ? [...this.trigger.zones, this.drag.zone] : this.trigger.zones;
    }

    private boxes(): void {
        const list = this.list(), boxes = this.pad.children;
        while (boxes.length > list.length) this.pad.lastElementChild!.remove();
        while (boxes.length < list.length) {
            const box = h("div", { class: "zone-box" }, h("b"),
                h("button", { type: "button", class: "zone-del", textContent: "×", title: t("Remove the zone") }), h("i"));
            box.querySelector("button")!.onclick = () => {
                const z = this.trigger.zones[Array.prototype.indexOf.call(boxes, box)];
                if (z) this.trigger.remove(z);
                this.sync();
            };
            this.pad.append(box);
        }
        list.forEach((z, i) => {
            const box = boxes[i] as HTMLElement;
            box.classList.toggle("not", z.not);
            box.style.setProperty("--pen", `var(${seriesPen(z.input)})`);
            const label = `${seriesName(z.input)} ${z.not ? "✕" : "✓"}`;
            if (box.firstElementChild!.textContent !== label) box.firstElementChild!.textContent = label;
        });
        this.place();
    }

    /** Puts every zone where its times and its volts are on the screen now. */
    private place(): void {
        const list = this.list();
        if (!list.length || this.pad.childElementCount !== list.length) return;
        const space = this.deps.screen.space, [x0, x1] = space.span(), inputs = space.inputs();
        for (let i = 0; i < list.length; i++) {
            const z = list[i], box = this.pad.children[i] as HTMLElement;
            // a zone of an input that is not taken waits for it; one not yet dragged out is none
            box.hidden = !(inputs >>> z.input & 1) || this.drag?.zone === z && this.drag.kind === "new" && !this.drag.moved;
            if (box.hidden) continue;
            const top = space.divs(z.high, z.input), bottom = space.divs(z.low, z.input);
            box.style.left = `${(z.from - x0) / (x1 - x0) * 100}%`;
            box.style.width = `${(z.to - z.from) / (x1 - x0) * 100}%`;
            box.style.top = `${(DY / 2 - top) / DY * 100}%`;
            box.style.height = `${(top - bottom) / DY * 100}%`;
        }
    }

    // ------------------------------------------------------------------------------------ the pointer

    /** The time and the voltage of input `input` under the pointer, held within the screen. */
    private at(e: PointerEvent, input: number): { x: number; y: number; time: number; volts: number } {
        const r = this.pad.getBoundingClientRect(), space = this.deps.screen.space, [x0, x1] = space.span();
        const fx = Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), fy = Math.min(1, Math.max(0, (e.clientY - r.top) / r.height));
        return { x: fx * r.width, y: fy * r.height, time: x0 + fx * (x1 - x0), volts: space.volts(DY / 2 - fy * DY, input) };
    }

    private gestures(): void {
        const pad = this.pad;
        pad.addEventListener("pointerdown", e => {
            if (!this.drawing) return;
            e.stopPropagation(); // the gestures of the screen see nothing of it
            e.preventDefault();
            const target = e.target as HTMLElement;
            if (this.drag || e.button > 0 || target.classList.contains("zone-del")) return;
            const box = target.closest<HTMLElement>(".zone-box"), old = box ? this.trigger.zones[Array.prototype.indexOf.call(pad.children, box)] : undefined;
            const input = old?.input ?? this.deps.input();
            if (input === undefined) return;
            if (!old && this.trigger.zones.length >= MOST_ZONES) { this.deps.toast(t("No more zones")); return; }
            pad.setPointerCapture(e.pointerId);
            const p = this.at(e, input), zone = old ?? zoneOf(input, p.time, p.time, p.volts, p.volts, this.not);
            this.drag = { id: e.pointerId, kind: !old ? "new" : target.tagName === "I" ? "size" : "move", zone, was: { ...zone }, ...p, moved: false };
            if (!old) this.boxes();
        });
        pad.addEventListener("pointermove", e => {
            const d = this.drag;
            if (!d || e.pointerId !== d.id) return;
            e.stopPropagation();
            const p = this.at(e, d.zone.input), was = d.was;
            d.moved ||= Math.abs(p.x - d.x) >= LEAST || Math.abs(p.y - d.y) >= LEAST;
            if (!d.moved) return;
            if (d.kind === "move") {
                const dt = p.time - d.time, dv = p.volts - d.volts;
                Object.assign(d.zone, { from: was.from + dt, to: was.to + dt, low: was.low + dv, high: was.high + dv });
            } else { // a corner follows the pointer, the opposite one stays
                const time = d.kind === "new" ? d.time : was.from, volts = d.kind === "new" ? d.volts : was.high;
                Object.assign(d.zone, zoneOf(d.zone.input, time, p.time, volts, p.volts, was.not));
            }
            this.place();
        });
        pad.addEventListener("pointerup", e => { if (e.pointerId === this.drag?.id) { e.stopPropagation(); this.end(true); } });
        pad.addEventListener("pointercancel", e => { if (e.pointerId === this.drag?.id) this.end(false); });
        pad.addEventListener("dblclick", e => e.stopPropagation());
        pad.addEventListener("contextmenu", e => { if (this.drawing) e.preventDefault(); }); // a long press of a finger
    }

    /** The drag is over: `keep` what it made, or put back what was. */
    private end(keep: boolean): void {
        const d = this.drag;
        if (!d) return;
        this.drag = undefined;
        if (d.kind === "new") { if (keep && d.moved) this.trigger.add(d.zone); }
        else if (d.moved) {
            if (keep) this.trigger.reset();
            else Object.assign(d.zone, d.was);
        }
        this.sync();
    }
}

/** The input a zone is drawn for: the one the knobs are of, else the first that is taken. */
export const zoneInput = (inputs: number, active: number): number | undefined => inputs >>> active & 1 ? active : bitsOf(inputs)[0];
