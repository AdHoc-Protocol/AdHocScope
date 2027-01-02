// FNIRSI 2C53T, front view. The 2C23T has the same case: `fnirsi` draws both, the parts that differ are passed in.
// The places of the parts are taken from a straight front picture of the instrument, 2 units of the code below
// to a pixel of that picture; X and Y turn them into the coordinates of the sheet.
export const title = "FNIRSI 2C53T";

const K = 0.376, X = x => +(240 + (x - 393) * K).toFixed(1), Y = y => +(30 + (y - 15) * K).toFixed(1);
const WHITE = "#f6f1e6", DIM = "#dedad3", BLUE = "#3a8fd4", BLUE_DEEP = "#1d5c94", RED = "#d0483a", ORANGE = "#e8892c",
    YELLOW = "#f2cf4a", TRACE = "#63b7f2", GREEN = "#54c268";

/** Drawing tools that work in the coordinates of the photograph. */
export function tools(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, rx, ry = rx) => p.oval(X(x), Y(y), rx * K, ry * K);
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, +(size * K).toFixed(1), more);
    const line = (d, more) => p.path(at(d), more);
    /** A dark or coloured part: laid in solid, then gone over with the pencil, then outlined. */
    const fill = (d, color, { opacity = 0.92, tone = 0.35, angle = -50, weight = 0.8, grain = "#17161b" } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight });
    };
    return { at, box, oval, text, line, fill };
}

/** The signs of the meter's ranges, each drawn around its middle: a diode, a capacitor, the buzzer, a thermometer. */
export function signs(t, color) {
    const o = { weight: 0.6, color, rough: 0.1, over: 0.2, passes: 1 };
    const solid = d => t.fill(t.at(d), color, { tone: 0, weight: 0 });
    return {
        diode(x, y) {
            t.line(`M ${x - 12} ${y} L ${x + 12} ${y} M ${x + 6} ${y - 7} L ${x + 6} ${y + 7}`, o);
            solid(`M ${x - 6} ${y - 7} L ${x + 6} ${y} L ${x - 6} ${y + 7} Z`);
        },
        capacitor(x, y) {
            t.line(`M ${x - 12} ${y} L ${x - 4} ${y} M ${x - 4} ${y - 9} L ${x - 4} ${y + 9} M ${x + 4} ${y - 9} L ${x + 4} ${y + 9} M ${x + 4} ${y} L ${x + 12} ${y}`, o);
        },
        buzzer(x, y) {
            solid(`M ${x - 9} ${y - 2} L ${x - 5} ${y - 2} L ${x - 5} ${y + 2} L ${x - 9} ${y + 2} Z`);
            t.line(`M ${x - 1} ${y - 4} Q ${x + 3} ${y} ${x - 1} ${y + 4} M ${x + 3} ${y - 7} Q ${x + 9} ${y} ${x + 3} ${y + 7}`, o);
        },
        thermometer(x, y) {
            t.line(`M ${x - 3} ${y + 3} L ${x - 3} ${y - 9} Q ${x} ${y - 13} ${x + 3} ${y - 9} L ${x + 3} ${y + 3}`, o);
            solid(`M ${x - 5} ${y + 6} Q ${x - 5} ${y + 1} ${x} ${y + 1} Q ${x + 5} ${y + 1} ${x + 5} ${y + 6} Q ${x + 5} ${y + 11} ${x} ${y + 11} Q ${x - 5} ${y + 11} ${x - 5} ${y + 6} Z`);
        },
    };
}

