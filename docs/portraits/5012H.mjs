// The 5012H pocket oscilloscope, front view: a black case in a yellow rubber sleeve, the screen over eighteen keys.
// Its one BNC is sunk into the top edge and does not show from the front. The places of the parts are taken from
// photographs of the instrument: X and Y turn the coordinates of a straight front photograph into those of the sheet.
export const title = "5012H";

const YELLOW = "#ecce14", YELLOW_DEEP = "#9c8200", KEY = "#f2d62a", PALE = "#e9e6de", INK = "#222127", WHITE = "#f6f1e6", BLUE = "#2a7fd0",
    GREEN = "#2fae4b", RED = "#d0483a", TRACE = "#cbe44a", FACE = "#2b2a2f", GRAIN = "#121116", K = 0.424;
const X = x => +(240 + (x - 442.5) * K).toFixed(1), Y = y => +(28 + (y - 3) * K).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, r) => p.oval(X(x), Y(y), r * K);
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, size * K, more);
    /** A dark or coloured part: laid in solid, gone over with the pencil, then outlined. */
    const fill = (d, color, { opacity = 0.93, tone = 0.35, angle = -50, weight = 0.8, grain = GRAIN } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.6 });
    };
    const solid = (d, color) => fill(at(d), color, { tone: 0, weight: 0, opacity: 1 });
    const line = (d, more) => p.path(at(d), { rough: 0.2, over: 0.2, passes: 1, ...more });

    // the yellow rubber sleeve
    fill(box(25, 3, 836, 1274, 82), YELLOW, { tone: 0.5, grain: YELLOW_DEEP, weight: 1.8 });
    p.path(box(44, 21, 798, 1236, 66), { weight: 0.5, color: YELLOW_DEEP });

    // the black face
    fill(box(72, 53, 743, 1180, 34), FACE, { tone: 0.45, angle: 45, weight: 1.4, opacity: 1 });

    // the window of the screen
    fill(box(125, 105, 640, 503, 6), "#1d1c22", { tone: 0.2, angle: -45, weight: 1 });
    text(737, 133, "100MHz", 25, { anchor: "end", color: "#b59c98" });

    // the display: what is set above, a sine on the grid, what is measured below
    fill(box(174, 140, 580, 442, 2), "#131218", { tone: 0.15, angle: -45, weight: 0.6, opacity: 0.97 });
    const tag = (x, w, value, color, y = 150) => {
        fill(box(x, y, w, 32, 4), color, { tone: 0.15, weight: 0, opacity: 1 });
        text(x + w / 2, y + 25, value, 25, { bold: true, color: WHITE });
    };
    tag(182, 46, "1X", BLUE);
    text(262, 176, "5V", 26, { bold: true, color: WHITE });
    tag(316, 72, "RUN", GREEN);
    text(438, 176, "20uS", 26, { bold: true, color: WHITE });
    tag(490, 46, "DC", "#2b49c8");
    tag(552, 82, "Auto", "#5a7a2a");
    line("M 650 180 L 657 180 L 661 155 L 669 155 M 653 170 L 659 162 L 665 170", { weight: 0.7, color: TRACE });
    solid("M 682 156 L 730 156 L 730 178 L 682 178 Z", GREEN);
    line("M 736 162 L 736 172", { weight: 0.9, color: GREEN });

    const thin = { weight: 0.25, color: "#6a66a0", rough: 0.15, over: 0 };
    for (let i = 0; i <= 12; i++) line(`M ${188 + i * 46} 196 L ${188 + i * 46} 484`, thin);
    for (let i = 0; i <= 8; i++) line(`M 188 ${196 + i * 36} L 740 ${196 + i * 36}`, thin);
    line("M 464 196 L 464 484 M 188 340 L 740 340", { weight: 0.55, color: "#8a80e0" });
    line("M 188 340 C 218 292 244 292 280 340 C 316 388 336 388 372 340 C 408 292 428 292 464 340 C 500 388 520 388 556 340 C 592 292 612 292 648 340 C 684 388 710 388 740 340", { weight: 1.2, color: TRACE, rough: 0.3, over: 0, passes: 2 });
    solid("M 455 198 L 473 198 L 473 207 L 464 216 L 455 207 Z", TRACE);
    solid("M 176 332 L 186 332 L 194 340 L 186 348 L 176 348 Z", TRACE);
    solid("M 738 332 L 752 332 L 752 348 L 738 348 Z", RED);

    tag(184, 150, "VP: +0mV", "#4a55b0", 492);
    p.path(oval(200, 555, 16), { weight: 0.6, color: "#8a80e0", rough: 0.3 });
    line("M 190 555 L 210 555 M 200 545 L 200 565", { weight: 0.7, color: "#8a80e0" });
    const reading = (x, value, size) => text(x, 566, value, size, { bold: true, color: TRACE });
    reading(288, "VPP", 25);
    reading(378, "10", 40);
    reading(440, "V", 25);
    reading(510, "F", 25);
    reading(615, "12.5", 40);
    reading(708, "kHz", 25);

    // the rubber keys: yellow ones at the sides, light ones for the arrows and below
    const cap = (d, color) => {
        const grain = color === KEY ? YELLOW_DEEP : "#77746c";
        fill(d, color, { tone: 0.25, grain, weight: 0.9, opacity: 1 });
    };
    const key = (x, y, w, h, value, color = PALE) => {
        p.cover(box(x + 3, y + 6, w, h, 9), "#0d0c11", 0.9);
        cap(box(x, y, w, h, 9), color);
        if (value) text(x + w / 2, y + h / 2 + 10, value, 26, { bold: true, color: INK });
    };
    ["MENU", "SAVE", "TRIG"].forEach((name, i) => key(161, 689 + i * 100, 98, 52, name, KEY));
    ["MODE", "AUTO", "STOP"].forEach((name, i) => key(628, 688 + i * 100, 98, 52, name, KEY));
    ["50%", "AC/DC", "1X10X"].forEach((name, i) => key([319, 475, 631][i], 987, 97, 53, name));
    ["EDGE", "F1", "F2"].forEach((name, i) => key([319, 475, 631][i], 1090, 97, 54, name));
    key(163, 987, 95, 53);
    key(164, 1090, 95, 54);
    solid("M 211 999 L 230 1027 L 192 1027 Z", INK);
    solid("M 192 1104 L 230 1104 L 211 1132 Z", INK);

    // the four arrows around the middle
    for (const d of [
        "M 388 736 Q 418 695 445 694 Q 472 695 502 736 Q 496 752 478 749 Q 445 741 412 749 Q 394 752 388 736 Z",
        "M 388 900 Q 394 872 414 873 Q 445 882 476 873 Q 496 872 502 900 Q 472 932 445 932 Q 418 932 388 900 Z",
        "M 370 758 Q 330 782 329 815 Q 330 848 370 872 Q 392 868 392 850 Q 383 815 392 780 Q 392 762 370 758 Z",
        "M 519 758 Q 559 782 560 815 Q 559 848 519 872 Q 497 868 497 850 Q 506 815 497 780 Q 497 762 519 758 Z",
    ]) cap(at(d), PALE);
    for (const d of ["M 445 708 L 462 735 L 428 735 Z", "M 427 888 L 463 888 L 445 917 Z", "M 343 815 L 374 797 L 374 833 Z", "M 546 815 L 515 797 L 515 833 Z"]) solid(d, INK);

    // the shadow it stands on
    p.tone(at("M 80 1286 Q 442 1326 806 1286 Q 442 1298 80 1286 Z"), 0.32, { angle: 0, cross: false });
}
