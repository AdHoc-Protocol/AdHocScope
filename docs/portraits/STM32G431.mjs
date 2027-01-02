// DevEBox STM32G431CBT6 core board ( the one with "STM32G4" printed on it ), seen from the top, USB up. The places of
// the parts and the names on the board are taken from photographs of it: X and Y turn the coordinates of a straight
// top photograph into those of the sheet.
export const title = "DevEBox STM32G431CBT6 core board";

const BOARD = "#2b2b31", DEEP = "#121116", SILK = "#f1ecdf", SILVER = "#cfccc3", STEEL = "#8d8b85", TIN = "#dedbd1",
    PAPER = "#f3eee2", BODY = "#1f1e23", CERAMIC = "#b7ab94", GLASS = "#e9e6da", K = 0.346;
const X = x => +(240 + (x - 474) * K).toFixed(1), Y = y => +(23 + (y - 40) * K).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, r) => p.oval(X(x), Y(y), r * K);
    const fill = (d, color, { tone = 0, angle = -50, weight = 0.6, grain = DEEP, edge } = {}) => {
        p.cover(d, color);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.35, over: 0.4, color: edge });
    };
    const silk = (d, weight = 0.55) => p.path(at(d), { weight, rough: 0.25, over: 0.3, passes: 1, color: SILK });
    // the lettering; one that runs aslant on the board is turned about the point where it stands
    const text = (x, y, value, size = 9.4, { angle = 0, color = SILK, anchor = "middle", bold = true } = {}) =>
        p.text(X(x), Y(y), value, size, { color, anchor, bold, angle });
    /** A name in dark letters on a white patch. */
    const plate = (x, y, w, h, value, size, more) => {
        p.cover(box(x, y, w, h, 3), SILK);
        text(x + w / 2, y + h / 2 + size / 2 / K * 0.7, value, size, { color: BOARD, ...more });
    };

    // the board, its shadow and the four screw holes
    p.tone(box(48, 74, 886, 1616, 40), 0.22, { angle: -45, cross: false });
    const board = box(32, 57, 886, 1616, 40);
    fill(board, BOARD, { weight: 0 });
    p.tone(board, 0.42, { angle: -52, cross: false, color: DEEP });
    p.tone(board, 0.14, { angle: 40, cross: false, color: "#8a8894" });
    p.path(board, { weight: 1.7 });
    for (const [x, y] of [[80, 106], [870, 106], [78, 1625], [872, 1625]]) {
        fill(oval(x, y, 35), TIN, { tone: 0.2, grain: STEEL, weight: 0.7 });
        fill(oval(x, y, 24), PAPER, { weight: 0.6 });
    }
    for (const [x, y] of [[716, 90], [124, 1585], [829, 1582]]) p.cover(oval(x, y, 12), SILVER);

    // a few tracks under the lacquer
    for (const d of ["M 118 560 L 210 650 L 300 700 L 360 790", "M 118 632 L 196 712 L 288 745 L 340 818",
        "M 560 880 L 640 800 L 720 800", "M 582 925 L 690 925 L 760 985", "M 300 950 L 210 1040 L 130 1040",
        "M 520 450 L 520 560 L 470 610 L 470 760", "M 540 1015 L 600 1075 L 640 1075"])
        p.path(at(d), { weight: 0.6, rough: 0.3, passes: 1, color: "#5b5a66" });

    // the two rows of holes, 5V at the top left and 3V3 at the top right, and their names as printed beside them
    const PIN = i => 204 + i * 70.5;
    const hole = (x, y, square) => {
        fill(square ? box(x - 25, y - 25, 50, 50, 3) : oval(x, y, 26), TIN, { tone: 0.15, grain: STEEL, weight: 0.5 });
        fill(oval(x, y, 14), PAPER, { weight: 0.45 });
    };
    for (let i = 0; i < 20; i++) { hole(68, PIN(i), i === 0); hole(843, PIN(i), i === 0); }
    silk("M 36 164 L 106 164 L 106 1580 L 36 1580 Z");
    silk("M 806 164 L 880 164 L 880 1580 L 806 1580 Z");
    // ( the name of the first hole on the left is hidden under the USB socket )
    const slant = (names, x, first, angle) => names.forEach((name, i) => text(x, PIN(first + i) + 18, name, 8.6, { angle }));
    slant(["3V3", "GND"], 143, 1, 36);
    slant(["PB12", "PB13", "PB14", "PB15", "PA8"], 154, 3, 36);
    ["PA9(TX1)", "PA10(RX1)", "PA11", "PA12", "PA15", "PB3", "PB4", "PB5", "PB6", "PB7", "PB8", "PB9"]
        .forEach((name, i) => text(116, PIN(8 + i) + 12, name, 8.8, { anchor: "start" }));
    ["3V3", "VDDA", "VR+", "GND", "PB11", "PB10", "PB2", "PB1", "PB0", "PA7", "PA6", "PA5", "PA4", "PA3", "PA2", "PA1", "PA0",
        "PC15", "PC14", "PC13"].forEach((name, i) => text(i ? 760 : 772, PIN(i) + (i ? 22 : 40), name, 8.6, { angle: -34 }));

    // the SWD and the display headers
    const header = (x, y, w, h) => silk(p.box(x, y, w, h));
    header(428, 112, 369, 78);
    [470, 538, 606, 674, 744].forEach((x, i) => hole(x, 150, i === 0));
    plate(438, 61, 106, 45, "SWD", 9);
    for (const [x, name] of [[458, "3V3"], [532, "GND"], [612, "DIO"], [680, "CLK"], [742, "RST"]]) text(x, 213, name, 7.2);
    header(178, 266, 551, 80);
    [214, 282, 353, 422, 491, 561, 630, 700].forEach((x, i) => hole(x, 307, i === 7));
    silk("M 666 266 L 666 346");
    plate(554, 353, 172, 40, "OLED/TFT", 7.4);

    // the small parts: a body with two tinned ends, between the marks of the print
    const chip = (x, y, upright, color = CERAMIC) => {
        const w = upright ? 30 : 56, h = upright ? 56 : 30;
        fill(box(x - w / 2, y - h / 2, w, h), TIN, { weight: 0.35 });
        p.cover(upright ? box(x - 14, y - 14, 28, 28) : box(x - 14, y - 14, 28, 28), color);
        const a = upright ? `M ${x - 24} ${y - 22} L ${x - 24} ${y - 38} L ${x + 24} ${y - 38} L ${x + 24} ${y - 22} M ${x - 24} ${y + 22} L ${x - 24} ${y + 38} L ${x + 24} ${y + 38} L ${x + 24} ${y + 22}`
            : `M ${x - 22} ${y - 24} L ${x - 38} ${y - 24} L ${x - 38} ${y + 24} L ${x - 22} ${y + 24} M ${x + 22} ${y - 24} L ${x + 38} ${y - 24} L ${x + 38} ${y + 24} L ${x + 22} ${y + 24}`;
        silk(a, 0.4);
    };
    chip(470, 243, false); chip(542, 243, false, DEEP);
    text(424, 258, "C17", 6.8); text(615, 258, "R10", 6.8);
    chip(206, 400, true, DEEP); chip(289, 400, true, DEEP);
    text(238, 386, "R9", 6.8); text(325, 386, "R8", 6.8);
    chip(338, 465, true, "#d8d4c4"); chip(425, 465, true); chip(595, 468, true); chip(653, 478, true, DEEP);
    text(298, 462, "F1", 7); text(425, 408, "C1", 7); text(596, 556, "C2", 7); text(652, 560, "D3", 7);
    chip(193, 616, true, DEEP); chip(236, 616, true, DEEP);
    text(182, 682, "R6", 6.8); text(238, 682, "R5", 6.8);
    chip(463, 630, false); chip(465, 678, false);
    text(386, 642, "C13", 6.8); text(400, 692, "C11", 6.8);
    for (const [x, name] of [[600, "C8"], [640, "C9"], [678, "R3"]]) { chip(x, 668, true, name[0] === "R" ? DEEP : CERAMIC); text(x + 10, 604, name, 6.4, { angle: -90 }); }
    chip(634, 735, true); chip(690, 730, false, DEEP);
    text(652, 802, "C16", 6.8); text(712, 768, "R7", 6.8);
    chip(232, 905, true); chip(275, 1058, false, DEEP); chip(653, 1056, false); chip(285, 1125, false); chip(378, 1190, true); chip(258, 1274, false);
    text(242, 975, "C12", 6.8); text(275, 1030, "R2", 6.8); text(652, 1028, "C3", 6.8); text(213, 1138, "C10", 6.8);
    text(408, 1148, "C15", 6.8); text(334, 1288, "C14", 6.8);
    for (const y of [1262, 1326]) chip(458, y, true, DEEP);
    for (const y of [1212, 1276]) chip(718, y, true, DEEP);

    // the regulator and the transistor
    for (const x of [482, 514, 546]) { fill(box(x - 8, 418, 16, 34), TIN, { weight: 0.35 }); fill(box(x - 8, 500, 16, 34), TIN, { weight: 0.35 }); }
    fill(box(462, 444, 104, 64, 5), BODY, { tone: 0.25, weight: 0.8, edge: "#77757f" });
    p.cover(oval(580, 440, 5), SILK);
    text(506, 402, "U1", 7);
    fill(box(293, 1160, 18, 30), TIN, { weight: 0.35 });
    for (const x of [272, 322]) fill(box(x - 9, 1226, 18, 30), TIN, { weight: 0.35 });
    fill(box(262, 1180, 82, 52, 4), BODY, { tone: 0.2, weight: 0.8, edge: "#77757f" });
    silk("M 262 1178 L 246 1178 L 246 1200 M 344 1178 L 362 1178 L 362 1200", 0.4);
    text(225, 1203, "Q1", 6.8);

    // the microcontroller, on its corner: u and v run along its sides
    const C = [458, 903], turned = (u, v) => `${C[0] + (u - v) * 0.7071} ${C[1] + (u + v) * 0.7071}`;
    const quad = (u, v, w, h) => at(`M ${turned(u, v)} L ${turned(u + w, v)} L ${turned(u + w, v + h)} L ${turned(u, v + h)} Z`);
    for (let i = 0; i < 12; i++) {
        const t = -82 + i * 14.4;
        for (const pin of [quad(t, -128, 7, 34), quad(t, 94, 7, 34), quad(-128, t, 34, 7), quad(94, t, 34, 7)]) fill(pin, TIN, { weight: 0.3, edge: STEEL });
    }
    const body = at(`M ${turned(-97, -84)} L ${turned(-84, -97)} L ${turned(97, -97)} L ${turned(97, 97)} L ${turned(-97, 97)} Z`);
    fill(body, "#37363c", { tone: 0.35, angle: 35, weight: 1, edge: "#8a8892" });
    p.cover(at(p.oval(458, 985, 11)), "#1b1a1f");
    const mark = (u, v, value, size) => {
        const [x, y] = turned(u, v).split(" ").map(Number);
        text(x, y, value, size, { angle: 45, color: "#b9b7c0" });
    };
    mark(0, -44, "STM32G431", 6.6); mark(-4, -10, "CBT6", 6.6); mark(8, 24, "CHN", 5.6);
    mark(-46, 60, "ST", 10);
    text(572, 806, "STM32G4", 9.6, { angle: 45 });

    // the watch crystal, lying in its frame
    silk("M 477 1172 L 566 1172 L 566 1422 L 477 1422 Z", 0.5);
    for (const x of [496, 546]) fill(oval(x, 1152, 14), TIN, { weight: 0.4 });
    p.path(at("M 496 1152 L 508 1186 M 546 1152 L 534 1186"), { weight: 0.8, color: TIN, rough: 0.2 });
    fill(box(492, 1378, 58, 34, 5), TIN, { tone: 0.2, grain: STEEL, weight: 0.4 });
    fill(box(497, 1180, 49, 204, 12), SILVER, { tone: 0.25, angle: 88, grain: STEEL, weight: 0.8 });
    p.path(at("M 509 1194 L 509 1368"), { weight: 0.9, color: "#ffffff", rough: 0.2, passes: 1 });
    text(520, 1136, "U2", 7);

    // the 8 MHz crystal
    fill(box(566, 1103, 138, 292, 66), TIN, { tone: 0.2, grain: STEEL, weight: 1 });
    fill(box(586, 1124, 98, 250, 48), SILVER, { tone: 0.3, angle: 60, grain: STEEL, weight: 0.7 });
    p.path(at("M 600 1170 Q 598 1250 602 1330"), { weight: 1.4, color: "#ffffff", rough: 0.3 });
    text(652, 1250, "8.000", 10.5, { angle: -90, color: "#54524d" });

    // the memory chip and its eight legs
    for (const x of [249, 283, 316, 349]) {
        fill(box(x - 9, 1322, 18, 48, 4), TIN, { weight: 0.35 });
        fill(box(x - 9, 1484, 18, 48, 4), TIN, { weight: 0.35 });
    }
    fill(box(226, 1362, 148, 132, 6), BODY, { tone: 0.25, weight: 1, edge: "#7c7a84" });
    p.cover(oval(250, 1468, 9), "#55545c");
    for (const [y, w] of [[1404, 92], [1426, 66], [1448, 80]]) p.path(at(`M 252 ${y} L ${252 + w} ${y}`), { weight: 0.5, color: "#807e88", passes: 1, rough: 0.5 });
    fill(box(409, 1372, 46, 46, 3), SILVER, { weight: 0.5 }); fill(oval(432, 1395, 13), "#55545c", { weight: 0.4 });
    fill(oval(432, 1465, 24), SILVER, { weight: 0.5 }); fill(oval(432, 1465, 13), "#55545c", { weight: 0.4 });

    // the two lamps and their resistors
    const lamp = x => {
        fill(box(x - 17, 1540, 34, 82, 3), TIN, { weight: 0.4 });
        fill(box(x - 15, 1560, 30, 42), GLASS, { weight: 0.4 });
        p.cover(box(x - 4, 1568, 12, 26), "#9fbf8a");
        silk(`M ${x - 27} 1556 L ${x - 27} 1530 Q ${x} 1522 ${x + 27} 1530 L ${x + 27} 1556 M ${x - 27} 1606 L ${x - 27} 1632 L ${x + 27} 1632 L ${x + 27} 1606`, 0.4);
    };
    lamp(282); lamp(404);
    chip(226, 1600, true, DEEP); chip(357, 1600, true, DEEP);
    text(218, 1550, "R1", 6.8); text(350, 1550, "R4", 6.8);
    text(282, 1660, "D1", 8.6); text(404, 1660, "D2", 8.6);

    // the maker's name and the two keys
    p.cover(box(450, 1492, 46, 170, 3), SILK);
    text(486, 1577, "DevEBox", 9, { angle: -90, color: BOARD });
    const key = (x, name) => {
        silk(p.box(x - 47, 1497, 94, 172), 0.5);
        for (const y of [1503, 1628]) fill(box(x - 30, y, 60, 38, 4), TIN, { tone: 0.15, grain: STEEL, weight: 0.5 });
        fill(box(x - 40, 1530, 80, 104, 8), SILVER, { tone: 0.35, angle: -40, grain: STEEL, weight: 0.9 });
        fill(oval(x, 1582, 27), "#3a383e", { tone: 0.5, weight: 0.8 });
        p.path(at(`M ${x - 12} 1572 Q ${x - 2} 1562 ${x + 10} 1567`), { weight: 0.7, color: "#a8a6ae", rough: 0.2 });
        text(x, 1483, name, 10.5);
    };
    key(552, "RST"); key(677, "K1");

    // the USB-C socket, reaching over the edge
    for (const x of [142, 374]) fill(box(x, 182, 28, 62, 12), TIN, { tone: 0.25, grain: STEEL, weight: 0.6 });
    for (let i = 0; i < 12; i++) fill(box(178 + i * 15.6, 206, 8, 40), TIN, { weight: 0.25, edge: STEEL });
    const usb = at("M 148 32 Q 148 20 162 20 L 372 20 Q 388 20 388 34 L 388 206 Q 388 214 376 214 L 160 214 Q 148 214 148 204 Z");
    fill(usb, SILVER, { tone: 0.28, angle: 88, grain: STEEL, weight: 1.5 });
    p.path(at("M 150 52 L 386 52 M 162 58 L 162 200 M 374 58 L 374 200"), { weight: 0.6, rough: 0.3 });
    p.path(at("M 196 64 L 196 190 M 212 70 L 212 184"), { weight: 1.5, color: "#ffffff", rough: 0.3, passes: 1 });
    for (const x of [207, 330]) { fill(oval(x, 138, 13), "#8f8d86", { weight: 0.5 }); p.cover(oval(x - 3, 135, 5), "#ffffff"); }
    for (const x of [230, 292]) fill(box(x - 8, 170, 16, 44, 3), "#55534e", { weight: 0.4 });
}
