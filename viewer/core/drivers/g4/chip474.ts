// The facts of the chip and the board that the programs know of themselves: the analog inputs, which converters reach
// them, the clocks, how fast a selection is taken. No imports: the checks of the page run it without the protocol.
//
// The pins of the board: the analog inputs - PA0 .. PA9, PB0 .. PB2, PB11 .. PB15, PC4; the logic inputs D0 .. D15 -
// PB0 .. PB15; the square wave generator - PA15; the waveform generator - PB12; USB - PA11 and PA12.

/** As the description of the protocol has them: core/scope.ts stops at a difference. */
export const INPUTS = 19, CONVERTERS = 5, MEMORY = 49152;

export const OVERCLOCK = { rated: 0, core208: 1, core240: 2, converters: 3 } as const;
/** Bytes a second the link carries, USB of full speed: measured on the first board behind a hub. */
const LINK = 850_000;
/** Values a second of the stream that come without gaps, 12 and 8 bit. */
export const STREAM_16 = 560_000, STREAM_8 = LINK;
/** Instants a second of `lines` digital lines that come without gaps whatever they do: a bit each at the most. Their
    records say only what toggles, so most signals come whole far faster. */
export const streamLogic = (lines: number): number => Math.floor(LINK * 8 / Math.max(1, lines));

/** The analog inputs, by the pins of the chip, in the order of Input. */
export const INPUT_NAMES = ["PA0", "PA1", "PA2", "PA3", "PA4", "PA5", "PA6", "PA7", "PA8", "PA9",
    "PB0", "PB1", "PB2", "PB11", "PB12", "PB13", "PB14", "PB15", "PC4"] as const;
/** The converters that reach each input, bit k - ADC k+1: firmware/src/inputs.c. */
export const REACH = [3, 3, 1, 1, 2, 2, 2, 2, 16, 16, 5, 5, 2, 3, 9, 4, 9, 10, 2] as const;
/** The analog inputs of this chip, bit n - input n: all of them. */
export const AVAILABLE = (1 << INPUTS) - 1;
/** The inputs an amplifier of the chip reaches: only they have a gain. */
export const GAIN_INPUTS = 1 << 1 | 1 << 3 | 1 << 7 | 1 << 10 | 1 << 14 | 1 << 15 | 1 << 16;
/** The digital inputs are PB0 .. PB15. */
export const LOGIC_LINES = 16;
export const PINS = { logic: "PB0 … PB15", square: "PA15", wave: "PB12" } as const;
/** Clocks of the core and of the converters at each Overclock, Hz: clock_profiles of firmware/src/acq_core.c. */
export const CORE_HZ = [170_000_000, 208_000_000, 240_000_000, 170_000_000] as const;
export const ADC_HZ = [42_500_000, 52_000_000, 60_000_000, 85_000_000] as const;
/** Clocks of a converter a reading of converters in turn takes, by their number: firmware/src/acq_core.c. */
const PERIOD = [0, 15, 16, 15, 16, 15];
/** Core clocks of a digital sample at the least. */
const LOGIC_CLOCKS = 9;

export const bitsOf = (mask: number): number[] => {
    const list: number[] = [];
    for (let i = 0; i < 32 && mask >>> i; i++) if (mask >>> i & 1) list.push(i); // a shift count is taken modulo 32
    return list;
};

/** The digital lines whose pins an analog input takes: PB0..PB2 and PB11..PB15. */
export const takenLines = (inputs: number): number => inputs >> 10 & 7 | (inputs >> 13 & 0x1F) << 11;

function waysOf(inputs: number, gained: number, joined: readonly number[]): number {
    const list = bitsOf(inputs);
    let ways = list.length >= CONVERTERS ? 1 : Math.floor(CONVERTERS / (list.length || 1));
    for (const i of list) {
        let reach: number = REACH[i];
        for (const group of joined) if (group >>> i & 1) for (const j of bitsOf(group)) reach |= REACH[j];
        ways = Math.min(ways, gained >>> i & 1 ? 1 : bitsOf(reach).length);
    }
    return ways;
}

/** Instants a second an input is taken at the most; with no analog input - the digital pins. */
export function topRate(inputs: number, gained: number, overclock: number, joined: readonly number[] = []): number {
    if (!inputs) return Math.floor((CORE_HZ[overclock] ?? CORE_HZ[0]) / LOGIC_CLOCKS);
    const ways = waysOf(inputs, gained, joined), seq = Math.ceil(bitsOf(inputs).length / CONVERTERS);
    return Math.floor((ADC_HZ[overclock] ?? ADC_HZ[0]) * ways / PERIOD[ways] / seq);
}

/** The fastest stream the instrument samples, Hz: the digital pins, or one reading of each analog input ( firmware:
    acq_core_stream_plan ). Above what the link carries it comes with gaps. */
export function streamTop(inputs: number, overclock: number): number {
    if (!inputs) return Math.floor((CORE_HZ[overclock] ?? CORE_HZ[0]) / LOGIC_CLOCKS);
    return Math.floor((ADC_HZ[overclock] ?? ADC_HZ[0]) / 16 / Math.ceil(bitsOf(inputs).length / CONVERTERS));
}
