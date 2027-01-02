// The commands the voice knows and what a voice file of a language ( voice/*.ts ) holds. Pure.

import type { Kind } from "../page/signal.ts";

/** The commands by what they are for, in the order the list shows them. */
export const GROUPS = {
    "Run": ["stop", "run", "single", "auto"],
    "Vertical": ["bigger", "smaller", "up", "down", "center", "dc", "ac", "x1", "x10"],
    "Horizontal": ["stretch", "squeeze"],
    "Trigger": ["rising", "falling", "half"],
    "Readings": ["what", "frequency", "voltage", "duty"],
    "Tools": ["probeOn", "probeOff", "record", "compare", "spectrum", "save", "genOn", "genOff", "panelOn", "panelOff"],
    "Voice": ["help", "hintsOn", "hintsOff", "quiet", "aloud", "micOff"],
} as const;

export type Command = typeof GROUPS[keyof typeof GROUPS][number];

export type Unit = "Hz" | "kHz" | "MHz" | "V" | "mV" | "percent" | "Bd" | "ms" | "us" | "s";

export interface VoicePack {
    /** The language as it calls itself, and its code for the recognizer and the speaker of the browser. */
    name: string;
    locale: string;
    /** What is said for each command; the first phrase is the one the callouts and the list show. */
    commands: Record<Command, string[]>;
    negations: string[];
    negationsAfter?: string[];
    /** The words of the answers. */
    words: Record<Kind | "ripple" | "duty" | "swing" | "inverted" | "touch", string>;
    nothing: string;
    decimal: "." | ",";
    comma: string;
    /** The unit sticks to the number ( Chinese, Japanese, Korean ): its first form is all there is. */
    glued?: boolean;
    percent?: (x: number) => string;
    /** The forms of each unit; which one a number takes, `form` says ( without it: the first of 1, the second of others ). */
    units: Record<Unit, string[]>;
    form?: (x: number, forms: string[]) => string;
    range: (low: string, high: string, top: number) => string;
}
