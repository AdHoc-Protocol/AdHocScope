import { type MinMaxIndex } from '../minMaxIndex.js';
import type { uPlot } from '../uPlot.js';
export declare const BAND_CLIP_FILL = 1;
export declare const BAND_CLIP_STROKE = 2;
export type Arr = ArrayLike<number | null | undefined>;
export declare function seriesX(u: uPlot, si: number): Arr;
export declare function seriesY(u: uPlot, si: number): Arr;
export type MoveToOp = (p: Path2D, x: number, y: number) => void;
export type LineToOp = (p: Path2D, x: number, y: number) => void;
export type RectOp = (p: Path2D, x: number, y: number, w: number, h: number, endRad?: number, baseRad?: number) => void;
export type ArcOp = (p: Path2D, x: number, y: number, r: number, startAngle: number, endAngle: number) => void;
export type BezierCurveToOp = (p: Path2D, cp1x: number, cp1y: number, cp2x: number, cp2y: number, x: number, y: number) => void;
export type OrientCallback<T = unknown> = (series: uPlot.Series.Resolved, dataX: Arr, dataY: Arr, scaleX: uPlot.Scale.Resolved, scaleY: uPlot.Scale.Resolved, valToPosX: uPlot.ValToPos, valToPosY: uPlot.ValToPos, xOff: number, yOff: number, xDim: number, yDim: number, moveTo: MoveToOp, lineTo: LineToOp, rect: RectOp, arc: ArcOp, bezierCurveTo: BezierCurveToOp) => T;
/**
 * Calls `cb` with the series' raw data, its scales and plot box (canvas px) swapped into x / y roles, plus drawing
 * primitives that swap coordinates back for vertical charts - so one builder serves both orientations.
 * Arrays are raw ring buffers: read logical index i at `[(u.head + i) & u.mask]`.
 */
export declare function orient<T>(u: uPlot, seriesIdx: number, cb: OrientCallback<T>): T;
/** Drops them (on destroy): builders are often shared between charts and would keep a destroyed one alive. */
export declare function releaseGeoms(): void;
/**
 * The `orient()` view of one series for one build, resolved in place: each builder factory owns one, so builds
 * allocate nothing for it. `kx`/`bx` (`ky`/`by`) make value → px affine for linear and ordinal scales
 * (px = k * v + b); k is NaN for log / asinh / custom scales, which go through valToPos.
 */
export declare class Geom {
    series: uPlot.Series.Resolved;
    dataX: Arr;
    dataY: Arr;
    scaleX: uPlot.Scale.Resolved;
    scaleY: uPlot.Scale.Resolved;
    valToPosX: uPlot.ValToPos;
    valToPosY: uPlot.ValToPos;
    pxRound: (v: number) => number;
    xOff: number;
    yOff: number;
    xDim: number;
    yDim: number;
    /** x runs horizontally */
    hz: boolean;
    /** logical index step that walks the screen left → right (top → bottom when vertical) */
    dir: number;
    head: number;
    mask: number;
    /** the series' gapValue (NaN: none) and maxGap (Infinity: none) */
    gap: number;
    maxGap: number;
    kx: number;
    bx: number;
    ky: number;
    by: number;
    resolve(u: uPlot, seriesIdx: number): this;
    /** dataY for reading logical range [idx0, idx1] in a per-point loop (see column()): gap values are NaN there. */
    values(idx0: number, idx1: number): Arr;
    /** `gap` under the name column() asks for. */
    get gapValue(): number;
    /** Forgets the chart it was last resolved for. */
    release(): void;
    /** x value → canvas px, unrounded */
    posX(v: number): number;
    /** y value → canvas px, unrounded */
    posY(v: number): number;
    pxX(v: number): number;
    pxY(v: number): number;
    /** Appends (x, y) in this geometry's orientation. */
    lineTo(p: Path2D, x: number, y: number): void;
    /** Appends (x, y) to the line being built (see newLine), in this geometry's orientation. */
    vertex(x: number, y: number): void;
}
/**
 * Closed shapes (markers, bars) split over Path2D chunks of at most 256: Skia rasterizes one path of thousands of
 * subpaths superlinearly (20K circles: ~2.3 s as one path, ~60 ms in chunks).
 */
