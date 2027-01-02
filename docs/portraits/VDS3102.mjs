// OWON VDS3102, the box without a screen: a three-quarter view with the BNC end in front, and under it the other
// end with its ports. The instrument is modelled in millimetres after the maker's photographs and then projected:
// X runs from the port end to the BNC end, Y from the CH1 side back to the probe-output side, Z upwards.
export const title = "OWON VDS3102";

const BLACK = "#2c2b2f", PAPER = "#f3eee2", NAVY = "#28324a", SILVER = "#6b6f78", ORANGE = "#c4561c", BRASS = "#a87a1e";

const W = 172, D = 108, H = 9;        // length, depth, half of the height
const LEFT = 7.5, RIGHT = W - 8.5;    // where the dark end caps meet the silver shell
const R = 3.6;                        // the rounding of the long edges

// the letters, as strokes on a grid 6 high: [ width, path ]
const GLYPHS = {
    C: [4, "M 4 5 Q 3 6 2 6 Q 0 6 0 3 Q 0 0 2 0 Q 3 0 4 1"],
    O: [4, "M 2 6 Q 0 6 0 3 Q 0 0 2 0 Q 4 0 4 3 Q 4 6 2 6"],
    M: [5, "M 0 0 L 0 6 L 2.5 2 L 5 6 L 5 0"],
    U: [4, "M 0 6 L 0 2 Q 0 0 2 0 Q 4 0 4 2 L 4 6"],
    S: [4, "M 4 5 Q 3 6 2 6 Q 0 6 0 4.5 Q 0 3.2 2 3 Q 4 2.8 4 1.5 Q 4 0 2 0 Q 1 0 0 1"],
    B: [4, "M 0 0 L 0 6 L 2.5 6 Q 3.8 6 3.8 4.6 Q 3.8 3.2 2.5 3.2 L 0 3.2 M 2.5 3.2 Q 4 3.2 4 1.6 Q 4 0 2.5 0 L 0 0"],
    L: [3.5, "M 0 6 L 0 0 L 3.5 0"],
    A: [4.6, "M 0 0 L 2.3 6 L 4.6 0 M 0.9 2 L 3.7 2"],
    N: [4, "M 0 0 L 0 6 L 4 0 L 4 6"],
    H: [4, "M 0 0 L 0 6 M 4 0 L 4 6 M 0 3 L 4 3"],
    T: [4, "M 0 6 L 4 6 M 2 6 L 2 0"],
    I: [1, "M 0.5 0 L 0.5 6"],
    V: [4.4, "M 0 6 L 2.2 0 L 4.4 6"],
    D: [4.2, "M 0 0 L 0 6 L 1.6 6 Q 4.2 6 4.2 3 Q 4.2 0 1.6 0 L 0 0"],
    k: [3.4, "M 0 6 L 0 0 M 3.2 4 L 0 1.6 M 1.2 2.5 L 3.4 0"],
    z: [3.4, "M 0 4 L 3.4 4 L 0 0 L 3.4 0"],
    0: [3.6, "M 1.8 6 Q 0 6 0 3 Q 0 0 1.8 0 Q 3.6 0 3.6 3 Q 3.6 6 1.8 6"],
    1: [2.4, "M 0 4.8 L 1.8 6 L 1.8 0"],
    2: [3.6, "M 0 4.8 Q 0.4 6 1.8 6 Q 3.6 6 3.6 4.4 Q 3.6 3.4 2 2 L 0 0 L 3.6 0"],
    3: [3.6, "M 0 5.2 Q 0.6 6 1.8 6 Q 3.4 6 3.4 4.5 Q 3.4 3.2 1.4 3.2 Q 3.6 3.2 3.6 1.6 Q 3.6 0 1.8 0 Q 0.4 0 0 0.9"],
    ".": [0.8, "M 0.2 0 L 0.6 0.4"],
    " ": [2, ""],
};
const GAP = 1.4;
const widthOf = s => [...s].reduce((w, c) => w + GLYPHS[c][0] + GAP, -GAP);
const pairs = (d, f) => d.replace(/(-?\d*\.?\d+)[ ,]+(-?\d*\.?\d+)/g, (_, x, y) => f(+x, +y).map(v => v.toFixed(1)).join(" "));

export function draw(p) {
    threeQuarter(p);
    portEnd(p);
}

/** The outline of the cross-section in ( Y, Z ): a rectangle with rounded corners. */
function section() {
    const points = [];
    for (const [cy, cz, from] of [[D - R, H - R, 0], [R, H - R, 90], [R, -H + R, 180], [D - R, -H + R, 270]])
        for (let i = 0; i <= 5; i++) {
            const a = (from + i * 18) * Math.PI / 180;
            points.push([cy + R * Math.cos(a), cz + R * Math.sin(a)]);
        }
    return points;
}

