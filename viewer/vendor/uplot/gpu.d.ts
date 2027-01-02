/**
 * For a chart that would draw through WebGPU now: asks for the device on the first one; `repaint` runs when it arrives
 * and when it's lost. The request waits for the frame on screen: starting WebGPU holds up canvas work for ~100 ms,
 * which would else be the page's first charts.
 */
export declare function gpuWatch(repaint: () => void): void;
export declare function gpuUnwatch(repaint: () => void): void;
/** Whether charts too small to gain from it are drawn this way too (tests). */
export declare let gpuSmallToo: boolean;
export declare function gpuReady(): boolean;
/** Whether no chart can be drawn this way: switched off, or the browser has no WebGPU on a graphics processor. */
export declare function gpuOff(): boolean;
/** Bench hook: false draws every chart by canvas 2D (pixel checks read the chart's canvas), 'all' small ones too. */
export declare function setGpu(use: boolean | 'all'): void;
/** 0..1 components of a `#rrggbb` color. */
export declare function rgbOf(hex: string): Float32Array;
/** The lines of one chart, on a canvas over its own. */
export declare class LineLayer {
    readonly can: HTMLCanvasElement;
    private context;
    private device;
    private samples;
    private pass;
    private target;
    private draws;
    private count;
    private dirty;
    constructor(after: HTMLElement);
    /** Starts the chart's next frame, `width` × `height` device px; false when the canvas can't take one. */
    open(width: number, height: number): boolean;
    /**
     * Takes a polyline of `len / 2` canvas px points, `rgb` in 0..1, `width` px wide and shifted by `shift`; returns its
     * slot for clip(), which draws it.
     */
    line(v: Float32Array, len: number, rgb: Float32Array, width: number, shift: number): number;
    private first;
    private segs;
    /** Draws the last line() within a canvas px box; several boxes draw it in pieces (breaks at gaps). */
    clip(slot: number, left: number, top: number, right: number, bottom: number): void;
    /** (called for each opened layer when the frame is submitted) */
    encode(encoder: GPUCommandEncoder, pipeline: GPURenderPipeline, buffer: GPUBuffer, group: GPUBindGroup): void;
    private drop;
    /** Hides the canvas and releases its bitmaps; open() allocates them again. */
    hide(): void;
}
