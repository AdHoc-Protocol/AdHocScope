// A pencil for the pictures of the instruments: strokes that tremble a little, hatching for tone, the grain of paper.
// A drawing is made on a sheet of 480 x 600; portraits.mjs writes it as SVG, one file of docs/portraits/ for each.
// The sheet itself is not drawn: around the instrument the picture is transparent, on a light page and on a dark one.

const GRAPHITE = "#2c2b2f";

export function sheet(seed = 7) {
    // a small random generator: the same drawing comes out each time
    let state = seed >>> 0;
    const random = () => (state = (state * 1664525 + 1013904223) >>> 0) / 2 ** 32;
    const spread = a => (random() * 2 - 1) * a;
    const out = [], clips = [];
    const n = v => Math.round(v * 10) / 10;

    /** Points of a path given as "M x y L x y Q cx cy x y C c1x c1y c2x c2y x y Z", as polylines about `step` apart. */
    function flatten(d, step = 9) {
        const t = d.match(/[MLQCZ]|-?\d*\.?\d+/gi), lines = [];
        let i = 0, cur = null, at = [0, 0], cmd = "";
        const num = () => Number(t[i++]);
        const to = (f, length) => { const k = Math.max(2, Math.ceil(length / step)); for (let j = 1; j <= k; j++) cur.push(f(j / k)); at = cur[cur.length - 1]; };
        const dist = (a, b) => Math.hypot(b[0] - a[0], b[1] - a[1]);
        while (i < t.length) {
            if (/[MLQCZ]/i.test(t[i])) cmd = t[i++].toUpperCase();
            if (cmd === "M") { at = [num(), num()]; cur = [at]; lines.push(cur); cmd = "L"; }
            else if (cmd === "L") { const a = at, b = [num(), num()]; to(s => [a[0] + (b[0] - a[0]) * s, a[1] + (b[1] - a[1]) * s], dist(a, b)); }
            else if (cmd === "Q") {
                const a = at, c = [num(), num()], b = [num(), num()];
                to(s => [0, 1].map(k => (1 - s) ** 2 * a[k] + 2 * (1 - s) * s * c[k] + s * s * b[k]), dist(a, c) + dist(c, b));
            } else if (cmd === "C") {
                const a = at, c = [num(), num()], e = [num(), num()], b = [num(), num()];
                to(s => [0, 1].map(k => (1 - s) ** 3 * a[k] + 3 * (1 - s) ** 2 * s * c[k] + 3 * (1 - s) * s * s * e[k] + s ** 3 * b[k]), dist(a, c) + dist(c, e) + dist(e, b));
            } else if (cmd === "Z") { const a = at, b = cur[0]; to(s => [a[0] + (b[0] - a[0]) * s, a[1] + (b[1] - a[1]) * s], dist(a, b)); cmd = ""; }
            else throw new Error(`path: ${d}`);
        }
        return lines;
    }

    const smooth = pts => {
        let d = `M${n(pts[0][0])} ${n(pts[0][1])}`;
        for (let i = 1; i < pts.length - 1; i++) d += `Q${n(pts[i][0])} ${n(pts[i][1])} ${n((pts[i][0] + pts[i + 1][0]) / 2)} ${n((pts[i][1] + pts[i + 1][1]) / 2)}`;
        const end = pts[pts.length - 1];
        return d + `L${n(end[0])} ${n(end[1])}`;
    };
    /** The line as a hand draws it: shifted and wavering by `rough`, the ends a little long. */
    const hand = (pts, rough, over) => {
        const dx = spread(rough * 0.8), dy = spread(rough * 0.8), phase = random() * 6, wave = 0.05 + random() * 0.06;
        const r = pts.map((p, i) => [p[0] + dx + Math.sin(phase + i * wave * 9) * rough * 0.5 + spread(rough * 0.25),
            p[1] + dy + Math.cos(phase + i * wave * 7) * rough * 0.5 + spread(rough * 0.25)]);
        const stretch = (a, b) => { const l = Math.hypot(a[0] - b[0], a[1] - b[1]) || 1, k = spread(over) + over * 0.4; return [a[0] + (a[0] - b[0]) / l * k, a[1] + (a[1] - b[1]) / l * k]; };
        if (r.length > 1) { r[0] = stretch(r[0], r[1]); r[r.length - 1] = stretch(r[r.length - 1], r[r.length - 2]); }
        return r;
    };
    const mark = (d, width, opacity, color = GRAPHITE) =>
        out.push(`<path d="${d}" fill="none" stroke="${color}" stroke-width="${n(width)}" stroke-opacity="${opacity}" stroke-linecap="round" stroke-linejoin="round"/>`);

    const pencil = {
        /** An outline or a line along a path. weight 1 is the usual line, 1.8 an outline of the body, 0.6 a detail. */
        path(d, { weight = 1, color, rough = 0.9, over = 2, passes = 2 } = {}) {
            for (const pts of flatten(d)) for (let i = 0; i < passes; i++)
                mark(smooth(hand(pts, rough * (i ? 1.5 : 1), over)), (i ? 0.7 : 1.5) * weight, i ? 0.4 : 0.85, color);
        },
        line(x1, y1, x2, y2, o) { pencil.path(`M ${x1} ${y1} L ${x2} ${y2}`, o); },
        /** A rectangle with corners of radius r, as a path: to draw, to tone or to fill. */
        box(x, y, w, h, r = 0) {
            return r ? `M ${x + r} ${y} L ${x + w - r} ${y} Q ${x + w} ${y} ${x + w} ${y + r} L ${x + w} ${y + h - r} Q ${x + w} ${y + h} ${x + w - r} ${y + h} L ${x + r} ${y + h} Q ${x} ${y + h} ${x} ${y + h - r} L ${x} ${y + r} Q ${x} ${y} ${x + r} ${y} Z`
                : `M ${x} ${y} L ${x + w} ${y} L ${x + w} ${y + h} L ${x} ${y + h} Z`;
        },
        oval(cx, cy, rx, ry = rx) {
            const k = 0.5523;
            return `M ${cx + rx} ${cy} C ${cx + rx} ${cy + ry * k} ${cx + rx * k} ${cy + ry} ${cx} ${cy + ry} C ${cx - rx * k} ${cy + ry} ${cx - rx} ${cy + ry * k} ${cx - rx} ${cy} C ${cx - rx} ${cy - ry * k} ${cx - rx * k} ${cy - ry} ${cx} ${cy - ry} C ${cx + rx * k} ${cy - ry} ${cx + rx} ${cy - ry * k} ${cx + rx} ${cy}`;
        },
        /** Covers what lies under a shape with paper ( or a colour ), so that lines do not show through a part in front. */
        cover(d, color = "#f3eee2", opacity = 1) { out.push(`<path d="${d}" fill="${color}" fill-opacity="${opacity}"/>`); },
        /** Hatching inside a shape. tone 0..1: how dark; angle in degrees; cross adds a second layer. */
        tone(d, tone = 0.4, { angle = -45, cross = tone > 0.65, color = GRAPHITE } = {}) {
            const pts = flatten(d).flat(), xs = pts.map(p => p[0]), ys = pts.map(p => p[1]);
            const cx = (Math.min(...xs) + Math.max(...xs)) / 2, cy = (Math.min(...ys) + Math.max(...ys)) / 2;
            const r = Math.hypot(Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)) / 2 + 3;
            const id = `c${seed}-${clips.length}`;
            clips.push(`<clipPath id="${id}"><path d="${d}"/></clipPath>`);
            out.push(`<g clip-path="url(#${id})"><path d="${d}" fill="${color}" fill-opacity="${n(tone * 0.35)}"/>`);
            const gap = 6.5 - tone * 4;
            for (const a of cross ? [angle, angle + 70] : [angle]) {
                const c = Math.cos(a * Math.PI / 180), s = Math.sin(a * Math.PI / 180);
                for (let k = -r; k <= r; k += gap * (0.8 + random() * 0.4)) {
                    const from = [cx - s * k - c * r, cy + c * k - s * r], till = [cx - s * k + c * r, cy + c * k + s * r];
                    const mid = [(from[0] + till[0]) / 2 + spread(2), (from[1] + till[1]) / 2 + spread(2)];
                    mark(`M${n(from[0])} ${n(from[1])}Q${n(mid[0])} ${n(mid[1])} ${n(till[0])} ${n(till[1])}`, 0.8 + tone * 0.6, n(0.2 + tone * 0.55), color);
                }
            }
            out.push("</g>");
        },
        /** A part that stands on the body: its paper, its tone and its outline. */
        part(d, { tone = 0, weight = 1, angle, color, cover = true } = {}) {
            if (cover) pencil.cover(d);
            if (tone) pencil.tone(d, tone, { angle, color });
            pencil.path(d, { weight });
        },
        /** Lettering on the instrument. `angle` turns it about its point; with `middle` the point is the middle of the
         *  letters and not their base line. */
        text(x, y, value, size = 14, { bold = false, color = GRAPHITE, anchor = "middle", spacing = 0, angle = 0, middle = false } = {}) {
            const turned = (middle ? 'dy="0.36em" ' : "") + (angle ? `transform="rotate(${angle} ${x} ${y})" ` : "");
            const v = String(value).replace(/&/g, "&amp;").replace(/</g, "&lt;");
            out.push(`<text x="${x}" y="${y}" ${turned}font-family="'Segoe Print','Comic Neue','Bradley Hand',cursive" font-size="${size}" ${bold ? 'font-weight="700" ' : ""}fill="${color}" text-anchor="${anchor}" letter-spacing="${spacing}">${v}</text>`);
        },
        svg(title) {
            return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 480 600" width="240" height="300"><title>${title}, a pencil drawing</title>`
                // the grain lies only on what is drawn ( "atop" ), so that it does not tint the transparent sheet
                + `<defs><filter id="grain" filterUnits="userSpaceOnUse" x="0" y="0" width="480" height="600" color-interpolation-filters="sRGB"><feTurbulence type="fractalNoise" baseFrequency="0.85" numOctaves="2" seed="${seed}"/><feColorMatrix values="0 0 0 0 0.62  0 0 0 0 0.59  0 0 0 0 0.53  0 0 0 0.22 0"/><feComposite in2="SourceGraphic" operator="atop"/></filter>${clips.join("")}</defs>`
                + `<g filter="url(#grain)">${out.join("")}</g></svg>\n`;
        },
    };
    return pencil;
}
