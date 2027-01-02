import { type MinMaxIndex } from '../minMaxIndex.js';
import type { Arr, Geom } from './utils.js';
/** Output of extrema(): min, max (inf / -inf without values) and whether there's a null / NaN / gap value. */
export declare const ext: Float64Array<ArrayBuffer>;
export declare function extrema(ys: Arr, ix: MinMaxIndex | undefined, head: number, mask: number, i0: number, i1: number, gapValue: number): void;
/**
 * The last logical index in [i, iTo] with `sgn * x px < lim`, which i must satisfy; `sgn` is the direction of px
 * along the data. Gallops, so a bucket costs the log of its length.
 */
export declare function bucketEnd(g: Geom, i: number, iTo: number, sgn: number, lim: number): number;
