import { assign, type FnOf } from './utils.js';
import { join } from './data.js';
import { rangeAsinh, rangeLog, rangeNum } from './range.js';
import { fmtNum } from './axis.js';
import { fmtDate, tzDate } from './date.js';
import { Ring } from './ring.js';
import { _sync } from './sync.js';
import { orient } from './paths/utils.js';
/** setSeries changes, also carried across sync groups */
type SeriesChange = {
    show?: boolean;
    focus?: boolean;
};
/**
 * A small, fast canvas chart for time series, lines, areas, bars & points: linear / log / asinh / custom scales,
 * zero-copy ring buffers for streaming, pan / pinch / wheel interaction, legend, cursor sync, CSS themes, plugins.
 */
export declare class uPlot {
    /** The device pixel ratio used for high-DPI displays. */
    pxRatio: number;
    /** The configured bands for highlighting regions between series. */
    bands: uPlot.Band.Resolved[];
    /** The options object passed to the constructor. Most fields are consumed
     *  once at init and won't react to mutation, but a few are read on each
     *  use - notably `loadStrategy` and `onLoadRange`. Mutate carefully. */
    opts: uPlot.Options;
    /** Ring buffer: physical slot of logical index 0 (the oldest point). */
    head: number;
    /** Ring buffer: `bufferLen - 1` in ring mode, `0xFFFFFFFF` (no wrap) otherwise. */
    mask: number;
    /** Active logical point count. Physical index of logical `i` is `(head + i) & mask`. */
    count: number;
    /** Paged-loader state. `false` when idle, `'past'` or `'future'` while a
     *  `onLoadRange` fetch is in flight. Gestures keep working during this
     *  window - read it from a draw hook to render a shimmer or spinner. */
    loading: false | 'past' | 'future';
    /**
     * How x reacts to new data. `'auto'`: the chart ranges it (all data, or the newest `scales.x.span`); `'tail'`:
     * the user's span, pinned to the newest point; `'none'`: it stays where the user put it (also during a drag).
     */
    follow: uPlot.FollowMode;
    /** The data as drawn: `data`, with ordinal x replaced by logical indices. */
    _data: uPlot.AlignedData;
    /** Normalized padding functions for each side [top, right, bottom, left] */
    padding: FnOf<uPlot.PaddingSide>[];
    /** Calculated padding values in CSS pixels [top, right, bottom, left] */
    _padding: number[];
    /**
     * Creates a uPlot instance.
     * @param opts - Chart options.
     * @param initData - Chart data.
     * @param targ - Target element or a function that receives the instance and an init function.
     *               When passing a function, call `init()` after attaching `self.root` to the DOM.
     */
    constructor(opts: uPlot.Options, initData?: uPlot.AlignedData, targ?: HTMLElement | ((self: uPlot, init: () => void) => void));
    /** The root DOM element containing the chart. */
    root: HTMLElement;
    /** Initialization status: 0 = initializing, 1 = ready. */
    status: 0 | 1;
    /** Width of the plotting area + axes in CSS pixels. */
    width: number;
    /** Height of the plotting area + axes in CSS pixels (excludes title & legend height). */
    height: number;
    /**
     * Canvas 2D rendering context used for plotting area + axes. A chart far out of view releases its canvas (0 × 0):
     * call batch() before reading it.
     */
    ctx: CanvasRenderingContext2D;
    /** Bounding box coordinates of plotting area in canvas pixels (relative to full canvas w/axes). */
    bbox: uPlot.BBox;
    /** cached global DOMRect of plotting area in CSS pixels */
    get rect(): DOMRect;
    private _rect;
    /** Cursor state and options. */
    cursor: uPlot.Cursor.Resolved;
    /** Legend state and options. */
    legend: uPlot.Legend.Resolved;
    /** Series state and options. */
    series: uPlot.Series.Resolved[];
    /** Scales state and options. */
    scales: Record<string, uPlot.Scale.Resolved>;
    /** Axes state and options. */
    axes: uPlot.Axis.Resolved[];
    /** Event hooks, including any added by plugins. */
    hooks: uPlot.Hooks.Arrays;
    /** Current chart data. */
    data: uPlot.AlignedData;
    /** The .u-over DOM element for overlays like cursor and selection. */
    over: HTMLDivElement;
    /** The .u-under DOM element for elements rendered below the plot. */
    under: HTMLDivElement;
    /** Global device pixel ratio, updated on change. */
    static pxRatio: number;
    /** Sets the device pixel ratio and updates dependent elements. */
    setPxRatio: (pxRatio?: number) => void;
    /** Converts a value to horizontal position on the canvas. */
    valToPosH: uPlot.ValToPos;
    /** Converts a value to vertical position on the canvas. */
    valToPosV: uPlot.ValToPos;
    /** After changing data or options in place: re-index, re-range, re-layout and repaint. `redraw(false)` only repaints. */
    redraw: (rebuild?: boolean) => void;
    /**
     * Applies txn's mutations as one commit and paints synchronously, even out of view (other changes paint on the next
     * animation frame, and only while the chart is in view): use it when the canvas is read right after.
     */
    batch: (txn: (self: uPlot) => void, deferHooks?: boolean) => void;
    /** Destroys the chart, removing DOM elements and event listeners. */
    destroy: () => void;
    /** Publishes an event to synchronized charts. */
    pub: (type: string, src: uPlot, x: number, y: number, w: number, h: number, i: number | undefined, opts?: SeriesChange) => void;
    /**
     * Replaces the data: `setData(data)` for plain arrays, `setData(columns, { ring })` for the columns of a `uPlot.Ring`.
     * Fits x to the data unless `fit: false`.
     */
    setData: (data: uPlot.AlignedData, opts?: uPlot.SetDataOpts) => void;
    /**
     * Sets a scale's limits. On x, the view then follows the live tail if it ends there, else stays put;
     * No limits re-fit x to all data (or the newest `scales.x.span`). On other scales explicit limits pin the scale (no auto-ranging)
     * until reset without limits or by a double-click.
     */
    setScale: (scaleKey: string, limits: {
        min: number | undefined;
        max: number | undefined;
    }) => void;
    /** Sets the cursor position (relative to plotting area). */
    setCursor: (opts: {
        left: number;
        top: number;
    }, fireHook?: boolean) => void;
    /** Sets the legend to the values of the specified index. */
    setLegend: (opts: {
        idx?: number;
        idxs?: (number | undefined)[];
    }, fireHook?: boolean) => void;
    /** Toggles series visibility or focus. */
    setSeries: (seriesIdx: number | undefined, opts: {
        show?: boolean;
        focus?: boolean;
    }, fireHook?: boolean) => void;
    /** Adds a series to the chart. */
    addSeries: (opts: uPlot.Series, seriesIdx?: number) => void;
    /** Deletes a series from the chart. */
    delSeries: (seriesIdx: number) => void;
    /** Replaces all bands (`[]` removes them) and redraws. The options objects are copied, not kept. */
    setBands: (bands: uPlot.Band[]) => void;
    /** Sets the width and height of the plotting area + axes (excludes title & legend height). */
    setSize: (opts: {
        width: number;
        height: number;
    }) => void;
    /** Converts a CSS pixel position (relative to plotting area) to the closest data index. */
    posToIdx: (left: number, canvasPixels?: boolean) => number;
    /** Converts a CSS pixel position (relative to plotting area) to a value along the given scale. */
    posToVal: (leftTop: number, scaleKey: string, canvasPixels?: boolean) => number;
    /** Converts a value along the given scale to a CSS (default) or canvas pixel position. Default canvasPixels is false. */
    valToPos: (val: number, scaleKey: string, canvasPixels?: boolean) => number;
    /** Converts a value along x to the closest data index. */
    valToIdx: (val: number) => number;
    /** Updates getBoundingClientRect() cache for cursor positioning. Use when plot's position changes (excluding window scroll & resize). */
    syncRect: (defer?: boolean) => void;
    /** The chart's colors, resolved from CSS custom properties (see uPlot.Theme). */
    theme: uPlot.Theme;
    /** Re-reads the theme colors from CSS and redraws if they changed. Automatic on OS theme changes and on
     *  attribute changes of `<html>` / `<body>`; call it after re-theming any other ancestor. */
    syncTheme: () => void;
    /** uPlot's path-builder factories. */
    /** A deep merge utility function. */
    static assign: typeof assign;
    /** Re-ranges a given min/max by a multiple of the range's magnitude (used internally to expand/snap/pad numeric y scales). */
    static rangeNum: typeof rangeNum;
    /** Re-ranges a given min/max outwards to nearest 10% of given min/max's magnitudes, unless fullMags = true. */
    static rangeLog: typeof rangeLog;
    /** Re-ranges a given min/max outwards to nearest 10% of given min/max's magnitudes, unless fullMags = true. */
    static rangeAsinh: typeof rangeAsinh;
    /** Default numeric formatter using browser's locale: new Intl.NumberFormat(navigator.language).format. */
    static fmtNum: typeof fmtNum;
    /** Creates an efficient formatter for Date objects from a template string, e.g. {YYYY}-{MM}-{DD}. */
    static fmtDate: typeof fmtDate;
    /** Converts a Date into new Date that's time-adjusted for the given IANA Time Zone Name. */
    static tzDate: typeof tzDate;
    /** Outer joins multiple data tables on table[0] values. */
    static join: typeof join;
    static addGap: uPlot.Series.AddGap;
    static clipGaps: uPlot.Series.ClipPathBuilder;
    /** Helper function for grabbing proper drawing orientation vars and fns for a plot instance (all dims in canvas pixels). */
    static orient: typeof orient;
    /** Returns a pub/sub instance shared by all plots using the provided key. */
    static sync: typeof _sync;
    /** Ring buffer columns a decoder writes into and charts read in place. */
    static Ring: typeof Ring;
}
export default uPlot;
export declare namespace uPlot {
    export import AlignedData = globalThis.uPlot.AlignedData;
    export import Options = globalThis.uPlot.Options;
    export import Theme = globalThis.uPlot.Theme;
    export import Orientation = globalThis.uPlot.Orientation;
    export import PaddingSide = globalThis.uPlot.PaddingSide;
    export import DrawOrderKey = globalThis.uPlot.DrawOrderKey;
    export import BBox = globalThis.uPlot.BBox;
    export import Plugin = globalThis.uPlot.Plugin;
    export import DateFormatterFactory = globalThis.uPlot.DateFormatterFactory;
    export import LocalDateFromUnix = globalThis.uPlot.LocalDateFromUnix;
    export import TypedArray = globalThis.uPlot.TypedArray;
    export import SetDataOpts = globalThis.uPlot.SetDataOpts;
    export import XY = globalThis.uPlot.XY;
    export import FollowMode = globalThis.uPlot.FollowMode;
    export import Series = globalThis.uPlot.Series;
    export import Band = globalThis.uPlot.Band;
    export import Scale = globalThis.uPlot.Scale;
    export import Axis = globalThis.uPlot.Axis;
    export import Hooks = globalThis.uPlot.Hooks;
    export import Cursor = globalThis.uPlot.Cursor;
    export import Range = globalThis.uPlot.Range;
    export import Legend = globalThis.uPlot.Legend;
    export import LoadStrategy = globalThis.uPlot.LoadStrategy;
    export import LoadStrategyContext = globalThis.uPlot.LoadStrategyContext;
    type ValToPos = (val: number, scale: uPlot.Scale.Resolved, dim: number, off: number) => number;
}
