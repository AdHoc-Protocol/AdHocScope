// WeAct STM32G474CE core board V1.0, seen from the top, standing with the USB socket up. The places of the parts and the
// names on the board are those of the maker's dimensioned drawing of it ( 36.28 x 28.14 mm ), in which the board lies
// with the socket on the left: X and Y turn it onto the sheet, and the lettering is turned with it.
export const title = "WeAct STM32G474CE core board";

const BOARD = "#25231f", DEEP = "#0f0e0b", SILK = "#f4f1e6", GOLD = "#d6ae52", GOLD_DEEP = "#8a6a22", SILVER = "#cfccc3",
    STEEL = "#8d8b85", TIN = "#dedbd1", PAPER = "#f3eee2", BODY = "#1d1c20", CERAMIC = "#a8834e", CREAM = "#e6dfca", K = 0.534;
const X = (x, y) => +(240 - (y - 415) * K).toFixed(1), Y = (x, y) => +(22 + (x - 54) * K).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x, +y)} ${Y(+x, +y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, rx, ry = rx) => p.oval(X(x, y), Y(x, y), ry * K, rx * K);
    const fill = (d, color, { tone = 0, angle = -50, weight = 0.6, grain = DEEP, edge } = {}) => {
        p.cover(d, color);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.35, over: 0.4, color: edge });
    };
    const silk = (d, weight = 0.6) => p.path(at(d), { weight, rough: 0.25, over: 0.3, passes: 1, color: SILK });
    // the lettering of the board reads towards the USB socket's other end: a quarter turn, plus what it has of its own
    const text = (x, y, value, size = 12, { angle = 0, color = SILK, bold = true } = {}) =>
        p.text(X(x, y), Y(x, y), value, size, { color, bold, angle: 90 + angle, middle: true });

    // the board and its shadow
    const outline = "M 124 11 L 1069 11 L 1097 39 L 1097 791 L 1069 819 L 124 819 Q 54 819 54 749 L 54 81 Q 54 11 124 11 Z";
    p.tone(at("M 140 -6 L 1085 -6 L 1113 22 L 1113 774 L 1085 802 L 140 802 Q 70 802 70 732 L 70 64 Q 70 -6 140 -6 Z"), 0.22, { angle: -45, cross: false });
    fill(at(outline), BOARD, { weight: 0 });
    p.tone(at(outline), 0.42, { angle: -52, cross: false, color: DEEP });
    p.tone(at(outline), 0.14, { angle: 40, cross: false, color: "#8a8470" });
    p.path(at(outline), { weight: 1.7 });

    // a few tracks under the lacquer
    for (const d of ["M 452 300 L 420 268 L 380 268", "M 620 280 L 690 210 L 690 180", "M 690 330 L 720 300 L 730 240",
        "M 520 530 L 470 580 L 430 640", "M 650 520 L 710 580 L 800 580 L 840 610", "M 720 470 L 760 510", "M 300 440 L 360 440 L 440 400"])
        p.path(at(d), { weight: 0.6, rough: 0.3, passes: 1, color: "#5f5a4a" });

    // the two double rows of gilded holes
    for (let i = 0; i < 12; i++) for (const y of [50, 123, 707, 779]) {
        const x = 255 + i * 73;
        fill(oval(x, y, 25), GOLD, { tone: 0.18, grain: GOLD_DEEP, weight: 0.55 });
        fill(oval(x, y, 13), PAPER, { weight: 0.5 });
    }

    // the names of the pins: the one nearer the edge first
    const names = (y, list) => list.forEach((name, i) => name && text(255 + i * 73 - (name === "NRST" ? 2 : 0), y, name, name === "NRST" ? 10 : 11.5));
    names(171, ["3V3", "GND", "B11", "V+", "B1", "C4", "A6", "A4", "A2", "A0", "C15", "C13"]);
    names(199, ["3V3", "GND", "B10", "B2", "B0", "A7", "A5", "A3", "A1", "NRST", "C14", "VB"]);
    names(633, ["VCC", "", "B13", "B15", "A8", "A10", "A12", "C10", "B3", "B5", "B7", "B9"]);
    names(661, ["VCC", "GND", "B12", "B14", "C6", "A9", "A11", "A15", "C11", "B4", "B6", "B8"]);

    // the small parts: a body with two tinned ends; `turn` in degrees
    const chip = (x, y, turn, color = CERAMIC, long = 40, wide = 19) => {
        const c = Math.cos(turn * Math.PI / 180), s = Math.sin(turn * Math.PI / 180);
        const quad = (u, v, w, h) => at(`M ${[[u, v], [u + w, v], [u + w, v + h], [u, v + h]].map(([a, b]) => `${x + a * c - b * s} ${y + a * s + b * c}`).join(" L ")} Z`);
        fill(quad(-long / 2, -wide / 2, long, wide), TIN, { weight: 0.35 });
        p.cover(quad(-long / 4, -wide / 2 + 1, long / 2, wide - 2), color);
    };
    const R = "#1b1a1d";
    for (const y of [231, 251]) chip(233, y - 7, 0, R);
    chip(356, 242, 0, R);
    for (const y of [297, 345]) chip(338, y, 90, R);
    for (const y of [224, 243]) chip(470, y, 0);
    for (const [x, y, colour] of [[415, 259, R], [437, 274, CERAMIC], [457, 296, CERAMIC], [473, 314, CERAMIC], [397, 313, R], [431, 358, CERAMIC]]) chip(x, y, 45, colour);
    chip(683, 297, 90);
    for (const y of [252, 308]) chip(735, y, 90);
    chip(888, 298, 0, R);
    for (const y of [364, 420]) chip(795, y, 90);
    chip(769, 420, 90); chip(743, 461, 90);
    chip(844, 574, 90, R);
    chip(362, 484, 90, R); chip(413, 495, 0);
    chip(318, 591, 0); chip(325, 621, 0, CERAMIC, 54, 30);
    chip(618, 577, 0, R); chip(572, 595, 45);
    text(372, 326, "R6", 11, { angle: 45 });

    // the three solder bridges
    for (const [x, y] of [[359, 394], [359, 436], [243, 589]]) {
        fill(box(x - 30, y - 15, 60, 30, 3), TIN, { weight: 0.4 });
        p.cover(box(x - 18, y - 13, 36, 26), R);
        text(x, y, "0", 8.5, { color: "#d9d6cc" });
        silk(`M ${x - 30} ${y - 19} L ${x - 37} ${y - 19} L ${x - 37} ${y + 19} L ${x - 30} ${y + 19} M ${x + 30} ${y - 19} L ${x + 37} ${y - 19} L ${x + 37} ${y + 19} L ${x + 30} ${y + 19}`, 0.4);
    }
    text(379, 362, "SB8"); text(405, 470, "SB9");
    text(144, 590, "BOOT0"); text(144, 242, "NRST"); text(301, 268, "P", 11); text(665, 576, "C6", 11);
    text(879, 235, "KEY", 11); text(879, 264, "C13", 11);

    // the two lamps, dark: power and C6
    for (const [x, y] of [[294, 236], [630, 604]]) {
        fill(box(x - 30, y - 12, 60, 24, 3), TIN, { weight: 0.45 });
        fill(box(x - 17, y - 11, 34, 22, 3), "#e9e2bd", { weight: 0.4, edge: "#807a5c" });
    }

    // the diode, the regulator and the pair of diodes: black bodies on three or five legs
    fill(box(306, 508, 36, 52), BODY, { weight: 0.6, edge: "#77757f" });
    p.cover(box(306, 540, 36, 9), SILK);
    for (const y of [498, 558]) fill(box(314, y - 6, 20, 16), TIN, { weight: 0.3 });
    const black = (x, y, w, h) => fill(box(x, y, w, h, 5), BODY, { tone: 0.2, weight: 0.8, edge: "#77757f" });
    for (const [x, y] of [[350, 546], [418, 518], [418, 574]]) fill(box(x, y, 28, 24), TIN, { weight: 0.35 });
    black(372, 516, 52, 90);
    p.cover(oval(410, 592, 6), SILK);
    silk("M 364 520 L 364 517 L 400 517 M 364 586 L 364 597 L 400 597", 0.4);
    for (const [x, y] of [[762, 485], [832, 457], [832, 511]]) fill(box(x, y, 34, 22), TIN, { weight: 0.35 });
    black(790, 453, 44, 80);
    silk("M 813 453 L 792 453 L 792 478 M 792 512 L 792 538 L 813 538", 0.4);

    // the SWD holes, the white bar and the four arrows that name them
    p.cover(box(868, 393, 74, 152), SILK);
    silk("M 942 321 L 978 321 L 978 612 L 942 612 Z", 0.8);
    for (const y of [357, 430, 503]) { fill(oval(905, y, 26), GOLD, { tone: 0.18, grain: GOLD_DEEP, weight: 0.55 }); fill(oval(905, y, 13), PAPER, { weight: 0.5 }); }
    fill(box(880, 552, 50, 47, 3), GOLD, { tone: 0.18, grain: GOLD_DEEP, weight: 0.55 });
    fill(oval(905, 575, 13), PAPER, { weight: 0.5 });
    for (const [y, name] of [[358, "GND"], [431, "CLK"], [504, "DIO"], [577, "3V3"]]) {
        silk(`M 980 ${y - 13} L 1074 ${y - 13} L 1088 ${y} L 1074 ${y + 13} L 980 ${y + 13}`, 0.55);
        text(1048, y - 29, name, 11);
    }

    // the microcontroller, on its corner: u and v run along its sides
    const C = [587, 415], turned = (u, v) => `${C[0] + (u - v) * 0.7071} ${C[1] + (u + v) * 0.7071}`;
    const quad = (u, v, w, h) => at(`M ${turned(u, v)} L ${turned(u + w, v)} L ${turned(u + w, v + h)} L ${turned(u, v + h)} Z`);
    for (let i = 0; i < 12; i++) {
        const t = -80 + i * 14;
        for (const pin of [quad(t, -111, 7, 14), quad(t, 97, 7, 14), quad(-111, t, 14, 7), quad(97, t, 14, 7)]) fill(pin, TIN, { weight: 0.25, edge: STEEL });
    }
    for (const [a, b] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) silk(`M ${turned(a * 112, b * 88)} L ${turned(a * 112, b * 112)} L ${turned(a * 88, b * 112)}`, 0.7);
    fill(quad(-100, -100, 200, 200), "#343338", { tone: 0.35, angle: 35, weight: 1, edge: "#8a8892" });
    p.cover(oval(741, 398, 10), SILK);
    // the print on the chip reads from its pin 1, at the lower corner of the sheet
    const mark = (dx, dy, value, size) => {
        const c = Math.SQRT1_2;
        const mx = +(X(...C) + (dx + dy) * c).toFixed(1), my = +(Y(...C) + (dy - dx) * c).toFixed(1);
        p.text(mx, my, value, size, { color: "#bdbbc4", bold: true, angle: -45, middle: true });
    };
    mark(0, -22, "STM32G474", 9.4); mark(-12, -8, "CEU6", 9.4); mark(-2, 7, "CHN GQ", 7.6);
    mark(-8, 24, "ST", 12);
    p.cover(oval(684, 415, 7), "#141317");

    // the 8 MHz crystal and the watch crystal
    fill(box(752, 236, 88, 92, 8), GOLD, { tone: 0.2, grain: GOLD_DEEP, weight: 0.8 });
    fill(box(761, 245, 70, 74, 6), SILVER, { tone: 0.2, angle: 60, grain: STEEL, weight: 0.7 });
    text(796, 268, "8.000", 9.4, { color: "#514f49" });
    text(796, 296, "MHz", 8, { color: "#514f49" });
    for (const y of [352, 418]) fill(box(814, y, 52, 24, 3), GOLD, { weight: 0.4 });
    fill(box(822, 364, 36, 70, 5), SILVER, { tone: 0.25, angle: 88, grain: STEEL, weight: 0.7 });
    p.path(at("M 848 372 L 848 426"), { weight: 0.8, color: "#ffffff", rough: 0.2, passes: 1 });

    // the three keys: tinned feet, a cream body and a black button
    const feet = (x, y, w, h) => fill(box(x, y, w, h, 3), TIN, { tone: 0.15, grain: STEEL, weight: 0.45 });
    const button = (x, y, upright) => {
        const w = upright ? 92 : 122, h = upright ? 122 : 92;
        for (const a of [-1, 1]) for (const b of [-1, 1])
            feet(x + a * (upright ? 33 : 66) - (upright ? 11 : 16), y + b * (upright ? 66 : 33) - (upright ? 16 : 11), upright ? 22 : 32, upright ? 32 : 22);
        fill(box(x - w / 2, y - h / 2, w, h, 8), CREAM, { tone: 0.2, angle: -40, grain: STEEL, weight: 0.9 });
        fill(box(x - w / 2 + 12, y - h / 2 + 12, w - 24, h - 24, 14), SILVER, { tone: 0.2, grain: STEEL, weight: 0.5 });
        fill(oval(x, y, 31), "#302e34", { tone: 0.5, weight: 0.9 });
        p.path(at(`M ${x - 10} ${y + 14} Q ${x - 21} ${y} ${x - 10} ${y - 13}`), { weight: 0.8, color: "#a8a6ae", rough: 0.2 });
    };
    button(145, 130, true); button(145, 700, true); button(1001, 264, false);

    // the USB-C socket, reaching over the edge
    for (const y of [292, 538]) for (const x of [131, 250]) fill(oval(x, y, 27, 16), TIN, { tone: 0.2, grain: STEEL, weight: 0.6 });
    for (let i = 0; i < 12; i++) fill(box(250, 316 + i * 17, 42, 9), i < 2 || i > 9 ? GOLD : TIN, { weight: 0.25, edge: GOLD_DEEP });
    const usb = "M 46 302 Q 46 290 58 290 L 250 290 Q 264 290 264 304 L 264 528 Q 264 540 250 540 L 58 540 Q 46 540 46 528 Z";
    fill(at(usb), SILVER, { tone: 0.28, angle: 88, grain: STEEL, weight: 1.5 });
    p.path(at("M 72 292 L 72 538 M 78 302 L 244 302 M 78 528 L 244 528"), { weight: 0.6, rough: 0.3 });
    p.path(at("M 88 338 L 220 338 M 96 352 L 206 352"), { weight: 1.5, color: "#ffffff", rough: 0.3, passes: 1 });
    for (const y of [362, 468]) { fill(oval(165, y, 14), "#8f8d86", { weight: 0.5 }); p.cover(oval(162, y + 3, 5), "#ffffff"); }
    for (const y of [330, 500]) fill(box(205, y - 9, 46, 18, 3), "#55534e", { weight: 0.4 });
}