/** The maker's lettering, drawn stroke by stroke. */
function logo(p, t) {
    const o = { weight: 0.85, color: WHITE, rough: 0.18, over: 0.3 };
    const s = d => t.line(d.replace(/(-?\d*\.?\d+) (-?\d*\.?\d+)/g, (_, x, y) => `${(139 + (+x - 50) * 0.178).toFixed(1)} ${(134 + (+y - 90) * 0.15).toFixed(1)}`), o);
    s("M 60 240 L 60 135 Q 60 100 100 100 L 140 100");
    s("M 70 168 L 185 168");
    s("M 228 240 L 228 100 L 378 240 L 378 95");
    s("M 430 95 L 430 240");
    s("M 465 100 L 580 100 Q 620 105 618 135 Q 615 168 575 168 L 482 172 L 575 232");
    s("M 800 100 L 690 100 Q 645 105 645 135 Q 650 168 695 168 L 760 170 Q 805 175 800 205 Q 795 232 750 232 L 570 232");
    s("M 838 140 L 838 240");
    s("M 838 95 L 838 104");
}

export function fnirsi(p, model) {
    const t = tools(p), { at, box, oval, text, line, fill } = t;

    // the shadow it lies on
    p.tone(at("M 90 1462 Q 400 1530 720 1458 Q 400 1478 90 1462 Z"), 0.4, { angle: 0, cross: false });

    // the three BNC connectors of the top edge, as far as they show from the front
    for (const x of [185, 345, 508]) {
        p.part(box(x + 6, 13, 64, 24, 3), { tone: 0.25, weight: 0.8 });
        line(`M ${x + 8} 22 L ${x + 68} 22`, { weight: 0.5, over: 0.5, rough: 0.3 });
    }

    // the black case with its waist
    const shell = at("M 30 72 Q 46 24 110 18 L 166 18 L 186 30 L 602 30 L 622 18 L 680 18 Q 742 24 758 72 Q 776 130 774 260 L 772 388 Q 742 428 742 470 L 745 1008 Q 746 1060 775 1098 Q 779 1250 766 1350 Q 744 1458 650 1463 L 140 1465 Q 40 1458 22 1350 Q 8 1250 12 1100 Q 44 1058 44 1008 L 42 470 Q 42 428 14 388 L 12 250 Q 12 125 30 72 Z");
    fill(shell, "#3a3940", { tone: 0.55, weight: 1.8 });

    // the blue rubber: two shoulders above, the foot below
    const blue = d => fill(at(d), BLUE, { tone: 0.5, grain: BLUE_DEEP, weight: 1, opacity: 0.88 });
    blue("M 14 388 L 12 250 Q 12 125 30 72 Q 46 24 110 18 L 166 18 L 186 30 L 176 44 L 112 42 Q 66 46 52 92 Q 37 140 36 250 L 36 362 Z");
    blue("M 772 388 L 774 260 Q 776 130 758 72 Q 742 24 680 18 L 622 18 L 602 30 L 612 44 L 676 42 Q 722 46 735 92 Q 750 140 751 250 L 751 362 Z");
    line("M 186 31 L 602 31", { weight: 1.3, color: BLUE });
    blue("M 12 1100 Q 20 1084 46 1084 L 72 1135 L 92 1310 Q 102 1392 165 1418 L 625 1418 Q 688 1392 698 1310 L 718 1135 L 742 1084 Q 768 1084 775 1098 Q 779 1250 766 1350 Q 744 1458 650 1463 L 140 1465 Q 40 1458 22 1350 Q 8 1250 12 1100 Z");

    // the grips: slits above and below, the ledges along the waist
    for (const y of [172, 229, 286]) {
        fill(at(`M 47 ${y} L 58 ${y - 2} L 78 ${y + 24} L 76 ${y + 42} L 66 ${y + 42} L 47 ${y + 18} Z`), "#a9b4c2", { tone: 0.3, weight: 0.6 });
        fill(at(`M 739 ${y - 5} L 728 ${y - 7} L 707 ${y + 20} L 709 ${y + 38} L 719 ${y + 38} L 739 ${y + 13} Z`), "#a9b4c2", { tone: 0.3, weight: 0.6 });
    }
    for (const y of [1150, 1200, 1250]) {
        fill(at(`M 30 ${y + 18} L 62 ${y} L 70 ${y + 24} L 38 ${y + 44} Z`), "#16151a", { tone: 0, weight: 0.6 });
        fill(at(`M 758 ${y + 18} L 726 ${y} L 718 ${y + 24} L 750 ${y + 44} Z`), "#16151a", { tone: 0, weight: 0.6 });
    }
    line("M 60 478 Q 66 490 66 520 L 68 960 Q 68 992 58 1002", { weight: 0.9, color: "#0f0e13" });
    line("M 728 478 Q 722 490 722 520 L 722 960 Q 722 992 732 1002", { weight: 0.9, color: "#0f0e13" });

    // the front plate
    const plate = at("M 106 112 Q 106 102 118 102 L 672 102 Q 686 102 686 114 L 692 1000 L 668 1280 Q 662 1300 640 1300 L 148 1300 Q 126 1300 120 1280 L 96 1000 L 100 116 Q 100 104 106 112 Z");
    fill(plate, model.plate, { tone: 0.3, angle: 40, weight: 1.1 });

    // the screen window, the name and the type above the screen
    fill(box(108, 120, 568, 482, 10), "#222127", { tone: 0.25, opacity: 0.96, weight: 1.2 });
    logo(p, t);
    text(600, 156, model.type, 26, { bold: true, color: WHITE });
    fill(box(134, 168, 516, 388), "#191820", { tone: 0, weight: 0 });
    model.screen(p, t);
    line("M 134 168 L 650 168 L 650 556 L 134 556 Z", { weight: 0.4, color: "#77747e", passes: 1 });

    // the keys of the top row, with what is printed over them
    const key = (x, y, w, h, { r = 13, color = "#26252b" } = {}) => fill(box(x, y, w, h, r), color, { tone: 0.3, weight: 1.1, opacity: 0.95 });
    for (const x of [130, 270, 413, 552]) key(x, 644, 101, 59);
    model.over?.(p, t);
    model.move(p, t);
    text(181, 694, "MOVE", 20, { bold: true, color: WHITE });
    model.second(p, t);
    text(319, 694, model.secondName, 19, { bold: true, color: WHITE });
    // the gear of TRIGGER
    for (let i = 0; i < 8; i++) {
        const a = i * Math.PI / 4, c = Math.cos(a), s = Math.sin(a);
        line(`M ${(464 + c * 6).toFixed(1)} ${(661 + s * 6).toFixed(1)} L ${(464 + c * 13).toFixed(1)} ${(661 + s * 13).toFixed(1)}`, { weight: 0.9, color: WHITE, rough: 0.1, over: 0 });
    }
    p.path(oval(464, 661, 8), { weight: 1, color: WHITE, rough: 0.15, passes: 1 });
    text(464, 694, "TRIGGER", 19, { bold: true, color: WHITE });
    // the sliders of PRM
    for (const [y, x] of [[655, 593], [668, 612]]) {
        line(`M 586 ${y} L 620 ${y}`, { weight: 0.8, color: WHITE, rough: 0.15, over: 0.3 });
        p.cover(oval(x, y, 6), "#26252b");
        p.path(oval(x, y, 6), { weight: 0.7, color: WHITE, rough: 0.15, passes: 1 });
    }
    text(603, 694, "PRM", 20, { bold: true, color: WHITE });

    // the keys at both sides of the arrows
    for (const [x, y, name] of [[132, 748, "CH1"], [563, 746, "CH2"], [132, 844, "AUTO"], [562, 842, "SAVE"]]) {
        key(x, y, 91, 59);
        text(x + 45.5, y + 39, name, 25, { bold: true, color: WHITE });
    }
    // power and menu
    fill(box(134, 942, 90, 58, 29), "#26252b", { tone: 0.2, weight: 0 });
    p.path(box(136, 944, 86, 54, 27), { weight: 1.5, color: RED, rough: 0.3 });
    p.path(at("M 170 960 Q 158 970 162 980 Q 168 992 182 991 Q 196 988 197 975 Q 196 964 188 960"), { weight: 1, color: RED, rough: 0.2 });
    line("M 179 953 L 179 972", { weight: 1.1, color: RED, rough: 0.2, over: 0.3 });
    fill(box(564, 940, 90, 58, 29), "#26252b", { tone: 0.2, weight: 0 });
    p.path(box(566, 942, 86, 54, 27), { weight: 1.5, color: ORANGE, rough: 0.3 });
    text(609, 978, "MENU", 23, { bold: true, color: ORANGE });

    // the arrows in their blue ring
    fill(box(240, 732, 306, 282, 56), "#2c2b31", { tone: 0.3, weight: 0.7 });
    p.path(box(242, 734, 302, 278, 54), { weight: 2.2, color: BLUE, rough: 0.35 });
    p.path(box(247, 739, 292, 268, 50), { weight: 0.7, color: "#8fcaf2", rough: 0.3, passes: 1 });
    const arrowKey = d => fill(at(d), "#1d1c22", { tone: 0.25, weight: 1, opacity: 0.95 });
    arrowKey("M 292 756 Q 393 746 494 756 L 450 808 Q 440 814 420 814 L 366 814 Q 346 814 336 808 Z");
    arrowKey("M 292 990 Q 393 1000 494 990 L 450 938 Q 440 931 420 931 L 366 931 Q 346 931 336 938 Z");
    arrowKey("M 264 794 Q 262 786 270 792 L 316 832 Q 322 842 322 856 L 322 892 Q 322 906 316 914 L 270 954 Q 262 960 264 950 Z");
    arrowKey("M 522 794 Q 524 786 516 792 L 470 832 Q 464 842 464 856 L 464 892 Q 464 906 470 914 L 516 954 Q 524 960 522 950 Z");
    for (const d of ["M 379 795 L 393 771 L 407 795 Z", "M 379 950 L 393 974 L 407 950 Z", "M 303 859 L 279 873 L 303 887 Z", "M 481 859 L 505 873 L 481 887 Z"])
        fill(at(d), WHITE, { tone: 0, weight: 0.3 });
    key(342, 834, 102, 78, { color: model.centre });
    line("M 367 857 L 367 889 M 382 857 L 382 889", { weight: 1.5, color: WHITE, rough: 0.15, over: 0.3 });
    fill(at("M 394 855 L 422 873 L 394 891 Z"), WHITE, { tone: 0, weight: 0.3 });

    // what is printed over the sockets
    const print = { weight: 0.55, color: DIM, rough: 0.25, over: 0.5, passes: 1 };
    line("M 165 1142 L 165 1072 Q 165 1057 180 1057 L 200 1057 M 366 1057 L 448 1057 Q 456 1057 456 1072 L 456 1130", print);
    line("M 326 1138 L 326 1096 Q 326 1083 340 1083 L 348 1083 M 434 1083 L 440 1083 Q 452 1083 452 1096 L 452 1130", print);
    line("M 470 1130 L 470 1072 Q 470 1057 485 1057 L 525 1057 M 576 1057 L 616 1057 Q 630 1057 630 1072 L 630 1138", print);
    line("M 550 1044 L 550 1055 M 537 1055 L 563 1055 M 542 1061 L 558 1061 M 547 1067 L 553 1067", print);
    const small = (x, y, value, size = 18) => text(x, y, value, size, { color: DIM, bold: true });
    small(283, 1064, "10A MAX FUSED", 16.5);
    small(254, 1112, "250V MAX", 19);
    small(390, 1089, "1A MAX", 16);
    small(390, 1108, "FUSED", 16);
    small(390, 1128, "250V MAX", 16);
    model.cat(small);

    // the four sockets with the warning signs between them
    [["10A", 185], ["mA", 325], ["COM", 465], ["VΩ", 605]].forEach(([name, x], i) => {
        fill(oval(x, 1189, 49), "#222127", { tone: 0.3, weight: 1.1 });
        p.path(oval(x, 1189, 39), { weight: 0.5, color: "#807d88", passes: 1 });
        fill(oval(x, 1189, 28), i === 2 ? "#33323a" : BLUE, { tone: 0.25, grain: i === 2 ? "#000000" : BLUE_DEEP, weight: 0.9 });
        fill(oval(x, 1189, 14), "#121117", { tone: 0, weight: 0.7 });
        p.path(at(`M ${x - 9} 1187 Q ${x - 6} 1178 ${x + 3} 1179`), { weight: 0.5, color: "#c8c4bd", passes: 1 });
        text(i === 3 ? x - 14 : x, 1275, name, i === 3 ? 26 : 28, { bold: true, color: WHITE });
    });
    const sign = signs(t, WHITE);
    sign.capacitor(627, 1265);
    sign.diode(585, 1288);
    sign.buzzer(611, 1288);
    sign.thermometer(636, 1287);
    for (const x of [253, 536]) {
        fill(at(`M ${x} 1206 L ${x + 21} 1242 L ${x - 21} 1242 Z`), ORANGE, { tone: 0.2, grain: "#a85a10", weight: 0.6 });
        if (x < 400) text(x, 1238, "!", 24, { bold: true });
        else line(`M ${x + 4} 1216 L ${x - 5} 1230 L ${x + 3} 1229 L ${x - 3} 1240`, { weight: 0.7, rough: 0.1, over: 0.3 });
    }

    // the blue strip with the words
    const strip = at("M 140 1306 L 650 1306 L 638 1350 Q 634 1360 622 1360 L 168 1360 Q 156 1360 152 1350 Z");
    fill(strip, "#5aaae4", { tone: 0.2, grain: BLUE_DEEP, weight: 0.9 });
    text(395, 1342, "Oscilloscope & Multimeter", 28.5, { bold: true, color: "#17232f" });
}

