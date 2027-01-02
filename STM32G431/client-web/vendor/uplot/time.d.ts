import type { uPlot } from './uPlot.js';
/** A time label config (rows of [min incr, template, rollover templates…, mode]) rather than one label per tick. */
export declare const isStampCfg: (v: uPlot.Axis.StaticValues | uPlot.Axis.TimeValuesConfig) => v is uPlot.Axis.TimeValuesConfig;
type DateFmt = (d: Date) => string;
/** A TimeStamp with its templates compiled to formatters (rollover ones combined with the default per mode). */
type CompiledStamp = [minIncr: number, dflt: DateFmt, year: DateFmt | undefined, month: DateFmt | undefined, day: DateFmt | undefined, hour: DateFmt | undefined, minute: DateFmt | undefined, second: DateFmt | undefined];
/** A split generator: the callback form of uPlot.Axis.Splits. */
type SplitsFn = Exclude<uPlot.Axis.Splits, number[]>;
/** Time axis helpers for one timestamp unit (1 s = 1e3 * ms): increments, label stamps, calendar-snapped splits. */
interface TimeAxisKit {
    incrs: number[];
    stamps: uPlot.Axis.TimeValuesConfig;
    splitsFor: (tzDate: uPlot.LocalDateFromUnix) => SplitsFn;
}
/** Time axis kits for timestamps in ms (`ms: 1`) and in seconds (`ms: 1e-3`, the default). */
export declare const timeKitMs: TimeAxisKit;
export declare const timeKitS: TimeAxisKit;
/** Compiles a stamp config's templates into formatters (rollover formats prefixed with the default in mode 1). */
export declare function compileStamps(stamps: uPlot.Axis.TimeValuesConfig, fmt: uPlot.DateFormatterFactory): CompiledStamp[];
/**
 * Tick labels from compiled stamps: the format of the coarsest unit that rolled over since the previous tick. The same
 * tick timestamps come back frame after frame: their dates, and their labels per format, are kept.
 */
export declare function timeAxisVals(tzDate: uPlot.LocalDateFromUnix, stamps: CompiledStamp[]): uPlot.Axis.DynamicValues;
/** Tick labels from one fixed template, kept per timestamp. */
export declare function timeAxisVal(tzDate: uPlot.LocalDateFromUnix, tpl: string): uPlot.Axis.DynamicValues;
/** Default legend template for time x values. */
export declare const TIME_SERIES_TPL = "{YYYY}-{MM}-{DD} {h}:{mm}{aa}";
/** Legend formatter for time values, kept per value: the cursor passes the same points again and again. */
export declare function timeSeriesVal(tzDate: uPlot.LocalDateFromUnix, stamp: DateFmt): (_u: uPlot, rawValue: number | null | undefined, _seriesIdx: number, dataIdx: number | undefined) => string;
export {};
