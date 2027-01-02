// Catching words off the gap-free sample stream: waits on a quiet line, then takes everything from the first edge to the
// next long quiet. A line that does not pause comes in pieces, each continued where its reader says the last whole byte
// ended. Pure: samples in codes of the ADC in, words out. Nothing is lost between two words, unlike between two captures.

export interface Caught {
    codes: Float32Array;
    start: number; // the sample of the first edge
    cut: boolean;  // longer than a word may be, or samples of it were lost
    joined: boolean; // it goes on where the piece before it ended
}

/** What takes the words. Of a cut one it may answer how many samples it has read: the rest begins the next piece. */
export type Take = (caught: Caught) => number | void;

const QUIET_BITS = 12; // more than a byte of ones with its parity and stop: only a pause is this long
const LEAD_BITS = 2;
const MEASURE_EDGES = 24;

/**
 * Catches the words of a line whose speed nobody has set: the first traffic tells it, and is then cut into words as any
 * later one - nothing of it is lost for the measuring.
 */
export class Listener {
    baud = 0; // 0: not measured yet
    private catcher: Catcher | undefined;
    private readonly held: Float32Array; // the line since a little before its first edge
    private readonly before: number;     // how much of the quiet is kept ahead of it
    private length = 0;
    private level = 0;
    private edges = 0;
    private first = 0;
    private last = 0;
    private readonly floor: number;
    private readonly rate: number;
    private readonly measure: (codes: Float32Array) => number;
    private readonly word: Take;

    /** baud: 0 if unknown; measure: the speed the samples speak, 0 - they do not say. */
    constructor(floor: number, rate: number, baud: number, measure: (codes: Float32Array) => number, word: Take) {
        this.floor = floor;
        this.rate = rate;
        this.measure = measure;
        this.word = word;
        this.before = Math.ceil(rate * 0.05);
        this.held = new Float32Array(baud ? 0 : Math.ceil(rate * 1.1) + 2 * this.before);
        if (baud) this.tune(baud);
    }

    /** Takes the speed: the words from here on are cut by its pause. */
    tune(baud: number): void {
        if (this.catcher && Math.abs(baud / this.baud - 1) < 0.1) return;
        this.baud = baud;
        const bit = this.rate / baud;
        // a tenth of a second, or what two dozen bytes take on a slow line: so often a line that does not pause is told
        const piece = Math.max(Math.round(this.rate / 10), Math.round(240 * bit));
        this.catcher = new Catcher(this.floor, Math.round(QUIET_BITS * bit), Math.round(LEAD_BITS * bit), piece, this.word);
    }

    break(): void {
        this.catcher?.break();
        this.length = this.edges = 0;
    }

    feed(codes: Float32Array): void {
        if (this.catcher) { this.catcher.feed(codes); return; }
        for (let i = 0; i < codes.length; i++) {
            const v = codes[i];
            if (!this.length) this.level = v;
            this.held[this.length++] = v;
            if (Math.abs(v - this.level) > this.floor) {
                this.level = v;
                if (!this.edges++) this.first = this.length;
                this.last = this.length;
            }
            if (!this.edges) {
                if (this.length >= 2 * this.before) { this.held.copyWithin(0, this.length - this.before, this.length); this.length = this.before; }
                continue;
            }
            // enough edges, or the traffic ended, or a second of it has passed
            if (this.edges < MEASURE_EDGES && this.length - this.last < this.before && this.length - this.first < this.rate) continue;
            const traffic = this.held.subarray(0, this.length), baud = this.measure(traffic);
            this.length = this.edges = 0;
            if (!baud) continue; // a glitch
            this.tune(baud);
            this.catcher!.feed(traffic);
            this.catcher!.feed(codes.subarray(i + 1));
            return;
        }
    }
}

export class Catcher {
    private idle = 0;   // the level of the quiet line
    private quietRun = 0;
    private state: "seek" | "armed" | "taking" = "seek";
    private peak = 0;
    private holdLevel = 0; // the level the line holds, and for how long
    private held = 0;
    private readonly ring: Float32Array; // the quiet before the word
    private ringAt = 0;
    private ringCount = 0;
    private readonly taken: Float32Array;
    private length = 0;
    private lead = 0;
    private joined = false;
    private readonly floor: number;
    private readonly quiet: number;
    private readonly word: Take;

