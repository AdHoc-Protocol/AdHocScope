// The facts of the chip and the board that the programs know of themselves: the analog inputs, which converters reach
// them, the clocks, how fast a selection is taken. No imports: the checks of the page run it without the protocol.
//
// The pins of the board: the analog inputs - PA0 .. PA7, PB0 .. PB2, PB11, PB12, PB14, PB15, PC4; the logic inputs
// D0 .. D15 - PB0 .. PB15; the square wave generator - PB9; the waveform generator - PB1; USB - PA11 and PA12.

/** Inputs as the description of the protocol numbers them - those of the STM32G474, of which this chip has some
    ( AVAILABLE ) - the converters of this chip and the samples its capture memory holds. */
export const INPUTS = 19, CONVERTERS = 2, MEMORY = 7168;

export const OVERCLOCK = { rated: 0, core208: 1, core240: 2, converters: 3 } as const;
/** Bytes a second the link carries, USB of full speed: measured on the board behind a hub. */
const LINK = 850_000;
/** Values a second of the stream that come without gaps, 12 and 8 bit. */
export const STREAM_16 = 560_000, STREAM_8 = LINK;
/** Instants a second of `lines` digital lines that come without gaps whatever they do: a bit each at the most. Their
    records say only what toggles, so most signals come whole far faster. */
export const streamLogic = (lines: number): number => Math.floor(LINK * 8 / Math.max(1, lines));

/** The analog inputs, by the pins of the chip, in the order of Input. */
export const INPUT_NAMES = ["PA0", "PA1", "PA2", "PA3", "PA4", "PA5", "PA6", "PA7", "PA8", "PA9",
    "PB0", "PB1", "PB2", "PB11", "PB12", "PB13", "PB14", "PB15", "PC4"] as const;
/** The channel of each converter ( ADC1, ADC2 ) on each input, 0 - none: firmware/src/inputs.c. PA8, PA9 and PB13 are
    no analog inputs of this chip. Channels 1 .. 5 of a converter are its fast ones. */
const CHANNEL = [[1, 1], [2, 2], [3, 0], [4, 0], [0, 17], [0, 13], [0, 3], [0, 4], [0, 0], [0, 0],
    [15, 0], [12, 0], [0, 12], [14, 14], [11, 0], [0, 0], [5, 0], [0, 15], [0, 5]] as const;
/** The converters that reach each input, bit k - ADC k+1. */
export const REACH: readonly number[] = CHANNEL.map(([first, second]) => (first ? 1 : 0) | (second ? 2 : 0));
/** The analog inputs of this chip, bit n - input n. */
export const AVAILABLE = REACH.reduce((mask: number, reach, i) => reach ? mask | 1 << i : mask, 0);
/** The inputs an amplifier of the chip reaches: only they have a gain. */
export const GAIN_INPUTS = 1 << 1 | 1 << 3 | 1 << 7 | 1 << 10 | 1 << 16;
/** The amplifiers each input can go through, the first free one is taken: [ amplifier, input ]. */
const AMPLIFIERS = [[1, 1], [3, 1], [1, 3], [1, 7], [2, 7], [3, 10], [2, 10], [2, 16]] as const;
/** The converter that reads each amplifier inside the chip. */
const AMPLIFIER_CONVERTER = [-1, 0, 1, 1] as const;
/** The digital inputs are PB0 .. PB15. */
export const LOGIC_LINES = 16;
export const PINS = { logic: "PB0 … PB15", square: "PB9", wave: "PB1" } as const;
/** Clocks of the core and of the converters at each Overclock, Hz: clock_profiles of firmware/src/acq_core.c. */
export const CORE_HZ = [170_000_000, 208_000_000, 240_000_000, 170_000_000] as const;
export const ADC_HZ = [42_500_000, 52_000_000, 60_000_000, 85_000_000] as const;
/** Clocks of a converter a reading takes: on a fast channel, on any other one and through an amplifier, and of
    converters in turn: firmware/src/acq_core.c. */
const FAST = 15, SLOW = 19, IN_TURN = 16;
/** Core clocks of a digital sample at the least. */
const LOGIC_CLOCKS = 9;

export const bitsOf = (mask: number): number[] => {
    const list: number[] = [];
    for (let i = 0; i < 32 && mask >>> i; i++) if (mask >>> i & 1) list.push(i); // a shift count is taken modulo 32
    return list;
};

