// Probe mode, the part without a page: when something is on the probe and when it is off again.

/** What one capture says of the probe. */
export interface Glance { mean: number; pp: number; clipped: boolean; hum: boolean }

/** The mean and the swing in volts, without the extreme 0.5 %. `low` and `high` - the window of the input, `step` -
    volts of one code. A window that begins at 0 V cuts nothing there: a signal to ground rests on it. */
const counts = new Uint32Array(256); // of the capture being looked at, how often each code

export function glance(v: ArrayLike<number>, rate: number, low: number, high: number, step: number): Glance {
    const n = v.length;
    let sum = 0, railed = 0, min = Infinity, max = -Infinity;
    const under = low < -8 * step ? low + 8 * step : -Infinity, over = high - 8 * step;
    for (let i = 0; i < n; i++) {
        const x = v[i];
        sum += x;
        if (x < min) min = x;
        if (x > max) max = x;
        if (x <= under || x >= over) railed++;
    }
    const k = max > min ? 255 / (max - min) : 0;
    counts.fill(0);
    for (let i = 0; i < n; i++) counts[Math.round((v[i] - min) * k)]++;
    const skip = n * 0.005;
    let bottom = 0, top = 255; // the swing without the extreme 0.5 %
    for (let seen = counts[0]; bottom < 255 && seen <= skip; seen += counts[++bottom]);
    for (let seen = counts[255]; top > 0 && seen <= skip; seen += counts[--top]);
    const mean = sum / n, pp = k ? (top - bottom) / k : 0, least = threshold(high - low);
    const clipped = railed > n * 0.02; // off the window for good, not a glitch or two
    // a probe in the air picks up the mains: a small wave about zero at its frequency
    const hum = !clipped && pp > 0 && Math.abs(mean) < least && pp < 6 * least && mains(v, rate, min + (bottom + top) / 2 / k, pp * 0.2);
    return { mean, pp, clipped, hum };
}

function mains(codes: ArrayLike<number>, rate: number, mid: number, hysteresis: number): boolean {
    let armed = false, first = -1, last = 0, rises = 0;
    for (let i = 0; i < codes.length; i++) {
        if (codes[i] < mid - hysteresis) armed = true;
        else if (armed && codes[i] > mid + hysteresis) {
            armed = false;
            if (first < 0) first = i;
            last = i;
            rises++;
        }
    }
    if (rises < 2) return false;
    const hz = rate * (rises - 1) / (last - first);
    return hz > 45 && hz < 66;
}

/** Volts that tell something is there: more than the noise of the input. */
export const threshold = (window: number): number => Math.max(0.25, 5 / 256 * Math.abs(window));

export const present = (g: Glance, least: number): boolean => g.clipped || !g.hum && (Math.abs(g.mean) > least || g.pp > least);

export type Phase = "waiting" | "tuning" | "reading" | "held";

const TOUCH_MS = 100;    // present this long, over two captures at least: the probe is on
const LIFT_MS = 500;     // absent this long: it is off
const RAIL_MS = 600;     // off the screen this long while read: the input is set anew, once a touch
const DEAF_MS = 400;     // captures taken before the input was set as asked
const TUNE_MS = 20000;   // an instrument that does not say it has tuned; auto set itself takes up to some 15 s

/** Follows the probe over the captures; `see` answers what to do with the instrument. */
export class Touch {
    phase: Phase = "waiting";
    private since = -1;      // when what is being counted began
    private railed = -1;
    private deaf = 0;
    private deadline = 0;
    private size = 0;        // volts of what is read, to know it is gone
    private retuned = false;

    see(g: Glance, now: number, least: number): "tune" | "search" | undefined {
        if (this.phase === "tuning") {
            if (now >= this.deadline) this.tuned(now);
            return undefined;
        }
        if (now < this.deaf) return undefined;
        if (this.phase !== "reading") {
            if (!present(g, least)) { this.since = -1; return undefined; }
            if (this.since < 0) { this.since = now; return undefined; }
            if (now - this.since < TOUCH_MS) return undefined;
            this.retuned = false;
            return this.tune(now);
        }
        const floor = Math.max(least, this.size * 0.15);
        const gone = !g.clipped && (g.hum || Math.abs(g.mean) < floor && g.pp < floor);
        if (!gone) this.size = Math.max(this.size, Math.abs(g.mean), g.pp);
        if (!gone) this.since = -1;
        else if (this.since < 0) this.since = now;
        else if (now - this.since >= LIFT_MS) {
            this.phase = "held";
            this.since = -1;
            this.deaf = now + DEAF_MS;
            return "search";
        }
        if (!g.clipped || this.retuned) this.railed = -1;
        else if (this.railed < 0) this.railed = now;
        else if (now - this.railed >= RAIL_MS) {
            this.retuned = true;
            return this.tune(now);
        }
        return undefined;
    }

    private tune(now: number): "tune" {
        this.phase = "tuning";
        this.since = this.railed = -1;
        this.deadline = now + TUNE_MS;
        return "tune";
    }

    /** The instrument has chosen its settings: what comes from now on is read. */
    tuned(now: number): void {
        if (this.phase !== "tuning") return;
        this.phase = "reading";
        this.since = this.railed = -1;
        this.size = 0;
        this.deaf = now + DEAF_MS;
    }
}