export declare class Chunks {
    readonly paths: Path2D[];
    private n;
    /** The path for the next shape. */
    next(): Path2D;
}
/**
 * Segments per chunk of a wide stroke. Skia's Ganesh and software rasterizers take superlinear time for one long,
 * self-overlapping stroke wider than a device px (6000 noisy vertices at 2 px: ~120 ms; ~4 ms in chunks).
 */
export declare const STROKE_CHUNK = 64;
/** Whether the series' line also gets stroke chunks: wider than a device px and not dashed (chunks restart dashes). */
export declare function chunkStroke(series: uPlot.Series.Resolved, pxRatio: number): boolean;
/** What a line's vertices are: a polyline, or the knots of a monotone cubic on a horizontal / vertical chart. */
export declare const LINE = 0;
export declare const CURVE = 1;
export declare const CURVE_SWAPPED = 2;
export type LineKind = typeof LINE | typeof CURVE | typeof CURVE_SWAPPED;
/**
 * Starts the series' next line; returns its vertex buffer, with room for `cap` vertices, for loops that write it
 * directly. The paths of the previous line that are still to be drawn from the buffer take their Path2D first.
 */
export declare function newLine(series: uPlot.Series.Resolved, cap?: number): Float32Array<ArrayBuffer>;
/** Ends a direct write of `len` numbers into newLine()'s buffer. */
export declare function setLineLength(len: number): void;
/**
 * The paths of a line-like builder, over the vertices of the series' line: the stroke Path2D and the chunks of a wide
 * one are built when first read. The first stroke of a new line doesn't need either: it goes to the context straight
 * from the vertices (`direct` / `trace`), which costs about half; a line drawn again gets its Path2D.
 */
export declare class LinePaths implements uPlot.Series.Paths {
    clip: Path2D | undefined;
    band: Path2D | [yMinClip: Path2D, yMaxClip: Path2D] | undefined;
    gaps: uPlot.Series.Gaps | undefined;
    readonly flags: number;
    /** stroked by uPlot at least once */
    drawn: boolean;
    private v;
    private len;
    private kind;
    private wide;
    private whole;
    private parts;
    private chunked;
    private area;
    private toX;
    private frX;
    private baseY;
    private hz;
    constructor(v: Float32Array<ArrayBuffer>, len: number, kind: LineKind, wide: boolean);
    /** The canvas px points of a straight line, `pointsLength` numbers; undefined for a curve, or once sealed. */
    vertices(): Float32Array | undefined;
    get pointsLength(): number;
    /** Makes a dropped line's object the paths of a new one. */
    reset(v: Float32Array<ArrayBuffer>, len: number, kind: LineKind, wide: boolean): this;
    get stroke(): Path2D;
    set stroke(p: Path2D);
    /** The line in chunks, when it is wide (see chunkStroke). */
    get chunks(): Path2D[] | undefined;
    /** The line closed down to its baseline; built when first read (uPlot does for a filled series or a band). */
    get fill(): Path2D;
    set fill(p: Path2D);
    /** Sets where `fill` closes the line. */
    closeAt(frX: number, toX: number, baseY: number, hz: boolean): void;
    /** Takes what the vertex buffer is about to lose. */
    seal(): void;
    /**
     * Marks a stroke of the line, in chunks or whole; true when `trace()` should draw it: the first one, with the
     * Path2D(s) not built for something else.
     */
    direct(chunked: boolean): boolean;
    /** Strokes the line from its vertices with the context's current style (see direct). */
    trace(ctx: CanvasRenderingContext2D): void;
    private emit;
    private chunkCount;
    private emitChunk;
}
export declare let colX: Float64Array<ArrayBuffer>;
export declare let colIdx: Float64Array<ArrayBuffer>;
export declare let colIn: Float64Array<ArrayBuffer>;
export declare let colOut: Float64Array<ArrayBuffer>;
export declare let colMin: Float64Array<ArrayBuffer>;
export declare let colMax: Float64Array<ArrayBuffer>;
/** whether the last `columns()` run met a gap */
export declare let colGap: boolean;
/** Bench hook: moves the index threshold (Infinity disables the index). */
export declare function setIdxThreshold(v: number): void;
/**
 * Buckets the values of logical range [idx0, idx1] (trimmed to values at both ends) into pixel columns and fills
 * the col* arrays in screen order. Returns the column count. Columns without values are skipped. Very dense affine
 * ranges come from the block index (galloping on x) instead of a scan; both give the same columns.
 *
 * On affine x the columns are anchored to the data, not to the window: a sample's column is its rounded px from
 * x = 0 plus one whole-px offset, at most 1 px from where a full-resolution line would put it. So a scrolling
 * window keeps its columns and moves them; bucketed by screen px, the samples of a dense line regroup at every
 * step and its spikes and edges shimmer.
 */
