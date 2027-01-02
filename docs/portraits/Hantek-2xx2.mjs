// Hantek 2D72, front view. The places of the parts are taken from a photograph of the instrument, in its own
// pixels; X and Y turn them into the coordinates of the sheet. The BNC connectors sit deep in the top end and do
// not show from the front.
export const title = "Hantek 2D72";

const K = 0.563, X = x => +(240 + (x - 250) * K).toFixed(1), Y = y => +(28 + (y - 12) * K).toFixed(1);
const WHITE = "#f6f1e6", KEY = "#d8d4cb", INK = "#222127", BLUE = "#5b93dd", BLUE_DEEP = "#27568f",
    RED = "#e2492f", TEAL = "#2c9fae";

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, rx, ry = rx) => p.oval(X(x), Y(y), rx * K, ry * K);
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, +(size * K).toFixed(1), more);
    const line = (d, more) => p.path(at(d), more);
    /** A dark or coloured part: laid in solid, then gone over with the pencil, then outlined. */
    const fill = (d, color, { opacity = 0.93, tone = 0.35, angle = -50, weight = 0.8, grain = "#17161b" } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight });
    };

    // the shadow it lies on
    p.tone(at("M 40 978 Q 260 1008 482 974 Q 260 988 40 978 Z"), 0.4, { angle: 0, cross: false });

    // the case: the rubber rim around, bevelled at the top
    const shell = at("M 26 44 Q 30 14 62 13 L 450 12 Q 481 13 484 44 L 492 945 Q 491 978 458 980 L 44 981 Q 10 979 9 946 Z");
    fill(shell, "#3b3a40", { tone: 0.55, weight: 1.8 });
    line("M 34 46 Q 40 24 66 23 L 446 22 Q 472 24 476 48", { weight: 0.7, color: "#8d8a94", passes: 1 });
    line("M 22 120 L 12 940 M 488 120 L 482 940", { weight: 0.6, color: "#77747e", passes: 1 });

    // the front of the case, set into the rim
    const front = at("M 58 70 Q 59 59 72 59 L 448 57 Q 461 58 462 70 L 468 940 Q 467 954 452 954 L 52 956 Q 40 955 41 941 Z");
    fill(front, "#46444b", { tone: 0.4, angle: 45, weight: 1.3 });

    // the screen with the maker's name above it
    fill(box(76, 87, 362, 296, 16), "#1c1b21", { tone: 0.25, opacity: 0.97, weight: 1.2 });
    const logo = { weight: 1.9, color: WHITE, rough: 0.15, over: 0.2 };
    line("M 100 110 L 100 133 M 116 110 L 116 133 M 100 121 L 116 121", logo);
    line("M 123 118 Q 130 113 135 118 L 136 133 M 135 123 Q 121 122 122 129 Q 125 137 135 130", logo);
    line("M 143 116 L 143 133 M 143 121 Q 150 112 156 119 L 156 133", logo);
    line("M 166 110 L 166 128 Q 167 134 173 132 M 162 117 L 173 117", logo);
    line("M 179 124 L 193 124 Q 193 115 186 115 Q 178 116 179 125 Q 180 134 188 133 Q 191 133 193 130", logo);
    line("M 200 108 L 200 133 M 215 116 L 201 126 M 206 123 L 217 133", logo);
    p.path(oval(228, 113, 6), { weight: 0.4, color: WHITE, rough: 0.1, passes: 1 });
    text(228, 116.5, "R", 9, { color: WHITE, bold: true });
    text(243, 121, "Hantek2D72", 13.5, { bold: true, color: WHITE, anchor: "start" });
    text(243, 139, "Handheld Oscilloscope", 16.5, { bold: true, color: WHITE, anchor: "start" });

    // the screen, switched off: grey glass with the light on it
    const glass = box(115, 152, 284, 218, 3);
    fill(glass, "#6c6a6e", { tone: 0.3, angle: -45, weight: 0.9 });
    p.tone(at("M 150 367 L 300 155 L 350 155 L 205 367 Z"), 0.08, { angle: -55, cross: false, color: "#cfcbc4" });
    line("M 128 240 L 128 164 L 220 164", { weight: 0.7, color: "#cfcbc4", passes: 1 });

    // a key: a cap with a shadow under it
    const key = (x, y, w, h, color, { r = 5, grain, tone = 0.18 } = {}) => {
        p.cover(box(x + 1, y + 4, w, h, r), "#0e0d11", 0.85);
        fill(box(x, y, w, h, r), color, { tone, weight: 0.9, grain, opacity: 0.97 });
    };
    const cap = (x, y, w, h, name, size = 18) => {
        key(x, y, w, h, KEY, { grain: "#77736c" });
        text(x + w / 2, y + h / 2 + size * 0.36, name, size, { bold: true, color: INK });
    };

    // F1..F4 and the four modes, framed together
    line("M 84 420 L 422 420 Q 433 421 433 432 L 434 515 Q 433 527 421 527 L 82 528 Q 71 527 71 515 L 72 432 Q 73 421 84 420", { weight: 0.9, color: "#15141a" });
    [[88, "F1"], [176, "F2"], [263, "F3"], [349, "F4"]].forEach(([x, name]) => cap(x, 426, 70, 23, name, 17));
    [[79, "Scope"], [172, "DMM"], [265, "AWG"], [356, "Menu"]].forEach(([x, name], i) => {
        key(x, 474 + i, 70, 30, BLUE, { grain: BLUE_DEEP, tone: 0.25 });
        text(x + 35, 495 + i, name, 18, { bold: true, color: WHITE });
    });

    // the left and right columns of keys
    cap(78, 535, 70, 29, "");
    p.cover(oval(113, 543, 5), INK);
    p.cover(at("M 103 558 Q 104 548 113 549 Q 122 548 123 558 Z"), INK);
    cap(77, 590, 70, 30, "Trig");
    key(355, 538, 70, 30, "#1b1a20");
    text(390, 560, "Enter", 18, { bold: true, color: WHITE });
    cap(355, 593, 71, 30, "Auto");

    // the four arrows
    const arrow = (d, head) => {
        p.cover(at(d.replace(/(-?\d*\.?\d+) (-?\d*\.?\d+)/g, (_, x, y) => `${+x + 1} ${+y + 4}`)), "#0e0d11", 0.85);
        fill(at(d), "#232228", { tone: 0.2, weight: 1, opacity: 0.97 });
        line(d, { weight: 0.35, color: "#8d8a94", passes: 1, rough: 0.2 });
        fill(at(head), WHITE, { tone: 0, weight: 0.3 });
    };
    arrow("M 218 574 L 218 562 Q 224 544 251 543 Q 279 544 285 562 L 286 574 Z", "M 241 566 L 252 552 L 263 566 Z");
    arrow("M 218 606 L 285 606 L 284 619 Q 278 637 252 638 Q 224 637 218 619 Z", "M 240 615 L 263 615 L 251 629 Z");
    arrow("M 198 558 L 198 623 L 186 622 Q 167 616 166 591 Q 167 564 186 558 Z", "M 188 579 L 188 602 L 174 591 Z");
    arrow("M 306 558 L 319 558 Q 337 564 338 591 Q 337 616 319 623 L 306 623 Z", "M 316 579 L 316 602 L 330 591 Z");

    // power, Channel, Time and run
    fill(box(80, 655, 62, 61, 10), "#1c1b21", { tone: 0.2, weight: 0.9 });
    const square = (x, y) => {
        key(x, y, 39, 39, KEY, { grain: "#77736c" });
        fill(box(x + 5, y + 6, 29, 28, 2), TEAL, { tone: 0.2, grain: "#126470", weight: 0.3 });
    };
    square(93, 662);
    line("M 106 674 Q 100 681 104 687 Q 108 694 116 692 Q 124 689 123 681 Q 122 676 119 674", { weight: 0.9, color: WHITE, rough: 0.1, over: 0 });
    line("M 113 670 L 113 681", { weight: 1, color: WHITE, rough: 0.1, over: 0.2 });
    cap(169, 667, 69, 31, "Channel", 14.5);
    cap(262, 667, 69, 31, "Time");
    square(370, 668);
    line("M 380 678 L 380 698", { weight: 1.6, color: WHITE, rough: 0.1, over: 0.2 });
    fill(at("M 386 678 L 401 688 L 386 698 Z"), WHITE, { tone: 0, weight: 0.3 });

    // the raised field of the sockets
    const field = at("M 44 752 L 450 752 L 452 934 Q 451 944 440 944 L 56 945 Q 43 944 43 933 Z");
    fill(field, "#38363e", { tone: 0.35, angle: -35, weight: 1 });
    line("M 44 750 L 461 750", { weight: 1.1, color: "#121116" });
    line("M 48 757 L 447 756", { weight: 0.45, color: "#8d8a94", passes: 1 });
    for (const [x, name] of [[105, "A"], [198, "mA"], [292, "COM"]]) text(x, 822, name, 20, { bold: true, color: WHITE });
    text(412, 822, "V/Ω/C/", 20, { bold: true, color: WHITE, anchor: "end" });
    line("M 413 815 L 439 815 M 421 808 L 421 822", { weight: 0.7, color: WHITE, rough: 0.1, over: 0.2, passes: 1 });
    fill(at("M 433 808 L 422 815 L 433 822 Z"), WHITE, { tone: 0, weight: 0.2 });

    // the four sockets with the warning signs between them
    [[108, 862], [202, 864], [294, 864], [386, 865]].forEach(([x, y], i) => {
        fill(oval(x, y, 23), "#121117", { tone: 0.2, weight: 1 });
        fill(oval(x, y, 16.5), i === 2 ? "#3a3940" : RED, { tone: 0.06, grain: i === 2 ? "#000000" : "#a62c18", weight: 0.9 });
        fill(oval(x, y, 8), i === 2 ? "#77736c" : "#8a6a52", { tone: 0.3, weight: 0.6 });
        p.cover(oval(x, y, 4), "#121117");
        p.path(at(`M ${x - 11} ${y - 2} Q ${x - 7} ${y - 12} ${x + 4} ${y - 11}`), { weight: 0.5, color: "#e8e2d6", passes: 1 });
    });
    for (const x of [151, 338]) {
        line(`M ${x} 855 L ${x + 16} 882 L ${x - 16} 882 Z`, { weight: 0.8, color: WHITE, rough: 0.2, over: 0.5 });
        text(x, 879, "!", 19, { bold: true, color: WHITE });
    }

    // what is printed under them
    const print = { weight: 0.6, color: WHITE, rough: 0.2, over: 0.3, passes: 1 };
    line("M 104 894 L 104 916 Q 104 923 111 924", print);
    line("M 111 916 L 190 916 L 190 931 L 111 931 Z", print);
    line("M 190 924 L 283 924 Q 291 923 291 915 L 291 896", print);
    line("M 197 895 L 197 910 Q 197 916 204 916 L 213 916 M 270 916 L 281 916 Q 288 916 288 910 L 288 896", print);
    line("M 296 896 L 296 918 Q 296 925 304 925 L 326 925 M 349 925 L 378 925 Q 385 925 385 918 L 385 896", print);
    line("M 337 912 L 337 920 M 329 921 L 345 921 M 332 925 L 342 925 M 335 929 L 339 929", print);
    const small = (x, y, value, size = 13.5) => text(x, y, value, size, { bold: true, color: WHITE });
    small(150, 913, "10A MAX");
    small(151, 928.5, "UNFUSED", 14);
    small(242, 908, "200mA MAX", 13);
    small(242, 921, "FUSED");
    small(340, 907, "CAT II 600V", 12.5);
}
