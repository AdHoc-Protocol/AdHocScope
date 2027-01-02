// The symbols of the panel: what oscilloscopes print on their keys and soft keys. 24 × 24, drawn with the colour of the text.

/** A stroke path; `dim` draws it faint ( the part of a diagram that is only context ), `fill` fills it. */
type Part = string | { d: string; dim?: boolean; fill?: boolean; dash?: boolean };

const circle = (x: number, y: number, r: number) => `M${x - r} ${y}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0z`;
const head = "M4 19v-1a5 5 0 0 1 5-5h2a5 5 0 0 1 5 5v1" + circle(10, 7, 3.5);
const sineWave = "M3 12q4.5-11 9 0t9 0";

// a pulse train the measurement symbols are drawn on
const pulse: Part = { d: "M2 19h3V9h7v10h7V9h3", dim: true };

const ICONS = {
    run: [{ d: "M7 4.5l12 7.5-12 7.5z", fill: true }],
    stop: [{ d: "M6 6h12v12H6z", fill: true }],
    bell: ["M6 17V11a6 6 0 0 1 12 0v6l2 2H4z", "M10 21a2 2 0 0 0 4 0"],
    moon: ["M20 14.5A8.5 8.5 0 0 1 9.5 4a8.5 8.5 0 1 0 10.5 10.5z"],
    tools: ["M14.5 6.5a4 4 0 0 0 5.200 5.200L11 20.400a2 2 0 0 1-3-3l8.700-8.700", "M14.5 6.5a4 4 0 0 1 5-4L17 5l2 2 2.5-2.5a4 4 0 0 1-1.800 5.300"],
    single: ["M2 17h5V7h7v10h4", "M21 5v14"],
    ai: [{ d: "M10 4l2 5.5 5.5 2-5.5 2-2 5.5-2-5.5-5.5-2 5.5-2z", fill: true }, { d: "M18.5 2.5l.9 2.1 2.1.9-2.1.9-.9 2.1-.9-2.1-2.1-.9 2.1-.9z", fill: true }],
    auto: ["M2 15q3.5-10 7 0t7 0", { d: "M18.5 2l1.1 2.9 2.9 1.1-2.9 1.1-1.1 2.9-1.1-2.9-2.9-1.1 2.9-1.1z", fill: true }],
    cursors: [{ d: "M6 3v18M18 3v18", dash: true }, "M9 12h6M10.5 10l-2 2 2 2M13.5 10l2 2-2 2"],
    zoomWindow: ["M3 4h18v16H3zM3 9h18", circle(11, 14, 3), "M13.2 16.2L16 19"],
    zones: [{ d: "M9 5h10v9H9z", dash: true }, "M3 19l5-9 4 6 4-8 5 6"],
    // one signal against another: an ellipse in its axes
    xy: [{ d: "M12 2v20M2 12h20", dim: true }, "M5.500 18.500c-2.200-2.200 0-7.800 4-11.500s9-5 9-1.500-2.300 7.800-6 11.500-4.800 3.700-7 1.500z"],
    fft: ["M2 20h20", "M5 20v-4M8.5 20V5M12 20v-3M15.5 20v-9M19 20v-4"],
    reference: [{ d: "M3 8q4.5-7 9 0t9 0", dash: true }, "M3 17q4.5-7 9 0t9 0"],
    measure: ["M3 16L16 3l5 5L8 21z", "M7 12l2.5 2.5M10 9l2 2M13 6l2.500 2.500"],
    generator: [circle(12, 12, 9.5), "M6 12q3-7 6 0t6 0"],
    files: ["M3 6h6l2 2h10v11H3z"],
    lock: ["M5 11h14v9H5z", "M8 11V8a4 4 0 0 1 8 0v3", "M12 14.5v2"],
    unlock: ["M5 11h14v9H5z", "M8 11V8a4 4 0 0 1 7.6-1.700", "M12 14.5v2"],
    system: [circle(12, 12, 3.2), "M12 2.5V6M12 18v3.5M2.5 12H6M18 12h3.5M5.3 5.3l2.5 2.5M16.200 16.200l2.5 2.5M18.7 5.3l-2.5 2.5M7.8 16.200l-2.5 2.5", circle(12, 12, 6.3)],
    usb: ["M12 19V3", "M12 2l-2.2 3.3h4.4z", "M12 15l5-3V9", "M12 17l-5-3v-2.5", { d: circle(12, 20, 2), fill: true }, { d: "M15.5 6h3v3h-3z", fill: true }, { d: circle(7, 9.8, 1.6), fill: true }],
    demo: ["M9 3h6M10 3v6L4.500 19a1.5 1.5 0 0 0 1.3 2h12.4a1.5 1.5 0 0 0 1.3-2L14 9V3", "M7.500 15h9"],
    gateway: ["M4 4h16v6H4z", "M4 14h16v6H4z", "M8 7h.1M8 17h.1", "M12 10v4"],
    unlink: ["M9 7H7a5 5 0 0 0 0 10h2M15 7h2a5 5 0 0 1 0 10h-2", "M4 4l16 16"],
    full: ["M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"],
    shrink: ["M9 4v5H4M15 4v5h5M20 15h-5v5M4 15h5v5"],
    save: ["M4 4h13l3 3v13H4z", "M8 4v5h7V4", "M8 20v-6h8v6"],
    camera: ["M3 8h4l2-3h6l2 3h4v11H3z", circle(12, 13.500, 3.5)],
    open: ["M3 19V5h6l2 2h8v4", "M3 19l3.500-8H22l-3.5 8z"],
    download: ["M12 3v12M7 10l5 5 5-5M4 21h16"],
    upload: ["M12 16V4M7 9l5-5 5 5M4 21h16"],
    drive: ["M3 13h18v7H3z", "M3 13l3-8h12l3 8", "M7 16.500h.1M11 16.500h6"],
    trash: ["M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6"],
    eye: ["M2 12q4-7 10-7t10 7q-4 7-10 7t-10-7z", circle(12, 12, 3)],
    refresh: ["M20 12a8 8 0 1 1-2.3-5.7M20 3v5h-5"],
    reset: ["M4 12a8 8 0 1 0 2.300-5.700M4 3v5h5"],
    prev: ["M15 5l-7 7 7 7"],
    next: ["M9 5l7 7-7 7"],
    older: ["M12 5l-7 7 7 7M19 5l-7 7 7 7"],
    record: [{ d: circle(12, 12, 6.500), fill: true }],
    zoomIn: [circle(10.500, 10.500, 6.500), "M15.500 15.500L21 21M7.500 10.500h6M10.500 7.500v6"],
    zoomOut: [circle(10.500, 10.500, 6.500), "M15.500 15.500L21 21M7.500 10.500h6"],
    fit: ["M3 12h18M7 8l-4 4 4 4M17 8l4 4-4 4"],
    globe: [circle(12, 12, 9), "M3 12h18M12 3c3.200 3.200 3.200 14.800 0 18M12 3c-3.200 3.200-3.200 14.800 0 18"],
    mic: ["M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3z", "M5.500 11a6.500 6.500 0 0 0 13 0M12 17.500V21M8.500 21h7"],
    probe: ["M3 21l5-5", "M8 16l-1.500-1.500L16 5a2.100 2.100 0 0 1 3 3L9.500 17.500z", "M13 8l3 3"],
    // a limit ( dashed ) and the way out past it
    limitAbove: [{ d: "M3 13h18", dash: true }, "M12 13V3M8 7l4-4 4 4", { d: "M3 19q4.500-4 9 0t9 0", dim: true }],
    limitBelow: [{ d: "M3 11h18", dash: true }, "M12 11v10M8 17l4 4 4-4", { d: "M3 5q4.500-4 9 0t9 0", dim: true }],
    search: [circle(10.500, 10.500, 6.500), "M15.500 15.500L21 21"],
    chart: ["M3 3v18h18", "M7 15l4-5 3 3 6-7"],
    bode: ["M3 3v18h18", "M4 8h6c4 0 6 6 10 11"],
    up: [{ d: "M12 6l7 11H5z", fill: true }],
    down: [{ d: "M12 18L5 7h14z", fill: true }],
    menu: ["M4 7h16M4 12h16M4 17h16"],
    press: [circle(12, 12, 8.500), { d: circle(12, 12, 3.500), fill: true }],
    live: [{ d: "M5 5l10 7-10 7z", fill: true }, "M19 5v14"],
    minus: ["M5 12h14"],
    plus: ["M12 5v14M5 12h14"],
    close: ["M6 6l12 12M18 6L6 18"],
    copy: ["M9 9h11v11H9z", "M15 9V4H4v11h5"],
    userPlus: [head, "M19 8v6M16 11h6"],
    userX: [head, "M16.500 8.500l5 5M21.500 8.500l-5 5"],
    power: ["M12 2.500v9M7.500 6a8 8 0 1 0 9 0"],
    beep: ["M4 9v6h4l5 4V5L8 9z", "M16 9q2 3 0 6M18.500 6.500q4 5.500 0 11"],
    brightness: [circle(12, 12, 4), "M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2"],
    clock: [circle(12, 12, 9), "M12 7v5l3.5 2"],
    calendar: ["M4 6h16v14H4zM4 10h16M8 3v5M16 3v5"],
    zero: ["M12 3v9M4 12h16M7 16h10M10 20h4"],
    chip: ["M7 7h10v10H7z", "M10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4"],
    keys: ["M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z"],
    info: [circle(12, 12, 9), "M12 11v6M12 7v.5"],

    dc: ["M4 9h16", { d: "M4 15h16", dash: true }],
    ac: [sineWave],
    rising: ["M3 20h7V4h11", { d: "M10 8l-4 6h8z", fill: true }],
    falling: ["M3 4h7v16h11", { d: "M10 16l-4-6h8z", fill: true }],
    horizontal: ["M3 12h18M7 8l-4 4 4 4M17 8l4 4-4 4"],
    vertical: ["M12 3v18M8 7l4-4 4 4M8 17l4 4 4-4"],
    yt: ["M2.500 4h19v16h-19z", "M5 12q3.500-8 7 0t7 0"],
    roll: ["M2.500 4h19v16h-19z", "M5 15l2.500-5 3 6 3-8 2.500 5", "M22 12h-4M19.500 10l-2 2 2 2"],

    // smoothing: the more, the calmer the line
    smooth0: ["M2 12l2-4 2 9 2-11 2 12 2-10 2 9 2-8 2 7 2-6 2 3"],
    smooth1: ["M2 13l2-3 2-3 2 2 2-1 2 5 2 4 2-1 2 2 2-4 2-3"],
    smooth2: ["M3 12l2-4.500 1.500-1 1.500-1 1.500 1 1.500 2.500 2 6 1.500 2.500 1.500 1 1.500-1 1.500-1 2-4.500"],
    smooth3: [sineWave],

    // waveforms of the generator
    sine: [sineWave],
    square: ["M3 17V6h5v12h5V6h5v12h3"],
    triangle: ["M3 12l4.500-7 9 14 4.500-7"],
    sawtooth: ["M3 18l9-12v12l9-12v12"],
    dcLevel: ["M3 8h18", { d: "M3 17h18", dash: true }],
    halfWave: ["M2 17q3.500-16 7 0h6q3.500-16 7 0"],
    fullWave: ["M2 17q5-18 10 0q5-18 10 0"],
    expRise: ["M3 19C3.500 8 7 6 12 6v13c.5-11 4-13 9-13"],
    expFall: ["M3 6c.5 11 4 13 9 13V6c.5 11 4 13 9 13"],
    custom: ["M2 14c1-6 3-8 4-3s2 7 3 0 3-7 4-2 0 7 3 7 2-5 3-9 2-3 3-1"],
    pulses: ["M2 18h4V6h3v12h7V6h3v12h3"],
    positiveSine: ["M3 11q4.5-12 9 0t9 0", { d: "M3 19h18", dash: true }],
    trapezoid: ["M2 17l3-10h4l3 10 3-10h4l3 10"],
    stepUp: ["M3 19h4.5v-4.5H12V10h4.5V5.5H21"],
    stepDown: ["M3 5.5h4.5V10H12v4.5h4.5V19H21"],
    noise: ["M2 12l2-4 2 9 2-11 2 12 2-10 2 9 2-8 2 7 2-6 2 3"],
    tones: ["M2 12c1-5 2-9 3-4s1 3 2 0 1-3 2 1 2 10 3 9 1-5 2-5 1 2 2-1 2-9 3-7 1 5 3 7"],
    sinc: ["M2 14q1.500-2.500 3 0t3 0q2 1.500 4-10q2 11.500 4 10t3 0q1.500-2.500 3 0"],
    lorentz: ["M2 18c5 0 7-2 8.500-8q1.500-7 3 0c1.500 6 3.500 8 8.500 8"],

    // measurements: the measured part bright over a faint pulse train
    mFrequency: [pulse, "M5 5h14M5 2.500v5M19 2.500v5", { d: circle(5, 5, 1.2), fill: true }, { d: circle(19, 5, 1.2), fill: true }],
    mPeriod: [pulse, "M5 5h14M7.500 2.500L5 5l2.500 2.500M16.500 2.500L19 5l-2.500 2.500"],
    mDutyPos: [pulse, "M5 19V9h7v10", { d: "M6.500 17.500h4v-7h-4z", fill: true }],
    mDutyNeg: [pulse, "M12 9v10h7V9", { d: "M13.500 10.500h4v7h-4z", fill: true }],
    mWidthPos: [pulse, "M5 9h7", "M5 4h7M7 2L5 4l2 2M10 2l2 2-2 2"],
    mWidthNeg: [pulse, "M12 19h7", "M12 4h7M14 2l-2 2 2 2M17 2l2 2-2 2"],
    mMax: [{ d: sineWave, dim: true }, "M3 6.500h18"],
    mMin: [{ d: sineWave, dim: true }, "M3 17.500h18"],
    mPeakPeak: [{ d: "M3 5h18M3 19h18", dash: true }, "M12 5v14M9 8l3-3 3 3M9 16l3 3 3-3"],
    mAmplitude: [{ d: "M2 18h3V6h6v12h6V6h5", dim: true }, "M14 6v12M11.500 9L14 6l2.500 3M11.500 15l2.5 3 2.5-3"],
    mRms: [{ d: sineWave, dim: true }, { d: "M3 8h18", dash: true }, { d: circle(7, 8, 1.3), fill: true }, { d: circle(17, 8, 1.3), fill: true }],
    mAverage: [{ d: "M3 16q4.5-16 9-4t9 0", dim: true }, { d: "M3 11.500h18", dash: true }],
    mRise: [{ d: "M2 19h5l10-14h5", dim: true }, "M8.500 17l7-10", { d: "M3 17h5.500M15.500 7H21", dash: true }],
    mFall: [{ d: "M2 5h5l10 14h5", dim: true }, "M8.500 7l7 10", { d: "M3 7h5.500M15.500 17H21", dash: true }],
    mOvershoot: [{ d: "M2 19h4V7", dim: true }, "M6 7q1.500-8 3.500 0t3.500 2 3 0h6", { d: "M2 9.500h20", dash: true }],
    mPreshoot: [{ d: "M11 17V5h11", dim: true }, "M2 17h3q2 0 3 2t3-2", { d: "M2 17h20", dash: true }],
    mTop: [{ d: "M2 18h3l1-13q1-2 2 1h9l1 12h4", dim: true }, "M3 6h18"],
    mBase: [{ d: "M2 18h3l1-13q1-2 2 1h9l1 12h4", dim: true }, "M3 18h18"],
    mDelayUp: [{ d: "M2 12h3V4h5M12 20h3v-8h5", dim: true }, "M5 16h10M7.500 13.500L5 16l2.500 2.500M12.500 13.500L15 16l-2.500 2.500"],
    mDelayDown: [{ d: "M2 4h3v8h5M12 12h3v8h5", dim: true }, "M5 16h10M7.500 13.500L5 16l2.500 2.500M12.500 13.500L15 16l-2.500 2.500"],
} satisfies Record<string, Part[]>;

