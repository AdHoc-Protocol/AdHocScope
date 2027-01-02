// The magnifier of a phone, for eyes that miss small print: a look, never a setting - nothing of the instrument changes.
//
// A double tap where nothing is pressed magnifies the page there and keeps it so: a drag moves around, a tap returns.
// Not on the traces of the screen: a double tap there opens a zoom window ( zoom.ts ); a held finger magnifies there too,
// except the second press of a double tap, which may be held before it is dragged to select what the window shows.
// A finger held anywhere, keys included, magnifies while it is down and returns as it lifts.
// While magnified a second finger changes the strength. A mouse is left alone: a computer has a zoom of its own.

const POWER = 2.5, LEAST = 1.5, MOST = 6;
const HOLD_MS = 450, TAP_MS = 300, BETWEEN_MS = 350, STILL = 10;

/** A finger held here turns, repeats, confirms or seeks: it is not asking for a look. */
const NO_HOLD = ".dial, .key.hold, .overview, .zoom-window, .zoom-tag, .zone-pad.drawing, input, select, textarea, dialog";
/** A tap here does something already: two of them are two taps. */
const NO_DOUBLE = "button, input, select, textarea, summary, label, a, .dial, .layer, .mark, .cursor, .overview, .zoom-window, .zoom-tag, .stream, .spectrum, .hint, dialog";

interface Point { x: number; y: number }
interface Finger extends Point { x0: number; y0: number; at: number; moved: boolean; alone: boolean; target: Element }

