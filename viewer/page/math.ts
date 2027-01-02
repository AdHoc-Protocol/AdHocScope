// The math trace: an expression over the inputs ( ch1-ch2, ch1*ch2, ch1/lp:10k ), drawn over the capture with a pen and
// a scale of its own, and measured like an input. Its inputs are those the screen draws: smoothed and coupled.

import { bare } from "../core/marks.ts";
import type { Frame } from "../core/dsp.ts";
import { analyse } from "../core/dsp.ts";
import { bitsOf, profile } from "../core/panel.ts";
import type { Input } from "../core/analysis/types.ts";
import { extremes, inputNumber, keptScale, operands, rung, rungAbove, work, type Scale, type Worked } from "../core/math.ts";
import { inputsOf } from "../core/analysis/inputs.ts";
import { Calm } from "./calm";
import type { MathLine, Trace } from "./screen";
import { EXPRESSION_HELP } from "../core/analysis/source.ts";
import { field, h, knob, named, si, t, type Control } from "./ui";
import { fresh, load, save } from "../core/kept.ts";

/** What the math trace needs of the page. */
export interface MathHost {
    /** The capture on the screen. */
    frame(): Frame | undefined;
    /** Takes analog inputs, by number, that are not taken yet. */
    take(inputs: number[]): void;
    /** Volts a division of an input at the tip, the input the knobs are of, the seconds the screen holds. */
    perDiv(input: number): number;
    active(): number;
    screenSeconds(): number;
    /** The trace is another: the screen is drawn anew, the spectrum is shown. */
    changed(): void;
    spectrum(): void;
}

/** The trace as the screen draws it, what it is of, and what is measured of it. */
export interface MathDrawn extends MathLine { unit: string; values: Float32Array }

let last: { frame: Frame; inputs: Input[] } | undefined;
/** A capture as the screen draws it, read the way the analyses read one. */
export function shownInputs(frame: Frame): Input[] {
    if (last?.frame !== frame) last = { frame, inputs: inputsOf({ ...frame, traces: frame.traces.map(x => x && { ...x, volts: x.shown }) }) };
    return last.inputs;
}

/** A value with its unit. A square has no prefix: a "mV²" would not be a thousandth of a V². */
export function amount(v: number, unit: string, digits = 4): string {
    if (unit === "%") return `${+v.toPrecision(digits)} %`;
    return unit.includes("²") ? `${+v.toPrecision(digits)} ${unit}` : si(v, unit, digits);
}

const OFF = "", TYPED = "=";
const SHOWN = ["Frequency", "Peak to peak", "Max", "Min", "Average", "RMS"] as const;
const UPDATE_MS = 500;
/** The ends of the ladder of the scale knob: 1 nV .. 1e12 a division. */
const FINEST = -27, COARSEST = 36;

/** A cutoff as an expression takes it: 1200 → "2k". */
function cutoff(hz: number): string {
    const v = rung(rungAbove(hz));
    return v >= 1e6 ? `${v / 1e6}M` : v >= 1e3 ? `${v / 1e3}k` : `${v}`;
}

export class MathTrace {
    private readonly was = load("Math", profile.instrument.INSTRUMENT);
    private expression = this.was?.expression ?? OFF;
    /** What the user set of the scale; absent: found by itself. */
    private hand: { perDiv?: number; zero?: number } = { perDiv: this.was?.per_div, zero: this.was?.zero };
    private auto: Scale | undefined;
    private made: { frame: Frame; drawn: MathDrawn; problem: string } | undefined;
    private unit = "V";

    private readonly choose = h("select", { class: "long local", onchange: () => this.chosen(this.choose.value) });
    private readonly typed = h("input", { type: "text", class: "wanted local math-typed", placeholder: "ch1-ch2/lp:10k", title: EXPRESSION_HELP, spellcheck: false, onchange: () => this.set(this.typed.value.trim()) });
    private readonly problem = h("p", { class: "note math-problem" });
    private readonly scaleRange = {
        min: FINEST, max: COARSEST, symbol: "vertical" as const, title: t("Math scale"), invert: true, degrees: 30, unit: "/div",
        marks: () => Array.from({ length: 11 }, (_, k) => this.first + k),
        format: (k: number) => amount(rung(k), this.unit, 3),
        change: (k: number) => this.scale({ perDiv: rung(k) }),
        push: { title: t("Auto"), act: () => this.scale(undefined) },
    };
    /** The lowest rung that has a label: the ladder is far too long to be shown whole, so the ring holds eleven of it. */
    private first = -5;
    private readonly placeRange = {
        min: -100, max: 100, symbol: "zero" as const, title: t("Math position"), degrees: 3, every: 25, unit: "div",
        format: (k: number) => bare(String(+(k / 25).toFixed(2))),
        change: (k: number) => this.scale({ zero: k / 25 }),
        push: { title: t("Auto"), act: () => this.scale(undefined) },
    };
    private readonly scaleKnob: Control<number | undefined> = knob(this.scaleRange);
    private readonly placeKnob: Control<number | undefined> = knob(this.placeRange);
    private readonly outputs = SHOWN.map(() => h("output", { textContent: "—" }));
    private readonly spectrumBox = h("input", { type: "checkbox", class: "local", checked: !!this.was?.spectrum, onchange: () => { this.keep(); this.host.spectrum(); } });
    private readonly body: HTMLElement;
    private readonly calm = new Calm((i, v) => i ? Math.max(Math.abs(v) * 0.005, (this.auto?.perDiv ?? 0) / 50) : Math.abs(v) * 0.001);
    private shownAt = 0;
    private waiting: number | undefined;
    readonly content: readonly HTMLElement[];
    private readonly host: MathHost;

