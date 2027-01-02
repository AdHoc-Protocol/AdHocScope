// An input of a capture as the math trace and the XY view read it. The analyses of a capture are the program's
// ( common/csharp, core/compute.ts ). Pure: no DOM, no Node.

/** An input of a capture: volts of an analog one, or the bits of a logic line. */
export interface Input {
    name: string;                 // "ch1", "ch2", "d0" ..
    volts?: Float32Array;         // analog
    bits?: Uint8Array;            // a logic line, 0 or 1 a sample
    rate_hz: number;              // samples a second
    start_s: number;              // the time of sample 0 from the trigger
    step_v?: number;              // volts of one code of the converter
    low_v?: number;               // the ends of the range of an analog input, volts: tells a clipped signal
    high_v?: number;
}