/** The digital lines whose pins an analog input takes: PB0..PB2 and PB11..PB15. */
export const takenLines = (inputs: number): number => inputs >> 10 & 7 | (inputs >> 13 & 0x1F) << 11;

/** How each input that is on is converted: by each converter the clocks a reading takes, 0 - that one cannot. As
    firmware/src/inputs.c shares them: with a gain, the amplifier; else the input and the pins wired to it. */
function reachOf(list: readonly number[], gained: number, joined: readonly number[]): number[][] {
    const reach = Array.from({ length: INPUTS }, () => [0, 0]);
    let busy = 0;
    for (const i of list) {
        if (gained >>> i & 1) {
            const amp = AMPLIFIERS.find(([n, input]) => input === i && !(busy >> n & 1))?.[0];
            if (amp) {
                busy |= 1 << amp;
                reach[i][AMPLIFIER_CONVERTER[amp]] = SLOW;
                continue;
            }
        }
        let pins = 1 << i;
        for (const group of joined) if (group >>> i & 1) pins |= group;
        for (const pin of bitsOf(pins))
            CHANNEL[pin]?.forEach((channel, a) => {
                const clocks = channel > 5 ? SLOW : FAST;
                if (channel && (!reach[i][a] || clocks < reach[i][a])) reach[i][a] = clocks;
            });
    }
    return reach;
}

/** Converter clocks of the longest sequence: every input a converter, the sequences as short in values as the pins
    let, inputs with less choice and fast channels first ( layout_make of the firmware ). */
function sequence(list: readonly number[], reach: number[][]): number {
    const at = new Array<number>(INPUTS).fill(-1), load = [0, 0];
    let limit = Math.ceil(list.length / CONVERTERS);
    const place = (i: number, seen: { set: number }): boolean => {
        for (const clocks of [FAST, SLOW])
            for (let a = 0; a < CONVERTERS; a++)
                if (reach[i][a] === clocks && !(seen.set >> a & 1) && load[a] < limit) { load[a]++; at[i] = a; return true; }
        for (let a = 0; a < CONVERTERS; a++) {
            if (!reach[i][a] || seen.set >> a & 1) continue;
            seen.set |= 1 << a;
            for (const j of list) {
                if (j === i || at[j] !== a) continue;
                at[j] = -1;
                if (place(j, seen)) { at[i] = a; return true; }
                at[j] = a;
            }
        }
        return false;
    };
    for (; ; limit++) {
        at.fill(-1);
        load.fill(0);
        let all = true;
        for (let choice = 1; choice <= CONVERTERS && all; choice++)
            for (const i of list)
                if (all && reach[i].filter(Boolean).length === choice) all = place(i, { set: 0 });
        if (all || limit >= list.length) break;
    }
    const sum = [0, 0];
    for (const i of list) if (at[i] >= 0) sum[at[i]] += reach[i][at[i]];
    return Math.max(...sum);
}

/** Instants a second an input is taken at the most; with no analog input - the digital pins. One input that both
    converters reach is taken by them in turn. */
export function topRate(inputs: number, gained: number, overclock: number, joined: readonly number[] = []): number {
    if (!inputs) return Math.floor((CORE_HZ[overclock] ?? CORE_HZ[0]) / LOGIC_CLOCKS);
    const list = bitsOf(inputs), reach = reachOf(list, gained, joined), adc = ADC_HZ[overclock] ?? ADC_HZ[0];
    if (list.length === 1 && reach[list[0]].every(Boolean)) return Math.floor(adc * CONVERTERS / IN_TURN);
    return Math.floor(adc / sequence(list, reach));
}

/** The fastest stream the instrument samples, Hz: the digital pins, or one reading of each analog input, a timer
    asking each instant ( firmware: acq_core_stream_plan ). Above what the link carries it comes with gaps. */
export function streamTop(inputs: number, overclock: number): number {
    if (!inputs) return Math.floor((CORE_HZ[overclock] ?? CORE_HZ[0]) / LOGIC_CLOCKS);
    const list = bitsOf(inputs);
    return Math.floor((ADC_HZ[overclock] ?? ADC_HZ[0]) / Math.max(IN_TURN, sequence(list, reachOf(list, 0, [])) + 2));
}