/** The screen of the 2C53T, stopped on a sine and a square wave. */
function screen(p, t) {
    const { at, box, text, line, fill } = t;
    const thin = { weight: 0.22, color: "#8b8894", passes: 1, rough: 0.15, over: 0 };
    for (let i = 0; i <= 10; i++) line(`M ${150 + i * 48} 206 L ${150 + i * 48} 522`, thin);
    for (let i = 0; i <= 8; i++) line(`M 150 ${206 + i * 39.5} L 630 ${206 + i * 39.5}`, thin);
    line("M 390 206 L 390 522 M 150 364 L 630 364", { weight: 0.4, color: "#b6b3bd", passes: 1, rough: 0.15, over: 0 });

    // the bar above
    fill(box(138, 172, 70, 22, 3), "#b02c25", { tone: 0, weight: 0 });
    line("M 154 188 L 162 188 L 162 178 L 172 178 L 172 188 L 180 188 L 180 178 L 188 178 L 188 188 L 194 188", { weight: 0.6, color: WHITE, rough: 0.1, over: 0 });
    text(278, 192, "H=50uS", 21, { color: WHITE });
    fill(at("M 328 172 L 448 172 L 432 196 L 346 196 Z"), "#b02c25", { tone: 0, weight: 0 });
    text(389, 192, "STOP", 21, { color: WHITE });
    fill(at("M 474 177 L 482 177 L 490 184 L 482 191 L 474 191 Z"), YELLOW, { tone: 0, weight: 0 });
    fill(at("M 527 179 L 545 179 L 536 192 Z"), GREEN, { tone: 0, weight: 0 });
    line("M 598 176 L 628 176 L 628 191 L 598 191 Z M 630 180 L 630 187", { weight: 0.6, color: WHITE, rough: 0.1, over: 0 });
    fill(box(602, 179, 22, 9), WHITE, { tone: 0, weight: 0 });
    fill(at("M 382 201 L 402 201 L 392 214 Z"), GREEN, { tone: 0, weight: 0 });
    fill(at("M 137 266 L 147 266 L 154 273 L 147 280 L 137 280 Z"), YELLOW, { tone: 0, weight: 0 });
    fill(at("M 137 405 L 147 405 L 154 412 L 147 419 L 137 419 Z"), TRACE, { tone: 0, weight: 0 });
    fill(at("M 648 371 L 648 389 L 634 380 Z"), GREEN, { tone: 0, weight: 0 });

    // eight periods of a sine, and the square wave below
    let sine = "M 152 238";
    for (let i = 0; i < 8; i++) {
        const x = 152 + i * 60;
        sine += ` C ${x + 16} 238 ${x + 14} 330 ${x + 30} 330 C ${x + 46} 330 ${x + 44} 238 ${x + 60} 238`;
    }
    p.path(at(sine), { weight: 1.1, color: YELLOW, rough: 0.25, over: 0 });
    let square = "M 152 377 L 155 377 L 155 470";
    for (let x = 197; x < 626; x += 86) square += ` L ${x} 470 L ${x} 377 L ${x + 43} 377 L ${x + 43} 470`;
    p.path(at(square.replace(/ L 626 470$/, " L 626 377 L 630 377")), { weight: 1.1, color: TRACE, rough: 0.25, over: 0 });

    const value = (x, y, s, color) => text(x, y, s, 17, { color, anchor: "start" });
    value(153, 494, "Freq:10.00KHz", "#eee3b4"); value(312, 494, "Vp-p:5.31mV", "#eee3b4"); value(474, 494, "Vrms:1.76mV", "#eee3b4");
    value(153, 516, "Freq:99.98KHz", TRACE); value(312, 516, "Duty+:50.63%", TRACE); value(474, 516, "Amp:488.00mV", TRACE);
    value(153, 547, "2V", YELLOW); value(202, 547, "X1", WHITE); value(249, 547, "DC", WHITE);
    p.cover(t.oval(326, 540, 11), GREEN);
    text(326, 546, "T", 17, { bold: true, color: "#14240f" });
    value(343, 547, "Auto", WHITE);
    line("M 400 550 L 408 550 L 410 531 L 418 531 M 405 543 L 409 537 L 413 543", { weight: 0.7, color: YELLOW, rough: 0.1, over: 0 });
    value(430, 547, "CH1", WHITE);
    value(505, 547, "200mV", TRACE); value(576, 547, "X1", WHITE); value(614, 547, "DC", WHITE);
}

