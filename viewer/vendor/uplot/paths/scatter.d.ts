import type { uPlot } from '../uPlot.js';
/**
 * Markers of a series with its own columns (`series.xy`): a circle per point, its diameter in css px from `xy.size`, else
 * `points.size`. With a `palette`, each is filled with the color `xy.color` indexes.
 */
export declare function scatter(opts?: {
    palette?: CanvasRenderingContext2D['fillStyle'][];
}): (u: uPlot, seriesIdx: number) => uPlot.Series.Paths | undefined;
