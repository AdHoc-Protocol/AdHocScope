import type { uPlot } from './uPlot.js';
/** Increments base^exp × mult for exp in [minExp, maxExp), recording each one's decimal precision in fixedDec. */
export declare function genIncrs(base: number, minExp: number, maxExp: number, mults: number[]): number[];
/** integer-only increments, for counts and ordinal indices */
export declare const wholeIncrs: number[];
export declare const numIncrs: number[];
/** Sub-second increments for time axes: whole ms when timestamps are in ms, else fractions of a second. */
export declare function subSecIncrs(ms: number): number[];
/**
 * The first increment from `incrs` that leaves at least `minSpace` px between ticks across `dim` px, skipping
 * ones too fine for float64 at this magnitude, into `out` as [incr, space px] - [0, 0] if none fits.
 */
export declare function findIncr(minVal: number, maxVal: number, incrs: number[], dim: number, minSpace: number, out: [number, number]): [number, number];
/** Multiples of `incr` within [scaleMin, scaleMax]; `forceMin` starts exactly at scaleMin (ordinal indices). */
export declare function numAxisSplits(_u: uPlot, _axisIdx: number, scaleMin: number, scaleMax: number, incr: number, _space: number, forceMin?: boolean, out?: number[]): number[];
/** 1, 2, … 9 × each power of the base from scaleMin's magnitude up to scaleMax. */
export declare function logAxisSplits(u: uPlot, axisIdx: number, scaleMin: number, scaleMax: number, _incr?: number, _space?: number, _forceMin?: boolean, out?: number[]): number[];
/** Log splits on each side of the linear zone [-linthresh, linthresh], plus 0. */
export declare function asinhAxisSplits(u: uPlot, axisIdx: number, scaleMin: number, scaleMax: number, _incr?: number, _space?: number, _forceMin?: boolean, out?: number[]): number[];
export declare function log10AxisValsFilt(u: uPlot, splits: number[], axisIdx: number, _space?: number, _incr?: number, out?: (number | undefined)[]): (number | undefined)[];
export declare function log2AxisValsFilt(u: uPlot, splits: number[], axisIdx: number, _space?: number, _incr?: number, out?: (number | undefined)[]): (number | undefined)[];
export declare const fmtNum: (val: number) => string;
export declare function numAxisVals(_u: uPlot, splits: (number | undefined)[], _axisIdx?: number, _space?: number, incr?: number, out?: uPlot.Axis.StaticValues): uPlot.Axis.StaticValues;
/**
 * A built-in label formatter that leaves `out` as it is while the tick values and the increment repeat, as they do in
 * most frames of a pan or a live tick: even a label found by its value costs an allocation (the number as a map key).
 * Only for formatters whose labels depend on nothing else; one per axis (what each of its buffers holds is kept).
 */
export declare function memoVals(fmt: uPlot.Axis.DynamicValues): uPlot.Axis.DynamicValues;
/** Axis font as [canvas font with px scaled by DPR, scaled px, css px]. */
export type ScaledFont = [string, number, number];
export declare function scaleFont(font: string, pxRatio: number): ScaledFont;
/** Re-scales an axis's canvas fonts after a DPR change. */
export declare function rescaleFonts(axis: uPlot.Axis.Resolved, pxRatio: number): void;
export declare const SIDE_TOP = 0;
export declare const SIDE_RIGHT = 1;
export declare const SIDE_BOTTOM = 2;
export declare const SIDE_LEFT = 3;
export declare const SIDE_IDX: Readonly<Record<uPlot.Axis.Side, number>>;
export declare const SIDES: readonly uPlot.Axis.Side[];
/** Default axis size (css px) of both x and y axes. */
export declare const AXIS_SIZE = 50;
/**
 * Default side padding: room for the edge labels of a perpendicular axis when this side has no axis of its own
 * (a third of the default axis size top/bottom, half of it left/right).
 */
export declare function autoPadSide(_u: uPlot, side: uPlot.Axis.Side, sidesWithAxes: readonly boolean[]): number;
