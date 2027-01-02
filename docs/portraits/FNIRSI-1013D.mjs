// FNIRSI 1013D: the top edge with its connectors, the glass front under it, and the back with its folding stand.
// The places of the parts are taken from straight photographs of the instrument; each view has its own X and Y,
// which turn the coordinates of its photograph into those of the sheet.
export const title = "FNIRSI 1013D";

const RED = "#a83a2e", GREEN = "#47734a", BRASS = "#a87a1e", BLACK = "#2c2b2f", PAPER = "#f3eee2";

/** A view: the point ( x0, y0 ) of the photograph lies at ( left, top ) of the sheet, k sheet units for a pixel. */
function view(p, x0, y0, left, top, k) {
    const X = x => +(left + (x - x0) * k).toFixed(1), Y = y => +(top + (y - y0) * k).toFixed(1);
    const at = d => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => `${X(+x)} ${Y(+y)}`);
    return {
        at,
        box: (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r)),
        oval: (x, y, rx, ry = rx) => p.oval(X(x), Y(y), rx * k, ry * k),
        text: (x, y, value, size, more) => p.text(X(x), Y(y), value, size * k, more),
    };
}

/** Black glass or black plastic: graphite laid on thickly, then hatched. */
const black = (p, d, depth = 0.78, angle = -45) => { p.cover(d); p.cover(d, BLACK, depth); p.tone(d, 0.55, { angle }); };

export function draw(p) {
    top(p);
    front(p);
    back(p);
}

// the top edge: the black back above, the white front below, the panel with the connectors between them
function top(p) {
    const v = view(p, 232, 185, 24, 34, 0.3963);
    const white = v.at("M 232 312 L 1322 312 L 1322 414 Q 1322 427 1308 427 L 246 427 Q 232 427 232 414 Z");
    p.cover(white);
    p.tone(v.box(232, 390, 1090, 37), 0.16, { angle: 20, cross: false });
    p.path(white, { weight: 1.5 });

    const shell = v.at("M 238 198 Q 770 180 1306 186 Q 1316 188 1316 200 L 1322 318 L 1130 318 L 1130 357 L 425 357 L 425 318 L 232 318 L 237 210 Z");
    black(p, shell, 0.7, 35);
    p.path(shell, { weight: 1.4 });

    const panel = v.box(426, 229, 704, 128, 3);
    black(p, panel, 0.88, 60);
    p.path(panel, { weight: 0.9 });
    p.path(v.at("M 429 232 L 1127 232"), { weight: 0.5, color: PAPER, rough: 0.4, passes: 1 });

    // two BNC sockets with their bayonet studs
    for (const x of [487, 671]) {
        const y = x < 500 ? 297 : 295;
        for (const dy of [-32, 32]) p.part(v.box(x - 8, y + dy - 6, 16, 12, 3), { weight: 0.5 });
        p.cover(v.oval(x, y, 31));
        p.tone(v.oval(x, y, 31), 0.22, { angle: -45, cross: false });
        p.path(v.oval(x, y, 31), { weight: 1.1, rough: 0.4 });
        p.path(v.oval(x, y, 25), { weight: 0.6, rough: 0.3 });
        p.tone(v.oval(x, y, 24), 0.45, { angle: 30 });
        p.cover(v.oval(x, y, 17));
        p.path(v.oval(x, y, 17), { weight: 0.6, rough: 0.3 });
        p.cover(v.oval(x, y, 6.5), BRASS);
        p.path(v.oval(x, y, 6.5), { weight: 0.5, rough: 0.2 });
    }
    // the small metal tab between them
    p.cover(v.box(581, 308, 8, 22, 2), PAPER, 0.85);
    p.path(v.box(581, 308, 8, 22, 2), { weight: 0.4, rough: 0.2, over: 0.5 });

    // the lamps, USB-C and the red button
    p.cover(v.oval(790, 286, 9), GREEN);
    p.path(v.oval(790, 286, 10), { weight: 0.45, color: PAPER, rough: 0.2, passes: 1 });
    p.cover(v.oval(790, 318, 10), RED);
    p.path(v.oval(790, 318, 11), { weight: 0.45, color: PAPER, rough: 0.2, passes: 1 });
    v.text(739, 325, "POWER", 18, { color: PAPER });
    p.path(v.box(849, 312, 53, 19, 9), { weight: 0.8, color: PAPER, rough: 0.2, over: 0.5 });
    p.path(v.at("M 860 322 L 891 322"), { weight: 0.7, color: PAPER, rough: 0.2, passes: 1 });
    p.cover(v.oval(1055, 293, 31), RED);
    p.tone(v.oval(1055, 296, 31), 0.4, { color: "#6d1f18", angle: 40 });
    p.path(v.oval(1055, 293, 31), { weight: 0.9, rough: 0.4 });
    p.path(v.at("M 1036 284 Q 1042 271 1058 269"), { weight: 1.1, color: PAPER, rough: 0.2, passes: 1 });

    p.tone(v.at("M 300 434 Q 777 470 1270 434 Q 777 444 300 434 Z"), 0.3, { angle: 0, cross: false });
}

