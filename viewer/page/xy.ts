// The XY view: an input or an expression against another, on equal divisions, with the traces kept for a while or for
// good. It takes the place of the screen; the captures are taken and measured as before.

import { analyse, type Frame } from "../core/dsp.ts";
import { bitsOf, profile } from "../core/panel.ts";
import { delayed, extremes, inputNumber, keptScale, operands, rung, work, type Scale } from "../core/math.ts";
import { amount, shownInputs, type MathTrace } from "./math.ts";
import { css, lineColor } from "./screen";
import { EXPRESSION_HELP } from "../core/analysis/source.ts";
import { field, h, key, named, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";
import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";

/** What the view needs of the page. */
export interface XyHost {
    frame(): Frame | undefined;
    /** Takes analog inputs, by number, that are not taken yet. */
    take(inputs: number[]): void;
    /** Volts a division of an input at the tip, and the divisions from the middle where its 0 V stands. */
    scale(input: number): Scale;
    /** Back to the time view. */
    leave(): void;
}

/** One axis of a capture. */
interface Axis { name: string; v: ArrayLike<number>; rate: number; unit: string; scale: Scale }

const TYPED = "=", MATH = "math", DELAYED = "delayed";
/** How long a trace stays, seconds. */
const KEPT = ["0", "0.5", "2", "Infinity"];
/** Divisions of a side: the screen's, up and down, both ways. */
const DIVS = profile.divisions_y;
/** A fade of less than this is not drawn: in 8 bits it would leave a ghost for good. */
const LEAST_FADE = 0.08;

export class XyView {
    on = false;
    private readonly canvas = h("canvas");
    readonly el: HTMLElement;
    readonly content: HTMLElement;
    private readonly picked: { select: HTMLSelectElement; typed: HTMLInputElement; choice: string; expression: string }[];
    private readonly persist: HTMLSelectElement;
    /** The traces alone, over which the picture is made. */
    private readonly trail = h("canvas");
    private trailOf = "";
    private faded = 0;
    private auto: (Scale | undefined)[] = [undefined, undefined];
    private readonly host: XyHost;
    private readonly math: MathTrace;

    constructor(host: XyHost, math: MathTrace) {
        this.host = host;
        this.math = math;
        const inputs = bitsOf(profile.available);
        const was = load("XY", profile.instrument.INSTRUMENT), saved = [was?.x, was?.y];
        const initial = [`ch${inputs[0] + 1}`, inputs.length > 1 ? `ch${inputs[1] + 1}` : DELAYED];
        this.picked = [0, 1].map(i => {
            const choices: [string, string][] = [
                ...inputs.map(n => [`ch${n + 1}`, profile.channels[n].toLowerCase() === `ch${n + 1}` ? `ch${n + 1}` : `ch${n + 1} · ${profile.channels[n]}`] as [string, string]),
                [MATH, t("Math trace")],
                ...(i ? [[DELAYED, t("X a quarter period later")] as [string, string]] : []),
                [TYPED, t("Expression")],
            ];
            const choice = choices.find(c => c[0] === saved[i]?.choice)?.[0] ?? initial[i];
            const pick = {
                choice, expression: saved[i]?.expression ?? "",
                select: h("select", { class: "long local", onchange: () => this.chosen(i) }, ...choices.map(([value, textContent]) => h("option", { value, textContent }))),
                typed: h("input", { type: "text", class: "wanted local", placeholder: "ch1/lp:10k", title: EXPRESSION_HELP, spellcheck: false, onchange: () => this.typedIn(i) }),
            };
            pick.select.value = choice;
            pick.typed.value = pick.expression;
            pick.typed.hidden = choice !== TYPED;
            return pick;
        });
        this.persist = h("select", { class: "long local", onchange: () => { this.remember(); this.draw(); } },
            ...KEPT.map(v => h("option", { value: v, textContent: v === "0" ? t("Off") : v === "Infinity" ? t("For good") : si2(+v) })));
        this.persist.value = KEPT.find(v => +v === was?.persistence) ?? "0";
        this.el = h("div", { class: "xy", hidden: true }, this.canvas,
            key("yt", t("Back to the time view"), () => host.leave(), "Y-T"));
        const rows = this.picked.flatMap((p, i) => {
            const label = t(i ? "Vertical axis, Y" : "Horizontal axis, X");
            return [field(label, named(p.select, label)), named(p.typed, t("Expression"))];
        });
        this.content = h("div", { class: "xy-box", hidden: true }, ...rows,
            field(t("Persistence"), named(this.persist, t("Persistence"))),
            h("div", { class: "keys" }, key("trash", t("Clear the traces"), () => { this.trailOf = ""; this.draw(); }, t("Clear"), "local")));
        new ResizeObserver(() => this.draw()).observe(this.el);
    }

    /** Takes the place of the screen, or gives it back. */
    set(on: boolean): void {
        if (on === this.on) return;
        this.on = on;
        this.content.hidden = !on;
        this.trailOf = "";
        this.auto = [undefined, undefined];
        if (on) this.wanted();
    }

    private remember(): void {
        const pack = fresh("XY"), [x, y] = this.picked.map(p => {
            const axis = new Viewer.Viewer_.XyAxis();
            axis.choice = p.choice;
            axis.expression = p.expression.slice(0, 200);
            return axis;
        });
        pack.instrument = profile.instrument.INSTRUMENT;
        pack.x = x;
        pack.y = y;
        pack.persistence = +this.persist.value;
        save("XY", pack);
    }

    private chosen(i: number): void {
        const p = this.picked[i];
        p.choice = p.select.value;
        p.typed.hidden = p.choice !== TYPED;
        this.auto[i] = undefined;
        this.remember();
        this.wanted();
        this.draw();
    }

    private typedIn(i: number): void {
        const p = this.picked[i];
        p.expression = p.typed.value.trim();
        this.auto[i] = undefined;
        this.remember();
        this.wanted();
        this.draw();
    }

    /** The inputs the axes name are taken. */
    private wanted(): void {
        const names = this.picked.flatMap(p => p.choice === TYPED ? operands(p.expression) : p.choice === MATH ? operands(this.math.text) : [p.choice]);
        const inputs = names.map(inputNumber).filter((n): n is number => n !== undefined && !!(profile.available >>> n & 1));
        if (inputs.length) this.host.take(inputs);
    }

    private axis(frame: Frame, i: number, x?: Axis): Axis {
        const p = this.picked[i];
        if (p.choice === MATH) {
            const line = this.math.line(frame);
            if (!line) throw new Error(t("The math trace is off"));
            if (!line.values.length) throw new Error(line.label);
            return { name: this.math.text, v: line.values, rate: line.rate_hz, unit: line.unit, scale: { perDiv: line.perDiv, zero: line.zero } };
        }
        if (p.choice === DELAYED) {
            // against itself a quarter period late a sine is a circle; with no period, a fiftieth of the record
            const [low, high] = extremes(x!.v), period = analyse(x!.v, x!.rate, (high - low) / 256).period;
            const by = Math.max(1, Math.round(period ? period * x!.rate / 4 : x!.v.length / 50));
            return { ...x!, name: `${x!.name}/shift:${amount(by / x!.rate, "s", 3).replace(" ", "").replace("µ", "u")}`, v: delayed(x!.v, by) };
        }
        const expression = p.choice === TYPED ? p.expression : p.choice;
        if (!expression) throw new Error(t("Type an expression"));
        const made = work(expression, shownInputs(frame));
        const input = inputNumber(expression);
        let scale: Scale;
        if (input !== undefined) scale = this.host.scale(input);
        else {
            const [low, high] = extremes(made.v);
            scale = this.auto[i] = keptScale(this.auto[i], low, high, 0, DIVS);
        }
        return { name: expression, v: made.v, rate: made.rate_hz, unit: made.unit, scale };
    }

    /** Draws the capture on the screen. */
    draw(frame = this.host.frame()): void {
        if (!this.on || this.el.hidden) return;
        const w = this.el.clientWidth, hgt = this.el.clientHeight, ratio = devicePixelRatio;
        if (w < 40 || hgt < 40) return;
        const pw = Math.round(w * ratio), ph = Math.round(hgt * ratio);
        for (const c of [this.canvas, this.trail]) if (c.width !== pw || c.height !== ph) { c.width = pw; c.height = ph; this.trailOf = ""; }
        const g = this.canvas.getContext("2d")!;
        g.setTransform(ratio, 0, 0, ratio, 0, 0);
        g.clearRect(0, 0, w, hgt);

        const side = Math.floor(Math.min(w, hgt) - 12), left = Math.round((w - side) / 2) + 0.5, top = Math.round((hgt - side) / 2) + 0.5, cell = side / DIVS;
        this.graticule(g, left, top, side, cell);

        let x: Axis | undefined, y: Axis | undefined, problem = "";
        if (frame) try {
            x = this.axis(frame, 0);
            y = this.axis(frame, 1, x);
        } catch (e) { problem = (e as Error).message.split("\n")[0]; x = y = undefined; }

        const tg = this.trail.getContext("2d")!;
        // in the colour of the beam of the input along X, else of the one up it
        const input = x && y ? inputNumber(x.name) ?? inputNumber(y.name) : undefined;
        const beam = input === undefined ? css("--trace") : lineColor(input);
        const of = x && y ? [x, y].map(a => `${a.name.replace(/shift:.*/, "shift")} ${a.scale.perDiv} ${a.scale.zero}`).join() + this.persist.value + beam : "";
        if (of !== this.trailOf || !(+this.persist.value)) {
            tg.setTransform(1, 0, 0, 1, 0, 0);
            tg.clearRect(0, 0, pw, ph);
            this.trailOf = of;
            this.faded = performance.now();
        } else this.fade(tg, pw, ph);

        if (x && y) {
            tg.save();
            tg.setTransform(ratio, 0, 0, ratio, 0, 0);
            tg.beginPath();
            tg.rect(left, top, side, side);
            tg.clip();
            tg.strokeStyle = beam;
            tg.lineWidth = 1.25;
            tg.lineJoin = "round";
            tg.beginPath();
            const n = Math.min(x.v.length, y.v.length), cx = left + side / 2, cy = top + side / 2;
            const kx = cell / x.scale.perDiv, ox = cx + x.scale.zero * cell, ky = cell / y.scale.perDiv, oy = cy - y.scale.zero * cell;
            for (let i = 0, down = false; i < n; i++) {
                const px = ox + x.v[i] * kx, py = oy - y.v[i] * ky;
                if (Number.isNaN(px + py)) { down = false; continue; }
                if (down) tg.lineTo(px, py);
                else tg.moveTo(px, py);
                down = true;
            }
            tg.stroke();
            tg.restore();
        }
        g.drawImage(this.trail, 0, 0, w, hgt);

        g.font = "600 11px system-ui, sans-serif";
        g.textBaseline = "top";
        const say = (text: string, at: number, down: number, align: CanvasTextAlign) => {
            g.textAlign = align;
            const wide = g.measureText(text).width, from = align === "left" ? at : align === "right" ? at - wide : at - wide / 2;
            g.fillStyle = css("--screen");
            g.fillRect(from - 3, down - 2, wide + 6, 15);
            g.fillStyle = css("--scale");
            g.fillText(text, at, down);
        };
        if (x && y) {
            say(`Y  ${y.name}  ${amount(y.scale.perDiv, y.unit, 3)}/div`, left + 4, top + 4, "left");
            say(`X  ${x.name}  ${amount(x.scale.perDiv, x.unit, 3)}/div`, left + side - 4, top + side - 15, "right");
        } else say(problem || t("No capture yet"), left + side / 2, top + side / 2 - 24, "center");
    }

    /** What was drawn before goes out little by little. */
    private fade(g: CanvasRenderingContext2D, w: number, hgt: number): void {
        const seconds = +this.persist.value, now = performance.now();
        const gone = 1 - Math.exp(-(now - this.faded) / 1000 / (seconds / 3)); // after its time, a twentieth is left
        if (!(gone >= LEAST_FADE)) return;
        this.faded = now;
        g.setTransform(1, 0, 0, 1, 0, 0);
        g.globalCompositeOperation = "destination-out";
        g.fillStyle = `rgba(0,0,0,${gone})`;
        g.fillRect(0, 0, w, hgt);
        g.globalCompositeOperation = "source-over";
    }

    private graticule(g: CanvasRenderingContext2D, left: number, top: number, side: number, cell: number): void {
        const at = (i: number) => Math.round(i * cell);
        g.lineWidth = 1;
        g.strokeStyle = css("--grid");
        g.setLineDash([1, 4]);
        g.beginPath();
        for (let i = 0; i <= DIVS; i++) {
            if (i === DIVS / 2) continue;
            g.moveTo(left + at(i), top); g.lineTo(left + at(i), top + side);
            g.moveTo(left, top + at(i)); g.lineTo(left + side, top + at(i));
        }
        g.stroke();
        g.setLineDash([]);
        g.strokeStyle = css("--axis");
        g.beginPath();
        const mx = left + at(DIVS / 2), my = top + at(DIVS / 2);
        g.moveTo(mx, top); g.lineTo(mx, top + side);
        g.moveTo(left, my); g.lineTo(left + side, my);
        for (let i = 1; i < 5 * DIVS; i++) {
            const d = Math.round(i * cell / 5);
            g.moveTo(left + d, my - 3); g.lineTo(left + d, my + 3);
            g.moveTo(mx - 3, top + d); g.lineTo(mx + 3, top + d);
        }
        g.stroke();
    }
}

/** A time of the choice of persistence. */
const si2 = (seconds: number): string => amount(seconds, "s", 2);
