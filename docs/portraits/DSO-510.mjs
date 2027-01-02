// FNIRSI DSO-510: the front, and above it the top edge, where the two small MCX sockets and the thumb wheel are.
// The places of the parts are taken from photographs of the instrument; both views have the same width, so X is
// shared and Y / T turn the height on the photograph of the front / of the top edge into that of the sheet.
export const title = "FNIRSI DSO-510";

const BLUE = "#6a97dc", BLUE_DEEP = "#35619f", GREEN = "#37a94e", TRACE = "#5fb0f0", WHITE = "#f6f1e6", DIM = "#8fb6ee",
    BLACK = "#2b2a31", FACE = "#36333f", KEYS = "#46424f", SCREEN = "#151419", GRAIN = "#131217", K = 0.333;
const X = x => +(24 + (x - 18) * K).toFixed(1), Y = y => +(232 + (y - 38) * K).toFixed(1), T = y => +(58 + (y - 35) * K).toFixed(1);

export function draw(p) {
    const on = H => {
        const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${H(+y)}`);
        /** A dark or coloured part: laid in solid, gone over with the pencil, then outlined. */
        const fill = (d, color, { opacity = 0.93, tone = 0.35, angle = -50, weight = 0.8, grain = GRAIN } = {}) => {
            p.cover(d, color, opacity);
            if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
            if (weight) p.path(d, { weight, rough: 0.6 });
        };
        return {
            at, fill,
            box: (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r)),
            oval: (x, y, r) => p.oval(X(x), H(y), r * K),
            text: (x, y, value, size, more) => p.text(X(x), H(y), value, size * K, more),
        };
    };

    // ---- the top edge ----
    {
        const { at, box, oval, text, fill } = on(T);
        // the blue of the front shell, seen from above below the black back
        fill(at("M 40 244 L 1290 244 L 1244 296 L 88 296 Z"), BLUE, { grain: BLUE_DEEP });
        fill(at("M 22 112 Q 30 60 100 44 L 1228 40 Q 1298 58 1306 112 L 1306 222 Q 1298 252 1262 256 L 66 256 Q 28 250 22 222 Z"), BLACK, { tone: 0.5, angle: 20, weight: 1.4 });
        p.path(at("M 34 104 L 205 104 M 690 106 L 1294 106 M 150 58 L 1170 52"), { weight: 0.6, color: "#77758a" });
        p.path(at("M 78 106 Q 66 175 80 252 M 1250 106 Q 1262 175 1248 252"), { weight: 0.5, color: "#9d9bb0" });
        // the bay of the sockets
        fill(at("M 204 92 Q 204 78 222 78 L 658 78 L 692 108 L 692 268 Q 690 286 668 286 L 224 286 Q 204 284 204 266 Z"), "#1d1c22");
        fill(box(234, 90, 412, 176, 16), BLUE, { grain: BLUE_DEEP, angle: -40 });
        p.path(at("M 250 210 L 632 210"), { weight: 0.4, passes: 1, color: BLUE_DEEP });
        for (const [x, name] of [[330, "DSO"], [548, "DDS"]]) {
            fill(oval(x, 160, 34), "#a2683a", { tone: 0.3 });
            fill(oval(x, 160, 19), BLACK, { weight: 0.6 });
            p.cover(oval(x, 160, 6), "#c9a25a");
            text(x, 248, name, 30, { bold: true, color: "#182a4a" });
        }
        // the small switch
        fill(box(774, 128, 68, 62, 10), "#1d1c22");
        fill(box(800, 141, 13, 36, 4), WHITE, { tone: 0, weight: 0.5 });
        // the thumb wheel in its slot: turned either way, pressed for OK
        fill(box(976, 150, 180, 48, 20), "#121116", { weight: 0.9 });
        fill(box(1012, 154, 94, 40, 8), "#5a5862", { tone: 0.4 });
        for (let x = 1020; x <= 1098; x += 11) p.path(at(`M ${x} 157 L ${x} 191`), { weight: 0.6, passes: 1, color: "#d9d6cc" });
        for (const d of ["M 1003 223 L 1019 214 L 1019 232 Z", "M 1131 223 L 1115 214 L 1115 232 Z"]) fill(at(d), DIM, { tone: 0, weight: 0 });
        text(1067, 233, "OK", 30, { bold: true, color: DIM });
    }

    // ---- the front ----
    const { at, box, oval, text, fill } = on(Y);
    const solid = (d, color) => fill(at(d), color, { tone: 0, weight: 0, opacity: 1 });

    // what stands out above: the lip of the socket bay and the wheel
    fill(at("M 210 42 L 690 40 L 662 80 L 244 80 Z"), "#1d1c22");
    fill(box(256, 40, 392, 24, 5), BLUE, { grain: BLUE_DEEP, weight: 0.6 });
    fill(at("M 1030 42 Q 1036 22 1064 22 Q 1092 22 1098 42 Z"), "#1d1c22");

    // the black shell showing around the blue one, thickest at the corners
    fill(at("M 18 130 Q 20 56 100 44 L 210 42 L 244 66 L 660 66 L 690 40 L 1230 40 Q 1308 52 1312 130 L 1312 850 Q 1306 920 1230 928 L 100 928 Q 24 920 18 850 Z"), BLACK, { tone: 0.5, weight: 1.8 });
    fill(at("M 130 68 L 220 66 L 244 84 L 662 84 L 690 64 L 1200 64 Q 1282 72 1288 160 L 1288 820 Q 1282 898 1204 904 L 126 904 Q 48 898 42 820 L 42 160 Q 48 74 130 68 Z"), BLUE, { tone: 0.45, grain: BLUE_DEEP, weight: 1.1 });

    // the slanted ridges at the sides
    for (const d of ["M 40 218 L 90 266 L 90 292 L 40 246 Z", "M 40 732 L 88 688 L 88 714 L 40 760 Z", "M 1290 218 L 1240 266 L 1240 292 L 1290 246 Z", "M 1290 732 L 1242 688 L 1242 714 L 1290 760 Z"])
        fill(at(d), "#a9c6f2", { tone: 0.25, grain: BLUE_DEEP, weight: 0.7 });

    // the black face
    fill(box(110, 130, 1094, 706, 42), FACE, { tone: 0.4, angle: 45, weight: 1.2 });

    // the screen, 12 by 8 divisions
    fill(box(172, 187, 772, 590, 4), SCREEN, { tone: 0.2, opacity: 0.97, weight: 1 });
    const thin = { weight: 0.22, color: "#77738f", passes: 1, rough: 0.15, over: 0 };
    for (let i = 0; i <= 12; i++) p.path(at(`M ${192 + i * 60.3} 238 L ${192 + i * 60.3} 730`), thin);
    for (let i = 0; i <= 8; i++) p.path(at(`M 192 ${238 + i * 61.5} L 916 ${238 + i * 61.5}`), thin);
    p.path(at("M 554 238 L 554 730 M 192 484 L 916 484"), { weight: 0.5, color: "#9a96b4", passes: 1, rough: 0.15, over: 0 });
    p.path(at("M 192 396 C 219 396 235 440 244 485 C 256 538 270 580 296 580 C 322 580 336 538 348 485 C 360 435 374 396 400 396 C 426 396 440 435 452 485 C 464 538 478 580 504 580 C 530 580 544 538 556 485 C 568 435 582 396 608 396 C 634 396 648 435 660 485 C 672 538 686 580 712 580 C 738 580 752 538 764 485 C 776 435 790 396 816 396 C 842 396 856 435 868 485 C 880 538 894 576 916 578"), { weight: 0.95, color: TRACE, rough: 0.3, over: 0 });
    solid("M 174 473 L 188 473 L 196 484 L 188 495 L 174 495 Z", TRACE);
    solid("M 942 473 L 922 484 L 942 495 Z", GREEN);

    // the line over the screen
    for (const d of ["M 176 190 L 262 190 L 290 234 L 176 234 Z", "M 470 190 L 644 190 L 616 234 L 498 234 Z", "M 856 190 L 940 190 L 940 234 L 828 234 Z"])
        fill(at(d), GREEN, { tone: 0.25, weight: 0 });
    p.path(at("M 203 222 L 215 222 M 215 222 L 215 202 M 215 202 L 229 202 M 229 202 L 229 222 M 229 222 L 241 222 M 241 222 L 241 202 M 241 202 L 255 202 M 255 202 L 255 222 M 255 222 L 265 222"), { weight: 0.55, color: WHITE, rough: 0.05, over: 0.2, passes: 1 });
    text(386, 224, "H=20mS", 31, { bold: true, color: WHITE });
    text(557, 224, "RUN", 30, { bold: true, color: WHITE });
    text(700, 224, "V", 30, { bold: true, color: TRACE });
    text(766, 224, "H", 30, { bold: true, color: TRACE });
    p.path(box(866, 203, 44, 22, 5), { weight: 0.7, color: WHITE, rough: 0.15, passes: 1 });
    p.path(at("M 916 208 L 916 220"), { weight: 0.8, color: WHITE, rough: 0.1, over: 0 });
    solid("M 872 208 L 900 208 L 900 220 L 872 220 Z", WHITE);

    // the measurements
    [["Freq:240.00KHz", "Peri:4.17mS", "Duty+:99.33%"], ["Duty-:0.67%", "Wid+:4.17mS", "Wid-:27.69uS"],
        ["Vmax:0.40mV", "Vmin:-0.80mV", "Vp-p:1.20mV"], ["Amp:0.80mV", "Vrms:0.00mV", "Avg:-0.40mV"]]
        .forEach((row, j) => row.forEach((value, i) => text([196, 438, 700][i], 618 + j * 34.5, value, 23, { anchor: "start", color: DIM })));

    // the line under the screen
    p.path(at("M 176 736 L 400 736 L 436 774 M 482 736 L 448 774 M 482 736 L 688 736 L 724 774 M 770 736 L 736 774 M 770 736 L 940 736"), { weight: 0.5, passes: 1, color: "#a7a3bc", rough: 0.2, over: 0 });
    text(292, 768, "10mV", 31, { bold: true, color: WHITE });
    p.cover(oval(455, 756, 18), GREEN);
    text(455, 766, "T", 26, { bold: true, color: "#0f2410" });
    text(556, 768, "Auto", 31, { bold: true, color: WHITE });
    p.path(at("M 632 768 L 644 768 L 648 744 L 660 744 M 639 758 L 646 749 L 652 758"), { weight: 0.65, color: WHITE, rough: 0.1, over: 0.3 });
    text(784, 767, "1X", 31, { bold: true, color: WHITE });
    text(878, 767, "AC", 31, { bold: true, color: WHITE });

    // the column of keys at the right
    fill(at("M 1038 131 L 1170 131 Q 1200 135 1202 165 L 1202 800 Q 1200 832 1170 835 L 1038 835 Z"), KEYS, { tone: 0.25, weight: 1 });
    for (const y of [270, 412, 553, 697]) p.path(at(`M 1040 ${y} L 1200 ${y}`), { weight: 0.9, color: "#17161b" });
    text(1121, 215, "AUTO", 40, { bold: true, color: WHITE });
    text(1121, 355, "MODE", 40, { bold: true, color: WHITE });
    solid("M 1121 464 L 1145 503 L 1097 503 Z", WHITE);
    solid("M 1097 604 L 1145 604 L 1121 643 Z", WHITE);
    text(1121, 780, "RUN", 40, { bold: true, color: WHITE });

    // the power key under the screen
    fill(at("M 234 836 L 356 836 L 340 880 Q 336 884 328 884 L 262 884 Q 254 884 250 880 Z"), "#34333b", { weight: 0.9 });
    p.path(at("M 286 850 Q 276 862 286 872 Q 296 880 306 872 Q 316 862 306 850 M 296 844 L 296 861"), { weight: 0.55, color: "#b9b6c6", rough: 0.2, over: 0.5 });

    // the shadow it lies on
    p.tone(at("M 60 936 Q 665 990 1280 936 Q 665 954 60 936 Z"), 0.32, { angle: 0, cross: false });
}