const cross = (o, a, b) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
/** The convex hull of points on the sheet: the silhouette of a convex body. */
function hull(points) {
    const s = [...points].sort((a, b) => a[0] - b[0] || a[1] - b[1]), half = list => {
        const out = [];
        for (const q of list) { while (out.length > 1 && cross(out[out.length - 2], out[out.length - 1], q) <= 0) out.pop(); out.push(q); }
        return out.slice(0, -1);
    };
    return half(s).concat(half([...s].reverse()));
}
const closed = points => "M " + points.map(q => `${q[0].toFixed(1)} ${q[1].toFixed(1)}`).join(" L ") + " Z";

function threeQuarter(p) {
    const turn = 38 * Math.PI / 180, tilt = 42 * Math.PI / 180, far = 620;
    const flat = (x, y, z) => {
        const u = (x - W / 2) * Math.cos(turn) + (y - D / 2) * Math.sin(turn);
        const v = (x - W / 2) * Math.sin(turn) - (y - D / 2) * Math.cos(turn);
        const near = far / (far - (v * Math.sin(tilt) + z * Math.cos(tilt)));
        return [u * near, (v * Math.cos(tilt) - z * Math.sin(tilt)) * near];
    };
    // fitted into the upper part of the sheet, with room for the connectors that stick out
    const all = [];
    for (const [y, z] of section()) all.push(flat(0, y, z), flat(W, y, z));
    for (const y of [23, 50, 76]) all.push(flat(W + 12, y, -6), flat(W + 12, y, 6));
    const xs = all.map(q => q[0]), ys = all.map(q => q[1]);
    const k = Math.min(436 / (Math.max(...xs) - Math.min(...xs)), 398 / (Math.max(...ys) - Math.min(...ys)));
    const dx = 240 - k * (Math.max(...xs) + Math.min(...xs)) / 2, dy = 226 - k * (Math.max(...ys) + Math.min(...ys)) / 2;
    const at = (x, y, z) => { const [u, v] = flat(x, y, z); return [u * k + dx, v * k + dy]; };

    const line = (from, to, more) => { const a = at(...from), b = at(...to); p.line(+a[0].toFixed(1), +a[1].toFixed(1), +b[0].toFixed(1), +b[1].toFixed(1), more); };
    const top = (x0, x1, y0, y1) => closed([at(x0, y0, H), at(x1, y0, H), at(x1, y1, H), at(x0, y1, H)]);
    // the long side towards us with its rounded edges, down to where the lower one turns out of sight
    const arc = (cz, from, till) => [0, 1, 2, 3, 4, 5].map(i => {
        const a = (from + (till - from) * i / 5) * Math.PI / 180;
        return [R + R * Math.cos(a), cz + R * Math.sin(a)];
    });
    const side = (x0, x1) => {
        const s = [...arc(H - R, 90, 180), ...arc(-H + R, 180, 214)];
        return closed([...s.map(([y, z]) => at(x0, y, z)), ...s.map(([y, z]) => at(x1, y, z)).reverse()]);
    };
    const body = closed(hull(section().flatMap(([y, z]) => [at(0, y, z), at(W, y, z)])));

    // the shadow it lies on
    p.tone(closed([at(8, 2, -H), at(60, -6, -H - 3), at(W - 2, -7, -H - 3), at(W + 5, 14, -H - 2), at(W - 8, 6, -H)]), 0.13, { angle: 33, cross: false });

    // the aluminium shell
    p.cover(body);
    p.tone(top(LEFT, RIGHT, R, D - R), 0.13, { angle: 62, color: SILVER, cross: false });
    p.tone(side(LEFT, RIGHT), 0.55, { angle: -72, color: SILVER, cross: false });
    p.cover(top(LEFT, RIGHT, 48, 62), PAPER, 0.4);
    line([LEFT, R, H], [RIGHT, R, H], { weight: 0.7 });
    line([LEFT, D - R, H], [RIGHT, D - R, H], { weight: 0.45 });
    line([LEFT, 0, -H + R], [RIGHT, 0, -H + R], { weight: 0.5 });
    // the two grooves along the top
    for (const y of [48, 62]) {
        line([LEFT, y, H], [RIGHT, y, H], { weight: 0.75, rough: 0.4 });
        line([LEFT, y - 1.3, H], [RIGHT, y - 1.3, H], { weight: 0.9, color: "#fffdf6", rough: 0.3, passes: 1 });
    }

    // lettering on a level of the body: `from` is the start of the base line, `along` and `up` are directions in X, Y
    const write = (string, [x, y], [ax, ay], [ux, uy], size, more) => {
        const s = size / 6, w = widthOf(string) * s;
        let pen = -w / 2;
        for (const c of string) {
            const [width, d] = GLYPHS[c];
            if (d) p.path(pairs(d, (i, j) => {
                const a = pen + i * s, b = j * s - size / 2;
                return at(x + ax * a + ux * b, y + ay * a + uy * b, H);
            }), more);
            pen += (width + GAP) * s;
        }
    };

    // OWON: an orange O, then the rounded letters in black. Each is drawn in a box 12 mm high
    const logo = (x, d, color) => p.path(pairs(d, (i, j) => at(x + i, 49 + j, H)), { weight: 3.1, color, rough: 0.12, over: 0.1 });
    logo(63.5, "M 5.5 11 Q 0 11 0 5.5 Q 0 0 5.5 0 Q 11 0 11 5.5 Q 11 11 5.5 11 Z", ORANGE);
    logo(77.5, "M 0 11 L 0 3.5 Q 0 0 3.7 0 Q 7.5 0 7.5 3.5 L 7.5 10 M 7.5 3.5 Q 7.5 0 11.2 0 Q 15 0 15 3.5 L 15 11", BLACK);
    logo(95.5, "M 5 11 Q 0 11 0 5.5 Q 0 0 5 0 Q 10 0 10 5.5 Q 10 11 5 11 Z", BLACK);
    logo(109, "M 0 0 L 0 7 Q 0 11 4.5 11 Q 9 11 9 7 L 9 0", BLACK);
    write("VDS3102", [137, 52], [1, 0], [0, 1], 5, { weight: 0.75, rough: 0.12, over: 0.5 });

    // the dark end caps
    const navy = (d, deep = 0.82, angle = 50) => { p.cover(d); p.cover(d, NAVY, deep); p.tone(d, 0.5, { angle, color: BLACK, cross: false }); };
    for (const [x0, x1] of [[0, LEFT], [RIGHT, W]]) {
        navy(top(x0, x1, R, D - R), 0.8);
        navy(side(x0, x1), 0.9, -20);
        p.path(top(x0, x1, R, D - R), { weight: 0.9, rough: 0.4 });
        line([x0, 0, -H + R], [x1, 0, -H + R], { weight: 0.6 });
    }

    // the BNC end: its face towards us
    const end = closed(section().map(([y, z]) => at(W, y, z)));
    navy(end, 0.9, 20);
    p.path(end, { weight: 1.1, rough: 0.4 });
    line([W, R, H - 0.4], [W, D - R, H - 0.4], { weight: 0.5, color: "#a9adba", rough: 0.3, passes: 1 });

    const ink = { weight: 0.6, color: PAPER, rough: 0.1, over: 0.3 };
    const cap = W - 4.4;
    for (const [name, y] of [["CH1", 23], ["CH2", 50], ["MULTI", 71]]) write(name, [cap, y], [0, 1], [-1, 0], 4.2, ink);
    write("3.3V 1kHz", [cap, 91.5], [0, 1], [-1, 0], 3.4, { ...ink, weight: 0.5 });
    const capL = 4;
    for (const [name, y] of [["COM", 89], ["USB", 63], ["LAN", 33]]) write(name, [capL, y], [0, -1], [1, 0], 4, ink);

    /** A circle that faces along X. */
    const ring = (x, y, z, r) => {
        const points = [];
        for (let i = 0; i < 24; i++) points.push(at(x, y + r * Math.cos(i * Math.PI / 12), z + r * Math.sin(i * Math.PI / 12)));
        return points;
    };
    const hole = (y, r) => { p.cover(closed(ring(W, y, 0, r)), "#0f1118"); p.path(closed(ring(W, y, 0, r)), { weight: 0.5, color: "#8d93a5", rough: 0.15, passes: 1 }); };
    hole(4.8, 2.3);
    hole(D - 4.8, 2.3);

    // the probe output: a slot with two gilt pins
    const slot = closed([at(W, 90, -3.6), at(W, 99, -3.6), at(W, 99, 3.6), at(W, 90, 3.6)]);
    p.cover(slot, "#0f1118");
    p.path(slot, { weight: 0.6, color: "#8d93a5", rough: 0.2, over: 0.5 });
    for (const y of [92.8, 96.2]) line([W, y, 0], [W + 2.5, y, 0], { weight: 1.2, color: "#c9a24a", rough: 0.1, over: 0.2 });

    // three BNC sockets, the farthest first
    for (const y of [76, 50, 23]) {
        const collar = closed(hull([...ring(W, y, 0, 7), ...ring(W + 2, y, 0, 7)]));
        p.cover(collar, "#17161a");
        p.path(collar, { weight: 0.7, rough: 0.25 });
        p.path(closed(ring(W + 2, y, 0, 7)), { weight: 0.45, color: "#8a8790", rough: 0.15, passes: 1 });
        const barrel = closed(hull([...ring(W + 2, y, 0, 5.4), ...ring(W + 12, y, 0, 5.4)]));
        p.cover(barrel, "#222026");
        p.tone(barrel, 0.5, { angle: 60, cross: false });
        p.path(barrel, { weight: 0.9, rough: 0.25 });
        // the bayonet stud and the light along the barrel
        p.cover(closed(ring(W + 7, y, 6, 1.4)), "#17161a");
        p.path(closed(ring(W + 7, y, 6, 1.4)), { weight: 0.5, rough: 0.15 });
        line([W + 2.5, y + 2, 4.6], [W + 11, y + 2, 4.6], { weight: 0.9, color: "#b9b6bd", rough: 0.15, passes: 1 });
        // the mouth: brass, white insulator, the contact
        p.cover(closed(ring(W + 12, y, 0, 4.6)), BRASS);
        p.path(closed(ring(W + 12, y, 0, 4.6)), { weight: 0.55, rough: 0.15, over: 0.3 });
        p.cover(closed(ring(W + 12, y, 0, 3.1)), "#3a2f1c");
        p.cover(closed(ring(W + 12, y, 0, 2)), PAPER);
        p.cover(closed(ring(W + 12, y, 0, 0.8)), "#5a4310");
    }

    p.path(body, { weight: 1.7, rough: 0.5, over: 0.5 });
}