    constructor(host: MathHost) {
        this.host = host;
        const two = bitsOf(profile.available).length > 1;
        const offered: [string, string][] = [
            [OFF, t("Off")],
            ...(two ? [["-", "ch1 − ch2"], ["+", "ch1 + ch2"], ["*", "ch1 × ch2"]] as [string, string][] : []),
            ["lp", t("Low pass")], ["hp", t("High pass")], ["diff", t("Slope")], ["int", t("Integral")],
            [TYPED, t("Expression")],
        ];
        this.choose.append(...offered.map(([value, textContent]) => h("option", { value, textContent })));
        this.body = h("div", {},
            field(t("Expression"), named(this.typed, t("Expression"))),
            this.problem,
            h("div", { class: "knobs" },
                h("figure", { class: "ctl" }, this.scaleKnob.el),
                h("figure", { class: "ctl" }, this.placeKnob.el, h("figcaption", { textContent: "↕" }))),
            h("div", { class: "math-values" }, ...SHOWN.flatMap((name, i) => [h("span", { textContent: t(name) }), this.outputs[i]])),
            h("label", { class: "check" }, this.spectrumBox, h("span", { textContent: t("Spectrum of the math trace") })));
        this.content = [h("div", { class: "math-block" }, h("h4", {}, t("Math")), named(this.choose, t("Math")), this.body)];
        this.show();
    }

    private keep(): void {
        const pack = fresh("Math");
        pack.instrument = profile.instrument.INSTRUMENT;
        pack.expression = this.expression.slice(0, 200);
        pack.spectrum = this.spectrumBox.checked;
        pack.per_div = this.hand.perDiv;
        pack.zero = this.hand.zero;
        save("Math", pack);
    }

    get on(): boolean { return this.expression !== OFF; }
    get text(): string { return this.expression; }
    /** Whether the spectrum is to be of this trace. */
    get spectrum(): boolean { return this.on && this.spectrumBox.checked; }

    /** The two analog inputs the ready choices are of: the first two the instrument has. */
    private pair(): [number, number] {
        const list = bitsOf(profile.available);
        return [list[0], list[1] ?? list[0]];
    }

    /** The expression a ready choice makes. */
    private of(choice: string): string {
        const [a, b] = this.pair(), one = `ch${this.host.active() + 1}`, span = this.host.screenSeconds();
        if (choice === "-" || choice === "+" || choice === "*") return `ch${a + 1}${choice}ch${b + 1}`;
        // the filters at cutoffs that suit the time base: noise goes, or what takes longer than two screens to repeat
        if (choice === "lp") return `${one}/lp:${cutoff(20 / span)}`;
        if (choice === "hp") return `${one}/hp:${cutoff(0.5 / span)}`;
        if (choice === "diff") return `${one}/diff`;
        if (choice === "int") return `${one}/dc/int`;
        return this.expression || `ch${a + 1}-ch${b + 1}`;
    }

    private chosen(choice: string): void {
        this.set(choice === OFF ? OFF : this.of(choice));
        if (choice === TYPED) { this.choose.value = TYPED; this.typed.focus(); }
    }

    /** Another expression: its scale is found anew, the inputs it names are taken. */
    set(expression: string): void {
        this.expression = expression;
        this.hand = {};
        this.keep();
        this.auto = undefined;
        this.made = undefined;
        this.calm.drop();
        this.show();
        this.outputs.forEach(o => o.textContent = "—");
        const named = operands(expression).map(inputNumber).filter((n): n is number => n !== undefined && !!(profile.available >>> n & 1));
        if (expression) this.host.take(named);
        this.host.changed();
    }

    /** The select and what stands under it, as the expression is. */
    private show(): void {
        const e = this.expression;
        const ready = ["-", "+", "*"].find(c => { const [a, b] = this.pair(); return e === `ch${a + 1}${c}ch${b + 1}`; })
            ?? (/^ch\d+\/lp:[\d.]+[kM]?$/.test(e) ? "lp" : /^ch\d+\/hp:[\d.]+[kM]?$/.test(e) ? "hp" : /^ch\d+\/diff$/.test(e) ? "diff" : /^ch\d+\/dc\/int$/.test(e) ? "int" : undefined);
        this.choose.value = e === OFF ? OFF : ready ?? TYPED;
        if (this.typed.value.trim() !== e) this.typed.value = e;
        this.body.hidden = e === OFF;
    }

