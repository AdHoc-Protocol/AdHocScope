import type { Gapped } from '../column.js';
import type { Arr } from './utils.js';
/**
 * Logical indices in [idx0, idx1] of values whose neighbours (alignment holes aside) are null / NaN / `of.gapValue` or missing;
 * undefined if there are none. With `gapped` false the data is known to hold no gap inside, and only a lone value
 * qualifies.
 */
export declare function isolatedIdxs(ys: Arr, head: number, mask: number, count: number, idx0: number, idx1: number, gapped: boolean, of: Gapped): number[] | undefined;
