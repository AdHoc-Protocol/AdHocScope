import type { uPlot } from '../uPlot.js';
/**
 * Straight lines. From 4 points per pixel column on, points are bucketed into columns and each column emits only
 * the values where the line enters and leaves it plus its min & max (M4): the same pixels at ≤ 4 vertices per column.
 */
export declare function linear(opts?: uPlot.Series.LinearPathBuilderOpts): uPlot.Series.PathBuilder;
