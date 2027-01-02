// A panel of controls that can be put away: the screen takes its place. A tab on the border of the screen brings it
// back, and so do a swipe, the key P and a badge of the page. Chosen once, it stays so.
// Of no page in particular and of no other file but panel.css. The page: marks what is its panel with the class
// "stowable", puts `handle` into the body after <main>, names the two states in its own language, says in its own
// style which columns its grid has while body.stowed, and calls `press` for a badge that stands for a card of the panel.

/** Where a page keeps whether the panel is put away; without one of its own, the storage of the browser. */
export interface Memory { read(): boolean; keep(away: boolean): void }
const STORED: Memory = {
    read: () => { try { return localStorage.getItem("panel.stowed") === "1"; } catch { return false; /* storage may be closed */ } },
    keep: away => { try { localStorage.setItem("panel.stowed", away ? "1" : "0"); } catch { /* storage may be closed */ } },
};
const SLIDE_MS = 200; // no shorter than the transitions of panel.css
const EDGE = 40;      // px from the right edge, where a finger pulls the panel out
const FAR = 36;       // px, a swipe is at least so long
const WORKS = "button, input, select, textarea, label, summary, canvas, dialog, [role=slider], .knob, .slide, .mark, .cursor"; // what a finger is for
const TYPES = "input, select, textarea, dialog"; // where a key is a letter

export class Panel {
    readonly handle = document.createElement("button");
    private readonly show: string;
    private readonly hide: string;
    private readonly memory: Memory;
    private away = false;
    private sliding = 0;
    private swiped = -1e9;
    private from: { id: number; x: number; y: number; upwards: boolean } | undefined;

    /** `show`, `hide`: what the tab does, in the words of the page. */
    constructor(show: string, hide: string, memory = STORED) {
        this.show = show;
        this.hide = hide;
        this.memory = memory;
        this.away = memory.read();
        this.handle.type = "button";
        this.handle.className = "stow-handle";
        this.handle.append(chevron());
        this.handle.onclick = () => { if (performance.now() - this.swiped > 400) this.toggle(); }; // a swipe is not a click too
        // capture at the document: a screen may keep its pointer events to itself, and a magnifier which listens at the
        // window takes them away before they come here
        document.addEventListener("pointerdown", e => this.down(e), { capture: true });
        document.addEventListener("pointermove", e => this.move(e), { capture: true });
        for (const end of ["pointerup", "pointercancel"] as const)
            document.addEventListener(end, e => { if (e.pointerId === this.from?.id) this.from = undefined; }, { capture: true });
        document.addEventListener("keydown", e => {
            if (e.code !== "KeyP" || e.ctrlKey || e.metaKey || e.altKey || e.repeat || (e.target as Element).closest?.(TYPES)) return; // by its place: any keyboard layout
            e.preventDefault();
            this.toggle();
        });
        this.dress();
    }

    get stowed(): boolean { return this.away; }

    toggle(): void { this.set(!this.away); }

    /** A badge under the screen, or what else stands for a card of the panel: puts the panel away if that card is on the
     *  screen, else brings the panel out with it. `open` brings the card up. */
    press(card: Element | null | undefined, open: () => void): void {
        if (!this.away && card?.getClientRects().length) this.set(true); // no rects: another card is up, or none
        else {
            this.set(false);
            open();
        }
    }

    set(away: boolean): void {
        if (away === this.away) return;
        this.away = away;
        // the transitions are on only while it slides: what else changes the layout does it at once
        document.body.classList.add("stow-sliding");
        clearTimeout(this.sliding);
        this.sliding = window.setTimeout(() => document.body.classList.remove("stow-sliding"), SLIDE_MS);
        this.dress();
        this.memory.keep(away);
    }

    private dress(): void {
        document.body.classList.toggle("stowed", this.away);
        const name = `${this.away ? this.show : this.hide} (P)`;
        this.handle.title = name;
        this.handle.setAttribute("aria-label", name);
        this.handle.setAttribute("aria-expanded", String(!this.away));
    }

    private down(e: PointerEvent): void {
        this.from = undefined;
        if (e.pointerType === "mouse" || !e.isPrimary || !this.handle.getClientRects().length) return; // no tab, no panel to move
        const target = e.target as Element;
        // where the panel is under the screen, not beside it, the finger goes up and down: panel.css says which
        const upwards = getComputedStyle(this.handle).getPropertyValue("--way").trim() === "y";
        let takes = this.handle.contains(target);
        if (!takes && !upwards) {
            if (!this.away) takes = !!target.closest(".stowable") && !target.closest(WORKS); // pushed back by what is free of it
            else if (e.clientX > innerWidth - EDGE && !target.closest(WORKS)) {
                takes = true;
                e.stopPropagation(); // the screen under the finger must not move the trace meanwhile
            }
        }
        if (takes) this.from = { id: e.pointerId, x: e.clientX, y: e.clientY, upwards };
    }

    private move(e: PointerEvent): void {
        const from = this.from;
        if (!from || e.pointerId !== from.id) return;
        const dx = e.clientX - from.x, dy = e.clientY - from.y;
        const along = from.upwards ? dy : dx, across = from.upwards ? dx : dy;
        if (Math.abs(along) < FAR || Math.abs(along) < 1.5 * Math.abs(across)) return;
        this.from = undefined;
        if ((along < 0) !== this.away) return; // towards the edge puts it away, from the edge brings it back
        this.swiped = performance.now();
        this.toggle();
    }
}

/** The arrow of the tab: to where the panel goes; panel.css turns it. */
function chevron(): SVGSVGElement {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("aria-hidden", "true");
    const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
    path.setAttribute("d", "M9 5l7 7-7 7");
    svg.append(path);
    return svg;
}
