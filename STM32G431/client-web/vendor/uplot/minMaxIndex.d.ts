/**
 * Block min/max index over a data array: range min / max / has-gap in O(log n) instead of O(n).
 *
 * The array is split into blocks of BLOCK physical slots under an iterative segment tree holding each node's min,
 * max and whether it holds a gap (null, NaN or the gap value the index was built for; undefined is an alignment hole
 * and is skipped). Superblocks of SUPER
 * slots carry a gap flag too, so gap searches skip clean stretches quickly. Queries scan the partial blocks at the
 * ends and combine whole blocks from the tree.
 *
 * Indexes live per array object (WeakMap). Upkeep is explicit: uPlot marks an array's index dirty when the client
 * may have rewritten it (setData / redraw) and patches the slots of the new rows of a ring.
 *
 * A build costs a full pass (~5 ns / value, about twice a plain scan, since per-block extremes defeat branch
 * prediction), so an index is only built for an array asked for in two different commits with no rewrite in
 * between. Data replaced every frame then never pays for it; static or streamed data gets it from its second frame.
 * A caller that would otherwise scan the whole range twice in this commit (y auto-ranging, then the pixel columns)
 * builds it at once (`now`): the build costs less than the two scans it replaces.
 *
 * A ring column's index is patched, not rebuilt, as rows arrive (mmStreamed), so it pays for itself over the frames:
 * it is built for windows down to 1/16 of the buffer, any other array's from half of it.
 */
import { type Gapped } from './column.js';
type Floats = Float32Array | Float64Array;
/** Whether 4 bytes hold every value of `arr`'s type exactly (8 would be four times a 2-byte column). */
export declare function isNarrow(arr: Arr): boolean;
/** A float array for copies or extremes of `arr`'s values, no wider than they need. */
export declare function floatsFor(arr: Arr, len: number): Floats;
export interface MinMaxIndex {
    /** array length the index covers */
    len: number;
    /** the value that marks a gap besides null / NaN; NaN: none */
    gap: number;
    /** block count = leaf offset; node i combines nodes 2i and 2i+1 (the iterative tree works for any m) */
    m: number;
    mn: Floats;
    mx: Floats;
    gp: Uint8Array;
    /** per-superblock gap flag */
    sgp: Uint8Array;
    /** needs a rebuild before use */
    dirty: boolean;
    /** commit in which the stale index was first asked for since the last rewrite, -1 if not since */
    asked: number;
}
type Arr = ArrayLike<number | null | undefined>;
/** Bench hook: build on the first ask (identity checks render each scene once). */
export declare function setIdxEager(v: boolean): void;
/** Starts a new commit (see the build rule above). */
export declare function mmNextCommit(): void;
/** Query result: [min, max, gap]. min = Infinity / max = -Infinity when the range holds no value. */
export declare const mmOut: Float64Array<ArrayBuffer>;
/** The client may have rewritten any slot of `arr`. */
export declare function mmInvalidate(arr: object): void;
/** `arr` is a ring column: its index will be patched as rows arrive. */
export declare function mmStreamed(arr: object): void;
/** Physical slots [p0, p1] of `arr` were written: re-derives their blocks and the paths up the tree, each once. */
export declare function mmSlotsChanged(arr: Arr, p0: number, p1: number): void;
/**
 * The index for `arr`, or undefined if there's none worth using for a query over `span` values: a stale index is
 * rebuilt only when the query covers enough of the array and the build rule above (or `now`) allows it.
 * `of.gapValue` is the value that marks a gap in this array besides null / NaN.
 */
export declare function mmIndex(arr: Arr, span: number, now?: boolean, of?: Gapped): MinMaxIndex | undefined;
/** min / max / gap of logical range [i, j] (i <= j) of a ring-mapped array into `mmOut`. */
export declare function mmQuery(ix: MinMaxIndex, arr: Arr, head: number, mask: number, i: number, j: number): void;
/**
 * The first logical index from `i` walking in `dir` (up to `stop`, exclusive) whose value is a gap, else `stop`.
 * Gap-free superblocks and blocks that end before `stop` are skipped whole.
 */
export declare function mmNextGap(ix: MinMaxIndex, arr: Arr, head: number, mask: number, i: number, stop: number, dir: number): number;
export {};
