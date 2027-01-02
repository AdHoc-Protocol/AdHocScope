declare const M: Math;
export declare const PI: number;
export declare const abs: typeof M.abs;
export declare const floor: typeof M.floor;
export declare const round: typeof M.round;
export declare const fround: typeof M.fround;
export declare const ceil: typeof M.ceil;
export declare const min: typeof M.min;
export declare const max: typeof M.max;
export declare const pow: typeof M.pow;
export declare const sqrt: typeof M.sqrt;
export declare const sign: typeof M.sign;
export declare const log10: typeof M.log10;
export declare const log2: typeof M.log2;
export declare const inf: number;
/** sinh / asinh with a linear zone of half-width `linthresh` around zero (asinh scales). */
export declare const sinh: (v: number, linthresh?: number) => number;
export declare const asinh: (v: number, linthresh?: number) => number;
export declare function clamp(num: number, lo: number, hi: number): number;
/** Rounds to `dec` decimals, nudged by an epsilon so values like 1.005 round up as written. */
export declare function roundDec(val: number, dec?: number): number;
/** Known decimal precision of generated tick increments (e.g. 0.25 → 2), filled by genIncrs. */
export declare const fixedDec: Map<number, number>;
/** Decimal places of a number as written (0.25 → 2, 1.5e-7 → 8). */
export declare function guessDec(num: number): number;
/** Rounds to the nearest multiple of `incr`. */
export declare function incrRound(num: number, incr: number, noNoise?: boolean): number;
export declare function incrRoundUp(num: number, incr: number, noNoise?: boolean): number;
export declare function incrRoundDn(num: number, incr: number, noNoise?: boolean): number;
export {};