export type IconName = keyof typeof ICONS;

export function icon(name: IconName): SVGSVGElement {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("class", "icon");
    svg.setAttribute("aria-hidden", "true");
    for (const part of ICONS[name] as Part[]) {
        const p = typeof part === "string" ? { d: part } : part;
        const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
        path.setAttribute("d", p.d);
        const kind = [p.dim && "dim", p.fill && "fill", p.dash && "dash"].filter(Boolean).join(" ");
        if (kind) path.setAttribute("class", kind);
        svg.append(path);
    }
    return svg;
}

/** The picture of each waveform, by its name in the constants of an instrument. */
export const WAVE_ICONS: Readonly<Record<string, IconName>> = {
    Sine: "sine", Square: "square", Triangle: "triangle", Sawtooth: "sawtooth", DC: "dcLevel", HalfSine: "halfWave", FullWaveSine: "fullWave",
    ExpRise: "expRise", ExpFall: "expFall", Custom: "custom", Pulse: "pulses", PositiveSine: "positiveSine", Trapezoid: "trapezoid",
    PositiveStep: "stepUp", ReverseStep: "stepDown", Noise: "noise", MultiAudio: "tones", SinkerPulse: "sinc", Lorentz: "lorentz",
};
export const MEASURE_ICONS: readonly IconName[] = ["mFrequency", "mPeriod", "mDutyPos", "mDutyNeg", "mWidthPos", "mWidthNeg", "mMax", "mMin", "mPeakPeak", "mAmplitude", "mRms", "mAverage",
    "mRise", "mFall", "mOvershoot", "mPreshoot", "mTop", "mBase", "mDelayUp", "mDelayDown"];
export const SMOOTH_ICONS: readonly IconName[] = ["smooth0", "smooth1", "smooth2", "smooth3"];
