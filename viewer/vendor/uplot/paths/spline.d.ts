import type { uPlot } from '../uPlot.js';
/**
 * Monotone cubic spline (Fritsch–Carlson) through every value: never overshoots between knots, so monotonic runs
 * stay monotonic. From 4 points per pixel column on, curves between neighbouring points are sub-pixel: the series
 * is drawn by linear()'s per-column decimation instead.
 */
export declare function spline(opts?: uPlot.Series.SplinePathBuilderOpts): uPlot.Series.PathBuilder;
