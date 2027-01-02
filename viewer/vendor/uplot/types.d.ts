declare namespace uPlot{
    /** A chart: what callbacks, hooks and plugins receive as `self` / `u`. */
    export type uPlot = import( './uPlot.js' ).uPlot;

    /** Which way a scale runs across the plot. */
    export type Orientation = 'horizontal' | 'vertical';

    /**
     * A union of all JavaScript standard TypedArrays.
     * uPlot heavily optimizes for TypedArrays to avoid memory overhead and garbage collection
     * associated with standard JS Arrays of numbers.
     */
    export type TypedArray =
        Int8Array
        | Uint8Array
        | Int16Array
        | Uint16Array
        | Int32Array
        | Uint32Array
        | Uint8ClampedArray
        | Float32Array
        | Float64Array;

    /**
     * The primary data format for uPlot.
     *
     * It is a "Columnar" format (array of arrays), where:
     * - Index 0: The X-Axis values (usually timestamps in seconds). Must be sorted ascending.
     * - Index 1+: The Y-Axis values for each series.
     *
     * @example
     * [
     *   [100, 200, 300], // X-Values (Time)
     *   [10,  20,  50],  // Series 1 Y-Values
     *   [null, 5,  15]   // Series 2 Y-Values (with a gap)
     * ]
     *
     * Note: While standard arrays allow mixed types (number | null | undefined),
     * using TypedArrays for numeric data is recommended for performance with large datasets (>100k points).
     */
    export type AlignedData = TypedArray[] | [ xValues: number[] | TypedArray, ...yValues: ( ( number | null | undefined )[] | TypedArray )[], ]

    /**
     * The columns of a scatter / bubble series (`series.xy`): its own x and y, one point per index, in no order (NaN:
     * no point). Every series of such a chart has its own. The chart reads them in place: after rewriting them, or
     * replacing them in `u.series[i].xy`, call `u.setData( u.data )`.
     */
    export interface XY{
        x: TypedArray;
        y: TypedArray;
        /** Marker diameters in css px. Default: `points.size`. */
        size?: TypedArray;
        /** Indices into the `palette` of `scatter`. */
        color?: TypedArray;
    }

    /** How x reacts to new data, see `u.follow`. */
    export type FollowMode = 'auto' | 'tail' | 'none';

    /** Options of `setData`. */
    export interface SetDataOpts{
        /**
         * The data's columns are those of this `uPlot.Ring`, the way to stream: it gives the chart `head` and `count`, and
         * tells which rows are new since this chart's last call, so that the rest is not read again. Rows rewritten in
         * place need `ring.changed()`.
         */
        ring?: import( './ring.js' ).Ring;
        /**
         * true (default): fit x to all the data (or the newest `scales.x.span`) and keep following it.
         * false: x reacts per the current follow mode - keeps fitting all data, tracks the live tail at a fixed
         * span, or stays put once the user moved into history. An explicit `setScale('x')` in the same tick wins.
         */
        fit?: boolean;
    }

    /**
     * Namespace for Scale Ranging logic.
     * Controls how uPlot determines the visible min/max of an axis based on the data.
     */
    export namespace Range{
        /**
         * A simple tuple representing the visible bounds of a scale.
         * [min, max]. Values can be undefined if no data is present.
         */
        export type MinMax = [ min: number | undefined, max: number | undefined ];

        /** What a range function is given: the data's [min, max], NaN where there is none. */
        export type Extents = [ min: number, max: number ];

        /**
         * A custom function to calculate the range for a scale.
         *
         * @param self - The uPlot instance.
         * @param data - The [min, max] of the visible data on this scale, NaN where there is none. It's the scale's own
         *   tuple: write the result into it and return it, and no tuple is made per commit
         *   (`uPlot.rangeNum( data[0], data[1], pad, extra, data )` does).
         * @param scaleKey - The key of the scale being calculated (e.g. 'x', 'y').
         * @returns A MinMax tuple representing the final scale boundaries (read at once, not kept).
         */
        export type Function = ( self: uPlot, data: Extents, scaleKey: string ) => MinMax;

        /**
         * When a soft limit applies (data must be on the limit's side, e.g. dataMin ≥ min.soft):
         *   - `'never'`;
         *   - `'always'`;
         *   - `'beyond-pad'`: when the padded data still doesn't reach the limit;
         *   - `'within-pad'`: when the limit falls inside the padding.
         */
        export type SoftMode = 'never' | 'always' | 'beyond-pad' | 'within-pad';

        /** Per-boundary (min OR max) configuration for `Scale.range`. */
        export interface Limit{
            /** Padding multiplier of the `dataMax − dataMin` magnitude. e.g. `0.1`
             *  pads the boundary outwards by 10 % of the data range. Default `0`. */
            pad?: number;

            /**
             * Soft boundary. The scale snaps to this value when the data is close
             * (per `mode`), but yields once data crosses it. Common use: pin the
             * y-axis to start at `0` for non-negative data with `min.soft = 0`,
             * but still drop below if the data goes negative.
             */
            soft?: number | undefined;

            /** When `soft` applies. Default `'never'`. */
            mode?: SoftMode;

            /** Hard clamp. The scale never exceeds this value, even if data does. */
            hard?: number;
        }

        /** `Scale.range` shape that pads / clamps both ends with separate rules. */
        export interface Config{
            /** Min-boundary rules (pad, soft, hard). */
            min: Range.Limit;
            /** Max-boundary rules. */
            max: Range.Limit;
        }
    }

    /** Map of all scales on this chart, keyed by scale id (`'x'`, `'y'`, custom). */
    export interface Scales{
        [key: string]: Scale;
    }

    /** Which sides of the chart have any axis rendered. Order: top, right,
     *  bottom, left. Passed to per-side padding callbacks so they can short-
     *  circuit when no axis is consuming that edge. */
    type SidesWithAxes = [ top: boolean, right: boolean, bottom: boolean, left: boolean ];

    /**
     * One side of the chart's outer padding, in CSS pixels.
     *   - `number`   fixed padding.
     *   - `undefined`     let uPlot decide based on axes (default).
     *   - function   recomputed each layout cycle; useful when the axis label
     *                size depends on data being rendered.
     *
     * `cycleNum` is `0` for the initial call at construction, then counts
     * passes of uPlot's iterative size-converging loop (`1`..`3`); higher
     * values mean uPlot is re-trying after axis sizes changed.
     */
    export type PaddingSide =
        number
        | undefined
        | ( ( self: uPlot, side: Axis.Side, sidesWithAxes: SidesWithAxes, cycleNum: number ) => number );

    /** `[top, right, bottom, left]` padding around the plot area, CSS pixels.
     *  Each side is independent; `undefined` lets uPlot derive a default from the
     *  axes on that side. */
    export type Padding = [ top: PaddingSide, right: PaddingSide, bottom: PaddingSide, left: PaddingSide ];

    /**
     * Configuration for the Chart Legend (the table showing series names and values).
     */
    export interface Legend{
        /**
         * Whether to display the legend.
         * Default: true
         */
        show?: boolean;

        /**
         * Whether the legend values update dynamically as the cursor moves.
         * Default: true
         */
        live?: boolean;

        /**
         * Interaction mode for clicking series in the legend.
         * false: Click toggles visibility of the clicked series; Ctrl/Meta+Click isolates it.
         * true: Click isolates the clicked series (others hide); Ctrl/Meta+Click toggles.
         * Default: false
         */
        isolate?: boolean;

        /**
         * Column headings of a table legend: each series row then holds one cell per column, filled by
         * `series.values`. Unset: one value per series (`series.value`). Needs `live`; read at construction.
         */
        columns?: readonly string[];

        /** Configuration for the colored markers in the legend */
        markers?: Legend.Markers;

        /**
         * Callback to render the legend into a custom DOM element.
         * Useful if you want the legend outside the chart div.
         * @param self - uPlot instance.
         * @param el - The legend <table> or <div> element uPlot created.
         */
        mount?: ( self: uPlot, el: HTMLElement ) => void;

        // -- Runtime read-back (don't set in opts) --

        /** Current data index displayed in the legend (the cursor's `dataIdx`
         *  for the X scale). `undefined` while the cursor is outside the plot. */
        idx?: number | undefined;
        /** Per-series data indices, after `cursor.dataIdx` refinement. Series 0
         *  carries the X index; series 1+ may differ if a `dataIdx` callback
         *  remaps them (e.g. nearest-non-null). */
        idxs?: ( number | undefined )[] | undefined;
        /** Current formatted values for each series. Set by uPlot from
         *  `series[i].value` / `values` callbacks, in place. Read-only. */
        values?: Legend.Values;
    }

    export namespace Legend{
        /**
         * Defines the width (in CSS pixels) of the series marker line in the legend.
         * The marker is the small colored box or line next to the series name.
         *
         * Can be a static number or a function that returns a number based on the series index.
         * @example 2
         * @example (u, i) => i === 0 ? 0 : 2 // Hide marker for first series
         */
        export type Width = number | ( ( self: uPlot, seriesIdx: number ) => number );

        /**
         * Defines the border color of the series marker.
         * Maps to the CSS `border-color` property.
         *
         * Can be a static CSS color string or a function.
         * @example "red"
         * @example "#ff0000"
         * @example (u, i) => u.series[i].stroke // Match the series line color
         */
        export type Stroke =
            CSSStyleDeclaration['borderColor']
            | ( ( self: uPlot, seriesIdx: number ) => CSSStyleDeclaration['borderColor'] );

        /**
         * Defines the border style (dash) of the series marker.
         * Maps to the CSS `border-style` property.
         * Use this to make the legend marker dashed or dotted to match the chart line.
         *
         * @example "solid"
         * @example "dashed"
         * @example (u, i) => i % 2 === 0 ? "solid" : "dashed"
         */
        export type Dash =
            CSSStyleDeclaration['borderStyle']
            | ( ( self: uPlot, seriesIdx: number ) => CSSStyleDeclaration['borderStyle'] );

        /**
         * Defines the background color/fill of the series marker.
         * Maps to the CSS `background` property.
         *
         * @example "red"
         * @example "linear-gradient(...)"
         * @example (u, i) => u.series[i].fill
         */
        export type Fill =
            CSSStyleDeclaration['background']
            | ( ( self: uPlot, seriesIdx: number ) => CSSStyleDeclaration['background'] );

        /** One legend cell (undefined shows as "--"). */
        export type Cell = string | number | undefined;

        /** A legend row's cells: one per `legend.columns` entry, else one. */
        export type Value = Cell[];

        /**
         * The rows of all series: index `i` corresponds to `series[i]`.
         * This is what `u.legend.values` returns at runtime; the arrays are refilled in place.
         */
        export type Values = Value[];

        /**
         * Configuration interface for the visual markers in the legend.
         * These options are nested under `opts.legend.markers`.
         */
        export interface Markers{
            /**
             * Whether to show the colored markers next to series names.
             * Default: true
             */
            show?: boolean;

            /**
             * Configuration for the marker's border width.
             * Default: 2 (if not specified)
             */
            width?: Legend.Width;

            /**
             * Configuration for the marker's border color (stroke).
             * Defaults to the series' `stroke` color if not provided.
             */
            stroke?: Legend.Stroke;

            /**
             * Configuration for the marker's fill/background color.
             * Defaults to the series' `fill` color if not provided.
             */
            fill?: Legend.Fill;

            /**
             * Configuration for the marker's border style (solid, dashed, etc.).
             * Default: "solid"
             */
            dash?: Legend.Dash;
        }
    }
    /**
     * Compiles a template string like `{YYYY}-{MM}-{DD} {HH}:{mm}:{ss}` into a
     * fast `(date) => string` formatter. Tokens follow uPlot's own micro-syntax
     * (not strftime). See `uPlot.fmtDate` for the runtime implementation.
     */
    export type DateFormatterFactory = ( tpl: string ) => ( date: Date ) => string;

    /**
     * Returns a `Date` whose getter methods report wall-clock fields in the
     * desired timezone - used to render time axes / legends in a fixed
     * timezone regardless of the browser's locale. Built from `uPlot.tzDate`.
     *
     * @param ts  Unix timestamp. Seconds by default, milliseconds when
     *            `Options.ms === 1`.
     */
    export type LocalDateFromUnix = ( ts: number ) => Date;

    /** A layer in `opts.drawOrder` (painted in order; default `['axes', 'series']`). */
    export type DrawOrderKey = 'axes' | 'series';

    /**
     * Main configuration interface for main uPlot.
     * Passed as the first argument to the constructor.
     */
    export interface Options{
        /**
         * Chart title displayed at the top (plain text).
         */
        title?: string;

        /**
         * ID attribute to set on the chart's root container `<div>`.
         * Useful for CSS selectors or DOM access.
         */
        id?: string;

        /**
         * Class name(s) to add to the chart's root container `<div>`.
         * Use space-separated strings for multiple classes.
         */
        class?: string;

        /** Width of the plot area + axes in CSS pixels. Excludes the title and
         *  the inline legend (those add to the root container's height). */
        width: number;

        /** Height of the plot area + axes in CSS pixels. Excludes the title and
         *  the inline legend. */
        height: number;

        /** Initial chart data. Identical effect to passing it as the second
         *  constructor argument; option form is convenient when the whole chart
         *  is declared as a single object. */
        data?: AlignedData;

        /**
         * Custom timezone resolver - produces `Date` instances whose getter
         *  fields are in the desired timezone. Use to render time axes / legends
         *  in a fixed zone (e.g. UTC, "America/New_York") regardless of the
         *  user's locale. See `uPlot.tzDate(date, tzName)` for the helper.
         */
        tzDate?: LocalDateFromUnix;

        /**
         * Override the built-in date-template compiler. Lets you replace
         * `uPlot.fmtDate`'s output with one from `date-fns`, `dayjs`, etc.
         */
        fmtDate?: DateFormatterFactory;

        /**
         * Time-axis data unit.
         *   - `1e-3` (default): X values are **Unix seconds** (multiplied by
         *     1000 internally to construct `Date`s).
         *   - `1`            : X values are **Unix milliseconds** (no scaling).
         */
        ms?: 1e-3 | 1;

        /**
         * Layer order during draw. Default `["axes", "series"]` paints the
         * grid behind the data; `["series", "axes"]` puts the grid on top
         * (useful for sparse / heatmap-style overlays).
         */
        drawOrder?: DrawOrderKey[];

        /**
         * Snap horizontal / vertical lines (axes, grid, ticks, paths) to the
         * pixel grid for crisp rendering.
         *   - `true`  / `1` snap to nearest pixel (default).
         *   - `false` / `0` allow sub-pixel positioning. Smoother for very
         *                   slow scrolls / animations, slightly blurrier
         *                   for static charts.
         *
         * A line's x is snapped only where its points stand 4 px apart or more;
         * closer ones keep their place.
         *
         * Unset on a live window (`scales.x.smooth`): what moves (series, x grid
         * and ticks) is not snapped, the value axes are.
         */
        pxAlign?: boolean | number;

        /**
         * Series configuration. Index 0 is the **X series** (timestamps).
         * Indices 1..n are Y series. Each entry's order in the array
         * fixes its z-order during draw and its position in the legend.
         */
        series?: Series[];

        /**
         * Filled regions between two series (high/low envelopes, confidence
         * intervals). Each band names the upper- and lower-bound series indices.
         */
        bands?: Band[];

        /**
         * Scales keyed by id. A chart needs at least `'x'` and one Y scale.
         * Multiple Y scales (`'y'`, `'price'`, `'vol'`) live side-by-side via
         * separate axes; dependent scales link via `Scale.from`.
         */
        scales?: Scales;

        /**
         * Visual axes - ticks, gridlines, value labels. Each axis references
         * a scale by `scale` key and lives on a `side`. Multiple axes may
         * reference the same scale for opposing-side rendering.
         */
        axes?: Axis[];

        /**
         * Outer padding around the plot area, `[top, right, bottom, left]` in
         * CSS pixels. `undefined` per-side lets uPlot derive it from axis labels.
         */
        padding?: Padding;

        /** Legend appearance, isolation behaviour, custom mount. */
        legend?: Legend;

        /** Cursor crosshair, hover points, sync and focus options. */
        cursor?: Cursor;

        /**
         * Lifecycle hooks: per hook a callback or an array of them, fired in order before the plugins' ones.
         */
        hooks?: Hooks.ArraysOrFuncs;

        /**
         * Plugins - bundles of `opts` mutation + hooks. Run in order; opts
         * mutations from earlier plugins are visible to later ones.
         */
        plugins?: Plugin[];

        /**
         * Device pixel ratio override. Defaults to `window.devicePixelRatio`.
         * Forcing `1` halves the canvas size on retina screens - significant
         * memory / fillrate savings, at the cost of sharpness on hairlines.
         */
        pxRatio?: number;

        /**
         * Draw series lines through WebGPU where the browser has it on a real GPU (default true): less CPU on pages
         * with many or wide live charts. A chart is drawn this way only when it looks the same: opaque solid lines,
         * fills no later than the first line, no visible points, bands, `draw` / `drawSeries` hooks or a `drawOrder`
         * that paints over the series; otherwise canvas 2D draws it all.
         *
         * The lines are then on a second canvas over `u.ctx.canvas`, not in it: set false where code reads or copies
         * the chart's pixels.
         */
        gpu?: boolean;

        /**
         * Paged-buffer loader. The browser holds a window over a much larger server-side
         * dataset; when the user pans past a buffer edge uPlot fires this callback. The
         * client fetches from the server, writes into the chart's `uPlot.Ring`
         * (`reserve` / `at` / `prepend`, or `append`), and calls `setData(columns, { ring, fit: false })`
         * before resolving the promise.
         *
         * Pointer and wheel gestures **stay live** while the fetch is in flight - the
         * user's pan continues into empty space past the loaded edge, and the data
         * backfills underneath when the chunk arrives. The `loading` flag on the
         * instance is exposed so a draw hook can render a shimmer / spinner if desired.
         * Edge detection itself *is* gated on `loading` to prevent simultaneous fires
         * for the same side.
         *
         * The `range` argument carries direction in its sign:
         *   - `from < to`  → fetch *future* data (extending the right edge).
         *   - `from > to`  → fetch *past* data (extending the left edge).
         *
         * Both values are in the X scale's units (typically Unix seconds for a time scale).
         *
         * If unset, panning past either loaded edge is permitted - the view drifts into
         * empty space (Android-overscroll style) without firing any request.
         */
        onLoadRange?: ( range: { from: number, to: number } ) => Promise<void> | void;

        /**
         * How much data to request when {@link onLoadRange} fires. Five named presets
         * plus a function form for full control. Default: `'auto'`.
         *
         *   - **`'gap'`** - fetch exactly the gap between the buffer edge and the visible
         *     window's offending edge. Conservative; a fast pan will hit the edge again
         *     immediately and trigger another fetch.
         *
         *   - **`'viewport'`** - fetch one full visible-span beyond the gap. Typical
         *     Mapbox / RecyclerView pattern (keep one viewport buffered on each side).
         *
         *   - **`'velocity'`** - measure pan velocity (units / sec) over the last ~150 ms
         *     and request `velocity × 1.5 s` of data ahead. Handles flings well; trading
         *     platforms (TradingView, Bloomberg) use this shape.
         *
         *   - **`'gesture'`** - at fire time, look at how far x has moved during the
         *     current pointer gesture and fetch `2 ×` that much beyond the gap.
         *     Matches the user's intent: "however far I've dragged so far, fetch enough
         *     for me to keep going at least that far again".
         *
         *   - **`'auto'`** *(default)* - the gap plus `max('viewport', 'velocity', 'gesture')`.
         *     The combined heuristic that's friendly to slow scrubs *and* fast flings.
         *
         *   Every preset's request is capped at `8 × visibleSpan`.
         *
         *   - **function** - `(ctx) => ({from, to})`. Receives full context (visible
         *     span, buffer edges, view edges, velocity, gesture span, side). Return the
         *     range to fetch, or `undefined` to suppress this fire.
         */
        loadStrategy?: LoadStrategy;
    }

    /** Context passed to a custom `loadStrategy` function. */
    export interface LoadStrategyContext {
        /** `'past'` if the view crossed the buffer's oldest point, `'future'` if it
         *  crossed the newest. */
        side: 'past' | 'future';
        /** Current visible window edges (X-scale units). */
        viewMin: number;
        viewMax: number;
        /** Current loaded-buffer edges (X-scale units). */
        bufMin: number;
        bufMax: number;
        /** `viewMax - viewMin`. */
        visibleSpan: number;
        /** Most recent X-scale velocity in units per second. Positive = scrolling
         *  toward newer data, negative = toward older. Computed from the last
         *  ~150 ms of pan / wheel motion. `0` if quiescent. */
        velocity: number;
        /** Units the X-scale has shifted since the current pointer gesture started.
         *  Signed: negative = panned into the past, positive = into the future.
         *  `0` outside an active drag. */
        gestureSpan: number;
    }

    export type LoadStrategy =
        | 'gap'
        | 'viewport'
        | 'velocity'
        | 'gesture'
        | 'auto'
        | ( ( ctx: LoadStrategyContext ) => { from: number, to: number } | undefined );

    /**
     * The chart's colors, resolved from CSS custom properties set on `.uplot` or any ancestor:
     * `--u-text`, `--u-grid`, `--u-ticks`, `--u-border`, `--u-cursor`, `--u-bg`. Unset ones derive from the
     * inherited text color, so charts follow the page's light/dark theme. Read as `u.theme`; `u.syncTheme()`
     * re-reads them (automatic on OS theme changes and on attribute changes of `<html>` / `<body>`).
     */
    export interface Theme{
        /** Axis values & labels (also the title & legend via CSS). Default: the inherited text color. */
        text: string;
        /** Grid lines. Default: the text color at 7% opacity. */
        grid: string;
        /** Tick marks. Default: `grid`. */
        ticks: string;
        /** Axis border lines. Default: `grid`. */
        border: string;
        /** Crosshair lines (drawn by CSS; here for plugins). Default: `#607D8B`. */
        cursor: string;
        /** Fill of hollow points. Default: the color scheme's background (`Canvas`). */
        bg: string;
    }

    /**
     * A rectangle: `u.bbox` (the plot area, in canvas pixels relative to the canvas)
     * or a cursor point's box from `cursor.points.bbox` (CSS pixels relative to the plot area).
     */
    export interface BBox{
        /** X of the top-left corner. */
        left: number;

        /** Y of the top-left corner. */
        top: number;

        /** Width of the box. */
        width: number;

        /** Height of the box. */
        height: number;
    }

    export namespace Cursor{
        /**
         * A simple tuple representing a 2D coordinate point [x, y].
         * Used for returning the adjusted position of the cursor (`cursor.move`).
         * @example [100, 200] // 100px left, 200px top
         */
        export type LeftTop = [ left: number, top: number ];

        /**
         * A callback to refine or override the index of the data point the cursor is hovering over.
         * By default, uPlot finds the closest index by X-distance. You can use this to add logic
         * like skipping specific data types, snapping to the next valid point, etc.
         *
         * @param self - The uPlot instance.
         * @param seriesIdx - The index of the series being queried (0 for X, 1+ for Y).
         * @param closestIdx - The data index uPlot calculated based on geometry (scatter charts: undefined, no shared x).
         * @param xValue - The value on the x-scale at the cursor position (scatter charts: undefined).
         * @returns The corrected data index, or undefined to indicate no hover.
         */
        export type DataIdxRefiner = ( self: uPlot, seriesIdx: number, closestIdx: number | undefined, xValue: number | undefined ) => number | undefined;

        /**
         * A callback to adjust the pixel position of the cursor.
         * Used for "snapping" the cursor to a grid line, a data point, or restricting movement.
         *
         * @param self - The uPlot instance.
         * @param mouseLeft - The raw pointer X position (CSS pixels) relative to the plot area.
         * @param mouseTop - The raw pointer Y position (CSS pixels) relative to the plot area.
         * @returns A [left, top] tuple of the adjusted coordinates.
         */
        export type MousePosRefiner = ( self: uPlot, mouseLeft: number, mouseTop: number ) => LeftTop;

        /**
         * Namespace for "Cursor Points" (The dots that appear on the lines when you hover).
         */
        export namespace Points{
            /**
             * Determines if the hover point is shown.
             * Can be a boolean or a function returning an HTMLElement.
             * Unlike Series points (which are drawn on Canvas), Cursor points can be DOM elements.
             */
            export type Show = boolean | ( ( self: uPlot, seriesIdx: number ) => HTMLElement );

            /**
             * Determines the diameter of the hover point.
             */
            export type Size = number | ( ( self: uPlot, seriesIdx: number ) => number );

            /**
             * Returns a Bounding Box (Rect) for the cursor point.
             * Used if the point isn't a perfect circle (e.g., a bar chart highlight rect).
             */
            export type BBox = ( self: uPlot, seriesIdx: number ) => uPlot.BBox;

            /**
             * The stroke width (border thickness) of the hover point.
             */
            export type Width = number | ( ( self: uPlot, seriesIdx: number, size: number ) => number );

            /**
             * The stroke color (border color) of the hover point.
             */
            export type Stroke =
                CSSStyleDeclaration['borderColor']
                | ( ( self: uPlot, seriesIdx: number ) => CSSStyleDeclaration['borderColor'] );

            /**
             * The fill color of the hover point.
             */
            export type Fill =
                CSSStyleDeclaration['background']
                | ( ( self: uPlot, seriesIdx: number ) => CSSStyleDeclaration['background'] );
        }

        /**
         * Configuration object for `opts.cursor.points`.
         * Controls the appearance of the indicators under the cursor line.
         */
        export interface Points{
            /** Logic to show/hide the point or create a DOM element for it. */
            show?: Points.Show;

            /**
             * If true, only one point (the closest one in Y) is shown at a time.
             * Requires `cursor.focus.prox >= 0` to enable proximity calculation.
             */
            one?: boolean;

            /** Diameter of the point in CSS pixels. */
            size?: Points.Size;

            /**
             * Custom bounding box logic.
             * If provided, `size` is ignored, and this defines the hit area/visual area.
             */
            bbox?: Points.BBox;

            /** Border width of the point. */
            width?: Points.Width;

            /** Border color. */
            stroke?: Points.Stroke;

            /** Background color. */
            fill?: Points.Fill;
        }

        /**
         * Namespace for Chart Synchronization (linking multiple charts together).
         */
        export namespace Sync{
            /**
             * A function to filter sync events. Returns true to allow, false to block.
             * `type` is `'mousemove'` (cursor position; `x, y` in the sender's CSS px over a plot of
             * size `w, h`, `i` its hovered index), `'dblclick'` (scale reset) or `'setSeries'`.
             */
            export type Filter = ( type: string, client: uPlot, x: number, y: number, w: number, h: number, i: number | undefined ) => boolean;

            export interface Filters{
                /** Filter for events leaving this chart (Published). */
                pub?: Filter;
                /** Filter for events entering this chart (Subscribed). */
                sub?: Filter;
            }

            /** This chart's series for series `pubSeriesIdx` of the sending chart: -1 for none, undefined (as received) for all. */
            export type SeriesIdxMatcher = ( sub: uPlot, pub: uPlot, pubSeriesIdx: number | undefined ) => number | undefined;
        }

        /**
         * Configuration object for `opts.cursor.sync`.
         */
        export interface Sync{
            /**
             * The Sync Group Key.
             * Charts with the same `key` will talk to each other (without one the chart syncs with no other).
             */
            key?: string | undefined;

            /**
             * The group's charts follow each other's x pan / zoom gestures (a double-click reset is shared anyway); x
             * values must mean the same in all of them (e.g. timestamps). An app's own `setScale('x')` stays local.
             * Default: false.
             */
            x?: boolean;

            /**
             * If true, toggling a series visibility on one chart toggles it on synced charts.
             */
            setSeries?: boolean;

            /** Maps series between charts for `setSeries` sync. Default: same index. (Cursor positions sync by relative position.) */
            matchSeries?: Sync.SeriesIdxMatcher;

            /** Filters to ignore specific sync events. */
            filters?: Sync.Filters;
        }

        /**
         * Options for how the cursor finds the "hovered" data point along the X-axis.
         */
        export interface Hover{
            /**
             * Proximity Threshold (X-axis).
             * If the cursor is further than `prox` pixels from a data point, no point is hovered.
             * Can be a number or a function for dynamic calculation.
             * undefined/Infinity means "always snap to closest".
             */
            prox?: number | undefined | ( ( self: uPlot, seriesIdx: number, closestIdx: number, xValue: number ) => number | undefined );

            /**
             * Directional Bias.
             * 0: None (closest).
             * 1: Forward (only look at data points to the right/future).
             * -1: Backward (only look at data points to the left/past).
             */
            bias?: -1 | 0 | 1;

            /**
             * A Set of values to ignore.
             * If the data at the current index is in this set (e.g. null, undefined),
             * uPlot will keep scanning for a valid neighbor.
             */
            skip?: Set<number | null | undefined>;
        }

        /**
         * Options for how the cursor determines which Series is "Focused" (highlighted) along the Y-axis.
         */
        /**
         * Focus: the series nearest the cursor (or hovered in the legend) stays opaque, the others dim to `alpha`.
         */
        export interface Focus{
            /**
             * Maximum distance in CSS pixels from the cursor to a series' point for it to be focused.
             * Negative disables focus (default `-1`).
             */
            prox: number;

            /** Opacity of the series that aren't focused, 0…1. Default 0.3; 1 turns dimming off. */
            alpha?: number;

            /**
             * Custom distance calculation function.
             * Overrides standard Euclidean or Y-distance logic for determining "closest" series.
             */
            dist?: ( self: uPlot, seriesIdx: number, dataIdx: number, valPos: number, curPos: number ) => number;
        }
    }

    /**
     * Cursor Configuration & Runtime State.
     * Controls the crosshair, hover points, legend tracking and cross-chart sync.
     * Pan / zoom gestures are built in and not configured here.
     */
    export interface Cursor{
        /**
         * Master switch for the cursor.
         * If false, no crosshairs, hover points, or legend updates will occur on mouseover.
         * Default: true
         */
        show?: boolean;

        /**
         * Show the vertical crosshair line?
         * Default: true
         */
        x?: boolean;

        /**
         * Show the horizontal crosshair line?
         * Default: true
         */
        y?: boolean;

        /**
         * The current horizontal position of the cursor in CSS pixels.
         * Relative to the top-left of the *plotting area* (not the canvas/div).
         * -10 if the cursor is outside the plot.
         * Use `setCursor()` to move it programmatically.
         */
        left?: number;

        /**
         * The current vertical position of the cursor in CSS pixels.
         * Relative to the top-left of the plotting area.
         */
        top?: number;

        /**
         * The "closest" data index to the cursor's position along the X-axis.
         * This is the raw result of the binary search/proximity check.
         * Read-only at runtime.
         */
        idx?: number | undefined;

        /**
         * A custom function to refine or override the `idx`.
         * Allows logic like: "Don't hover if the point is null (a gap)" or "Snap to the previous valid point".
         * If undefined, defaults to using `idx` directly.
         */
        dataIdx?: Cursor.DataIdxRefiner | undefined;

        /**
         * An array storing the active data index for *each* series.
         * Index `i` corresponds to `series[i]`.
         *
         * Why an array?
         * With a shared x these are usually all the same; scatter series (`series.xy`) each have their own points,
         * so the cursor might be hovering index 10 of Series A but index 50 of Series B.
         */
        idxs?: ( number | undefined )[] | undefined;

        /**
         * A custom function to refine the cursor's pixel position.
         * Called on every cursor update. Use this to implement "Snapping" behavior
         * (e.g., force the crosshair to stick exactly to the grid lines or data points).
         * @returns [left, top] tuple.
         */
        move?: Cursor.MousePosRefiner;

        /**
         * Configuration for the "Hover Points" (the circles drawn on the line under the cursor).
         */
        points?: Cursor.Points;

        /**
         * Configuration for synchronizing this cursor with other charts.
         */
        sync?: Cursor.Sync;

        /**
         * Configuration for "Focus" behavior (highlighting the series closest to the cursor).
         */
        focus?: Cursor.Focus;

        /**
         * Configuration for X-axis hover logic (proximity, bias, skipping).
         */
        hover?: Cursor.Hover;

        /**
         * The most recent legend MouseEvent (click / hover on a legend row); undefined until the first.
         * Useful for accessing modifier keys (Ctrl/Shift) inside hook callbacks.
         */
        event?: MouseEvent | undefined;
    }

    export namespace Scale{
        /**
         * Whether the scale's `min`/`max` should be re-derived from the visible
         * data on each commit.
         *   - `true`        always (default).
         *   - `false`       never - use the last known `min`/`max` until
         *                   something explicitly mutates them.
         *   - function      dynamic. Receives `fittingAll` (`true` while x is
         *                   being fit to the whole data: `setData(data)`,
         *                   fit-all follow, double-click reset). Return `true`
         *                   to range, `false` to keep the current bounds.
         */
        export type Auto = boolean | ( ( self: uPlot, fittingAll: boolean ) => boolean );

        /**
         * How `min` / `max` is derived. Three forms:
         *
         *   - `[min, max]` tuple - fixed range; `auto` is forced off. On non-x
         *                          scales a `undefined` side auto-ranges instead.
         *   - `Range.Config`     - pad / soft / hard rules per boundary
         *                          (e.g. start at 0 unless data goes negative).
         *   - function           - `(self, dataMin, dataMax, key, out) => [min, max]`, filling `out`.
         *                          Called every commit with the data extent;
         *                          returns the final scale bounds. Used for
         *                          custom snapping (e.g. nice-round numbers).
         */
        export type Range = Range.MinMax | Range.Function | Range.Config;

        /**
         * Mapping from value to position:
         *   - `'linear'` (default);
         *   - `'ordinal'`: categories at positions 0, 1, 2, … (the x values become labels);
         *   - `'log'`: logarithmic in base `log`; needs min > 0 (values ≤ 0 go through `clamp`);
         *   - `'asinh'`: log-like far from zero, linear near it - for data spanning orders of magnitude incl. ≤ 0;
         *   - `'custom'`: `fwd` / `bwd` map values to and from a linear space.
         */
        export type Distr = 'linear' | 'ordinal' | 'log' | 'asinh' | 'custom';

        /** Logarithm base for `distr: 'log'`. `10` (orders of magnitude,
         *  default) or `2` (powers of two - bits, bytes, octaves). */
        export type LogBase = 10 | 2;

        /**
         * Replacement for non-positive values on a logarithmic scale (where
         * `log(x ≤ 0)` is undefined). Either a static floor value or a
         * function that may depend on the scale's current bounds. Default
         * `scaleMin / 10`.
         */
        export type Clamp =
            number
            | ( ( self: uPlot, val: number, scaleMin: number, scaleMax: number, scaleKey: string ) => number );
    }

    /**
     * Scale = the value-to-position mapping for one dimension. Defines what
     * range of the underlying data is currently visible (`min`/`max`), which
     * mathematical distribution maps that range to the plot area (`distr`),
     * and how new ranges are derived (`range`, `auto`).
     *
     * Most fields below are read **and** written: uPlot writes `min`/`max`
     * each commit, the consumer writes them via `u.setScale(key, {min, max})`
     * to zoom or pan.
     */
    export interface Scale{
        /**
         * Treat values on this scale as Unix timestamps. Switches the default
         * tick generator and value formatter to uPlot's time-axis algorithms
         * (`uPlot.fmtDate`, `uPlot.tzDate`). The unit (seconds vs milliseconds)
         * is global - controlled by `Options.ms`. Default `true` on the x
         * scale, `false` on others.
         */
        time?: boolean;

        /**
         * Whether to refit `min`/`max` to the visible data on each commit.
         * See {@link Scale.Auto}. Default `true`.
         */
        auto?: Scale.Auto;

        /**
         * Whether a pan / pinch / wheel gesture leaves this value scale where it put it until x next moves without
         * the user. `false`: gestures don't move the scale, it keeps re-ranging from the visible data (a self-scaling
         * live graph). Default `true`; no effect on the x scale.
         */
        hold?: boolean;

        /**
         * Final-pass shaping of the auto-ranged `min`/`max`. A static tuple
         * forces a fixed range; a Config object pads / clamps each side; a
         * function sees the data extent and returns the chosen scale bounds.
         */
        range?: Scale.Range;

        /**
         * x scale of an aligned chart: the width, in x units, of the window that follows the newest point. While
         * `u.follow` is `'auto'` x ranges over [newest - span, newest], starting no earlier than the oldest point
         * (a lone point gets the full span). A gesture leaves it; a double-click (or `setScale('x')` without
         * limits, or `setData` with `fit`) returns. Unset: `'auto'` fits all data. Read on each re-range, so it can
         * be changed at runtime.
         */
        span?: number | undefined;

        /**
         * x scale of an aligned chart with `time` and `span` (a live window): while it follows a streaming ring
         * (`setData` with `ring`), the window moves at animation-frame rate
         * instead of jumping with each sample. The motion comes from the arrival times and the data's x, not from
         * the wall clock; the right edge runs about one sample interval behind the newest point, so the line always
         * reaches it, never goes back, and stops at the newest point when the data stops. Arrivals from 25 ms to
         * 15 s apart glide. It starts with the third sample. `setScale` hooks fire on each step; an app's own
         * `setScale('x')` holds the window until the next sample.
         *
         * Such a chart also leaves series, x grid and x ticks unsnapped unless `pxAlign` is set.
         * A number is the most redraws a second the motion may take; it can be changed on `u.scales.x` at any time.
         * Default true, which is 30; false restores a jump per sample and pixel snapping.
         */
        smooth?: boolean | number;

        /**
         * How a gliding window (`smooth`) moves. By default the chart draws once a sample, up to the newest point, on
         * layers of its own over the canvas, and between samples only shifts them: far less processor time than
         * drawing every step. `u.ctx.canvas` then holds only what stays (value axes, their grid, titles). false draws
         * every step on that one canvas; so does a chart with `draw`, `drawClear`, `drawSeries` or `drawAxes` hooks, a
         * `drawOrder` of its own or two x axes. It can be changed on `u.scales.x` at any time.
         */
        layer?: boolean;

        /**
         * Inherit `min`/`max` from another scale by key. The two scales share
         * the same value range but can drive separate axes / series styles.
         * Used for overlaying e.g. price + volume series on a shared time axis.
         */
        from?: string;

        /**
         * Distribution function. See {@link Scale.Distr}. Default `'linear'`.
         */
        distr?: Scale.Distr;

        /** Log base. Only consulted when `distr === 3`. Default `10`. */
        log?: Scale.LogBase;

        /** Floor value for non-positive inputs on a log scale. Default
         *  `scaleMin / 10`. See {@link Scale.Clamp}. */
        clamp?: Scale.Clamp;

        /**
         * Linear region threshold for ArcSinh (`distr: 'asinh'`). Inside `±asinh`
         * the transform is linear; outside it tapers logarithmically. Larger
         * values give a wider linear band near zero. Default `1`.
         */
        asinh?: number;

        /** Forward transform: data → normalised. Required when `distr: 'custom'`. */
        fwd?: ( v: number ) => number;

        /** Inverse transform: normalised → data. Required when `distr: 'custom'`. */
        bwd?: ( v: number ) => number;

        // -- Runtime read/write --

        /** In options: the initial minimum (undefined / unset: auto). At runtime: the current minimum, undefined while the scale has no range. */
        min?: number | undefined;

        /** The maximum, as `min`. */
        max?: number | undefined;

        /**
         * Direction.
         *   - ` 1` low→high goes up (Y) or right (X).
         *   - `-1` low→high goes down or left (inverted scale).
         *
         * Default `1` for both X **and** Y in this fork - note that Y axis
         * orientation comes from `ori: 1` plus the canvas's top-origin
         * coordinate system, not from `dir`. Set `dir: -1` on Y to put
         * `min` at the top of the plot area (e.g. for a Gantt chart with
         * row 0 at top).
         */
        dir?: 1 | -1;

        /** Default: x scales `'horizontal'`, others `'vertical'`. */
        ori?: Orientation;

        /** Scale id (e.g. `'x'`, `'y'`, `'vol'`). Filled by uPlot from the
         *  `opts.scales` key. */
        key?: string;

        /**
         * Runtime helper: Value to Percentage.
         * Converts a raw data value to a 0..1 percentage position on the scale.
         * Used internally for plotting.
         */
        valToPct?: ( v: number ) => number;

        // -- Internal Caches (Private) --

        /** Internal cache of the transformed min value (e.g. log10(min)). */
        _min?: number | undefined;

        /** Internal cache of the transformed max value. */
        _max?: number | undefined;
        /** The tuple `range` is given. */
        _range?: Range.Extents;

        /** Internal: set by an explicit `setScale` on a non-x scale; pinned scales stop
         *  auto-ranging until reset (undefined limits or double-click). */
        _pin?: boolean;
    }

    export namespace Series{
        /**
         * The result object returned by a PathBuilder function.
         * Contains the `Path2D` objects for the stroke, fill, and any clipping regions.
         */
        export interface Paths{
            /**
             * The path to stroke (draw the line).
             * A single Path2D, chunks of one path drawn in turn (markers / bars: see `fill`), or a Map of colors -> paths
             * for multi-colored lines.
             * Line builders (linear, stepped, spline) return an object whose `stroke`, `chunks` and `fill` are accessors, built when
             * first read: a wrapping builder changes properties on it, it doesn't spread it into a new object.
             */
            stroke?: Path2D | Path2D[] | Map<CanvasRenderingContext2D['strokeStyle'], Path2D | Path2D[]> | undefined;

            /**
             * The `stroke` line again, in pieces, drawn instead of it when the stroke is opaque: Skia's Ganesh and software
             * rasterizers take superlinear time for one long stroke wider than a device px. Seams of a translucent line
             * would show, so it is stroked whole.
             */
            chunks?: Path2D[] | undefined;

            /**
             * The path to fill (area under the line).
             * A single Path2D, chunks drawn in turn, or a Map for multi-colored fills. Builders emitting thousands of closed
             * shapes split them into chunks: Skia rasterizes one path of many subpaths superlinearly (20K circles: ~2 s
             * as one path, ~60 ms in chunks of 256). All fill chunks are drawn before the stroke chunks.
             */
            fill?: Path2D | Path2D[] | Map<CanvasRenderingContext2D['fillStyle'], Path2D | Path2D[]> | undefined;

            /** A picture drawn instead of paths, unsmoothed, over a canvas px box (heatmap). */
            image?: { source: CanvasImageSource, left: number, top: number, width: number, height: number } | undefined;

            /**
             * A clipping path generated from data gaps (null values).
             * Applied before drawing stroke/fill to prevent drawing lines through gaps.
             */
            clip?: Path2D | undefined;

            /**
             * Specialized clips for "Bands" (regions between two series).
             * Can define separate clips for yMin and yMax directions.
             */
            band?: Path2D | undefined | [ yMinClip: Path2D, yMaxClip: Path2D ];

            /**
             * Raw pixel coordinate tuples of the gap boundaries.
             * Used internally for point filtering.
             */
            gaps?: [ from: number, to: number ][] | undefined;

            /** Stroke width override for this build (`bars` sets `0` for stroke-less bars, so no half-px offset is applied). */
            _width?: number;

            /** Override for fill style for this frame. */
            _fill?: CanvasRenderingContext2D['fillStyle'] | undefined;

            /** Override for stroke style for this frame. */
            _stroke?: CanvasRenderingContext2D['strokeStyle'] | undefined;

            /**
             * Bitmap flags controlling how the `band` clip is applied.
             * (Internal optimization to avoid redundant clip operations).
             */
            flags?: number;
        }

        /**
         * Configuration options for the Stepped Line path builder (`stepped`).
         */
        export interface SteppedPathBuilderOpts{
            /**
             * Step alignment direction.
             *  1: Step After (Horizontal move then Vertical move). Standard "step-after".
             * -1: Step Before (Vertical move then Horizontal move). Standard "step-before".
             * Default: 1.
             */
            align?: -1 | 1;

            /** Overrides `series.alignGaps` for this builder. */
            alignGaps?: -1 | 0 | 1;

            /**
             * Draw vertical lines (ascenders/descenders) at the boundary of a null gap?
             * Default: false (gaps are empty space).
             */
            ascDesc?: boolean;

            /**
             * Extend horizontal lines to the very edges of the chart area?
             * Useful if the first data point is at x=5 but you want the line to start at x=0.
             * Default: false.
             */
            extend?: boolean;
        }

        /** What a bars facet's values are: scale values, fractions of the plot (0…1), or colors. */
        export type BarsPathBuilderFacetUnit = 'value' | 'fraction' | 'color';

        /**
         * A "Facet" defines a dynamic property of a bar (like its width, color, or y-position)
         * that can change per-datapoint: numbers for positions & sizes, colors for fill & stroke.
         */
        export interface BarsPathBuilderFacet<V = number>{
            /** Unit of the return values. */
            unit: BarsPathBuilderFacetUnit;
            /**
             * Returns the values covering logical range [idx0, idx1]. The array is indexed like the data
             * arrays - by physical slot `(u.head + i) & u.mask` - so it can be built straight from `u.data`.
             */
            values: ( self: uPlot, seriesIdx: number, idx0: number, idx1: number ) => ( V | undefined )[];
        }

        /**
         * Layout definition for Bar Charts.
         * Maps visual properties (x0, y0, size, fill) to Facets.
         */
        export interface BarsPathBuilderDisplay{
            x0?: BarsPathBuilderFacet;
            y0?: BarsPathBuilderFacet;
            y1?: BarsPathBuilderFacet;
            size?: BarsPathBuilderFacet;
            fill?: BarsPathBuilderFacet<CanvasRenderingContext2D['fillStyle']>;
            stroke?: BarsPathBuilderFacet<CanvasRenderingContext2D['strokeStyle']>;
        }

        /** Tuple defining [EndRadius, BaseRadius] for rounded bars. */
        export type BarsPathBuilderRadii = [ endRadius: number, baseRadius: number ];

        /**
         * Configuration for Bar Radii.
         * Can be a static number (all corners), a tuple (top vs bottom), or a function.
         */
        export type BarsPathBuilderRadius =
            number
            | BarsPathBuilderRadii
            | ( ( self: uPlot, seriesIdx: number ) => BarsPathBuilderRadii );

        /**
         * Configuration options for the Bar Chart path builder (`bars`).
         */
        export interface BarsPathBuilderOpts{
            /**
             * Alignment of the bar relative to the data point X-coordinate.
             * -1: Bar ends at X (Align Right).
             * 0: Bar centered on X.
             * 1: Bar starts at X (Align Left).
             * Default: 0.
             */
            align?: -1 | 0 | 1;

            /**
             * Bar sizing configuration [factor, max, min].
             * factor: % of available space (0..1).
             * max: Max width in pixels.
             * min: Min width in pixels.
             */
            size?: [ factor: number, max?: number, min?: number ];

            /** Corner radius configuration. */
            radius?: BarsPathBuilderRadius;

            /** Extra gap between bars in CSS pixels, on top of the `size` factor. */
            gap?: number;

            /** Custom layout display logic (for variable width/color bars). */
            disp?: BarsPathBuilderDisplay;

            /** Callback executed for each drawn bar (e.g. for building a spatial index for interactions). */
            each?: ( self: uPlot, seriesIdx: number, idx: number, left: number, top: number, width: number, height: number ) => void;
        }

        /** Configuration for Linear interpolation (straight lines). */
        export interface LinearPathBuilderOpts{
            /** Overrides `series.alignGaps` for this builder. */
            alignGaps?: -1 | 0 | 1;
        }

        /** Configuration for Spline interpolation (curved lines). */
        export interface SplinePathBuilderOpts{
            /** Overrides `series.alignGaps` for this builder. */
            alignGaps?: -1 | 0 | 1;
        }

        /** Which of a pixel column's values shows when there are more samples than columns. */
        export type LanePick = 'min' | 'max';

        /** Options of the state timeline (`timeline`). */
        export interface TimelinePathBuilderOpts{
            /**
             * Block colors: indexed by the (integer) state value, wrapping around, or a function of it (undefined: no
             * block). Default: red, green, orange, blue, … (so 0 = down is red, 1 = up is green).
             */
            colors?: readonly CanvasRenderingContext2D['fillStyle'][] | ( ( value: number ) => CanvasRenderingContext2D['fillStyle'] | undefined );

            /** Lane [index from the top (vertical charts: left), lane count]. Default: one lane per series. */
            lane?: ( self: uPlot, seriesIdx: number ) => [ index: number, count: number ];

            /** Block height as a fraction of the lane. Default: 0.9. */
            size?: number;

            /** 1: a sample holds until the next one; -1: it covers the time since the previous one. Default: 1. */
            align?: -1 | 1;

            /** Default: 'min' (a short "down" among "up" samples stays visible). */
            dense?: LanePick;

            /** Run the newest block (align -1: the oldest) to the plot edge. Default: false. */
            extend?: boolean;
        }

        /** Options of the heatmap (`heatmap`). */
        export interface HeatmapPathBuilderOpts{
            /** Values of the first and last color; those outside take the nearest one. */
            range: [ min: number, max: number ];

            /** CSS colors, low to high. Default: 16 steps from blue to red. */
            colors?: readonly string[];

            /** Series indices of the lanes, top (vertical charts: left) first. Default: this series and all after it. */
            rows?: readonly number[];

            /** 1: a sample holds until the next one; -1: it covers the time since the previous one. Default: -1. */
            align?: -1 | 1;

            /** Default: 'max'. */
            dense?: LanePick;

            /** Run the oldest column (align 1: the newest) to the plot edge. Default: false. */
            extend?: boolean;
        }

        /** Options of the candlestick / OHLC builder (`candles`), set on the close series. */
        export interface CandlesPathBuilderOpts{
            /** Series indices of open, high and low. Default: the three series before this one. */
            ohlc?: [ open: number, high: number, low: number ];

            /** Default: 'candle'. */
            style?: 'candle' | 'ohlc';

            /** Color when close >= open. */
            up?: CanvasRenderingContext2D['fillStyle'];

            /** Color when close < open. */
            down?: CanvasRenderingContext2D['fillStyle'];

            /** Body width [fraction of the x step, max css px, min css px]. Default: [0.7, 20, 1]. */
            size?: [ factor: number, max?: number, min?: number ];
        }

        // Factory type definitions for the built-in path builders.
        export type TimelinePathBuilderFactory = ( opts?: TimelinePathBuilderOpts ) => Series.PathBuilder;
        export type HeatmapPathBuilderFactory = ( opts: HeatmapPathBuilderOpts ) => Series.PathBuilder;
        export type CandlesPathBuilderFactory = ( opts?: CandlesPathBuilderOpts ) => Series.PathBuilder;
        export type PointsPathBuilderFactory = () => Points.PathBuilder;
        export type LinearPathBuilderFactory = ( opts?: LinearPathBuilderOpts ) => Series.PathBuilder;
        export type SplinePathBuilderFactory = ( opts: SplinePathBuilderOpts ) => Series.PathBuilder;
        export type SteppedPathBuilderFactory = ( opts?: SteppedPathBuilderOpts ) => Series.PathBuilder;
        export type BarsPathBuilderFactory = ( opts?: BarsPathBuilderOpts ) => Series.PathBuilder;

        /**
         * Series Stroke Style.
         * Defines the color/gradient/pattern of the series line.
         *
         * Can be:
         * 1. A static CSS color string: "red", "#ff0000".
         * 2. A CanvasPattern or CanvasGradient object.
         * 3. A function that returns one of the above based on the series index or state.
         *    @example (u, i) => i === 0 ? "red" : "blue"
         *
         * A function (stroke, fill, points and band fill alike) is not run on every draw: its result is kept until the
         * plot box, the pixel ratio, the data, a value scale's range, the theme or the set of shown / focused series
         * changes, or `redraw()` / `redraw(false)` is called. A change of the x range alone re-runs it only if it
         * converted an x position (`u.valToPos` / `u.posToVal` on the x scale), so a gradient made in it is made once
         * per change, not once per frame. A result that depends on anything else needs a `redraw(false)`.
         */
        export type Stroke =
            CanvasRenderingContext2D['strokeStyle']
            | ( ( self: uPlot, seriesIdx: number ) => CanvasRenderingContext2D['strokeStyle'] );

        /**
         * Series Fill Style.
         * Defines the color/gradient/pattern of the area under the line.
         */
        export type Fill =
            CanvasRenderingContext2D['fillStyle']
            | ( ( self: uPlot, seriesIdx: number ) => CanvasRenderingContext2D['fillStyle'] );

        /**
         * Line Cap Style.
         * Determines the shape of the ends of lines.
         * "butt" (flat), "round" (rounded), "square" (flat with overhang).
         */
        export type Cap = CanvasRenderingContext2D['lineCap'];

        /**
         * Namespace for "Series Points" (The markers drawn at every data vertex).
         * Not to be confused with Cursor/Hover points.
         */
        export namespace Points{
            /**
             * The return object of the Points PathBuilder.
             * Like Series.Paths: stroke/fill paths (single or chunked) and the clip.
             */
            export interface Paths{
                stroke?: Path2D | Path2D[] | undefined;
                fill?: Path2D | Path2D[] | undefined;
                clip?: Path2D | undefined;
                flags?: number;
            }

            /**
             * Function to determine if points should be drawn at all for the current view.
             * Useful for "Density Switching": Draw points only when zoomed in enough that they don't overlap.
             *
             * @param self - uPlot instance.
             * @param seriesIdx - Series index.
             * @param idx0 - Visible start index.
             * @param idx1 - Visible end index.
             * @param gaps - List of data gaps.
             * @returns true/false.
             */
            export type Show =
                boolean
                | ( ( self: uPlot, seriesIdx: number, idx0: number, idx1: number, gaps?: number[][] | undefined ) => boolean );

            /**
             * Function to filter *which* specific points to draw.
             *
             * @param self - uPlot instance.
             * @param seriesIdx - Series index.
             * @param show - Result of the `show` check.
             * @param gaps - List of data gaps.
             * @returns An array of indices to draw, or undefined (draw all visible).
             */
            export type Filter =
                number[]
                | undefined
                | ( ( self: uPlot, seriesIdx: number, show: boolean, gaps?: undefined | number[][] ) => number[] | undefined );

            /**
             * PathBuilder signature specific to Points.
             * Takes an optional `filtIdxs` array (from the filter function) to restrict drawing.
             */
            export type PathBuilder = ( self: uPlot, seriesIdx: number, idx0: number, idx1: number, filtIdxs?: number[] | undefined ) => Paths | undefined;
        }

        /**
         * Configuration for Series Points (`opts.series[i].points`).
         * Controls the appearance of the markers drawn on the line.
         */
        export interface Points{
            // -- Internal Runtime Caches (Private) --
            /** Cached paths for current frame (false: nothing to draw; undefined: not built yet). */
            _paths?: uPlot.Series.Points.Paths | false | undefined;
            /** Cached fill style. */
            _fill?: CanvasRenderingContext2D['fillStyle'] | undefined;
            /** Cached stroke style. */
            _stroke?: CanvasRenderingContext2D['strokeStyle'] | undefined;

            /**
             * Show points?
             * Default: Uses an internal density heuristic (points.space) to hide points when crowded.
             */
            show?: Points.Show;

            /**
             * Custom PathBuilder for points.
             * Default: `points` (Standard Circles).
             * Can be replaced to draw Squares, Triangles, etc.
             */
            paths?: Points.PathBuilder;

            /**
             * Filter function for selective point rendering.
             */
            filter?: Points.Filter;

            /**
             * Diameter of the point in CSS pixels.
             * Default: Derived from line width.
             */
            size?: number;

            /**
             * Density Threshold.
             * The minimum average pixel space required between points for them to be shown.
             * Default: size * 2.
             */
            space?: number;

            /**
             * Stroke width of the point border.
             */
            width?: number;

            /**
             * Stroke color of the point border.
             * Default: Inherits `series.stroke`.
             */
            stroke?: Stroke;

            /**
             * Line dash array for the point border.
             */
            dash?: number[];

            /**
             * Line cap style for the point border.
             */
            cap?: Series.Cap;

            /**
             * Fill color of the point.
             * Default: "white" (#fff).
             */
            fill?: Fill;
        }

        /**
         * A Gap is a pixel range `[from, to]` (canvas pixels along the x axis) covering a run
         * of missing (null / NaN) values. Gaps prevent the chart from drawing lines across it.
         */
        export type Gap = [ from: number, to: number ];

        /** An array of Gap tuples. */
        export type Gaps = Gap[];

        /**
         * A callback or static array to define or refine gaps in the data.
         *
         * By default, uPlot automatically detects nulls. However, you can provide this function to:
         * 1. Ignore small gaps (bridge over them).
         * 2. Define custom rules for what constitutes a gap (e.g., specific error codes).
         *
         * @param self - The uPlot instance.
         * @param seriesIdx - The series index.
         * @param idx0 - The visible start index.
         * @param idx1 - The visible end index.
         * @param nullGaps - The automatically detected gaps (from null values).
         * @returns The final array of Gaps to use for rendering.
         */
        export type GapsRefiner =
            Gaps
            | ( ( self: uPlot, seriesIdx: number, idx0: number, idx1: number, nullGaps: Gaps ) => Gaps );

        /**
         * Utility function signature for manually adding a gap to a Gaps array.
         * Used internally or by custom Gap Refiners.
         * Merges overlapping gaps automatically.
         */
        export type AddGap = ( gaps: Gaps, from: number, to: number ) => void;

        /**
         * Utility function signature for generating a Canvas Path2D that clips out the gaps.
         * This path is used to mask the canvas so that lines/fills are not drawn in the gap regions.
         *
         * @param gaps - The list of gaps.
         * @param ori - Orientation (Horizontal/Vertical).
         * @param left - Plot left position.
         * @param top - Plot top position.
         * @param width - Plot width.
         * @param height - Plot height.
         * @returns A Path2D object representing the valid (non-gap) regions, or null.
         */
        export type ClipPathBuilder = ( gaps: Gaps, ori: Orientation, left: number, top: number, width: number, height: number ) => Path2D | undefined;

        /**
         * The Core PathBuilder Function Signature.
         * This is the heart of uPlot's rendering flexibility.
         *
         * A PathBuilder takes the data indices and returns the drawing commands (Path2D)
         * for the stroke and fill. Plugins like `stepped` or `bars`
         * implement this interface.
         *
         * @param self - The uPlot instance.
         * @param seriesIdx - The series index.
         * @param idx0 - The start index of the data to draw.
         * @param idx1 - The end index of the data to draw.
         * @returns A `Series.Paths` object containing stroke/fill/clip paths, or undefined to skip drawing.
         */
        export type PathBuilder = ( self: uPlot, seriesIdx: number, idx0: number, idx1: number ) => Paths | undefined;

        /**
         * A tuple [minIdx, maxIdx] representing the currently visible slice of data (maxIdx < minIdx: none).
         * Optimization hint: renderers only need to loop from minIdx to maxIdx.
         */
        export type MinMaxIdxs = [ minIdx: number, maxIdx: number ];

        /**
         * Value Formatter for Series.
         * Used to display values in the legend.
         *
         * - string: A static template string (rarely used).
         * - function: The standard formatter.
         *   @param self - uPlot instance.
         *   @param rawValue - The numeric value from data.
         *   @param seriesIdx - The series index.
         *   @param idx - The data index.
         *   @returns The formatted string (e.g., "$100.00") or number.
         */
        export type Value =
            string
            | ( ( self: uPlot, rawValue: number | null | undefined, seriesIdx: number, idx: number | undefined ) => string | number | undefined );

        /**
         * Multi-Value Formatter: fills a series' row of a table legend (`legend.columns`), one cell per column, such
         * as the open / high / low / close of a candle. `out` is the row's own array, cleared to undefined ("--")
         * before each call; `idx` is undefined while the cursor is outside the plot.
         *
         * @example ( u, si, idx, out ) => { if( idx !== undefined ){ out[0] = open[idx]; out[1] = close[idx]; } }
         */
        export type Values = ( self: uPlot, seriesIdx: number, idx: number | undefined, out: Legend.Value ) => void;

        /**
         * "Fill To" Definition.
         * Determines the baseline Y-value for area charts.
         *
         * - number: A static Y-value (e.g., 0). Fills from the line to 0.
         * - function: Dynamic baseline calculation.
         *   Useful for creating "Bands" where the fill goes to another series line instead of a flat value.
         *   The extent of the visible data is in `self.series[seriesIdx].min` / `max` (NaN when not computed).
         *
         * @param bandDir - Direction of the fill (for bands).
         */
        export type FillTo =
            number
            | ( ( self: uPlot, seriesIdx: number, bandDir: number ) => number );

        /**
         * Data Sorting Enum.
         * Used as a hint to the auto-scaler.
         * If data is known to be sorted (like Time), the scaler can use binary search (O(log n))
         * instead of linear scanning (O(n)) to find min/max values.
         */
        export const enum Sorted{
            /** Data order is unknown. Full scan required. */
            Unsorted   = 0,
            /** Data is sorted ascending (e.g. Time). Binary search used. */
            Ascending  = 1,
            /** Data is sorted descending. Binary search used. */
            Descending = -1,
        }
    }

    /**
     * Configuration and Runtime State for a single Data Series.
     * Index 0 in `opts.series` is always the X-axis series (Time/Domain).
     * Indices 1+ are the Y-axis series (Data/Values).
     */
    export interface Series{
        /**
         * How interpolated segments behave at the edges of `null` runs.
         *   - ` 0` erase interpolation on both sides of the gap (default).
         *   - ` 1` to the right only - keeps the rising edge of a stepped line.
         *   - `-1` to the left only.
         *
         * Honoured by `linear`, `stepped`, `spline` path builders.
         */
        alignGaps?: -1 | 0 | 1;

        /**
         * Series visibility. When `false` the path is not drawn AND the series'
         * data is excluded from auto-ranging of its scale (per `auto`). Toggle
         * via the legend or `u.setSeries(idx, { show })`. Default `true`.
         */
        show?: boolean;

        /**
         * CSS class added to (a) the legend row for this series and (b) the
         * cursor hover-point DOM element. Useful for theming a single series
         * without overriding `stroke`/`fill`.
         */
        class?: string;

        /**
         * Scale id this series plots against. Series 0 must reference the X
         * scale (`'x'` by default). Y series default to `'y'`; assign other
         * keys to lay multiple Y axes side-by-side.
         */
        scale?: string;

        /**
         * Whether this series' values participate in its scale's auto-ranging.
         * Set `false` for fixed reference lines or a series with intentionally
         * out-of-range values. Default `true`.
         */
        auto?: boolean;

        /**
         * Sorting hint enabling fast min/max scans during auto-range:
         *   - ` 1` ascending (X is always ascending - set on series 0).
         *   - `-1` descending.
         *   - ` 0` unknown / unsorted (the default for Y series).
         *
         * Lying about this will produce wrong scale bounds.
         */
        sorted?: Series.Sorted;

        /**
         * Bridge over `null` / NaN values: `true` connects the line straight
         * across a gap instead of breaking it. Default `false`. No gaps are
         * computed then, so the `gaps` refiner isn't called (unless `maxGap` is set).
         */
        spanGaps?: boolean;

        /**
         * A number that marks a gap in this series' data, besides null / NaN - for integer columns, which can't
         * hold NaN (e.g. 255 in a Uint8Array, -32768 in an Int16Array). It must be exactly representable in the
         * column's type, and a real value equal to it is a gap too. A ring's writer
         * stores it where it has no value. Legend formatters and `cursor.hover.skip` see such a value as
         * null. Custom path builders read it from `series.gapValue` (NaN in `u.series` when unset). Ignored on x.
         */
        gapValue?: number;

        /**
         * Break the line where neighbouring values are further apart than this in x units (e.g. a source that was
         * offline), with `spanGaps` or without. Breaks narrower than a device pixel are left joined. Needs x
         * ascending. Applies to line, stepped and spline paths. Ignored on x.
         */
        maxGap?: number;

        /**
         * Refines or augments the gaps array derived from `null` values
         * (each gap is a `[fromCanvasX, toCanvasX]` pair). Use to mark
         * additional regions as gaps based on data semantics - e.g. mark
         * "stale" intervals where polling failed.
         */
        gaps?: Series.GapsRefiner;

        /**
         * Per-series override for `Options.pxAlign` (snap-to-pixel). Disable
         * for sub-pixel-smooth scrolling streams, scatter, or heatmaps where
         * banding artifacts from snapping would be visible.
         */
        pxAlign?: number | boolean;

        /** Label rendered in the legend. Plain string or arbitrary HTML node. */
        label?: string | HTMLElement;

        /**
         * Inline-legend value formatter for this series. A function receives
         * `(self, rawValue, seriesIdx, idx)` and returns a string. When the
         * scale is temporal, may also be a `uPlot.fmtDate` template like
         * `'{HH}:{mm}:{ss}'`.
         */
        value?: Series.Value;

        /**
         * Multi-cell legend formatter for compound series (OHLC, candlestick,
         * box-and-whisker). Returns an object whose keys become the legend
         * column headers. Disable the inline `value` formatter by setting
         * this - the two are mutually exclusive at render time.
         */
        values?: Series.Values | undefined;

        /**
         * Path builder used to draw this series. Defaults to a linear line
         * for Y series. Supply one of `{linear,spline,
         * stepped,bars,points}(...)` to switch shape, or pass a fully custom
         * function to draw arbitrary geometry.
         */
        paths?: Series.PathBuilder;

        /**
         * Per-datapoint markers drawn *on* the series path. (Distinct from
         * `cursor.points`, which are the hover indicators.)
         */
        points?: Series.Points;

        /**
         * The series' own x / y (size, color) columns, instead of a data column over the shared x: a scatter or bubble
         * series. Drawn by `scatter` unless `paths` says otherwise.
         */
        xy?: XY;

        /** Stroke width in CSS pixels. */
        width?: number;

        /**
         * Stroke style. Static CSS color, or a callback that may return a
         * gradient / pattern (`ctx.createLinearGradient(...)`, etc.). Doubles
         * as the legend-marker border colour.
         */
        stroke?: Series.Stroke;

        /**
         * Area fill style for line / area series. Same shape as `stroke`.
         * Use `undefined` or omit to render a stroke-only line. The legend marker's
         * background defaults to this fill.
         */
        fill?: Series.Fill;

        /**
         * Baseline value the area fill extends to. A static number, or a
         * function that may return `min` or `max` for "fill below / above"
         * effects. Default `0` - meaningful only when the scale spans 0.
         */
        fillTo?: Series.FillTo;

        /** Line-dash pattern, e.g. `[10, 5]` → 10px stroke, 5px gap. */
        dash?: number[];

        /** Line cap: `'butt'` (default), `'round'`, `'square'`. */
        cap?: Series.Cap;

        /** Multiplicative opacity 0..1, applied to both stroke and fill.
         *  Used by the focus effect to dim non-focused series. */
        alpha?: number;

        // -- Runtime read-only --

        /** First and last logical data indices currently in the visible
         *  X-scale window. Updated each commit. */
        idxs?: Series.MinMaxIdxs;

        /** Smallest value among the points in view, as of the last ranging of
         *  its scale; NaN until then. */
        min?: number;

        /** Largest value among the points in view. */
        max?: number;

        /** Pixel-rounding helper bound to this series' `pxAlign` setting.
         *  `pxAlign: 0` → identity, `1` → `Math.round`, fractional → snap to
         *  that increment. Provided so path builders use a consistent rounding. */
        pxRound?: ( v: number ) => number;

        // -- Internal cache (don't read in user code) --

        /** Cached `Paths` object from the most recent path-builder invocation (false: nothing to draw; undefined:
         *  not built yet). Reused across redraws when only the cursor / legend changed. */
        _paths?: uPlot.Series.Paths | false | undefined;
        /** `true` when this is the focused series (others dim per `Focus.alpha`). */
        _focus?: boolean | undefined;
        /** The paint epoch `_stroke` / `_fill` were made at, and the x one (-1: x wasn't read). */
        _paintAt?: number;
        _paintX?: number;
        /** Resolved stroke style for the current frame (after evaluating any
         *  function-form `stroke`). */
        _stroke?: CanvasRenderingContext2D['strokeStyle'] | undefined;
        /** Resolved fill style for the current frame. */
        _fill?: CanvasRenderingContext2D['fillStyle'] | undefined;
    }

    export namespace Band{
        /**
         * The Fill Style for the Band.
         *
         * Can be:
         * 1. A static CSS color string or Gradient/Pattern.
         * 2. A function dynamic determining the fill.
         *
         * @param self - The uPlot instance.
         * @param bandIdx - The index of this band in `opts.bands`.
         * @param highSeriesFill - The fill style of the "high" series (convenience argument).
         * @returns A valid Canvas fillStyle.
         */
        export type Fill =
            CanvasRenderingContext2D['fillStyle']
            | ( ( self: uPlot, bandIdx: number, highSeriesFill: CanvasRenderingContext2D['fillStyle'] | undefined ) => CanvasRenderingContext2D['fillStyle'] );

        /**
         * Tuple defining the two series that bound this band.
         * [SeriesIndex1, SeriesIndex2]
         *
         * The order and the `dir` property determine how the fill is clipped.
         */
        export type Bounds = [ fromSeriesIdx: number, toSeriesIdx: number ];
    }

    /**
     * Configuration for a Band (Area Fill between Series).
     */
    export interface Band{
        /**
         * The indices of the two series defining the band boundaries.
         * @example [1, 2] // Fill between Series 1 and Series 2.
         */
        series: Band.Bounds;

        /**
         * The fill style (color/gradient) for this band area.
         */
        fill?: Band.Fill;

        /**
         * Direction of the fill relative to the "from" series.
         *
         * - -1 (Default): Fill "Down" from series[0] to series[1].
         *   Only fills regions where series[0] > series[1].
         *
         * - 1: Fill "Up" from series[0] to series[1].
         *   Only fills regions where series[0] < series[1].
         *
         * To create a full fill regardless of which series is on top, you typically define
         * TWO bands: one with dir: -1 (color A) and one with dir: 1 (color B).
         */
        dir?: 1 | -1;

        /** `fill`'s kept result, the upper series' fill it was made over, and the paint epochs (see Series.Stroke). */
        _fill?: CanvasRenderingContext2D['fillStyle'] | undefined;
        _high?: CanvasRenderingContext2D['fillStyle'] | undefined;
        _paintAt?: number;
        _paintX?: number;
    }

    export namespace Axis{
        /**
         * Filter function for Axis Splits.
         * Allows hiding specific ticks/grid lines after they have been calculated.
         *
         * @param self - uPlot instance.
         * @param splits - Array of proposed tick values (scale units).
         * @param axisIdx - Index of the axis.
         * @param foundSpace - Calculated pixel space between ticks.
         * @param foundIncr - Calculated increment (step size) between ticks.
         * @param out - A buffer of the axis to fill and return, to make no array per call.
         * @returns An array of same length as `splits`, where kept values are numbers and hidden values are undefined.
         */
        export type Filter = ( self: uPlot, splits: number[], axisIdx: number, foundSpace: number, foundIncr: number, out: ( number | undefined )[] ) => ( number | undefined )[];

        /**
         * Function to calculate the cross-size (height for X, width for Y) of the axis container.
         * This size accounts for tick length, gap, and label font height/width.
         *
         * @param values - The formatted string values for the ticks (used to measure width).
         * @param cycleNum - Iteration count (uPlot runs a convergence loop to fit labels).
         * @returns Size in CSS pixels.
         */
        export type Size = number | ( ( self: uPlot, values: StaticValues | undefined, axisIdx: number, cycleNum: number ) => number );

        /**
         * Configuration for Minimum Spacing between ticks.
         * Controls density: higher space = fewer ticks.
         *
         * @param plotDim - The pixel size of the plot along this axis.
         * @returns Minimum spacing in CSS pixels (e.g. 40).
         */
        export type Space =
            number
            | ( ( self: uPlot, axisIdx: number, scaleMin: number, scaleMax: number, plotDim: number ) => number );

        /**
         * Configuration for Available Increments.
         * A set of "nice" step sizes the axis can snap to (e.g. [1, 2, 5, 10...]).
         *
         * @returns An array of valid increment numbers.
         */
        export type Incrs =
            number[]
            | ( ( self: uPlot, axisIdx: number, scaleMin: number, scaleMax: number, fullDim: number, minSpace: number ) => number[] );

        /**
         * Configuration for Split Strategy.
         * Determines *where* exactly the ticks go given a range and an increment.
         *
         * A function may fill `out` (set its length too) and return it: that array stays with the axis, so no array is made
         * per frame. The array handed on to `filter` and `values` is valid only during the call - copy it to keep it.
         *
         * @returns An array of tick values.
         */
        export type Splits =
            number[]
            | ( ( self: uPlot, axisIdx: number, scaleMin: number, scaleMax: number, foundIncr: number, foundSpace: number, forceMin: boolean, out: number[] ) => number[] );

        /** Static array of formatted labels. */
        export type StaticValues = ( string | number | undefined )[];

        /**
         * Dynamic formatter function, run on every draw of the axis. It may fill `out` (set its length too) and return
         * it: that array stays with the axis, so no array is made per frame. The labels are re-split into lines only
         * where they changed. The array is valid until the next call - copy it to keep it.
         */
        export type DynamicValues = ( self: uPlot, splits: ( number | undefined )[], axisIdx: number, foundSpace: number, foundIncr: number, out: StaticValues ) => StaticValues;

        /**
         * Time axis labels for one increment level: the minimum increment (in x units), the default template, the
         * templates used where the year / month / day / hour / minute / second rolls over since the previous tick
         * (undefined: none), and a mode - 0 replaces the default with the rollover template, 1 appends it to it.
         */
        export type TimeStamp = [ minIncr: number, dflt: string, year: string | undefined, month: string | undefined, day: string | undefined,
                                  hour: string | undefined, minute: string | undefined, second: string | undefined, mode: 0 | 1 ];

        /** Time axis label config: one row per increment level, coarsest first. */
        export type TimeValuesConfig = TimeStamp[];

        /** Simple time format string (e.g. "{YYYY}-{MM}-{DD}"). */
        export type TimeValuesTpl = string;

        /** Union type for all possible Axis Value configurations. */
        export type Values = StaticValues | DynamicValues | TimeValuesTpl | TimeValuesConfig;

        /**
         * Axis Label (The title of the axis, e.g. "Temperature (C)").
         */
        export type Label =
            string
            | ( ( self: uPlot, axisIdx: number, foundIncr: number, foundSpace: number ) => string );

        /** Axis stroke/color. */
        export type Stroke =
            CanvasRenderingContext2D['strokeStyle']
            | ( ( self: uPlot, axisIdx: number ) => CanvasRenderingContext2D['strokeStyle'] );

        /** The plot side an axis sits on. */
        export type Side = 'top' | 'right' | 'bottom' | 'left';

        /** Horizontal alignment of a vertical axis' values. */
        export type Align = 'left' | 'right';

        /** Which side of the axis gap the values sit on: `'inside'` keeps the gap next to the plot, `'outside'` at the edge. */
        export type AlignTo = 'inside' | 'outside';

        /**
         * Configuration for Label Rotation (Degrees).
         * Only supported on bottom axes.
         * Positive = Clockwise, Negative = Counter-Clockwise.
         */
        export type Rotate =
            number
            | ( ( self: uPlot, values: StaticValues, axisIdx: number, foundSpace: number ) => number );

        /**
         * Base interface for orthogonal lines (Grid lines, Ticks, Borders).
         */
        interface OrthoLines{
            /** Show lines? Default: true. */
            show?: boolean;

            /** Line color. */
            stroke?: Stroke;

            /** Line width. */
            width?: number;

            /** Line dash array. */
            dash?: number[];

            /** Line cap. */
            cap?: Series.Cap;
        }

        /** Configuration for Axis Border (the main line along the axis). */
        export interface Border extends OrthoLines{}

        /** Interface for lines that can be individually filtered (Grid/Ticks). */
        interface FilterableOrthoLines extends OrthoLines{
            /**
             * Filter specific lines.
             * e.g., only draw grid lines for integer values.
             */
            filter?: Filter;
        }

        /** Configuration for Grid Lines (lines across the chart). */
        export interface Grid extends FilterableOrthoLines{}

        /** Configuration for Ticks (short lines sticking out from the axis). */
        export interface Ticks extends FilterableOrthoLines{
            /** Length of the tick in CSS pixels. */
            size?: number;
        }
    }

    /**
     * Configuration and Runtime State for an Axis.
     * Controls the visual representation of a Scale (ticks, grid lines, labels).
     */
    export interface Axis{
        /** Whether to render this axis at all. `false` hides ticks, labels,
         *  gridlines, and reserves no layout space along its side. Default `true`. */
        show?: boolean;

        /** Scale id this axis displays. Defaults to `'x'` for the first axis,
         *  and to the same scale as the series for subsequent axes. */
        scale?: string;

        /** Edge to render on: `0` top, `1` right, `2` bottom, `3` left.
         *  Default: `2` (bottom) for X axes, `3` (left) for Y axes.
         *  Multiple axes can share a scale on different sides (e.g. left+right
         *  Y axis with the same gridline source). */
        side?: Axis.Side;

        /**
         * Thickness reserved for this axis (height for top/bottom, width for
         * left/right) in CSS pixels - covers labels, ticks, and gap. As a
         * function it's called every layout cycle and may inspect
         * already-formatted values to size to actual content. Excludes the
         * separate `labelSize` for the axis title.
         */
        size?: Axis.Size;

        /** Gap between the axis baseline (or last tick mark) and the value
         *  text, in CSS pixels. Default `5`. */
        gap?: number;

        /** Font for tick values: a CSS font shorthand with a px size (`'12px Arial'`). */
        font?: CanvasRenderingContext2D['font'];

        /** Line-height multiplier for wrapped / multi-line tick text.
         *  Default `1.5`. */
        lineGap?: number;

        /** Colour of the axis title and tick value text. Static or per-axis
         *  callback. The grid and tick strokes are colored separately under
         *  `grid`/`ticks`. */
        stroke?: Axis.Stroke;

        /** Axis title (e.g. `'Time'`, `'Revenue ($)'`). String or callback
         *  receiving the active increment/space - useful for showing the
         *  current unit (`'kB'` vs `'MB'`). */
        label?: Axis.Label;

        /** Width or height reserved for the axis title text in CSS pixels.
         *  Default `30`. */
        labelSize?: number;

        /** Gap between the axis title baseline and the tick text.
         *  Default `0`. */
        labelGap?: number;

        /** Font for the axis title, like `font`. */
        labelFont?: CanvasRenderingContext2D['font'];

        /**
         * Minimum CSS-pixel spacing between adjacent ticks. uPlot picks the
         * largest increment from `incrs` whose tick spacing exceeds this
         * value. Larger `space` → fewer ticks → shorter labels. As a
         * function, can be range-aware (e.g. tighten near scale extremes).
         */
        space?: Axis.Space;

        /**
         * Allowed tick increments in scale units. The default for numeric
         * scales is `1, 2, 2.5, 5` × decade powers; for time scales, a
         * predefined ladder of seconds / minutes / hours / months / years.
         * Override to force "nice" increments specific to your domain
         * (e.g. log scale: `[1, 2, 5, 10]`; angular: `[15, 30, 45, 90]`).
         */
        incrs?: Axis.Incrs;

        /**
         * Final tick positions in scale units. By default uPlot derives them
         * from the chosen increment. Override to render irregular ticks
         * (e.g. only Mondays, only highlighted events).
         */
        splits?: Axis.Splits;

        /**
         * Mask the splits before they're formatted. Returning `undefined` for an
         * entry suppresses *that* tick's label / gridline / tick mark
         * (e.g. `splits.map(v => v % 2 === 0 ? v : undefined)`). Useful for
         * label decimation without touching `splits` itself.
         */
        filter?: Axis.Filter;

        /**
         * Format tick values for display. Function form, an array of static
         * strings, a date-format template (when `scale.time`), or a
         * `[[minIncr, dayTpl, ...]]` table for time axes that switch format
         * by zoom level. See `uPlot.fmtDate` for the template grammar.
         */
        values?: Axis.Values;

        /**
         * Rotate value labels in degrees off horizontal. Honoured only on
         * bottom axes (`side: 2`); other sides ignore it.
         */
        rotate?: Axis.Rotate;

        /** Text alignment: `1` left, `2` right. Default depends on side. */
        align?: Axis.Align;

        /** Where the alignment baseline sits relative to the gap:
         *  `1` inside (text toward the plot), `2` outside (text away). */
        alignTo?: Axis.AlignTo;

        /** Gridlines drawn from this axis's splits. Set `show: false` to
         *  suppress without hiding the ticks. */
        grid?: Axis.Grid;

        /** Tick marks (the small lines at each split). */
        ticks?: Axis.Ticks;

        /** The axis baseline itself - the line at the edge of the plot area
         *  along this side. Independent of grid/ticks. */
        border?: Axis.Border;

        // -- Internal Runtime State (Private) --

        /** Effective visibility flag (e.g. hidden if scale has no data). */
        _show?: boolean;
        /** Calculated size in CSS pixels. */
        _size?: number;
        /** Position offset (CSS pixels). */
        _pos?: number;
        /** Label position offset. */
        _lpos?: number;
        /** Effective rotation. */
        _rotate?: number;
        /** Calculated increments for current view. */
        _incrs?: number[];
        /** Found Increment and Space [incr, space]. */
        _found?: [ number, number ];
        /** Calculated Split positions. */
        _splits?: number[];
        /** The arrays `splits` fills: the plot's and a sliding layer's wider one; and the one `filter` fills. */
        _splitBuf?: number[];
        _wideBuf?: number[];
        _filtered?: ( number | undefined )[];
        /** Tick values handed to filters & formatters: the splits, or the raw x values at ordinal splits. */
        _tickVals?: number[];
        /** Increment between tick values (in raw x units on ordinal scales). */
        _incr?: number;
        /** Canvas px offset of each split, reused across draws. */
        _canOffs?: number[];
        /** Formatted label strings. */
        _values?: ( string | number | undefined )[];
        /** The array `values` may fill. */
        _fmtBuf?: ( string | number | undefined )[];
        /** The labels `_lines` were split from. */
        _split?: ( string | number | undefined )[];
        /** `_values` as text lines, re-split where a label changed. */
        _lines?: ( string[] | undefined )[];
        /** `_fmtBuf`, `_split`, `_lines` of a sliding layer's wider window. */
        _wideFmt?: ( string | number | undefined )[];
        _wideSplit?: ( string | number | undefined )[];
        _wideLines?: ( string[] | undefined )[];
        /** `font` for the canvas: [font with its px scaled by pxRatio, scaled px, css px]. */
        _font?: [ font: string, px: number, cssPx: number ];
        /** `labelFont` for the canvas, like `_font`. */
        _labelFont?: [ font: string, px: number, cssPx: number ];
        /** Effective tick spacing. */
        _space?: number;
        /** `side` as an index into per-side arrays: top 0, right 1, bottom 2, left 3. */
        _side?: number;
        /** The `.u-axis` div over this axis's area (ticks and labels are drawn on the canvas). */
        _el?: HTMLDivElement;
    }

    /**
     * Lifecycle hooks. Each callback in `Defs` represents one event in the
     * chart's lifecycle. `Arrays` is the storage shape (each event holds an
     * array - multiple plugins coexist); `ArraysOrFuncs` is the looser shape
     * accepted from plugin definitions where a single function is also fine.
     */
    export namespace Hooks{
        export interface Defs{
            /** Fires once during construction, **after** option defaults and
             *  plugin `opts()` callbacks have run, but **before** the first
             *  `setData` and any scale ranging. The DOM container exists; data
             *  arrays are not yet populated. Good for binding event listeners. */
            init?: ( self: uPlot, opts: Options, data: AlignedData ) => void;

            /** Fires once per series creation - both during initial build (when
             *  `self.status === 0`) and on subsequent `u.addSeries()` calls
             *  (when `self.status === 1`). Discern via `self.status`. */
            addSeries?: ( self: uPlot, seriesIdx: number ) => void;

            /** Fires after `u.delSeries()`; the series at `seriesIdx` has
             *  already been spliced out of `self.series`. */
            delSeries?: ( self: uPlot, seriesIdx: number ) => void;

            /** Fires once per changed scale during `commit`. Use to react to
             *  pan / zoom / `setScale` calls. May fire multiple times in a
             *  single commit (one per scale that changed). */
            setScale?: ( self: uPlot, scaleKey: string ) => void;

            /** Fires after every cursor position update (pointer moves, gestures,
             *  sync, programmatic `setCursor`). Reads `self.cursor.left/top/idx`. */
            setCursor?: ( self: uPlot ) => void;

            /** Fires whenever the legend's displayed values would change
             *  (cursor moved to a new dataIdx, series toggled, data updated).
             *  Convenient join point for tooltip plugins. */
            setLegend?: ( self: uPlot ) => void;

            /** Fires after a series is toggled (`show`) or focused. The third
             *  arg carries which property changed. */
            setSeries?: ( self: uPlot, seriesIdx: number | undefined, opts: { show?: boolean, focus?: boolean } ) => void;

            /** Fires after `setData` finishes (data array installed, scales
             *  re-ranged if requested). Note: this fires *before* the redraw -
             *  use `draw` if you need the canvas in its final state. */
            setData?: ( self: uPlot ) => void;

            /** Fires after a `setSize()` call has applied new dimensions and
             *  recomputed axis layouts. */
            setSize?: ( self: uPlot ) => void;

            /** Fires at the start of every canvas redraw, immediately after
             *  `clearRect`. Use to paint background layers (weekend bands,
             *  zone shading) that should sit behind axes and series. */
            drawClear?: ( self: uPlot ) => void;

            /** Fires after all axes (ticks, labels, gridlines, border) have
             *  finished painting. */
            drawAxes?: ( self: uPlot ) => void;

            /** Fires after each series finishes painting. Series index is
             *  passed; you can read its bbox via `self.bbox` etc. */
            drawSeries?: ( self: uPlot, seriesIdx: number ) => void;

            /** Fires after the entire draw cycle completes (`drawClear` →
             *  axes → series → here). The natural place for overlays
             *  like dependency arrows, today lines, annotations. */
            draw?: ( self: uPlot ) => void;

            /** Fires once, after the chart is fully initialised, mounted in
             *  the DOM, and the first frame has been drawn. `self.status`
             *  flips to `1` immediately before this. */
            ready?: ( self: uPlot ) => void;

            /** Fires after `u.destroy()` has removed the DOM container and
             *  global listeners. Hooks attached to this can release plugin
             *  resources. */
            destroy?: ( self: uPlot ) => void;

            /** Fires after the cached bounding rect of `.u-over` was refreshed
             *  via `getBoundingClientRect()`. Useful for plugins that maintain
             *  their own DOM-overlay positioning. */
            syncRect?: ( self: uPlot, rect: DOMRect ) => void;
        }

        /** Hooks by name, as arrays of callbacks fired in order (`u.hooks`: the options' then the plugins'). */
        /** The hook names. */
        export type Name = keyof Defs;

        export type Arrays = { [P in Name]?: NonNullable<Defs[P]>[] };

        /** Hooks by name, each a callback or an array of them (`Options.hooks`, `Plugin.hooks`). */
        export type ArraysOrFuncs = { [P in Name]?: NonNullable<Defs[P]> | NonNullable<Defs[P]>[] };
    }

    /**
     * Plugin: a bundle of one-time `opts` mutation plus lifecycle hooks.
     * Plugins are invoked in declaration order; mutations done by an
     * earlier plugin's `opts()` are visible to later plugins.
     */
    export interface Plugin{
        /** Mutate `opts` before defaults are applied. May return a new object
         *  to fully replace the current opts, or `void` to indicate the in-
         *  place mutation is sufficient. */
        opts?( self: uPlot, opts: Options ): void | Options;
        /** Optional - plugins that only customise `opts` may omit hooks
         *  entirely. Each key may be a single function or an array. */
        hooks?: Hooks.ArraysOrFuncs;
    }

    // ---- runtime objects ----
    // u.axes, u.series, u.scales, u.cursor, u.legend and u.bands are built from the options with defaults filled in and
    // every value-or-callback option resolved to its callback. The Resolved types describe that form.

    /** T with options K required and narrowed to their callback form. */
    type WithFns<T, K extends keyof T> = Omit<T, K> & { [P in K]-?: Extract<NonNullable<T[P]>, ( ...args: never[] ) => unknown> };

    /** T with the members of U replaced. */
    type Override<T, U> = Omit<T, keyof U> & U;

    export namespace Axis{
        /** An axis in `u.axes`: defaults filled in, callbacks resolved, layout state initialized. */
        export type Resolved = Override<WithFns<Axis, 'stroke' | 'space' | 'incrs' | 'splits' | 'values' | 'filter' | 'rotate' | 'size'>, {
            grid: WithFns<Grid, 'stroke'> & Required<Pick<Grid, 'show' | 'width' | 'filter'>>;
            ticks: WithFns<Ticks, 'stroke'> & Required<Pick<Ticks, 'show' | 'width' | 'filter' | 'size'>>;
            border: WithFns<Border, 'stroke'> & Required<Pick<Border, 'show' | 'width'>>;
        }> & Required<Pick<Axis, 'show' | 'scale' | 'side' | 'gap' | 'alignTo' | 'labelGap' | 'labelSize' | 'lineGap'
                            | '_show' | '_side' | '_size' | '_pos' | '_lpos' | '_rotate' | '_incrs' | '_found' | '_splits' | '_values'
                            | '_font' | '_labelFont' | '_space' | '_incr' | '_tickVals' | '_canOffs' | '_lines'
                            | '_splitBuf' | '_wideBuf' | '_filtered'
                            | '_fmtBuf' | '_split' | '_wideFmt' | '_wideSplit' | '_wideLines'>>;
    }

    export namespace Series{
        export namespace Points{
            /** A series' points config in `u.series[i].points`. */
            export type Resolved = WithFns<Points, 'show' | 'filter' | 'fill' | 'stroke' | 'paths'> & Required<Pick<Points, 'size' | 'width' | 'space'>> & {
                /** the series' pixel alignment */
                pxAlign: number;
            };
        }

        /** A series in `u.series`. */
        export type Resolved = Override<WithFns<Series, 'stroke' | 'fill' | 'fillTo' | 'value' | 'paths' | 'gaps'>, {
            /** the scale of the series' values */
            scale: string;
            /** a scatter series' columns */
            xy: XY | undefined;
            /** the x extent of `xy`; NaN until computed */
            _xRange: { min: number, max: number };
            points: Points.Resolved;
            /** NaN: none */
            gapValue: number;
            /** Infinity: none */
            maxGap: number;
            width: number;
            pxAlign: number;
            pxRound: ( v: number ) => number;
            /** the visible data extent (series 0: x of the visible range; else y min / max); NaN until computed */
            min: number;
            max: number;
        }> & Required<Pick<Series, 'show' | 'alpha' | 'label' | 'idxs' | '_paintAt' | '_paintX'>>;
    }

    export namespace Scale{
        /** A scale in `u.scales`; min / max are undefined (and _min / _max NaN) while it has no range. */
        export type Resolved = Override<WithFns<Scale, 'range' | 'auto' | 'clamp' | 'valToPct'>, {
            min: number | undefined;
            max: number | undefined;
            _min: number;
            _max: number;
        }> & Required<Pick<Scale, 'key' | 'distr' | 'ori' | 'dir' | 'log' | 'asinh' | 'time' | 'fwd' | 'bwd' | 'hold' | '_range'>>;
    }

    export namespace Cursor{
        /** `u.cursor`. */
        export type Resolved = Override<Cursor, {
            points: WithFns<Points, 'show' | 'size' | 'width' | 'stroke' | 'fill'>;
            hover: Override<Required<Hover>, { prox: ( self: uPlot, seriesIdx: number, closestIdx: number, xValue: number ) => number | undefined }>;
            focus: Required<Focus>;
            sync: Override<Sync, Required<Pick<Sync, 'setSeries' | 'matchSeries' | 'x'>> & { filters: Required<Sync.Filters> }>;
            dataIdx: DataIdxRefiner;
            move: MousePosRefiner;
            left: number;
            top: number;
        }>;
    }

    export namespace Legend{
        /** `u.legend`. */
        export type Resolved = Override<Legend, { markers: WithFns<Markers, 'width' | 'dash' | 'stroke' | 'fill'>; values: Values }> & Required<Pick<Legend, 'show' | 'live' | 'isolate' | 'mount'>>;
    }

    export namespace Band{
        /** A band in `u.bands`. */
        export type Resolved = WithFns<Band, 'fill'> & Required<Pick<Band, '_paintAt' | '_paintX'>>;
    }
}