export declare function columns(g: Geom, idx0: number, idx1: number, keep?: boolean): number;
/** The client may have rewritten any slot of `arr`: what was kept from it is stale. */
export declare function columnsForget(arr: object): void;
/** Output of trimToValues. */
export declare const trimmed: {
    idx0: number;
    idx1: number;
};
/** Trims logical range [idx0, idx1] to its first & last values into `trimmed`; false when it holds none. */
export declare function trimToValues(g: Geom, idx0: number, idx1: number): boolean;
/**
 * The gaps of one build: the runs of gap values unless the series spans them (`sawGap`: the builder's pass met one),
 * and the breaks past series.maxGap; undefined when the series has neither to show.
 */
export declare function seriesGaps(g: Geom, idx0: number, idx1: number, sawGap: boolean, align: number): uPlot.Series.Gaps | undefined;
/**
 * Pixel ranges of the gap value runs in logical range [idx0, idx1], walked in screen order. The range must start
 * and end on values (see trimToValues), so every run has neighbours. `align` widens a run to its neighbouring
 * values: <= 0 on the leading side, >= 0 on the trailing side. Overlapping runs merge. With a block min/max index,
 * clean blocks and superblocks are skipped whole, so a huge mostly-clean range costs ~ length / 1024.
 */
export declare function findGaps(g: Geom, idx0: number, idx1: number, align: number, ix?: MinMaxIndex | undefined, gaps?: uPlot.Series.Gaps): uPlot.Series.Gaps;
/** The clip that hides a series' gaps: the plot (and beyond) minus each gap's [from, to) px along x. */
export declare function clipGaps(gaps: uPlot.Series.Gaps, ori: uPlot.Orientation, plotLft: number, plotTop: number, plotWid: number, plotHgt: number): Path2D | undefined;
/** Adds a gap, extending the previous one when it starts at the same px. */
export declare function addGap(gaps: uPlot.Series.Gaps, fromX: number, toX: number): void;
/** Default fill baseline: the band edge's scale limit, the low end of a log scale, else 0. */
export declare function seriesFillTo(u: uPlot, seriesIdx: number, bandFillDir: number): number;
/**
 * The band a series is the upper edge of: the first one declared. Its dir decides where the series fills to (one fill
 * can't serve two opposite bands); lines, areas and bars all use this.
 */
export declare function bandOf(u: uPlot, seriesIdx: number): uPlot.Band.Resolved | undefined;
/**
 * Shared tail of the line-like builders: the paths of the line written since newLine() (of `kind`), the fill closed down
 * to `fillTo`, gaps refined into a clip path and band clips. `frX`/`toX` are the screen-ordered first / last stroke x in
 * px, `frY` the first stroke y; `gaps` is undefined when the series spans gaps.
 */
export declare function finishPaths(u: uPlot, seriesIdx: number, g: Geom, frX: number, frY: number, toX: number, idx0: number, idx1: number, gaps: uPlot.Series.Gaps | undefined, kind?: LineKind): LinePaths;
/** px rounding for `pxAlign`: 0 none, 1 whole px, other values snap to multiples of it. */
export declare function pxRoundGen(pxAlign: number): (x: number) => number;
export declare const rectH: RectOp;
export declare const rectV: RectOp;
