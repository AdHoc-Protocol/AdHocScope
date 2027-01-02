/** Localized month and weekday names used by the formatter. */
interface DateNames {
    MMMM: string[];
    MMM: string[];
    WWWW: string[];
    WWW: string[];
}
export declare const PERIOD_DAY = 3;
export declare const PERIOD_MONTH = 4;
export declare const PERIOD_YEAR = 5;
/**
 * Compiles a template into a formatter: the template is parsed once, formatting only concatenates.
 * Tokens: YYYY, YY, MMMM, MMM, MM, M, DD, D, WWWW, WWW, HH, H, h, AA, aa, a, mm, m, ss, s, fff - e.g.
 * `fmtDate("At {h}:{mm}{aa} on {MMM} {D}")` → "At 2:30pm on Oct 5". `names` localizes month / weekday names.
 */
export declare function fmtDate(tpl: string, names?: DateNames): (d: Date) => string;
/** A Date reading the wall clock of `tz`: a native Date for the local zone, else a (slower) DateZoned. */
export declare function tzDate(dateOrTs: number | string | Date, tz?: string): Date;
/** Snaps a date to the start of its day / month / year in its zone, landing on midnight across DST shifts. */
export declare function floorSOP(dz: Date, per: number): Date;
export {};
