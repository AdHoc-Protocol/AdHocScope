// The "Blue Pill" board, STM32F103C8T6, straight from above and stood upright: micro-USB at the top, the SWD header
// at the bottom. The places of the parts are taken from a top view of the board lying with the USB end at the left;
// X and Y turn its coordinates into those of the sheet ( a quarter turn clockwise ). The pin names stay upright.
export const title = "Blue Pill STM32F103C8T6";

const BLUE = "#2c57a6", BLUE_DEEP = "#14295a", TRACE = "#6f97d8", SILK = "#f4f1e8", BLACK = "#29282e",
    GRAIN = "#121117", SILVER = "#cfcdc6", SHADE = "#6d6a66", GOLD = "#cda85c", YELLOW = "#e7b93b", YELLOW_DEEP = "#8c6510",
    K = 0.33;
const X = y => +(133 + (930 - y) * K).toFixed(1), Y = x => +(14 + (x - 93) * K).toFixed(1);

// the two pin rows, from the USB end to the SWD end
const LEFT = ["B12", "B13", "B14", "B15", "A8", "A9", "A10", "A11", "A12", "A15", "B3", "B4", "B5", "B6", "B7", "B8", "B9", "5V", "G", "3.3"];
const RIGHT = ["G", "G", "3.3", "R", "B11", "B10", "B1", "B0", "A7", "A6", "A5", "A4", "A3", "A2", "A1", "A0", "C15", "C14", "C13", "VB"];

