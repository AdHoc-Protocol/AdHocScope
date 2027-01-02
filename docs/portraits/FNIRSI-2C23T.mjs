// FNIRSI 2C23T, front view. The case and the keys are those of the 2C53T ( see that file, which draws both );
// its own are the greyer plate, the words over the top keys, CURSOR, the black middle key and the screen.
import { fnirsi, signs } from "./FNIRSI-2C53T.mjs";

export const title = "FNIRSI 2C23T";

const WHITE = "#f6f1e6", DIM = "#e4e0d8", BLUE = "#3a8fd4", BLUE_TAG = "#2a66c4", TRACE = "#63b7f2",
    ORANGE = "#f07a48", ORANGE_TAG = "#c8501f", GREEN = "#54c268";

/** The screen with both channels shown and no signal on them. */
function screen(p, t) {
    const { at, box, oval, text, line, fill } = t;
    const thin = { weight: 0.22, color: "#5f7fc0", passes: 1, rough: 0.15, over: 0 };
    for (let i = 0; i <= 12; i++) line(`M ${148 + i * 40.7} 212 L ${148 + i * 40.7} 478`, thin);
    for (let i = 0; i <= 8; i++) line(`M 148 ${212 + i * 33.2} L 636 ${212 + i * 33.2}`, thin);
    line("M 392 212 L 392 478 M 148 345 L 636 345", { weight: 0.55, color: "#4f86e0", passes: 1, rough: 0.15, over: 0 });
    for (let i = 1; i < 48; i++) line(`M ${148 + i * 10.2} 341 L ${148 + i * 10.2} 349`, { weight: 0.25, color: "#6f9ce8", passes: 1, rough: 0, over: 0 });

    // the marks above: running, the sweep, the channel, the battery
    p.cover(oval(152, 188, 10), GREEN);
    fill(at("M 172 177 L 250 177 L 260 201 L 178 201 Z"), BLUE_TAG, { tone: 0, weight: 0 });
    p.cover(oval(188, 189, 8), GREEN);
    text(188, 194, "H", 14, { bold: true, color: "#0f2410" });
    text(227, 196, "500us", 18, { color: WHITE });
    fill(at("M 292 179 L 340 179 L 348 201 L 298 201 Z"), BLUE_TAG, { tone: 0, weight: 0 });
    text(320, 196, "CH2", 18, { color: WHITE });
    fill(at("M 383 204 L 401 204 L 392 216 Z"), GREEN, { tone: 0, weight: 0 });
    line("M 588 180 L 628 180 L 628 197 L 588 197 Z M 631 185 L 631 192", { weight: 0.7, color: WHITE, rough: 0.1, over: 0 });
    fill(box(592, 184, 17, 9), GREEN, { tone: 0, weight: 0 });

    // two quiet traces and their zero marks
    line("M 150 279 L 300 280 L 450 278 L 636 279", { weight: 1.1, color: TRACE, rough: 0.35, over: 0 });
    line("M 150 411 L 300 412 L 450 411 L 636 412", { weight: 1.1, color: ORANGE, rough: 0.35, over: 0 });
    fill(at("M 137 272 L 150 279 L 137 286 Z"), TRACE, { tone: 0, weight: 0 });
    fill(at("M 137 404 L 150 411 L 137 418 Z"), ORANGE, { tone: 0, weight: 0 });

    const value = (x, y, s, color) => text(x, y, s, 17.5, { color, anchor: "start" });
    value(146, 496, "Vavg:-0.04V", TRACE); value(322, 496, "Vpp:0.02V", TRACE); value(496, 508, "Freq:0.00Hz", TRACE);
    value(146, 518, "Vavg:-0.06V", ORANGE); value(322, 518, "Vpp:0.09V", ORANGE); value(496, 527, "Freq:0.00Hz", ORANGE);
    fill(at("M 136 528 L 274 528 L 296 554 L 136 554 Z"), BLUE_TAG, { tone: 0, weight: 0 });
    text(207, 548, "200mV X1 AC", 17, { color: WHITE });
    fill(at("M 286 531 L 476 531 L 492 554 L 308 554 Z"), BLUE_TAG, { tone: 0, weight: 0 });
    p.cover(oval(319, 542, 10), GREEN);
    text(319, 548, "T", 16, { bold: true, color: "#0f2410" });
    text(405, 549, "Auto ƒ CH1", 17, { color: WHITE });
    fill(at("M 486 531 L 648 531 L 648 554 L 502 554 Z"), ORANGE_TAG, { tone: 0, weight: 0 });
    text(573, 549, "200mV X1 AC", 17, { color: WHITE });
}

export function draw(p) {
    fnirsi(p, {
        type: "2C23T", plate: "#6a676c", centre: "#1d1c22", screen,
        secondName: "CURSOR",
        // what the top keys do for the multimeter, printed over them
        over(p, t) {
            const { text } = t, o = { bold: true, color: DIM }, sign = signs(t, DIM);
            text(181, 631, "V/Ω", 21, o);
            sign.diode(287, 624);
            sign.buzzer(312, 624);
            text(329, 631, "/", 19, o);
            sign.capacitor(349, 624);
            text(464, 631, "℃℉/LIVE", 19, o);
            text(603, 631, "A/mA", 20, o);
        },
        // MOVE: a mark that points at a window
        move(p, { at, box, line, fill }) {
            fill(at("M 156 657 L 165 663 L 156 669 Z"), WHITE, { tone: 0, weight: 0 });
            p.path(box(171, 657, 38, 17, 3), { weight: 0.7, color: WHITE, rough: 0.15, passes: 1 });
            line("M 180 666 L 200 666", { weight: 0.8, color: WHITE, rough: 0.1, over: 0 });
            fill(at("M 184 649 L 196 649 L 190 656 Z"), WHITE, { tone: 0, weight: 0 });
        },
        // CURSOR: a window with its cursor
        second(p, { at, box, line, fill }) {
            p.path(box(297, 653, 36, 20, 3), { weight: 0.7, color: WHITE, rough: 0.15, passes: 1 });
            line("M 305 663 L 325 663", { weight: 0.8, color: WHITE, rough: 0.1, over: 0 });
            fill(at("M 338 663 L 346 657 L 346 669 Z"), WHITE, { tone: 0, weight: 0 });
        },
        cat(small) {
            small(550, 1089, "600V CAT IV", 17);
            small(550, 1113, "1000V CAT III", 17);
        },
    });
}
