// The symbols of the panel, 24 × 24, drawn with the colour of the text ( from the viewer of the DSO-510, and the parts
// this tester measures ).

/** A stroke path; `dim` draws it faint, `fill` fills it, `dash` breaks it. */
type Part = string | { d: string; dim?: boolean; fill?: boolean; dash?: boolean };

const circle = (x: number, y: number, r: number) => `M${x - r} ${y}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0z`;

const ICONS = {
    identify: [circle(10.5, 10.5, 6.5), "M15.5 15.5L21 21", "M7 10.5h1.5M12.5 10.5H14", { d: "M8.5 8.5h4v4h-4z", dim: true }],
    stop: [{ d: "M6 6h12v12H6z", fill: true }],
    resistance: ["M2 12h4M18 12h4", "M6 8.5h12v7H6z"],
    capacitance: ["M2 12h7M15 12h7", "M9 5v14M15 5v14"],
    inductance: ["M2 14h3q0-6 3.5-6t3.5 6q0-6 3.500-6t3.5 6h3"],
    repeat: ["M4 12a7 7 0 0 1 12.500-4.300M20 12a7 7 0 0 1-12.500 4.300", "M17 3.500v4.500h-4.500M7 20.500v-4.5h4.500"],
    counter: ["M2 17h4V7h6v10h6V7h4"],
    measure: ["M3 16L16 3l5 5L8 21z", "M7 12l2.500 2.500M10 9l2 2M13 6l2.500 2.500"],
    reference: [{ d: "M5 4h14v16l-7-4-7 4z", dim: true }, "M8.500 9.500l2.500 2.500 5-5"],
    record: [{ d: circle(12, 12, 6.5), fill: true }],
    compare: ["M4 8h13M13 4l4 4-4 4", "M20 16H7M11 12l-4 4 4 4"],
    trash: ["M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6"],
    calibration: ["M12 3v9M4 12h16M7 16h10M10 20h4"],
    system: [circle(12, 12, 3.2), "M12 2.500V6M12 18v3.500M2.500 12H6M18 12h3.500M5.300 5.300l2.500 2.500M16.200 16.200l2.500 2.500M18.700 5.300l-2.500 2.500M7.8 16.200l-2.500 2.500", circle(12, 12, 6.3)],
    usb: ["M12 19V3", "M12 2l-2.200 3.300h4.400z", "M12 15l5-3V9", "M12 17l-5-3v-2.5", { d: circle(12, 20, 2), fill: true }, { d: "M15.5 6h3v3h-3z", fill: true }, { d: circle(7, 9.8, 1.6), fill: true }],
    unlink: ["M9 7H7a5 5 0 0 0 0 10h2M15 7h2a5 5 0 0 1 0 10h-2", "M4 4l16 16"],
    mic: ["M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3z", "M5.500 11a6.500 6.500 0 0 0 13 0M12 17.500V21M8.500 21h7"],
    hints: ["M4 5h16v11h-9l-5 4v-4H4z", "M10 9a2 2 0 1 1 2.5 2v1M12.500 14v.3"],
    screen: ["M2.500 4h19v16h-19z", "M5 12q3.500-8 7 0t7 0"],
    full: ["M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"],
    download: ["M12 3v12M7 10l5 5 5-5M4 21h16"],
    reset: ["M4 12a8 8 0 1 0 2.300-5.700M4 3v5h5"],
    chip: ["M7 7h10v10H7z", "M10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4"],
    supply: ["M13 2L5 14h6l-1 8 9-13h-6z"],
    copy: ["M9 9h11v11H9z", "M15 9V4H4v11h5"],
    close: ["M6 6l12 12M18 6L6 18"],
} satisfies Record<string, Part[]>;

export type IconName = keyof typeof ICONS;

export const SVG = "http://www.w3.org/2000/svg";

export function icon(name: IconName): SVGSVGElement {
    const svg = document.createElementNS(SVG, "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("class", "icon");
    svg.setAttribute("aria-hidden", "true");
    for (const part of ICONS[name] as Part[]) {
        const p = typeof part === "string" ? { d: part } : part;
        const path = document.createElementNS(SVG, "path");
        path.setAttribute("d", p.d);
        const kind = [p.dim && "dim", p.fill && "fill", p.dash && "dash"].filter(Boolean).join(" ");
        if (kind) path.setAttribute("class", kind);
        svg.append(path);
    }
    return svg;
}