export function draw(p) {
    // all in the coordinates of the lying board: x along it, y across it
    const box = (x, y, w, h, r = 0) => p.box(X(y + h), Y(x), h * K, w * K, r * K);
    const oval = (x, y, rx, ry = rx) => p.oval(X(y), Y(x), ry * K, rx * K);
    const poly = pts => "M " + pts.map(([x, y]) => `${X(y)} ${Y(x)}`).join(" L ") + " Z";
    const line = (pts, o) => p.path("M " + pts.map(([x, y]) => `${X(y)} ${Y(x)}`).join(" L "), o);
    const text = (x, y, value, size, more) => p.text(X(y), +(Y(x) + size * 0.36).toFixed(1), value, size, more);
    const fill = (d, color, { opacity = 0.95, tone = 0.3, angle = -50, weight = 0.7, grain = GRAIN } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.45, over: 1 });
    };
    const solid = (d, color) => p.cover(d, color);
    const silk = { weight: 0.5, color: SILK, passes: 1, rough: 0.25, over: 0.6 };
    const fine = { weight: 0.4, color: SHADE, passes: 1, rough: 0.15, over: 0.3 };

    // its shadow on the paper, falling to the right and down
    p.tone(box(150, 238, 1580, 686, 20), 0.24, { angle: 35, cross: false });

    // the board
    fill(box(118, 266, 1582, 678, 14), BLUE, { tone: 0.5, grain: BLUE_DEEP, weight: 1.7, angle: -55 });

    // copper tracks under the blue lacquer
    const track = { weight: 0.45, color: TRACE, passes: 1, rough: 0.2, over: 0 };
    for (let i = 0; i < 6; i++) {
        line([[800 - i * 22, 445], [800 - i * 22, 478 + i * 5], [850 - i * 12, 528 + i * 5]], track);
        line([[1010 + i * 17, 445], [1010 + i * 17, 470 + i * 6], [975 + i * 10, 505 + i * 7]], track);
        line([[835 - i * 30, 778], [835 - i * 30, 740 - i * 4], [880 - i * 16, 695 - i * 4]], track);
        line([[1010 + i * 24, 778], [1010 + i * 24, 745 - i * 6], [965 + i * 16, 700 - i * 6]], track);
    }
    for (const dy of [0, 18, 36]) line([[345, 590 + dy], [380, 590 + dy], [430, 640 + dy], [470, 640 + dy]], track);

    // the two pin rows: silkscreen frame, soldered pins, names
    for (const [y, yName, names] of [[835, 906, LEFT], [378, 306, RIGHT]]) {
        p.path(box(154, y - 42, 1520, 84), silk);
        names.forEach((name, i) => {
            const x = 193 + i * 75.8, square = name === "VB" || (y === 835 && i === 19);
            fill(square ? box(x - 29, y - 29, 58, 58, 6) : oval(x, y, 30), GOLD, { tone: 0.15, weight: 0.5 });
            fill(oval(x, y, 20), SILVER, { tone: 0, weight: 0.35 });
            solid(poly([[x - 8, y], [x, y - 8], [x + 8, y], [x, y + 8]]), SHADE);
            solid(oval(x - 5, y + 7, 5), "#ffffff");
            text(x, yName, name, 10.2, { bold: true, color: SILK });
        });
    }

    // micro-USB: the four solder lugs, the shell sticking out over the edge, the five leads
    for (const [x, y] of [[145, 425], [258, 425], [145, 730], [258, 730]]) fill(box(x, y, 60, 55, 10), SILVER, { tone: 0.15, weight: 0.5 });
    for (let i = 0; i < 5; i++) fill(box(262, 553 + i * 27, 84, 15, 4), SILVER, { tone: 0.1, weight: 0.35 });
    fill(box(93, 490, 180, 222, 16), SILVER, { tone: 0.22, grain: SHADE, weight: 1.3 });
    p.path(box(108, 505, 150, 192, 10), fine);
    for (const y of [522, 647]) {
        fill(box(200, y, 48, 34, 6), "#4a4850", { tone: 0.4, weight: 0.5 });
        fill(box(122, y + 8, 28, 18, 6), "#4a4850", { tone: 0.3, weight: 0.4 });
    }
    line([[182, 492], [182, 710]], fine);

    // the BOOT jumpers: a yellow 3x2 header, two caps on it
    p.path(box(396, 430, 296, 176), silk);
    fill(box(585, 442, 92, 150, 8), YELLOW, { tone: 0.3, grain: YELLOW_DEEP, weight: 0.9 });
    for (const y of [468, 550]) {
        fill(box(601, y - 13, 28, 28, 4), SILVER, { tone: 0, weight: 0.5 });
        solid(oval(615, y + 1, 6), SHADE);
    }
    for (const y of [442, 519]) {
        fill(box(408, y, 184, 72, 10), "#efc54e", { tone: 0.24, grain: YELLOW_DEEP, weight: 0.9, angle: 35 });
        fill(box(438, y + 20, 124, 32, 8), "#a87c16", { tone: 0.35, grain: "#523a05", weight: 0.5 });
        line([[452, y + 36], [548, y + 36]], { weight: 1, color: "#e4e1d6", passes: 1, rough: 0.2, over: 0 });
    }
    text(718, 470, "1", 10, { bold: true, color: SILK });
    text(718, 556, "1", 10, { bold: true, color: SILK });
    text(372, 470, "0", 10, { bold: true, color: SILK });
    text(372, 556, "0", 10, { bold: true, color: SILK });

    // the reset button
    for (const y of [622, 736]) fill(box(462, y, 214, 20, 6), SILVER, { tone: 0.1, weight: 0.4 });
    fill(box(496, 618, 144, 144, 18), SILVER, { tone: 0.2, grain: SHADE, weight: 1 });
    for (const [x, y] of [[515, 637], [621, 637], [515, 743], [621, 743]]) p.path(oval(x, y, 8), fine);
    fill(oval(568, 690, 45), "#e6e3da", { tone: 0.15, grain: SHADE, weight: 0.8 });
    fill(oval(568, 690, 28), GOLD, { tone: 0.22, grain: YELLOW_DEEP, weight: 0.6 });
    text(684, 690, "RESET", 11, { bold: true, color: SILK, spacing: 0.5 });

    // the microcontroller, turned by 45 degrees, twelve leads on each side
    const cx = 920, cy = 612, h = 150;
    for (const [from, to, out] of [[[-1, 0], [0, -1], [-1, -1]], [[0, -1], [1, 0], [1, -1]], [[1, 0], [0, 1], [1, 1]], [[0, 1], [-1, 0], [-1, 1]]]) {
        for (let i = 0; i < 12; i++) {
            const s = 0.14 + i * 0.72 / 11;
            const x = cx + h * (from[0] + (to[0] - from[0]) * s), y = cy + h * (from[1] + (to[1] - from[1]) * s);
            line([[x, y], [x + out[0] * 33, y + out[1] * 33]], { weight: 1.5, color: "#e9e6dd", passes: 1, rough: 0.15, over: 0 });
        }
    }
    fill(poly([[cx - h, cy], [cx, cy - h], [cx + h, cy], [cx, cy + h]]), BLACK, { tone: 0.5, weight: 1.3, angle: 15 });
    p.path(poly([[cx - h + 14, cy], [cx, cy - h + 14], [cx + h - 14, cy], [cx, cy + h - 14]]), { weight: 0.35, color: "#77748a", passes: 1, rough: 0.15 });
    text(862, 612, "ST", 13, { bold: true, color: "#d6d3da", spacing: -0.5 });
    text(912, 612, "STM32", 8.5, { color: "#d6d3da" });
    text(945, 612, "F103C8T6", 8.5, { color: "#d6d3da" });
    p.cover(oval(1012, 612, 10), "#77748a");
    text(1068, 760, "STM32", 10, { bold: true, color: SILK });

    // the 8 MHz crystal in its metal can
    fill(box(1108, 442, 158, 346, 78), "#3c66b0", { tone: 0, weight: 0.4 });
    fill(box(1117, 450, 140, 330, 70), "#d9d7d0", { tone: 0.16, grain: SHADE, weight: 1.2, angle: 60 });
    p.path(box(1137, 470, 100, 290, 50), fine);
    text(1190, 615, "8.000", 12.5, { bold: true, color: "#55525a" });

    // the 32 kHz crystal: black, on four white lugs
    for (const [x, y] of [[1272, 505], [1392, 505], [1272, 690], [1392, 690]]) fill(box(x, y, 34, 40, 5), SILVER, { tone: 0, weight: 0.4 });
    fill(box(1294, 492, 112, 244, 12), BLACK, { tone: 0.45, weight: 0.9 });
    text(1328, 615, "32.768k", 9.5, { color: "#d6d3da" });
    text(1372, 615, "JHF", 9.5, { color: "#d6d3da" });
    text(1284, 440, "Y2", 8.5, { color: SILK });

    // the two LEDs: power and PC13
    for (const [y, glow] of [[445, "#e4655a"], [675, "#7fd08a"]]) {
        p.path(box(1454, y, 52, 118), silk);
        fill(box(1461, y + 12, 39, 24, 3), SILVER, { tone: 0, weight: 0.35 });
        fill(box(1461, y + 82, 39, 24, 3), SILVER, { tone: 0, weight: 0.35 });
        fill(box(1459, y + 35, 43, 48, 4), "#efeade", { tone: 0, weight: 0.5 });
        p.cover(oval(1480, y + 59, 11), glow);
    }
    text(1437, 500, "PWR", 8.5, { bold: true, color: SILK });
    text(1437, 734, "PC13", 8.5, { bold: true, color: SILK });

    // the SWD header, bent to lie flat and point out of the end of the board
    for (const y of [490, 567, 645, 722]) fill(oval(1528, y, 25), SILVER, { tone: 0.15, weight: 0.45 });
    for (const y of [490, 567, 645, 722]) {
        line([[1528, y], [1578, y]], { weight: 2.6, color: "#d5d2c9", passes: 1, rough: 0.2, over: 0 });
        fill(poly([[1648, y - 11], [1772, y - 11], [1790, y], [1772, y + 11], [1648, y + 11]]), SILVER, { tone: 0.15, grain: SHADE, weight: 0.6 });
    }
    for (const y of [453, 530, 608, 685]) fill(box(1562, y, 90, 75, 8), BLACK, { tone: 0.45, weight: 0.8 });
    [[722, "3V3"], [645, "DIO"], [567, "CLK"], [490, "GND"]].forEach(([y, name]) => text(1836, y, name, 9.6, { bold: true, color: "#86837c" }));
}
