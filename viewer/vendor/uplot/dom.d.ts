import { dppxchange } from './strings.js';
export declare const win: (Window & typeof globalThis) | undefined;
export declare const doc: Document | undefined;
export declare let pxRatio: number;
export declare function addClass(el: Element, c: string | undefined): void;
export declare function remClass(el: Element, c: string | undefined): void;
export declare function setStylePx(el: HTMLElement, name: "left" | "top" | "width" | "height" | "marginLeft" | "marginTop" | "borderWidth", value: number): void;
/** `instanceof` is false for elements of another window's document (popouts); the node type isn't. */
export declare function isElement(v: unknown): v is HTMLElement;
/** Creates `<tag class=cls>` and inserts it into `targ` (before `refEl`, else last). */
export declare function placeTag<K extends keyof HTMLElementTagNameMap>(tag: K, cls?: string | undefined, targ?: HTMLElement | undefined, refEl?: Node | undefined): HTMLElementTagNameMap[K];
export declare function placeDiv(cls?: string | undefined, targ?: HTMLElement | undefined): HTMLDivElement;
/** Moves hover point `el` to (x, y) css px; hides it (OFF) while it's outside [0, xMax] × [0, yMax]. */
export declare function elPoint(el: HTMLElement, x: number, y: number, xMax: number, yMax: number): void;
/** Moves a crosshair line along its axis (the other coordinate is 0); hides it (OFF) while it's outside the plot. */
export declare function elTrans(el: HTMLElement, x: number, y: number, xMax: number, yMax: number): void;
export declare function elColor(el: HTMLElement, bg: string, border: string): void;
/** Sizes `el`; `centered` offsets it by half its size so its translate positions its center. */
export declare function elSize(el: HTMLElement, w: number, h: number, centered: boolean): void;
type DrawFn = () => void;
export declare function queueDraw(fn: DrawFn): void;
export declare function unqueueDraw(fn: DrawFn): void;
type ViewFn = (visible: boolean) => void;
interface ViewWatch {
    /**
     * Calls fn whenever el comes within the margin or leaves it (also when an ancestor's overflow clips it or
     * `display: none` hides it). Without IntersectionObserver it never calls.
     */
    on: (el: Element, fn: ViewFn) => void;
    off: (el: Element) => void;
}
/** In view or about to be: charts draw and follow the sync group. */
export declare const nearView: ViewWatch;
/** Anywhere around the viewport: a chart beyond it gives its bitmaps back. */
export declare const farView: ViewWatch;
declare global {
    interface WindowEventMap {
        /** uPlot: the device pixel ratio changed (browser zoom, moving to another screen). */
        [dppxchange]: CustomEvent;
    }
}
/** addEventListener, passive by default (`true` adds capture; pass options for anything else). */
export declare function on<K extends keyof WindowEventMap>(ev: K, el: Window, cb: (e: WindowEventMap[K]) => void, opts?: boolean | AddEventListenerOptions): void;
export declare function on<K extends keyof HTMLElementEventMap>(ev: K, el: HTMLElement, cb: (e: HTMLElementEventMap[K]) => void, opts?: boolean | AddEventListenerOptions): void;
export {};
