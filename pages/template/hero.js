// The screen behind the title: channel 1 a sine wave, channel 2 a serial line that sends "AdHoc" at 9600 8N1, decoded
// under it. The pointer is a time cursor.
(() => {
    const canvas = document.getElementById("scope"), ctx = canvas.getContext("2d");
    const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const TEXT = "AdHoc", Y = "#ffd21f", C = "#34c8ff", GRID = "#1a2230", SOFT = "#8692a4", O = "#ff9d4a";

    // the bits of the line: idle high, then for each character a start bit 0, eight data bits from the lowest, a stop bit 1
    const bits = [1, 1, 1], marks = [];
    for (const ch of TEXT) {
        const start = bits.length;
        bits.push(0);
        for (let i = 0; i < 8; i++) bits.push((ch.charCodeAt(0) >> i) & 1);
        bits.push(1);
        marks.push({ ch, start, end: bits.length });
        bits.push(1);
    }
    bits.push(1, 1, 1);
    const BIT_US = 1e6 / 9600, SPAN_US = bits.length * BIT_US;

    let w = 0, h = 0, cursor = null;
    const size = () => {
        const r = devicePixelRatio || 1;
        w = canvas.clientWidth; h = canvas.clientHeight;
        canvas.width = w * r; canvas.height = h * r;
        ctx.setTransform(r, 0, 0, r, 0, 0);
        ctx.fillStyle = "#05070a"; ctx.fillRect(0, 0, w, h);
    };

    const text = (s, x, y, color, font = "12px ui-monospace, Consolas, monospace", align = "left") => {
        ctx.fillStyle = color; ctx.font = font; ctx.textAlign = align; ctx.textBaseline = "middle";
        ctx.fillText(s, x, y);
    };

    const readout = (x, y, color, label, value) => {
        ctx.fillStyle = "#0c1017"; ctx.strokeStyle = color; ctx.lineWidth = 1;
        ctx.beginPath(); ctx.roundRect(x, y, 150, 26, 7); ctx.fill(); ctx.stroke();
        ctx.fillStyle = color; ctx.beginPath(); ctx.roundRect(x, y, 30, 26, [7, 0, 0, 7]); ctx.fill();
        text(label, x + 15, y + 13, "#05070a", "700 12px ui-monospace, Consolas, monospace", "center");
        text(value, x + 40, y + 13, "#e9edf3");
    };

    const draw = time => {
        // the phosphor keeps the last frames: each frame fades the screen instead of clearing it
        ctx.fillStyle = still ? "#05070a" : "rgba(5,7,10,0.42)";
        ctx.fillRect(0, 0, w, h);

        const narrow = w < 640;
        const left = narrow ? 14 : Math.max(20, (w - 1200) / 2), right = w - left;
        const sineY = narrow ? h - 132 : h - 140, sineA = narrow ? 18 : 26;
        const lineHigh = narrow ? h - 90 : h - 100, lineLow = lineHigh + (narrow ? 30 : 30);
        const x = us => left + (right - left) * us / SPAN_US;

        // the graticule: a division is exactly 500 µs across and 1 V of channel 1 up, from the trigger
        const div = Math.max(30, x(500) - x(0));
        ctx.strokeStyle = GRID; ctx.lineWidth = 1; ctx.beginPath();
        for (let gx = x(3 * BIT_US) % div; gx < w; gx += div) { ctx.moveTo(gx + .5, 0); ctx.lineTo(gx + .5, h); }
        for (let gy = sineY % div; gy < h; gy += div) { ctx.moveTo(0, gy + .5); ctx.lineTo(w, gy + .5); }
        ctx.stroke();

        // channel 1: the trigger holds it still; a little noise makes it alive
        const noise = still ? 0 : 1.2, drift = still ? 0 : time / 900;
        const sine = px => {
            const t = (px - x(3 * BIT_US)) / (right - left) * SPAN_US;
            return sineY - sineA * (Math.sin(t / 1000 * 2 * Math.PI) + 0.04 * Math.sin(t / 1000 * 6 * Math.PI + drift));
        };
        ctx.lineJoin = "round";
        for (const [width, alpha] of [[7, .12], [2, 1]]) {
            ctx.globalAlpha = alpha; ctx.strokeStyle = Y; ctx.lineWidth = width; ctx.beginPath();
            for (let px = 0; px <= w; px += 2) {
                const y = sine(px) + (Math.random() - .5) * noise * 2;
                px ? ctx.lineTo(px, y) : ctx.moveTo(px, y);
            }
            ctx.stroke();
        }

        // channel 2
        for (const [width, alpha] of [[7, .12], [2, 1]]) {
            ctx.globalAlpha = alpha; ctx.strokeStyle = C; ctx.lineWidth = width; ctx.beginPath();
            ctx.moveTo(0, lineHigh);
            bits.forEach((bit, i) => {
                const y = (bit ? lineHigh : lineLow) + (Math.random() - .5) * noise;
                ctx.lineTo(x(i * BIT_US), y); ctx.lineTo(x((i + 1) * BIT_US), y);
            });
            ctx.lineTo(w, lineHigh); ctx.stroke();
        }
        ctx.globalAlpha = 1;

        // the decoder: one box for each character
        const boxY = lineLow + 8;
        for (const m of marks) {
            const a = x(m.start * BIT_US), b = x(m.end * BIT_US);
            ctx.fillStyle = "#1d1330"; ctx.strokeStyle = "#8d63c9"; ctx.lineWidth = 1;
            ctx.beginPath(); ctx.roundRect(a, boxY, b - a, 22, 5); ctx.fill(); ctx.stroke();
            text(narrow ? m.ch : "0x" + m.ch.charCodeAt(0).toString(16).toUpperCase() + "  '" + m.ch + "'",
                (a + b) / 2, boxY + 11, "#e7d5ff", "12px ui-monospace, Consolas, monospace", "center");
        }

        // the trigger marker on the start bit of the first character
        const tx = x(marks[0].start * BIT_US);
        ctx.fillStyle = O; ctx.beginPath(); ctx.moveTo(tx - 7, lineHigh - 22); ctx.lineTo(tx + 7, lineHigh - 22);
        ctx.lineTo(tx, lineHigh - 10); ctx.fill();
        text("T", tx, lineHigh - 30, O, "700 11px ui-monospace, Consolas, monospace", "center");

        if (!narrow) {
            readout(left, h - 34, Y, "1", "1 V/div  1 kHz");
            readout(left + 164, h - 34, C, "2", "UART 9600 8N1");
            readout(left + 328, h - 34, "#e9edf3", "H", "500 µs/div");
            text("● Trig'd", right, h - 21, "#3ddc84", "600 13px ui-monospace, Consolas, monospace", "right");
        }

        // the pointer: a time cursor, with the time from the trigger and the voltage of channel 1
        if (cursor !== null) {
            ctx.strokeStyle = "#e9edf3"; ctx.globalAlpha = .55; ctx.setLineDash([4, 4]); ctx.lineWidth = 1;
            ctx.beginPath(); ctx.moveTo(cursor + .5, 0); ctx.lineTo(cursor + .5, h - 40); ctx.stroke();
            ctx.setLineDash([]); ctx.globalAlpha = 1;
            const us = (cursor - tx) / (right - left) * SPAN_US, v = (sineY - sine(cursor)) / div;
            const label = "Δt " + (us / 1000).toFixed(3) + " ms   CH1 " + v.toFixed(2) + " V";
            const lx = Math.min(cursor + 10, w - 220);
            ctx.fillStyle = "#0c1017"; ctx.fillRect(lx - 4, sineY - sineA - 34, 210, 22);
            text(label, lx + 2, sineY - sineA - 23, SOFT);
        }
    };

    canvas.addEventListener("pointermove", e => { cursor = e.clientX - canvas.getBoundingClientRect().left; if (still) draw(0); });
    canvas.addEventListener("pointerleave", () => { cursor = null; if (still) draw(0); });

    // drawn only while it is on the screen, and about 30 times a second
    let visible = true, last = 0;
    new IntersectionObserver(e => { visible = e[0].isIntersecting; }).observe(canvas);
    const frame = time => {
        if (visible && time - last > 30) { last = time; draw(time); }
        requestAnimationFrame(frame);
    };
    new ResizeObserver(() => { size(); draw(0); }).observe(canvas);
    if (!still) requestAnimationFrame(frame);
})();
