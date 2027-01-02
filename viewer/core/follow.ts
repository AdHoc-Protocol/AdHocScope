// The panel of an instrument that has keys of its own, followed by the screen. The instrument tells a group of settings
// after every change of it, ours too: only what differs from what was sent to it last was changed past this page. It is
// told to the screen once it has stopped changing, so a report of an older turn of a knob does not turn the knob back.
//
// A page that comes to an instrument does not set it just because it has a panel stored: others may have set it - a
// person at its knobs, another viewer, a program, an AI through the gateway. Where the driver can not tell that nobody
// has ( Device.fresh ), it sends nothing and takes what stands: adopt().

import { COLUMNS, type ChannelSettings, type Settings, type Told } from "./device.ts";

const SETTLE_MS = 300;
type Value = number | boolean;
type Put = (told: Told) => void;

export class Follow {
    private readonly ours = new Map<string, Value>();
    private readonly heard = new Map<string, { value: Value; put: Put }>();
    /** The screen took what stood, and nothing has been sent from it since: until something is, a driver writes nothing
        of its own accord ( a level kept at its volts, a noise reject, a threshold ). */
    guest = false;
    /** Heard before the panel of the page was sent: what adopt() takes, if the page does not send its own. */
    private readonly early = new Map<string, { value: Value; put: Put }>();
    private timer: ReturnType<typeof setTimeout> | undefined;
    private readonly tell: (told: Told) => void;
    private readonly atLevel: ((told: Told, code: number) => void) | undefined;

    /** `atLevel` writes what the trigger level code of the instrument means for the screen: in volts it depends on the
        scale, so it is written anew when an input changes. */
    constructor(tell: (told: Told) => void, atLevel?: (told: Told, code: number) => void) {
        this.tell = tell;
        this.atLevel = atLevel;
    }

    /** `value` of `key` is on its way to the instrument: what was heard of it before is older. */
    sent(key: string, value: Value): void {
        this.ours.set(key, value);
        this.heard.delete(key);
        this.early.clear();
        this.guest = false;
    }

    /** The screen takes what the instrument has, instead of the instrument what the screen has: for a page that comes
        to an instrument others have set. Takes the place of the first push. */
    adopt(): void {
        this.guest = true;
        for (const [key, told] of this.early) this.heard.set(key, told);
        this.early.clear();
        this.flush();
    }

    /** The link is gone: nothing is known of the instrument any more. */
    reset(): void {
        clearTimeout(this.timer);
        this.ours.clear();
        this.heard.clear();
        this.early.clear();
        this.guest = false;
    }

    /** What the instrument was last known to have. */
    last(key: string): Value | undefined { return this.ours.get(key); }

    /** The instrument has `value` of `key`; `put` writes what that means for the screen. Before the panel of the page
        was sent nothing is taken: it is kept for adopt(). */
    has(key: string, value: Value, put: Put): void {
        if (!this.ours.size && !this.guest) {
            this.early.set(key, { value, put });
            return;
        }
        if (this.ours.get(key) === value) { this.heard.delete(key); return; }
        this.heard.set(key, { value, put });
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.flush(), SETTLE_MS);
    }

    private flush(): void {
        const told: Told = {};
        const last = (key: string) => key === "level" ? 1 : 0; // its volts are of the scale and the input told now
        for (const [key, { value, put }] of [...this.heard].sort((a, b) => last(a[0]) - last(b[0]))) {
            this.ours.set(key, value);
            put(told);
        }
        const code = this.ours.get("level");
        if (told.channels && !this.heard.has("level") && typeof code === "number") this.atLevel?.(told, code);
        this.heard.clear();
        if (told.time || told.channels || told.taken || told.trigger) this.tell(told);
    }
}

export function timeTo(told: Told, patch: NonNullable<Told["time"]>): void {
    Object.assign(told.time ??= {}, patch);
}

export function channelTo(told: Told, input: number, patch: Partial<ChannelSettings>): void {
    Object.assign((told.channels ??= [])[input] ??= {}, patch);
}

export function takenTo(told: Told, input: number, on: boolean): void {
    (told.taken ??= [])[input] = on;
}

export function triggerTo(told: Told, patch: NonNullable<Told["trigger"]>): void {
    Object.assign(told.trigger ??= {}, patch);
}

/** The panel as it will be once `told` is taken: what a report means in volts is of that. */
export function overlaid(s: Settings, told: Told): Settings {
    return { ...s, ...told.time, ...told.trigger, channel: s.channel.map((c, i) => ({ ...c, ...told.channels?.[i] })) };
}

/** The place of a ladder whose `score` is the least, `now` unless another is better: of the time base whose sampling is
    the one an instrument tells. */
export function bestPlace(places: number, now: number, score: (place: number) => number): number {
    let best = now, least = score(now);
    for (let i = 0; i < places; i++) {
        const own = score(i);
        if (own < least) [best, least] = [i, own];
    }
    return best;
}

/** Of the V/div places that call for input range `range`, the one nearest to `now`; undefined - none does. For an
    instrument that tells its input range and not the V/div of its screen. */
export function placeOfRange(places: number, now: number, range: number, rangeAt: (place: number) => number): number | undefined {
    let best: number | undefined;
    for (let v = 0; v < places; v++)
        if (rangeAt(v) === range && (best === undefined || Math.abs(v - now) < Math.abs(best - now))) best = v;
    return best;
}

/* A board is asked for the trigger at a part of its record, and the record and the rate it takes need not be those
   asked: it cuts a record to its memory and takes the nearest rate its clocks make. Only its answer tells both, so the
   place is worked out again from the answer and, where it differs, sent once more. Without that the trigger stands left
   of where the panel has it, and the left of the screen stays empty. */

/** An order whose answer is waited for: the place of the trigger on the screen ( columns ), the seconds of the screen,
    the rate asked and the permille sent. */
export interface Placing { position: number; screen: number; rate: number; permille: number }

/** The permille of a record of `length` samples at `rate` that puts the trigger at `position` of `screen` seconds. */
export const placed = (position: number, screen: number, rate: number, length: number): number =>
    Math.min(1000, Math.max(0, Math.round(position / COLUMNS * rate * screen / length * 1000)));

/** What a report of the board means for the order `p`: "other" - it answers something else ( the time bases are two
    times apart or more ); "settled" - the trigger is where asked; a number - the permille to send. */
export function replaced(p: Placing, rate: number, length: number, permille: number): number | "other" | "settled" {
    if (permille !== p.permille || !length || !(Math.abs(Math.log(rate / p.rate)) < 0.5)) return "other";
    const want = placed(p.position, p.screen, rate, length);
    return Math.abs(want - permille) > 1 ? want : "settled";
}
