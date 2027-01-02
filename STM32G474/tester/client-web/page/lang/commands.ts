// The commands the voice knows and what a voice file of a language ( voice/*.ts ) holds. Pure.

/** The commands by what they are for, in the order the list shows them. */
export const GROUPS = {
    "Part": ["identify", "what", "stop"],
    "Between probes": ["resistance", "capacitance", "inductance", "pair12", "pair13", "pair23", "repeat"],
    "Frequency counter": ["counterOn", "counterOff", "frequency"],
    "Reference part": ["record", "compare"],
    "Voice": ["help", "hintsOn", "hintsOff", "quiet", "aloud", "micOff"],
} as const;

export type Command = typeof GROUPS[keyof typeof GROUPS][number];

/** The units said aloud. */
export type Unit = "ohm" | "mohm" | "kohm" | "Mohm" | "pF" | "nF" | "uF" | "mF" | "F" | "nH" | "uH" | "mH" | "H"
    | "V" | "mV" | "pA" | "nA" | "uA" | "mA" | "A" | "Hz" | "kHz" | "MHz" | "percent";

export interface VoicePack {
    /** The language as it calls itself, and its code for the recognizer and the speaker of the browser. */
    name: string;
    locale: string;
    /** What is said for each command; the first phrase is the one the callouts and the list show. */
    commands: Record<Command, string[]>;
    negations: string[];
    negationsAfter?: string[];
    /** The words of the answers: a path that does not conduct, a path with no coil, nothing there, a number that is
        under the least, the duty cycle, the gain, no signal at the counter, the two outcomes of a comparison, its
        difference. */
    words: Record<"open" | "noCoil" | "none" | "below" | "duty" | "gain" | "silent" | "same" | "differs" | "deviation", string>;
    decimal: "." | ",";
    comma: string;
    /** The unit sticks to the number ( Chinese, Japanese, Korean ): its first form is all there is. */
    glued?: boolean;
    percent?: (x: number) => string;
    /** The forms of each unit; which one a number takes, `form` says ( without it: the first of 1, the second of others ). */
    units: Record<Unit, string[]>;
    form?: (x: number, forms: string[]) => string;
}