/** `spot` hears where on the page, as laid out, the eye is: undefined when the look is over. */
export function loupe(page: HTMLElement, spot: (at: Point | undefined) => void): void {
    const fingers = new Map<number, Finger>();
    let mode: "off" | "held" | "kept" = "off";
    let k = 1, tx = 0, ty = 0;
    let first: number | undefined; // the finger a held look follows
    let anchor: Point = { x: 0, y: 0 }; // where on the glass a kept look is read
    let pinch: { apart: number; k: number } | undefined;
    let timer: number | undefined;
    let tapped: { at: number; x: number; y: number } | undefined;
    let onTraces: { at: number; x: number; y: number } | undefined; // the last tap there, for screen.ts counts them
    let ended = -1e9;

    const draw = (smooth: boolean) => {
        page.style.transition = smooth ? "transform .12s ease-out" : "";
        page.style.transformOrigin = "0 0";
        page.style.transform = mode === "off" ? "" : `translate(${tx}px, ${ty}px) scale(${k})`;
    };
    /** A held look shows what is under the finger above it - below it near the top - so the finger hides nothing. */
    const follow = (f: Point, smooth: boolean) => {
        const shown = f.y + Math.min(90, Math.max(-90, (160 - f.y) * 1.5));
        tx = f.x * (1 - k);
        ty = shown - k * f.y;
        draw(smooth);
        spot({ x: f.x, y: f.y });
    };
    /** A kept look covers the glass whole. */
    const settle = (smooth: boolean) => {
        const root = document.documentElement;
        tx = Math.min(0, Math.max(root.clientWidth * (1 - k), tx));
        ty = Math.min(0, Math.max(root.clientHeight * (1 - k), ty));
        draw(smooth);
        spot({ x: (anchor.x - tx) / k, y: (anchor.y - ty) / k });
    };
    const leave = () => {
        mode = "off";
        first = undefined;
        pinch = undefined;
        ended = performance.now();
        draw(true);
        spot(undefined);
    };
    const eat = (e: Event) => { e.preventDefault(); e.stopPropagation(); };
    const unhold = () => { clearTimeout(timer); timer = undefined; };
    /** Whatever was following this finger lets it go. */
    const drop = (id: number, target: Element) => target.dispatchEvent(new PointerEvent("pointercancel", { pointerId: id, pointerType: "touch", bubbles: true }));
    const spread = () => { const [a, b] = [...fingers.values()]; return Math.max(30, Math.hypot(a.x - b.x, a.y - b.y)); };

    const down = (e: PointerEvent) => {
        if (!e.isTrusted || e.pointerType === "mouse") return;
        const target = e.target as Element;
        const alone = fingers.size === 0;
        fingers.set(e.pointerId, { x: e.clientX, y: e.clientY, x0: e.clientX, y0: e.clientY, at: e.timeStamp, moved: false, alone, target });
        if (mode !== "off") {
            eat(e);
            if (fingers.size === 2) {
                pinch = { apart: spread(), k };
                for (const f of fingers.values()) f.alone = false;
            }
            return;
        }
        unhold();
        if (!alone) { tapped = undefined; for (const f of fingers.values()) f.alone = false; return; } // two fingers on the screen: its own zoom
        if (target.closest(NO_HOLD)) return;
        if (target.closest(".layer") && onTraces && e.timeStamp - onTraces.at < 450 && Math.hypot(e.clientX - onTraces.x, e.clientY - onTraces.y) < 40) return;
        const id = e.pointerId;
        timer = window.setTimeout(() => {
            const f = fingers.get(id);
            if (!f || f.moved) return;
            drop(id, f.target);
            mode = "held";
            first = id;
            k = POWER;
            tapped = undefined;
            navigator.vibrate?.(15);
            follow(f, true);
        }, HOLD_MS);
    };

    const move = (e: PointerEvent) => {
        const f = e.isTrusted ? fingers.get(e.pointerId) : undefined;
        if (!f) return;
        const dx = e.clientX - f.x, dy = e.clientY - f.y;
        f.x = e.clientX;
        f.y = e.clientY;
        if (Math.hypot(f.x - f.x0, f.y - f.y0) > STILL) { f.moved = true; if (mode === "off") unhold(); }
        if (mode === "off") return;
        eat(e);
        if (pinch && fingers.size === 2) {
            const was = k;
            k = Math.min(MOST, Math.max(LEAST, pinch.k * spread() / pinch.apart));
            if (mode === "kept") {
                const [a, b] = [...fingers.values()], x = (a.x + b.x) / 2, y = (a.y + b.y) / 2;
                tx = x - (x - tx) * k / was; // what is between the fingers stays there
                ty = y - (y - ty) * k / was;
                settle(false);
            } else {
                const held = fingers.get(first!);
                if (held) follow(held, false);
            }
        } else if (mode === "held") {
            if (e.pointerId === first) follow(f, false);
        } else if (f.moved) {
            tx += dx;
            ty += dy;
            settle(false);
        }
    };

    const up = (e: PointerEvent) => {
        const f = e.isTrusted ? fingers.get(e.pointerId) : undefined;
        if (!f) return;
        unhold();
        fingers.delete(e.pointerId);
        if (fingers.size < 2) pinch = undefined;
        const tap = e.type === "pointerup" && f.alone && !f.moved && e.timeStamp - f.at < TAP_MS;
        onTraces = e.type === "pointerup" && f.alone && !f.moved && e.timeStamp - f.at < 400 && f.target.closest(".layer") ? { at: e.timeStamp, x: f.x, y: f.y } : undefined;
        if (mode === "held") {
            eat(e);
            if (e.pointerId === first) leave();
        } else if (mode === "kept") {
            eat(e);
            if (tap) leave();
        } else if (tap && !f.target.closest(NO_DOUBLE)) {
            const again = tapped && e.timeStamp - tapped.at < BETWEEN_MS && Math.hypot(f.x - tapped.x, f.y - tapped.y) < 40;
            if (!again) { tapped = { at: e.timeStamp, x: f.x, y: f.y }; return; }
            tapped = undefined;
            eat(e);
            drop(e.pointerId, f.target);
            mode = "kept";
            k = POWER;
            anchor = { x: f.x, y: f.y };
            tx = f.x * (1 - k);
            ty = f.y * (1 - k);
            ended = performance.now(); // the click of this tap presses nothing
            settle(true);
        } else tapped = undefined;
    };

    const at = { capture: true } as const;
    addEventListener("pointerdown", down, at);
    addEventListener("pointermove", move, at);
    addEventListener("pointerup", up, at);
    addEventListener("pointercancel", up, at);
    // a look presses nothing: neither while it lasts nor by the click its last touch would make
    addEventListener("click", e => { if (e.isTrusted && (mode !== "off" || performance.now() - ended < 400)) eat(e); }, at);
    addEventListener("contextmenu", e => { if (fingers.size || mode !== "off") eat(e); }, at);
    addEventListener("touchmove", e => { if (mode !== "off") eat(e); }, { capture: true, passive: false });
    addEventListener("keydown", e => { if (e.key === "Escape" && mode !== "off") { eat(e); leave(); } }, at);
    addEventListener("blur", () => { unhold(); fingers.clear(); if (mode !== "off") leave(); });
}