export function draw(p) {
    fnirsi(p, {
        type: "2C53T", plate: "#55535b", centre: BLUE, screen,
        secondName: "SELECT",
        // C1 and C2 change places
        move(p, { box, text, line, fill }) {
            for (const [x, n] of [[153, "C1"], [193, "C2"]]) {
                fill(box(x, 652, 18, 18, 2), WHITE, { tone: 0, weight: 0 });
                text(x + 9, 666, n, 11, { bold: true });
            }
            line("M 175 658 L 189 658 L 185 653 M 189 665 L 175 665 L 179 670", { weight: 0.6, color: WHITE, rough: 0.1, over: 0 });
        },
        // a frame with arrows to the four sides
        second(p, { at, box, line, fill }) {
            p.path(box(301, 651, 38, 24, 4), { weight: 0.7, color: WHITE, rough: 0.15, passes: 1 });
            for (const d of ["M 307 663 L 313 659 L 313 667 Z", "M 333 663 L 327 659 L 327 667 Z", "M 320 654 L 324 660 L 316 660 Z", "M 320 672 L 324 666 L 316 666 Z"])
                fill(at(d), WHITE, { tone: 0, weight: 0 });
        },
        cat(small) {
            small(550, 1089, "600V CAT IV", 17);
            small(550, 1113, "1000V CAT III", 17);
        },
    });
}