// the other end, seen from outside: the CH1 side is on the right, and the names stand on the rim of the cap above
function portEnd(p) {
    const k = 3.6, left = 46, y0 = 482;
    const X = mm => +(left + mm * k).toFixed(1), Y = mm => +(y0 + mm * k).toFixed(1);
    const at = d => pairs(d, (x, y) => [X(x), Y(y)]);
    const box = (x, y, w, h, r = 0) => at(p.box(x, y, w, h, r));

    const rim = box(1.5, -6.6, D - 3, 7.5, 2), face = box(0, 0, D, 2 * H, R);
    p.tone(at(`M 5 ${2 * H + 2.4} Q 54 ${2 * H + 6} 103 ${2 * H + 2.4} Q 54 ${2 * H + 3} 5 ${2 * H + 2.4} Z`), 0.3, { angle: 0, cross: false });
    for (const [d, deep] of [[rim, 0.76], [face, 0.9]]) {
        p.cover(d);
        p.cover(d, NAVY, deep);
        p.tone(d, 0.45, { angle: 45, color: BLACK, cross: false });
        p.path(d, { weight: 1.2, rough: 0.5 });
    }
    p.path(at(`M 4 1 L ${D - 4} 1`), { weight: 0.6, color: "#a9adba", rough: 0.3, passes: 1 });

    for (const [name, mm] of [["COM", 19], ["USB", 45], ["LAN", 75]]) {
        const s = 4.4 / 6;
        let pen = mm - widthOf(name) * s / 2;
        for (const c of name) {
            const [width, d] = GLYPHS[c];
            p.path(pairs(d, (i, j) => [X(pen + i * s), Y(-1.1 - j * s)]), { weight: 0.75, color: PAPER, rough: 0.1, over: 0.3 });
            pen += (width + GAP) * s;
        }
    }

    const edge = { weight: 0.6, color: "#8d93a5", rough: 0.2, over: 0.5 };
    for (const x of [4.8, D - 4.8]) {
        p.cover(p.oval(X(x), Y(H), 2.2 * k), "#0f1118");
        p.path(p.oval(X(x), Y(H), 2.2 * k), edge);
    }
    // COM: only two small openings
    for (const x of [16.5, 20]) {
        p.cover(box(x, H - 2.4, 1.8, 4.8), "#0f1118");
        p.path(box(x, H - 2.4, 1.8, 4.8), edge);
    }
    // USB, type A: the metal shell, the opening and the tongue with its contacts
    p.cover(box(38, H - 3.8, 14, 7.6, 0.6), "#c9b98c");
    p.path(box(38, H - 3.8, 14, 7.6, 0.6), { weight: 0.8, rough: 0.2, over: 0.5 });
    p.cover(box(39.2, H - 2.6, 11.6, 5.2), "#15141a");
    p.cover(box(40, H - 2, 10, 2.1), PAPER);
    for (const x of [42, 44.2, 46.4, 48.6]) p.path(at(`M ${x} ${H - 1.9} L ${x} ${H - 0.3}`), { weight: 0.6, color: BRASS, rough: 0.1, over: 0.2 });
    // LAN: a square, set in
    p.cover(box(68.5, H - 6.5, 13, 13, 0.8), "#151a28");
    p.path(box(68.5, H - 6.5, 13, 13, 0.8), { weight: 0.75, color: "#8d93a5", rough: 0.2, over: 0.5 });
    p.path(box(70.2, H - 4.8, 9.6, 9.6, 0.5), { weight: 0.4, color: "#6d7386", rough: 0.15, passes: 1 });
}
