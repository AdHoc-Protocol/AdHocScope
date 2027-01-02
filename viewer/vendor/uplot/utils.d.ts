/** The callback member of a value-or-callback option type. */
export type FnOf<T> = Extract<NonNullable<T>, (...args: never[]) => unknown>;
/** A value-or-callback option as its callback; a value becomes a callback returning it. */
export declare function fnOrSelf<T>(v: T): FnOf<T>;
export declare const noop: () => void;
export declare const retArg0: <T>(_0: T) => T;
export declare const retArg1: <T, U>(_0: T, _1: U) => U;
export declare const retUndef: (_: unknown) => undefined;
export declare const retTrue: (_: unknown) => true;
export declare const EMPTY_ARR: never[];
export declare const noRange: [number | undefined, number | undefined];
/** Throws a uPlot error: for states the types can't rule out but the runtime never reaches. */
export declare function fail(msg: string): never;
/** The own enumerable keys of o, typed as its keys. */
export declare function keysOf<T extends object>(o: T): (keyof T)[];
export declare const isUndef: (v: unknown) => v is undefined;
export declare const isStr: (v: unknown) => v is string;
export declare const microTask: typeof queueMicrotask;
/**
 * `fn` remembered per key: labels of ticks and hovered values, which come back frame after frame. Cleared whole at `max`
 * entries; the keys come in runs, so a full cache is a stale one.
 */
export declare function memoKey<K, T>(fn: (k: K) => T, max?: number): (k: K) => T;
/** Deep copy of plain objects and arrays; other values, typed arrays (they hold data) among them, returned as-is. */
export declare function copy<T>(o: T): T;
type Src = object | undefined;
/** Deep-merges copies of `sources` into `targ` (nested plain objects merge, everything else replaces). */
export declare function assign<T extends object, A extends Src>(targ: T, a: A): T & NonNullable<A>;
export declare function assign<T extends object, A extends Src, B extends Src>(targ: T, a: A, b: B): T & NonNullable<A> & NonNullable<B>;
export declare function assign<T extends object, A extends Src, B extends Src, C extends Src>(targ: T, a: A, b: B, c: C): T & NonNullable<A> & NonNullable<B> & NonNullable<C>;
export {};
