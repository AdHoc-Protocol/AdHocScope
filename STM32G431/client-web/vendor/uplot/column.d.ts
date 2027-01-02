/**
 * Value columns as the per-point loops read them: always Float64 (plain arrays as they are). A loop that has seen one
 * typed array kind is about twice as fast as one that has seen two, and past four kinds V8 makes its element read
 * generic for good, for every chart of the page (measured: a redraw of 200k points, 8 → 43 ms with eight column types).
 * So a window of any other type is copied into a shared Float64 buffer at the same physical slots - a native copy.
 * A column with a gap value gets NaN in its place: testing for it in the loops costs every series 6-19%.
 */
type Arr = ArrayLike<number | null | undefined>;
/**
 * What says a column's gap value (NaN: none): a series, or NO_GAP. Passed in place of the number, which, fractional
 * as NaN is, would be boxed anew by every call that isn't inlined.
 */
export type Gapped = {
    readonly gapValue: number;
};
export declare const NO_GAP: Gapped;
type Typed = Float64Array | Float32Array | Int32Array | Uint32Array | Int16Array | Uint16Array | Int8Array | Uint8Array | Uint8ClampedArray;
export declare const CHUNK = 1024;
/** The view of the CHUNK slots of `src` from `at` (a multiple of CHUNK) on. */
export declare function chunkOf(src: Typed, at: number): Typed;
/**
 * Whether columns of three or more typed array types are in use: the block index reads raw columns, and past two types
 * that costs it enough that a scan of the Float64 copy wins up to a higher density.
 */
export declare function mixedColumns(): boolean;
/** Notes the type of column `ys`; true where the loops want a Float64 copy of it instead. */
export declare function seeColumn(ys: Arr): boolean;
/** Frees the copy buffers: they are as long as the longest column read so far. */
export declare function releaseColumns(): void;
/**
 * `ys` (ring buffers: logical i at physical slot (head + i) & mask) for reading logical range [idx0, idx1] at the same
 * slots, with no gap value in it. Valid until the next call for this `slot`.
 */
export declare function column(ys: Arr, of: Gapped, head: number, mask: number, idx0: number, idx1: number, slot?: number): Arr;
export {};
