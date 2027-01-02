// What the program knows of a chip of this family by itself: chip431.ts and chip474.ts.

export interface Chip {
    readonly INPUTS: number; readonly CONVERTERS: number; readonly MEMORY: number;
    readonly INPUT_NAMES: readonly string[];
    readonly AVAILABLE: number; readonly GAIN_INPUTS: number;
    readonly STREAM_16: number; readonly STREAM_8: number;
    streamLogic(lines: number): number;
    takenLines(inputs: number): number;
    topRate(inputs: number, gained: number, overclock: number, joined?: readonly number[]): number;
    streamTop(inputs: number, overclock: number): number;
    readonly PINS: { readonly logic: string; readonly square: string; readonly wave: string };
}
