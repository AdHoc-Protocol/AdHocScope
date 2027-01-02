import type { uPlot } from '../uPlot.js';
/** Candlestick / OHLC builder for the close series; give the open, high and low series `paths: () => undefined`. */
export declare function candles({ ohlc, style, up, down, size, }?: uPlot.Series.CandlesPathBuilderOpts): uPlot.Series.PathBuilder;
