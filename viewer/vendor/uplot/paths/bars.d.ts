import type { uPlot } from '../uPlot.js';
/**
 * Bars from `fillTo` (or the lower band edge) to each value. Width = narrowest gap between neighbouring x values ×
 * `size[0]`, clamped to [size[2], size[1]] css px. `disp` overrides x / size / y / colors per bar from callbacks;
 * its arrays are indexed by physical ring slot, like the data.
 *
 * Bars closer than 1 device px are merged per pixel column into rects covering what the column's bars cover (from the
 * baseline to the extreme values on both sides of it; band and y0 / y1 spans are joined where they overlap). Corner
 * radii are dropped there. Bars stay one by one when something needs each of them: `each` (it always gets every drawn
 * bar's own box), `disp` x0 / size / fill / stroke, or a non-linear x scale.
 */
export declare function bars({ align, size, gap, radius, disp, each, }?: uPlot.Series.BarsPathBuilderOpts): uPlot.Series.PathBuilder;
