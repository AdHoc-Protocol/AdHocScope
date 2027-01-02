import type { uPlot } from './uPlot.js';
/** T with options K always set: the defaults fill them, so every config merged over the defaults has them. */
export type Filled<T, K extends keyof T> = T & {
    [P in K]-?: Exclude<T[P], undefined>;
};
export type LegendDefaults = Filled<uPlot.Legend, 'show' | 'live' | 'isolate' | 'mount' | 'markers' | 'values'>;
export declare const legendOpts: LegendDefaults;
/** Legend label of the x series. */
export declare const numSeriesLabel = "Value";
export declare const timeSeriesLabel = "Time";
/** Legend formatter for numeric values. */
export declare function numSeriesVal(_u: uPlot, val: number | null | undefined, _seriesIdx: number, dataIdx: number | undefined): string;
export type CursorDefaults = Filled<uPlot.Cursor, 'show' | 'x' | 'y' | 'move' | 'points' | 'left' | 'top'> & {
    focus: Filled<uPlot.Cursor.Focus, 'alpha' | 'dist'>;
    hover: Filled<uPlot.Cursor.Hover, 'skip' | 'bias'>;
    sync: Filled<uPlot.Cursor.Sync, 'setSeries' | 'matchSeries' | 'x'> & {
        filters: Filled<uPlot.Cursor.Sync.Filters, 'pub' | 'sub'>;
    };
};
export declare const cursorOpts: CursorDefaults;
declare const grid: Filled<uPlot.Axis.Grid, 'show' | 'stroke' | 'width' | 'filter'>;
declare const ticks: Filled<uPlot.Axis.Ticks, 'show' | 'stroke' | 'width' | 'filter' | 'size'>;
declare const border: Filled<uPlot.Axis.Border, 'show' | 'stroke' | 'width'>;
export type AxisDefaults = Filled<uPlot.Axis, 'show' | 'scale' | 'side' | 'size' | 'gap' | 'font' | 'lineGap' | 'stroke' | 'labelSize' | 'labelGap' | 'labelFont' | 'space' | 'rotate' | 'alignTo'> & {
    grid: typeof grid;
    ticks: typeof ticks;
    border: typeof border;
};
export declare const xAxisOpts: AxisDefaults;
export declare const yAxisOpts: AxisDefaults;
/** Default point diameter for a line of `width` css px. */
export declare function ptDia(width: number): number;
export type SeriesDefaults = Filled<uPlot.Series, 'show' | 'alpha' | 'scale' | 'idxs'>;
export declare const xSeriesOpts: SeriesDefaults;
export declare const ySeriesOpts: SeriesDefaults;
export type ScaleDefaults = Filled<uPlot.Scale, 'time' | 'auto' | 'hold' | 'distr' | 'log' | 'asinh' | 'dir' | 'ori'>;
export declare const xScaleOpts: ScaleDefaults;
export declare const yScaleOpts: ScaleDefaults;
/** Merges each user config over the x (index 0) or y defaults; axes always get at least an x and a y. */
export declare function withDefaults<T extends object, D extends T>(items: readonly (T | undefined)[], xDefaults: D, yDefaults: D, atLeastXY?: boolean): (T & D)[];
export declare function withDefault<T extends object, D extends T>(o: T | undefined, i: number, xDefaults: D, yDefaults: D): T & D;
export {};
