/**
 * A value counts as present unless it's null, undefined, NaN (Float64Array buffers mark gaps with NaN) or `gap`, the
 * series' gapValue (integer columns can't hold NaN). No gap value is NaN, which equals nothing.
 */
export declare const hasValue: (v: number | null | undefined, gap?: number) => v is number;
/** Binary search for the index of the value closest to `num` in an ascending (non-ring) array. */
export declare function closestIdx(num: number, arr: ArrayLike<number>, lo?: number, hi?: number): number;
/** Result of `scanMinMax`: [min, max], [Infinity, -Infinity] when the range holds no value. */
export declare const minMaxOut: Float64Array<ArrayBuffer>;
/**
 * min/max of the values in logical range [i0, i1] into `minMaxOut`.
 * `sorted` 1 / -1 (ascending / descending) reads only the edges; `log` ignores values <= 0; `gap` as in hasValue.
 */
export declare function scanMinMax(data: ArrayLike<number | null | undefined>, i0: number, i1: number, sorted: number, log: boolean, head: number, mask: number, gap?: number): void;
type Table = [xs: number[], ...ys: (number | null | undefined)[][]];
/**
 * Outer-joins tables [[x, y1, y2...], ...] on their x values into one aligned table.
 * `nullModes[table][series]` picks NULL_REMOVE / NULL_RETAIN (default) / NULL_EXPAND per series.
 */
export declare function join(tables: Table[], nullModes?: number[][]): Table;
export {};
