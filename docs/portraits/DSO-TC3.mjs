// FNIRSI DSO-TC3, front view: the screen, the component socket with its lever, the keys, and the tips of the three
// sockets of the top edge above it. The places of the parts are taken from photographs of the instrument:
// X and Y turn the coordinates of a straight front photograph into those of the sheet.
export const title = "FNIRSI DSO-TC3";

const BLUE = "#2f8ad8", BLUE_DEEP = "#14548f", RED = "#e0555c", YELLOW = "#f4d032", GREEN = "#2fae4b", BRASS = "#d3a53c", WHITE = "#f6f1e6",
    FACE = "#2a292f", GLASS = "#1c1b21", SCREEN = "#2c2b32", GRAIN = "#121116", K = 0.428;
const X = x => +(18 + (x - 18) * K).toFixed(1), Y = y => +(34 + (y - 26) * K).toFixed(1);

export function draw(p) {
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));
    const oval = (x, y, rx, ry = rx) => p.oval(X(x), Y(y), rx * K, ry * K);
    const text = (x, y, value, size, more) => p.text(X(x), Y(y), value, size * K, more);
    /** A dark or coloured part: laid in solid, gone over with the pencil, then outlined. */
    const fill = (d, color, { opacity = 0.93, tone = 0.35, angle = -50, weight = 0.8, grain = GRAIN } = {}) => {
        p.cover(d, color, opacity);
        if (tone) p.tone(d, tone, { angle, cross: false, color: grain });
        if (weight) p.path(d, { weight, rough: 0.6 });
    };
    const solid = (d, color) => fill(at(d), color, { tone: 0, weight: 0, opacity: 1 });
    const line = (d, more) => p.path(at(d), { rough: 0.2, over: 0.2, passes: 1, ...more });

    // the black top edge with the three SMA sockets
    for (const x of [410, 586, 763]) {
        fill(box(x - 17, 26, 34, 40, 5), BRASS, { tone: 0.3, grain: "#6f4f10" });
        line(`M ${x - 16} 36 L ${x + 16} 36 M ${x - 16} 46 L ${x + 16} 46`, { weight: 0.5, color: "#6f4f10" });
    }
    fill(at("M 320 90 Q 326 56 368 55 L 798 55 Q 840 56 846 90 Z"), "#232228", { weight: 1.2 });

    // the blue rubber shell
    fill(at("M 160 104 Q 176 56 236 47 L 314 45 Q 332 46 338 62 Q 346 84 372 84 L 794 84 Q 822 84 830 62 Q 836 46 854 45 L 932 47 Q 992 56 1006 104 Q 1048 180 1056 248 L 1054 296 Q 1042 312 1042 340 L 1042 902 Q 1042 924 1056 944 L 1058 1118 Q 1048 1238 932 1253 L 234 1253 Q 118 1238 108 1118 L 110 944 Q 124 924 124 902 L 124 340 Q 124 312 112 296 L 110 248 Q 118 180 160 104 Z"), BLUE, { tone: 0.5, grain: BLUE_DEEP, weight: 1.8 });
    p.path(at("M 146 190 Q 134 250 150 310 M 1020 190 Q 1032 250 1016 310 M 150 950 Q 132 1100 190 1190 M 1016 950 Q 1034 1100 976 1190"), { weight: 0.8, color: "#0f3e6c" });

    // the black face
    fill(box(160, 134, 846, 1072, 82), FACE, { tone: 0.4, angle: 45, weight: 1.4, opacity: 0.98 });

    // the glass over the screen
    fill(at("M 262 148 L 902 148 Q 982 152 984 228 L 984 706 Q 980 746 940 748 L 228 748 Q 188 746 186 706 L 186 228 Q 188 152 262 148 Z"), GLASS, { tone: 0.25, angle: -45, weight: 0.9 });
    line("M 966 244 L 972 262 L 972 288 L 984 304", { weight: 0.6, color: "#6b6977" });
    // the maker's lettering, stroke by stroke
    const logo = { weight: 0.95, color: WHITE, over: 0.3 };
    line("M 293 223 L 293 205 Q 294 198 303 198 L 320 198 M 295 211 L 316 211", logo);
    line("M 328 223 L 328 198 L 353 222 L 353 198 M 364 198 L 364 223", logo);
    line("M 375 198 L 396 198 Q 407 199 406 204 Q 405 210 395 210 L 377 210 L 403 223", logo);
    line("M 441 198 L 421 198 Q 414 199 414 204 Q 415 210 423 210 L 433 210 Q 441 211 440 217 Q 438 223 430 223 L 413 223", logo);
    line("M 453 208 L 453 223", logo);
    for (const [x, r] of [[453, 4], [464, 3.5], [474, 3]]) p.cover(oval(x, 198, r), WHITE);
    text(864, 223, "DSO-TC3", 31, { bold: true, anchor: "end", color: WHITE });

    // the screen: a sine, the measurements and the row of settings
    fill(box(285, 236, 595, 444, 4), SCREEN, { tone: 0.15, angle: -45, weight: 0.8 });
    const thin = { weight: 0.25, color: "#8189a8", rough: 0.15, over: 0 };
    for (let i = 1; i < 12; i++) line(`M ${310 + i * 44.9} 278 L ${310 + i * 44.9} 640`, thin);
    for (let i = 1; i < 8; i++) line(`M 310 ${277 + i * 45.4} L 848 ${277 + i * 45.4}`, thin);
    line("M 310 277 L 848 277 L 848 640 L 310 640 Z M 579 277 L 579 640 M 310 459 L 848 459", { weight: 0.55, color: "#8fa2d8" });
    line("M 310 474 C 330 420 346 355 372 355 C 402 355 420 420 428 465 C 440 522 456 575 483 575 C 510 575 526 522 539 465 C 552 408 568 355 595 355 C 622 355 638 408 650 465 C 662 522 680 575 706 575 C 732 575 750 522 762 465 C 774 408 790 355 816 355 C 830 355 840 372 848 390", { weight: 1.2, color: YELLOW, rough: 0.3, over: 0, passes: 2 });
    solid("M 290 449 L 298 449 L 308 459 L 298 469 L 290 469 Z", YELLOW);
    solid("M 850 459 L 862 450 L 862 456 L 869 456 L 869 462 L 862 462 L 862 468 Z", YELLOW);
    ["Vmax:1.37V", "Vmin:-1.23V", "Vave:0.07V", "Vrms:0.92V"].forEach((v, i) => text(326, 314 + i * 32.6, v, 25, { anchor: "start", color: WHITE }));
    ["Vpp:2.61V", "Fre:1.008kHz", "Dut:51.6%", "Cyc:0.992ms"].forEach((v, i) => text(599, 314 + i * 32.6, v, 25, { anchor: "start", color: WHITE }));

    const tag = (x, y, w, value, color = YELLOW, ink = "#1c1a14", size = 26) => {
        fill(box(x, y, w, 34, 7), color, { tone: 0.15, weight: 0, opacity: 1 });
        text(x + w / 2, y + 26, value, size, { bold: true, color: ink });
    };
    tag(310, 240, 117, "Auto");
    line("M 443 272 L 450 272 L 454 246 L 462 246 M 446 262 L 452 254 L 458 262", { weight: 0.75, color: YELLOW });
    line("M 798 248 L 842 248 L 842 268 L 798 268 Z M 846 254 L 846 262 M 808 252 L 808 264 M 817 252 L 817 264 M 826 252 L 826 264 M 834 252 L 834 264", { weight: 0.6, color: WHITE });
    tag(308, 644, 94, "500mV", YELLOW, "#1c1a14", 22);
    tag(422, 644, 90, "X1");
    tag(533, 644, 92, "200us");
    tag(646, 644, 90, "AC");
    tag(758, 644, 90, "RUN", GREEN, WHITE);

    // the light and the infrared window beside the screen
    fill(oval(940, 320, 11), "#57555f", { tone: 0.2, weight: 0.5 });
    text(940, 398, "IR", 25, { bold: true, color: WHITE });
    fill(box(924, 408, 34, 22, 10), "#57555f", { tone: 0.2, weight: 0.6 });

    // the component socket: two rows of seven contacts
    fill(box(270, 815, 236, 162, 6), "#494750", { tone: 0.35, weight: 1.2 });
    line("M 280 826 L 496 826 L 496 966 L 280 966 Z", { weight: 0.6, color: "#8a8794" });
    fill(box(284, 880, 208, 28, 4), "#36343c", { tone: 0.2, weight: 0.5 });
    for (const x of [298, 327, 357, 387, 416, 445, 475]) for (const y of [834, 915]) {
        fill(box(x - 7, y, 14, 40, 4), "#121116", { tone: 0, weight: 0.4, opacity: 1 });
        line(`M ${x} ${y + 4} L ${x} ${y + 36}`, { weight: 0.75, color: "#dedbd3" });
    }
    [..."1231232"].forEach((c, i) => text([303, 332, 360, 399, 425, 452, 480][i], 803, c, 29, { bold: true, color: WHITE }));
    [..."KAA1233"].forEach((c, i) => text([303, 332, 360, 399, 425, 452, 480][i], 1004, c, 29, { bold: true, color: WHITE }));

    // the lever of the socket, standing out of the left side
    fill(box(124, 956, 124, 36, 16), "#165c9c", { grain: BLUE_DEEP, weight: 0.8 });
    fill(at("M 88 964 L 226 964 Q 240 973 226 982 L 88 982 Z"), "#c4c3c0", { tone: 0.2, weight: 0.9 });
    line("M 94 969 L 220 969", { weight: 0.6, color: WHITE });
    fill(box(18, 947, 78, 51, 21), "#1d1c22", { weight: 1.2 });
    line("M 34 958 L 64 957 M 72 950 L 72 996", { weight: 0.6, color: "#a8a6b4" });

    // back and OK / MENU in their blue frame
    fill(box(262, 1025, 255, 107, 52), BLUE, { grain: BLUE_DEEP, weight: 1 });
    fill(oval(314, 1077, 39), RED, { tone: 0.3, grain: "#7c1f25", weight: 1.1 });
    line("M 306 1067 L 318 1067 Q 338 1068 336 1095", { weight: 2.6, color: WHITE, passes: 2 });
    solid("M 289 1067 L 311 1052 L 311 1082 Z", WHITE);
    fill(box(376, 1039, 128, 76, 36), "#1d1c22", { weight: 1.1 });
    text(440, 1073, "OK", 29, { bold: true, color: WHITE });
    line("M 404 1079 L 476 1079", { weight: 0.7, color: WHITE });
    text(440, 1105, "MENU", 26, { bold: true, color: WHITE });

    // the four arrow keys in their blue frame
    fill(box(594, 806, 352, 322, 62), BLUE, { grain: BLUE_DEEP, weight: 1.2 });
    fill(box(611, 822, 318, 290, 48), "#222127", { tone: 0.3, angle: -45, weight: 1 });
    p.path(at("M 628 838 L 752 953 M 912 838 L 788 953 M 628 1096 L 752 988 M 912 1096 L 788 988"), { weight: 0.9, color: "#6b6977" });
    fill(box(752, 953, 36, 35, 8), "#121116", { tone: 0, weight: 0.8, opacity: 1 });
    for (const d of ["M 770 857 L 792 895 L 748 895 Z", "M 748 1043 L 792 1043 L 770 1080 Z", "M 647 936 L 684 915 L 684 957 Z", "M 894 936 L 857 915 L 857 957 Z"]) solid(d, WHITE);
    line("M 630 970 L 714 970 M 828 970 L 912 970", { weight: 0.9, color: WHITE });
    text(668, 999, "RUN", 27, { bold: true, color: WHITE });
    text(871, 999, "HOLD", 27, { bold: true, color: WHITE });

    // the shadow it stands on
    p.tone(at("M 160 1262 Q 583 1306 1010 1262 Q 583 1276 160 1262 Z"), 0.32, { angle: 0, cross: false });
}
