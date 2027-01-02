// ZOYI ZT-703S, front view. The places of the parts are taken from photographs of the instrument:
// X and Y turn the coordinates of a straight front photograph into those of the sheet.
export const title = "ZOYI ZT-703S";

const RED = "#c9352b", BLACK = "#2d2c31", KEY = "#55545a", WHITE = "#f6f1e6", LINE = "#121114";
const X = x => +(112 + (x - 424) * 1.17).toFixed(1), Y = y => +(44 + (y - 32) * 1.17).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, rx, ry = rx) => p.oval(X(x), Y(y), rx * 1.17, ry * 1.17);
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, size * 1.17, { color: WHITE, ...more });

    // the red rubber shell with its waist, and the side button
    const shell = at("M 452 33 L 612 33 Q 636 34 640 56 L 642 150 Q 632 172 632 200 L 634 300 Q 634 330 643 352 L 640 440 Q 638 466 612 469 L 456 469 Q 428 466 426 440 L 423 352 Q 432 330 432 300 L 434 200 Q 434 172 424 150 L 426 56 Q 430 34 452 33 Z");
    p.cover(shell, RED);
    p.tone(shell, 0.35, { color: "#6d150f", angle: -50 });
    p.path(shell, { weight: 1.8 });
    p.part(box(642, 88, 8, 28, 3), { tone: 0.8 });
    p.path(at("M 437 60 Q 434 110 441 150 M 629 60 Q 632 110 625 150 M 436 360 Q 433 410 442 448 M 630 360 Q 633 410 624 448"), { weight: 0.7 });

    // the black face
    const face = at("M 456 36 L 610 36 Q 622 38 622 52 L 622 300 Q 620 330 624 352 L 624 438 Q 622 452 608 453 L 458 453 Q 444 452 442 438 L 442 352 Q 446 330 444 300 L 444 52 Q 444 38 456 36 Z");
    p.cover(face, BLACK);
    p.tone(face, 0.3, { angle: 45, color: "#000000" });
    p.path(face, { weight: 1.2 });

    // the name plate
    p.cover(box(452, 40, 162, 14, 3), "#17161a");
    p.path(box(452, 40, 162, 14, 3), { weight: 0.7 });
    text(465, 51, "ZOYI", 9.5, { bold: true });
    text(498, 50.5, "ZT-703S", 7, { bold: true });
    text(563, 50.5, "OSCILLOSCOPE MULTIMETER", 5.6);

    // the screen with a sine and a square on it
    p.cover(box(447, 61, 174, 129, 5), "#0f0e12");
    p.path(box(447, 61, 174, 129, 5), { weight: 1.4 });
    p.cover(box(451, 65, 166, 121, 2), "#1b1c22");
    for (let i = 1; i < 6; i++) p.path(at(`M ${451 + i * 27.7} 80 L ${451 + i * 27.7} 170`), { weight: 0.28, passes: 1, color: "#6c6f7d" });
    for (let i = 1; i < 4; i++) p.path(at(`M 453 ${80 + i * 22.5} L 615 ${80 + i * 22.5}`), { weight: 0.28, passes: 1, color: "#6c6f7d" });
    p.path(at("M 453 103 Q 470 74 487 103 Q 504 132 521 103 Q 538 74 555 103 Q 572 132 589 103 Q 602 82 615 98"), { weight: 1.2, color: "#f0cc3a" });
    p.path(at("M 453 157 L 474 157 L 474 134 L 507 134 L 507 157 L 540 157 L 540 134 L 573 134 L 573 157 L 606 157 L 606 134 L 615 134"), { weight: 1.2, color: "#55a6f0" });
    for (const [x, w] of [[453, 38], [495, 38], [537, 38], [579, 36]]) p.path(box(x, 173, w, 10, 1), { weight: 0.5, color: "#8d909c" });
    p.path(box(453, 68, 30, 8), { weight: 0.5, color: "#f0cc3a" });
    text(470, 202, "25000 COUNTS", 6.6, { bold: true });
    text(458, 212, "T-RMS", 6.6, { bold: true });
    text(580, 202, "AUTO POWER OFF", 6.6, { bold: true });

    // two rows of keys
    const key = (x, y, lines, color) => {
        p.cover(box(x, y, 31, 19, 4), color ?? KEY);
        p.path(box(x, y, 31, 19, 4), { color: LINE });
        lines.forEach((l, i) => text(x + 15.5, y + (lines.length > 1 ? 8.5 + i * 7.6 : 13), l, lines.length > 1 ? 5.6 : 7.4, { bold: true }));
    };
    ["F1", "F2", "F3", "F4"].forEach((name, i) => key(457 + i * 41, 215, [name]));
    key(457, 243, ["REL ⏻"], RED);
    key(498, 243, ["AUTO", "RANGE"]);
    key(539, 243, ["HOLD", "SAVE"]);
    key(580, 243, ["MODE"]);
    text(469, 278, "CE", 11, { bold: true });
    p.path(at("M 577 276 L 612 276 M 578 276 Q 584 258 590 276 Q 596 290 602 276 L 607 268 L 611 276"), { weight: 0.9, color: WHITE });

    // the ring of arrows around MENU
    for (const d of [at("M 508 281 Q 534 274 560 281 L 550 298 Q 534 293 518 298 Z"), at("M 508 359 Q 534 366 560 359 L 550 342 Q 534 347 518 342 Z"),
        at("M 494 295 Q 486 320 494 345 L 512 334 Q 506 320 512 306 Z"), at("M 574 295 Q 582 320 574 345 L 556 334 Q 562 320 556 306 Z"), oval(534, 320, 28, 16)]) {
        p.cover(d, KEY);
        p.path(d, { color: LINE });
    }
    text(534, 324, "MENU", 8, { bold: true });
    for (const d of ["M 529 289 L 534 281 L 539 289 Z", "M 529 351 L 534 359 L 539 351 Z", "M 503 315 L 495 320 L 503 325 Z", "M 565 315 L 573 320 L 565 325 Z"]) { p.cover(at(d), WHITE); p.path(at(d), { weight: 0.4, color: WHITE }); }

    // the four sockets, the warning signs between them and the lettering below
    ["10A", "mA", "COM", "VΩHz"].forEach((name, i) => {
        const x = 463 + i * 48;
        text(x + (i === 3 ? -2 : 0), 380, name, 8, { bold: true });
        p.cover(oval(x, 399, 12), i === 2 ? "#17161a" : RED);
        p.path(oval(x, 399, 12), { color: LINE });
        p.cover(oval(x, 399, 7), "#0c0b0e");
        p.path(oval(x, 399, 2.5), { weight: 0.8, color: "#d8b04a" });
    });
    for (const x of [487, 535, 583]) {
        const sign = at(`M ${x} 392 L ${x + 9} 407 L ${x - 9} 407 Z`);
        p.cover(sign, "#e39b26");
        p.path(sign, { weight: 0.5, color: LINE });
        text(x, 404, "!", 7, { bold: true, color: LINE });
    }
    p.path(at("M 463 414 L 463 438 L 473 438 M 511 414 L 511 438 L 558 438 L 558 414 M 607 414 L 607 438 L 597 438"), { weight: 0.5, color: WHITE });
    text(489, 425, "250V MAX", 4.6); text(489, 432, "10A MAX FUSED", 4.6);
    text(535, 425, "250V MAX", 4.6); text(535, 432, "250mA FUSED", 4.6);
    text(585, 425, "600V CAT IV", 4.6); text(585, 432, "1000V CAT III", 4.6);

    // the foot of the shell
    const foot = at("M 495 449 L 574 449 L 578 470 L 491 470 Z");
    p.cover(foot, "#1f1e23");
    p.tone(foot, 0.5, { color: "#000000" });
    p.path(foot, { weight: 1.2 });

    // the shadow it lies on
    p.tone(at("M 452 473 Q 534 490 622 473 Q 534 478 452 473 Z"), 0.3, { angle: 0, cross: false });
}
