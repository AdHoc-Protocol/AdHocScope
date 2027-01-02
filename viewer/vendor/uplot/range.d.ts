import type { uPlot } from './uPlot.js';
/** Snaps [min, max] out to whole powers of `base` (`fullMags`) or to the next multiple within the magnitude, into `out`. */
export declare function rangeLog(min: number, max: number, base: number, fullMags: boolean): [number, number];
export declare function rangeLog<T extends uPlot.Range.MinMax>(min: number, max: number, base: number, fullMags: boolean, out: T): T;
/** rangeLog that keeps an exact zero edge (asinh scales are linear through 0). */
export declare function rangeAsinh(min: number, max: number, base: number, fullMags: boolean): [number, number];
export declare function rangeAsinh<T extends uPlot.Range.MinMax>(min: number, max: number, base: number, fullMags: boolean, out: T): T;
/** Default fraction of the data span added on each side of an auto-ranged linear scale. */
export declare const rangePad = 0.1;
export declare const autoLimit: uPlot.Range.Limit;
/**
 * Linear range around [dataMin, dataMax]: padded, snapped to a tenth of the span's magnitude and clamped by
 * soft / hard limits. Either a full config, or a padding fraction (`extra` adds a soft 0 limit on each side).
 * The range goes into `out` (a range function's own tuple), else into a new one.
 */
export declare function rangeNum(dataMin: number, dataMax: number, cfg: number | uPlot.Range.Config, extra?: boolean): [number, number];
export declare function rangeNum<T extends uPlot.Range.MinMax>(dataMin: number, dataMax: number, cfg: number | uPlot.Range.Config, extra: boolean | undefined, out: T): T;
/**
 * rangeNum over the extents in `mm`, in place. The per-commit form: fractional numbers passed as arguments would be
 * boxed by the call.
 */
export declare function rangeIn(mm: uPlot.Range.Extents, cfg: number | uPlot.Range.Config, extra?: boolean): uPlot.Range.Extents;
/** Whether both extents are there (neither is NaN). */
export declare function isRange(data: uPlot.Range.Extents): boolean;
export declare function rangeDataX(_u: uPlot, data: uPlot.Range.Extents): uPlot.Range.MinMax;
export declare function rangePaddedY(_u: uPlot, data: uPlot.Range.Extents): uPlot.Range.MinMax;
export declare function rangeLogScale(u: uPlot, data: uPlot.Range.Extents, scaleKey: string): uPlot.Range.MinMax;
export declare function rangeAsinhScale(u: uPlot, data: uPlot.Range.Extents, scaleKey: string): uPlot.Range.MinMax;
/** Default `scale.clamp` for log scales: values <= 0 map to a tenth of the scale's min. */
export declare function clampScale(_u: uPlot, _val: number, scaleMin: number): number;