// the front: a white rim around one sheet of black glass, the screen dark inside it
function front(p) {
    const v = view(p, 110, 95, 24, 150, 0.4431);
    const rim = v.box(110, 95, 975, 643, 30);
    p.cover(rim);
    p.tone(v.at("M 1072 110 Q 1085 112 1085 125 L 1085 708 Q 1085 738 1055 738 L 130 738 Q 118 736 114 728 L 1060 728 Q 1076 726 1076 710 Z"), 0.25, { angle: 60, cross: false });
    p.path(rim, { weight: 1.8 });

    const glass = v.box(122, 104, 953, 624, 24);
    black(p, glass, 0.82);
    p.path(glass, { weight: 1.1 });

    const screen = v.at("M 191 171 L 1008 171 L 1015 628 L 183 628 Z");
    p.cover(screen, "#141318", 0.5);
    p.path(screen, { weight: 0.45, color: "#8a8790", rough: 0.3, passes: 1 });

    // the light on the glass
    p.cover(v.at("M 760 106 L 905 106 L 560 726 L 415 726 Z"), PAPER, 0.075);
    p.cover(v.at("M 935 106 L 975 106 L 630 726 L 590 726 Z"), PAPER, 0.055);
    p.path(v.at("M 134 300 L 134 132 Q 136 116 154 115 L 520 114"), { weight: 0.7, color: PAPER, rough: 0.4, passes: 1 });

    // FNIRSI as it is printed: heavy rounded letters
    const ink = { weight: 1.75, color: PAPER, rough: 0.15, over: 0.2 };
    for (const d of [
        "M 194 690 L 194 672 Q 195 662 208 662 L 217 662 M 195 676 L 214 676",        // F
        "M 224 690 L 224 662 L 245 690 L 245 662",                                    // N
        "M 257 662 L 257 690",                                                        // I
        "M 269 690 L 269 662 L 283 662 Q 294 663 293 669 Q 293 676 283 676 L 270 676 M 282 677 L 293 690", // R
        "M 325 664 Q 305 659 305 669 Q 306 675 315 676 Q 326 677 325 683 Q 325 693 303 688", // S
        "M 336 662 L 336 690",                                                        // I
    ]) p.path(v.at(d), ink);

    v.text(424, 689, "oscilloscope", 24, { color: PAPER, bold: true });
    v.text(1022, 668, "100MHz", 21, { color: PAPER, anchor: "end", bold: true });
    v.text(1022, 692, "1  GSa/s", 21, { color: PAPER, anchor: "end", bold: true });

    p.tone(v.at("M 160 748 Q 600 778 1050 748 Q 600 756 160 748 Z"), 0.32, { angle: 0, cross: false });
}

// the back, smaller: screw holes and the stand folded into it
function back(p) {
    const v = view(p, 170, 108, 137, 458, 0.168);
    const body = v.box(170, 108, 1227, 807, 45);
    p.cover(body);
    p.cover(body, BLACK, 0.5);
    p.tone(body, 0.46, { angle: -45 });
    p.path(body, { weight: 1.4 });

    for (const x of [232, 1245]) p.cover(v.box(x, 243, 95, 82, 12), BLACK, 0.6);

    // the stand, a U of flat bar, and the plate it lies around
    const stand = v.at("M 263 265 L 321 265 L 321 732 Q 321 764 355 764 L 1218 764 Q 1250 764 1250 732 L 1250 265 L 1310 265 L 1310 780 Q 1308 826 1262 826 L 308 826 Q 258 826 258 776 L 258 300 Z");
    p.cover(stand, PAPER, 0.16);
    p.path(stand, { weight: 0.9, rough: 0.35, over: 0.8 });
    p.path(v.at("M 272 280 L 272 775 Q 274 813 312 813 L 1255 813 Q 1298 811 1298 772 L 1298 280"), { weight: 0.45, color: PAPER, rough: 0.2, passes: 1 });

    const notch = v.at("M 712 757 Q 716 692 780 692 Q 845 692 850 757 Z");
    p.cover(notch, BLACK, 0.75);
    p.path(notch, { weight: 0.7, rough: 0.2, over: 0.5 });
    p.path(v.at("M 754 766 L 754 750 L 806 750 L 806 766"), { weight: 0.5, color: PAPER, rough: 0.2, passes: 1 });

    for (const [x, y] of [[273, 143], [1298, 146], [262, 873], [780, 877], [1301, 882]]) {
        p.cover(v.oval(x, y, 18), BLACK, 0.95);
        p.path(v.oval(x, y, 20), { weight: 0.55, rough: 0.2, over: 0.5 });
    }
    p.tone(v.at("M 250 928 Q 780 975 1320 928 Q 780 940 250 928 Z"), 0.3, { angle: 0, cross: false });
}