    /** `undefined` - found by itself again. */
    private scale(patch: { perDiv?: number; zero?: number } | undefined): void {
        this.hand = patch ? { ...this.hand, ...patch } : {};
        this.keep();
        this.auto = undefined;
        this.made = undefined;
        this.host.changed();
    }
    /** The zero was dragged on the screen to `zero` divisions from the middle; undefined: a double tap. */
    move(zero: number | undefined): void { this.scale(zero === undefined ? undefined : { zero: Math.round(zero * 25) / 25 }); }

    /** The trace of `frame`; without an expression none, and where it cannot be worked out, the words why. */
    line(frame: Frame): MathDrawn | undefined {
        if (!this.on) return undefined;
        if (this.made?.frame === frame) return this.made.drawn;
        let worked: Worked | undefined, problem = "";
        try { worked = work(this.expression, shownInputs(frame)); }
        catch (e) { problem = (e as Error).message.split("\n")[0]; }
        let drawn: MathDrawn;
        if (worked) {
            const { v, rate_hz, start_s, unit } = worked;
            const [min, max] = extremes(v);
            // what a tenth of a division of the inputs would hold is not magnified: noise of equal signals is not a signal
            const [a, b] = this.pair(), floor = unit === "V" ? this.host.perDiv(a) / 10 : unit === "V²" ? this.host.perDiv(a) * this.host.perDiv(b) / 10 : 0;
            this.auto = keptScale(this.auto, min, max, floor, profile.divisions_y);
            const perDiv = this.hand.perDiv ?? this.auto.perDiv;
            const zero = this.hand.zero ?? (this.hand.perDiv ? Math.round(-(min + max) / 2 / perDiv) || 0 : this.auto.zero);
            this.unit = unit;
            drawn = { values: v, rate_hz, start_s, unit, perDiv, zero, label: `${this.expression}   ${amount(perDiv, unit, 3)}/div` };
        } else {
            drawn = { values: new Float32Array(0), rate_hz: 1, start_s: 0, unit: "V", perDiv: 1, zero: 0, label: `${this.expression}: ${problem}` };
        }
        this.made = { frame, drawn, problem };
        return drawn;
    }

    /** The trace for the spectrum. */
    trace(): Trace | undefined {
        const frame = this.host.frame(), line = frame && this.line(frame);
        if (!line || line.values.length < 2) return undefined;
        // 0 dB of the spectrum is 1 V; of a trace in another unit it is what one of its divisions holds
        const one = line.unit === "V" ? 1 : line.perDiv;
        return { start: line.start_s, step: 1 / line.rate_hz, values: Float64Array.from(line.values, v => v / one), count: line.values.length };
    }

    /** A capture got onto the screen: what is measured of the trace, written twice a second. */
    see(frame: Frame): void {
        const line = this.line(frame);
        if (!line) return;
        this.refresh();
        const problem = this.made!.problem;
        if (this.problem.textContent !== problem) this.problem.textContent = problem;
        if (!line.values.length) { this.outputs.forEach(o => o.textContent = "—"); return; }
        const a = analyse(line.values, line.rate_hz, line.perDiv * profile.divisions_y / 256);
        this.calm.add([a.period && 1 / a.period, a.max - a.min, a.max, a.min, a.mean, a.rms]);
        this.waiting ??= window.setTimeout(() => {
            this.waiting = undefined;
            this.shownAt = performance.now();
            const unit = this.unit;
            this.calm.take().forEach((v, i) => this.outputs[i].textContent = v === undefined ? "—" : amount(v, i ? unit : "Hz"));
        }, Math.max(0, this.shownAt + UPDATE_MS - performance.now()));
    }

    /** What the badge says: the scale a division, or that the trace cannot be worked out. */
    get told(): string {
        const d = this.made?.drawn;
        return d && d.values.length ? `${amount(d.perDiv, d.unit, 3)}` : "—";
    }

    /** What the knobs show: they are touched only when it changes. */
    private knobs = "";

    /** The knobs as the trace stands. */
    private refresh(): void {
        const d = this.made?.drawn;
        if (!d || !d.values.length) return;
        const now = `${d.perDiv} ${d.zero} ${d.unit}`;
        if (now === this.knobs) return;
        this.knobs = now;
        // about the scale the trace would have by itself, so that the labels stay put while it is turned by hand
        const at = rungAbove(d.perDiv), own = rungAbove(this.auto?.perDiv ?? d.perDiv);
        this.first = Math.min(COARSEST - 10, Math.max(FINEST, (Math.abs(at - own) <= 5 ? own : at) - 5));
        this.scaleKnob.show(at);
        const units = Math.round(d.zero * 25);
        this.placeRange.min = Math.min(-100, units);
        this.placeRange.max = Math.max(100, units);
        this.placeKnob.show(units);
    }
}
