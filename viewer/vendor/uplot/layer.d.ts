export declare class Layer {
    readonly box: HTMLElement;
    readonly can: HTMLCanvasElement;
    readonly ctx: CanvasRenderingContext2D;
    constructor(parent: HTMLElement, before: HTMLElement);
    /**
     * Shows the box at canvas px `left, top, width, height`, and clears its canvas, `drawn` px wide; drawing then
     * takes chart coordinates.
     */
    open(left: number, top: number, width: number, height: number, drawn: number, pxRatio: number): CanvasRenderingContext2D;
    /** Shifts what was drawn `x` css px to the left. */
    slide(x: number): void;
    /** Hides the box and releases the bitmap; open() allocates it again. */
    hide(): void;
}
