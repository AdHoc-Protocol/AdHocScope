/** Redraws a second of a gliding chart unless `scales.x.smooth` says otherwise. */
export declare const GLIDE_FPS = 30;
/**
 * How fast one chart's data grows (x units per arrival, ms between arrivals) and where its gliding edge is. Only the
 * data's x and the arrival times count: timestamps need not be the wall clock.
 */
export declare class Glide {
    /** the right edge, x units */
    edge: number;
    /** the edge last given to the x scale: another x.max means someone else moved it */
    shown: number;
    /** the newest x seen */
    newest: number;
    private mark;
    private at;
    private wait;
    private step;
    private jit;
    private seen;
    private odd;
    private moved;
    /** Takes the newest x as of `now` (ms); a jump back, or ahead by more than `maxStep`, is another data set. */
    sample(x: number, now: number, maxStep: number): void;
    reset(): void;
    /** whether the data arrives steadily enough to glide */
    get on(): boolean;
    /** how far the edge runs behind the newest x: one interval, more when arrivals jitter */
    get lag(): number;
    /** whether a sample is expected within `ms` of `now`: its redraw moves the edge too */
    expects(now: number, ms: number): boolean;
    /** whether samples stopped coming */
    stale(now: number): boolean;
    /** Starts (again) from x value `edge`: no time has passed for it. */
    start(edge: number, now: number): void;
    /**
     * Moves the edge to `now`: at the data's rate, faster or slower to stay `lag` behind, never back and never past the
     * newest x. A backlog of several intervals (a hidden tab) is skipped.
     */
    advance(now: number): number;
}
/** One frame of a gliding chart; false once it has nothing left to move. */
export type GlideFrame = (now: number) => boolean;
export declare function startGlide(fn: GlideFrame): void;
export declare function stopGlide(fn: GlideFrame): void;
