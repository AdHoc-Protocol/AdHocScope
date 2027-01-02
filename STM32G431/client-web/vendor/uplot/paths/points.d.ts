import type { uPlot } from '../uPlot.js';
/** Point markers: a circle per value (or per index in `filtIdxs`), clipped to the plot box grown by a diameter. */
export declare function points(): (u: uPlot, seriesIdx: number, idx0: number, idx1: number, filtIdxs?: number[] | undefined) => uPlot.Series.Points.Paths;
