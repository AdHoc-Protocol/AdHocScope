import type { uPlot } from '../uPlot.js';
/**
 * State timeline: runs of equal values as colored blocks, e.g. link up / down, one lane per series. Set the series'
 * `points: { show: false }`; a series `stroke` outlines the blocks.
 */
export declare function timeline({ colors, size, align, dense, extend, lane, }?: uPlot.Series.TimelinePathBuilderOpts): uPlot.Series.PathBuilder;
/**
 * Heatmap (e.g. cores × time): attached to one series, it paints that series and the following ones (or `rows`) as
 * lanes, each value colored by its place in `range`. The lanes are one picture blitted over the plot, so its cost
 * doesn't depend on the number of cells. Give the other rows `paths: () => undefined` and all `points: { show: false }`.
 */
export declare function heatmap({ range, colors, align, dense, extend, rows, }: uPlot.Series.HeatmapPathBuilderOpts): uPlot.Series.PathBuilder;
