// JYE Tech DSO150 ( "DSO Shell" ) as it is sold: the ivory case seen from the front, the BNC and the loop of the
// 1 kHz test signal standing out of its upper end. The places of the parts are taken from photographs of the
// instrument ( a view from above and the maker's picture ); X and Y turn their coordinates into those of the sheet.
export const title = "JYE Tech DSO150";

const IVORY = "#ddd4b6", IVORY_LIGHT = "#e4dcc1", IVORY_DEEP = "#cdc29e", SEPIA = "#7d6f4d", INK = "#2f2b28",
    BLACK = "#2a2930", GRAIN = "#121117", SCREEN = "#121217", METAL = "#c8c6bf", SHADE = "#5f5c58",
    GREEN = "#5fd06a", YELLOW = "#ecd94c", CYAN = "#5cc8e0", MAGENTA = "#e072c8", K = 1.36;
const X = x => +(55 + (x - 238) * K).toFixed(1), Y = y => +(66 + (y - 18) * K).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, r) => p.oval(X(x), Y(y), +(r * K).toFixed(1));
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, +(size * K).toFixed(1), more);
    const fill = (d, color, { opacity = 0.95, tone = 0.22, angle = -50, weight = 0.8, grain = SEPIA } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.55, over: 1.2 });
    };

    // the shadow it lies in
    p.tone(box(250, 34, 268, 370, 30), 0.3, { angle: 40, cross: false });

    // ---- the upper end: the BNC socket and the test signal loop ----
    p.path(at("M 376 22 L 376 7 Q 376 2 382 2 L 392 2 Q 398 2 398 7 L 398 22"), { weight: 1.4, color: SHADE, rough: 0.3 });
    p.path(at("M 380 20 L 380 9 Q 381 6 384 6 L 390 6 Q 394 6 394 9 L 394 20"), { weight: 0.5, rough: 0.2 });
    fill(box(296, 7, 40, 16, 3), METAL, { tone: 0.3, grain: SHADE, angle: 85, weight: 1 });
    fill(box(300, -12, 32, 22, 3), METAL, { tone: 0.22, grain: SHADE, angle: 85, weight: 1.1 });
    fill(box(298, -15, 36, 5, 2), "#e2e0d9", { tone: 0, weight: 0.7 });
    for (const x of [305, 311, 325]) p.path(at(`M ${x} -9 L ${x} 7`), { weight: 0.5, passes: 1, color: SHADE, rough: 0.2 });
    fill(oval(318, -2, 3.4), "#eceae4", { tone: 0, weight: 0.7 });

    // ---- the case: the frame with its ribbed sides, then the front plate set into it ----
    fill(box(238, 18, 272, 377, 30), IVORY_DEEP, { tone: 0.42, weight: 1.9 });
    for (let i = 0; i < 11; i++) {
        const y = 58 + i * 27;
        for (const [x, edge] of [[239, 1], [498, -1]]) {
            fill(box(x, y, 11, 17, 5), IVORY, { tone: 0.2, weight: 0.7 });
            p.path(at(`M ${x + 3 + edge} ${y + 20} L ${x + 10 + edge} ${y + 20}`), { weight: 0.9, passes: 1, color: SEPIA, rough: 0.2 });
        }
    }
    fill(box(254, 31, 240, 352, 19), IVORY, { tone: 0.2, angle: 45, weight: 1.2 });
    p.path(box(257, 34, 234, 346, 17), { weight: 0.35, passes: 1, color: "#fbf7ea", rough: 0.25 });

    // ---- the window and the screen ----
    fill(box(268, 47, 216, 167, 10), IVORY_LIGHT, { tone: 0.14, weight: 0.9 });
    p.path(at("M 272 211 L 478 211 Q 481 210 481 206 L 481 54"), { weight: 1.1, passes: 1, color: SEPIA, rough: 0.2 });
    fill(box(279, 58, 194, 145, 3), SCREEN, { opacity: 0.98, tone: 0.18, grain: "#000000", weight: 1.3 });

    // the graticule, 12 by 8 divisions
    const left = 289, top = 74, dx = 14.6, dy = 13.75, right = left + 12 * dx, bottom = top + 8 * dy;
    const thin = { weight: 0.24, color: "#5f7197", passes: 1, rough: 0.12, over: 0 };
    for (let i = 0; i <= 12; i++) p.path(at(`M ${left + i * dx} ${top} L ${left + i * dx} ${bottom}`), thin);
    for (let i = 0; i <= 8; i++) p.path(at(`M ${left} ${top + i * dy} L ${right} ${top + i * dy}`), thin);
    p.path(at(`M ${left + 6 * dx} ${top} L ${left + 6 * dx} ${bottom} M ${left} ${top + 4 * dy} L ${right} ${top + 4 * dy}`), { ...thin, weight: 0.5, color: "#93a3c6" });

    // the test signal: 1 kHz square wave, two divisions to a period
    const low = top + 6 * dy, high = low - 3.3 * dy;
    let wave = `M ${left} ${low}`;
    for (let i = 0; i < 6; i++) {
        const x = left + i * 2 * dx;
        wave += ` L ${x} ${high} L ${x + dx} ${high + 0.6} L ${x + dx} ${low} L ${x + 2 * dx} ${low - 0.4}`;
    }
    p.path(at(wave), { weight: 0.9, color: YELLOW, rough: 0.2, over: 0, passes: 2 });
    p.cover(at(`M 281.5 ${low - 4} L 285 ${low - 4} L 288.5 ${low} L 285 ${low + 4} L 281.5 ${low + 4} Z`), YELLOW);
    p.cover(at(`M ${right + 2} ${top + 4.4 * dy} L ${right + 8} ${top + 4.4 * dy - 4} L ${right + 8} ${top + 4.4 * dy + 4} Z`), MAGENTA);

    // the lines above and below the graticule
    text(303, 69, "Running", 7.6, { bold: true, color: GREEN });
    p.path(at("M 352 64 L 349 64 L 349 70 L 352 70 M 404 64 L 407 64 L 407 70 L 404 70 M 352 67 L 404 67"), { weight: 0.5, color: GREEN, passes: 1, rough: 0.1, over: 0 });
    p.cover(box(368, 65, 20, 4, 1), GREEN);
    text(446, 69, "Trig'd", 7.6, { bold: true, color: GREEN });
    text(295, 196, "1V", 8, { bold: true, color: YELLOW });
    text(320, 196, "DC", 8, { bold: true, color: YELLOW });
    p.path(box(338, 188, 37, 11), { weight: 0.5, color: CYAN, passes: 1, rough: 0.1, over: 0 });
    text(356.5, 196, "0.5ms", 8, { bold: true, color: CYAN });
    text(398, 196, "AUTO", 8, { bold: true, color: MAGENTA });
    p.path(at("M 418 197 L 421 197 L 421 189 L 424 189 M 418.5 194 L 421 191 L 423.5 194"), { weight: 0.5, color: MAGENTA, passes: 1, rough: 0.05, over: 0 });
    text(447, 196, "1.60V", 8, { bold: true, color: MAGENTA });

    // ---- the four keys and their names ----
    for (const [x, name] of [[299, "V/DIV"], [352, "SEC/DIV"], [405, "TRIGGER"], [457, "OK"]]) {
        text(x, 229, name, 9.4, { bold: true, color: INK });
        fill(oval(x, 249, 15.5), IVORY_DEEP, { tone: 0.35, weight: 0.7 });
        fill(oval(x, 249, 12.5), BLACK, { tone: 0.5, grain: GRAIN, weight: 1.1 });
        p.path(at(`M ${x - 8} ${246} Q ${x - 6} ${240} ${x + 1} ${240}`), { weight: 0.9, passes: 1, color: "#8d8a99", rough: 0.15, over: 0 });
    }

    // ---- the encoder with its ribbed knob ----
    text(378, 289, "ADJ", 9.4, { bold: true, color: INK });
    const cx = 378, cy = 322, teeth = 16;
    p.tone(oval(cx + 4, cy + 5, 25), 0.45, { angle: 20, cross: false, color: SEPIA });
    let rim = "";
    for (let i = 0; i < teeth; i++) {
        const point = (turn, r) => { const a = (i + turn) * 2 * Math.PI / teeth; return `${(cx + r * Math.cos(a)).toFixed(1)} ${(cy + r * Math.sin(a)).toFixed(1)}`; };
        rim += `${i ? " L" : "M"} ${point(0, 24)} L ${point(0.55, 24)} L ${point(0.65, 22)} L ${point(0.9, 22)}`;
    }
    fill(at(`${rim} Z`), IVORY_LIGHT, { tone: 0.24, weight: 1.1 });
    for (let i = 0; i < teeth; i++) {
        const a = (i + 0.28) * 2 * Math.PI / teeth, c = Math.cos(a), s = Math.sin(a);
        p.path(at(`M ${(cx + 17.5 * c).toFixed(1)} ${(cy + 17.5 * s).toFixed(1)} L ${(cx + 23 * c).toFixed(1)} ${(cy + 23 * s).toFixed(1)}`), { weight: 0.4, passes: 1, color: SEPIA, rough: 0.1, over: 0 });
    }
    fill(oval(cx, cy, 16.5), "#ebe4cc", { tone: 0.12, weight: 0.8 });
    p.path(at(`M ${cx - 11} ${cy - 4} Q ${cx - 7} ${cy - 12} ${cx + 3} ${cy - 11}`), { weight: 0.7, passes: 1, color: "#fffcf0", rough: 0.15, over: 0 });

    // ---- the two name plates ----
    for (const x of [262, 407]) p.path(box(x, 346, 80, 24, 12), { weight: 0.55, color: SEPIA, rough: 0.35 });
    text(302, 362, "DSO Shell", 11.4, { bold: true, color: INK });
    fill(at("M 417 352 L 429 352 L 424 365 L 412 365 Z"), INK, { tone: 0, weight: 0, opacity: 0.92 });
    p.path(at("M 427 355 Q 418 355 421 358.5 Q 424 361.5 415 362"), { weight: 0.6, passes: 1, color: IVORY_LIGHT, rough: 0.1, over: 0 });
    text(456, 362, "JYE Tech", 10.2, { bold: true, color: INK });
}
