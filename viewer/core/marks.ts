// The arithmetic of what is written over a trace: the digits of a voltage, the marks of the highest and the lowest value,
// their places at the edge of the screen, the value under the pointer and the place of the box beside it.

/** A number as it is written on the page: no zero before the point. */
export const bare = (number: string): string => number.replace(/^([-−]?)0\./, "$1.");

/** No more digits than a code of the converter ( `step`, volts ) can bear: a coarse range tells tenths only. */
export function written(v: number, step: number): string {
    const digits = Math.abs(v).toFixed(step > 0.5 ? 0 : step > 0.05 ? 1 : 2);
    return +digits ? (v < 0 ? "−" : "") + bare(digits) : "0"; // the noise around 0 is not "minus zero"
}

/** A signal as flat as this is a line on the screen and has no highest and lowest to mark: within a few codes of the
    converter ( `step`, volts ), or a fifth of a division ( `perDiv`, volts ). */
export const flat = (low: number, high: number, step: number, perDiv: number): boolean =>
    high - low <= Math.max(4 * step, 0.2 * perDiv);

/** The lowest and the highest of `values[from..to]`; undefined: there is no value there. */
export function extremes(values: ArrayLike<number>, from: number, to: number): [number, number] | undefined {
    let low = Infinity, high = -Infinity;
    for (let i = Math.max(0, from), end = Math.min(values.length - 1, to); i <= end; i++) {
        const v = values[i];
        if (v < low) low = v;
        if (v > high) high = v;
    }
    return low <= high ? [low, high] : undefined;
}

/** A mark draws back no sooner than this, ms: a peak that one capture has and the next has not stays to be read. */
export const HOLD_MS = 700;

/** A highest ( `up` ) or a lowest value as it is written: digits that change at every capture are not read. */
export class Held {
    private value: number | undefined;
    private since = 0;
    private readonly up: boolean;

    constructor(up: boolean) { this.up = up; }

    /** Takes the value of a capture: one further out than what is written is written at once, one about the same leaves
        it, one that has drawn back by more than `band` is written after HOLD_MS. `live` false: nothing follows, the
        value is written as it is. */
    see(value: number, band: number, now: number, live: boolean): number {
        const out = this.value === undefined ? Infinity : this.up ? value - this.value : this.value - value;
        if (!live || out > band || out < -band && now - this.since >= HOLD_MS) {
            this.value = value;
            this.since = now;
        } else if (out >= -band) this.since = now;
        return this.value!;
    }

    /** Whether what is written still waits to draw back to `value`. */
    waits(value: number, band: number): boolean {
        return this.value !== undefined && (this.up ? this.value - value : value - this.value) > band;
    }
}

/** Where marks of `size` pixels stand in a column from `top` to `bottom`: each as near to where it is wanted ( its
    middle ) as it gets without covering another one or a `blocked` stretch of the column; their order is kept. */
export function stacked(wanted: readonly number[], size: number, top: number, bottom: number,
    blocked: readonly (readonly [number, number])[] = []): number[] {
    const half = size / 2;
    let free: [number, number][] = [[top + half, Math.max(top + half, bottom - half)]]; // where a middle may stand
    for (const [a, b] of blocked) {
        const from = a - half, to = b + half;
        const left = free.flatMap(([lo, hi]): [number, number][] => to <= lo || from >= hi ? [[lo, hi]]
            : [...from >= lo ? [[lo, from] as [number, number]] : [], ...to <= hi ? [[to, hi] as [number, number]] : []]);
        if (left.length) free = left; // a column that is blocked whole takes the marks all the same
    }
    /** The free place nearest to `want` that is not under `least` and not over `most`. */
    const near = (want: number, least: number, most: number): number | undefined => {
        let best: number | undefined;
        for (const [lo, hi] of free) {
            const a = Math.max(lo, least), b = Math.min(hi, most);
            if (a > b) continue;
            const at = Math.min(b, Math.max(a, want));
            if (best === undefined || Math.abs(at - want) < Math.abs(best - want)) best = at;
        }
        return best;
    };
    const order = wanted.map((_, i) => i).sort((a, b) => wanted[a] - wanted[b]), at = new Array<number>(wanted.length);
    let least = -Infinity;
    for (const i of order) {
        at[i] = near(wanted[i], least, Infinity) ?? free[free.length - 1][1];
        least = at[i] + size;
    }
    let most = Infinity; // those pushed against the bottom make room upwards
    for (const i of order.reverse()) {
        if (at[i] > most) at[i] = near(most, -Infinity, most) ?? free[0][0];
        most = at[i] - size;
    }
    return at;
}

/** The value of a trace at time `t`: sample `values[i]` stands at `start + i * step`; with `pairs` two of them are the
    lowest and the highest of one stretch. undefined: the trace has nothing there. */
export function sampleAt(values: ArrayLike<number>, start: number, step: number, t: number, pairs = false): [number, number] | undefined {
    let i = Math.round((t - start) / step);
    if (pairs) i &= ~1;
    if (!(i >= 0 && i < values.length)) return undefined;
    const a = values[i], b = pairs && i + 1 < values.length ? values[i + 1] : a;
    return Number.isNaN(a) || Number.isNaN(b) ? undefined : [Math.min(a, b), Math.max(a, b)];
}

/** A value as the crosshair writes it. The unit and the number of decimals follow the scale the value is read on - the
    volts or the seconds of a division - and not the value itself: while the pointer moves only digits change, the unit
    and the point stay where they are. */
export interface Written { number: string; unit: string }

/** `v` with `decimals`, the minus sign the other marks use; nothing that rounds to zero has one. */
const fixed = (v: number, decimals: number): string => v.toFixed(decimals).replace(/^-(?=0(\.0*)?$)/, "").replace("-", "−");

/** `v` volts on a scale of `perDiv` volts a division: about a five hundredth of a division is the last digit. No unit:
    volts go without one. */
export function voltsWritten(v: number, perDiv: number): Written {
    const decimals = perDiv >= 500 ? 0 : perDiv >= 10 ? 1 : perDiv >= 0.995 ? 2 : perDiv >= 0.0995 ? 3 : perDiv >= 0.00995 ? 4 : 5;
    return { number: bare(fixed(v, decimals)), unit: "" };
}

/** `t` seconds from the trigger on a screen of `perDiv` seconds a division: the unit of ten divisions, a hundredth of a
    division the last digit. */
export function timeWritten(t: number, perDiv: number): Written {
    const span = perDiv * 10 * 1.0001;
    const [k, unit] = span >= 1 ? [1, "s"] : span >= 1e-3 ? [1e3, "ms"] : span >= 1e-6 ? [1e6, "µs"] : [1e9, "ns"];
    const decimals = Math.max(0, Math.min(6, Math.ceil(-Math.log10(perDiv * k / 100) - 1e-9)));
    return { number: fixed(t * k, decimals), unit };
}

/** Where a box of `width` × `height` stands beside a pointer at `x`, `y` in an area of `w` × `h`: below and to the right
    of it, on the other side where there is no room. It does not cover the pointer. */
export function beside(x: number, y: number, width: number, height: number, w: number, h: number, gap = 14): [number, number] {
    const left = x + gap + width > w ? x - gap - width : x + gap;
    const top = y + gap + height > h ? y - gap - height : y + gap;
    return [Math.max(0, left), Math.max(0, Math.min(top, h - height))];
}
