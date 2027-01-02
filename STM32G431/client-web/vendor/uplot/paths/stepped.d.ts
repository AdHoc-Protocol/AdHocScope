import type { uPlot } from '../uPlot.js';
/**
 * Stepped (staircase) lines for digital-style signals.
 *   align   1: hold each value until the next x (step after), -1: step before
 *   ascDesc: draw the risers / fallers at gap boundaries
 *   extend:  run the first / last step out to the plot edge
 *
 * Dense snapped lines (pxAlign 1) go column by column: everything inside one pixel column is vertical at that x, so
 * an interior column reduces to entry, min, max and exit - same pixels, ≤ 5 vertices per column however dense the
 * data. The end columns keep every point: there the line ends in a cap, not a join, so the point order shows.
 */
export declare function stepped(opts?: uPlot.Series.SteppedPathBuilderOpts): uPlot.Series.PathBuilder;