    /** floor: codes a signal has to leave the quiet level by; quiet: samples of quiet that end a word and must precede it;
        margin: samples of quiet kept before the word; max: the longest word, in samples. */
    constructor(floor: number, quiet: number, margin: number, max: number, word: Take) {
        this.floor = floor;
        this.quiet = quiet;
        this.word = word;
        this.ring = new Float32Array(Math.max(1, margin));
        this.taken = new Float32Array(max);
    }

    /** Samples were lost: what was being taken is not whole, and the line has to be quiet anew. */
    break(): void {
        if (this.state === "taking") this.emit(true);
        this.seek();
    }

    private seek(): void {
        this.state = "seek";
        this.quietRun = 0;
        this.ringCount = this.length = 0;
        this.joined = false;
    }

    feed(codes: ArrayLike<number>): void {
        for (let i = 0; i < codes.length; i++) {
            const v = codes[i];
            if (this.state === "taking") this.take(v);
            else if (this.state === "armed") {
                if (Math.abs(v - this.idle) > this.floor) this.begin(v);
                else {
                    this.idle += (v - this.idle) / 64;
                    this.remember(v);
                }
            } else {
                // a level that holds for a whole quiet time is the quiet line
                if (this.quietRun && Math.abs(v - this.idle) <= this.floor) this.idle += (v - this.idle) / Math.min(++this.quietRun, 64);
                else { this.idle = v; this.quietRun = 1; this.ringCount = 0; }
                this.remember(v);
                this.taken[this.length++] = v;
                if (this.quietRun >= this.quiet) this.state = "armed";
                else if (this.length === this.taken.length) { // never quiet: a line that does not pause
                    this.lead = this.peak = this.held = 0;
                    this.idle = NaN; // told when the line holds a level
                    this.state = "taking";
                    this.piece();
                }
            }
        }
    }

    private remember(v: number): void {
        this.ring[this.ringAt] = v;
        this.ringAt = (this.ringAt + 1) % this.ring.length;
        if (this.ringCount < this.ring.length) this.ringCount++;
    }

    private begin(v: number): void {
        const n = this.ring.length;
        for (let i = 0; i < this.ringCount; i++) this.taken[i] = this.ring[(this.ringAt - this.ringCount + i + n) % n];
        this.length = this.lead = this.ringCount;
        this.state = "taking";
        this.quietRun = 0;
        this.peak = 0;
        this.held = 0;
        this.take(v);
    }

    private take(v: number): void {
        this.taken[this.length++] = v;
        this.remember(v); // the next word may come right after this one ends
        const away = Math.abs(v - this.idle);
        if (away > this.peak) this.peak = away;
        // "quiet" is near the idle level as this word swings: a high bit may sit a little below a high line
        this.quietRun = away <= Math.max(this.floor, this.peak * 0.4) ? this.quietRun + 1 : 0;
        if (Math.abs(v - this.holdLevel) <= this.floor && this.held) this.held++;
        else { this.holdLevel = v; this.held = 1; }
        // the line may hold a level other than its quiet one was ( its sender has just been switched on ): no byte holds
        // a level this long, so that is its quiet now
        if (this.quietRun >= this.quiet || this.held >= this.quiet) {
            if (this.quietRun < this.quiet) this.idle = this.holdLevel;
            this.emit(false);
            this.joined = false;
            this.state = "armed";
        } else if (this.length === this.taken.length) this.piece();
    }

    /** As much as a word may be has come and it goes on: what its reader has not read begins the next piece. */
    private piece(): void {
        const read = this.emit(true);
        if (!read || read < 0 || read > this.length) { this.seek(); return; }
        this.taken.copyWithin(0, read, this.length);
        this.length -= read;
        this.lead = 0;
        this.joined = true;
    }

    /** The quiet at the end stays: a last byte of ones is as high as the quiet line. */
    private emit(cut: boolean): number | void {
        return this.word({ codes: this.taken.slice(0, this.length), start: this.lead, cut, joined: this.joined });
    }
}
