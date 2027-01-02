// Rough.js ( MIT, see LICENSE ): what the page uses of it.
export interface RoughOptions { roughness?: number; bowing?: number; stroke?: string; strokeWidth?: number; fill?: string; fillStyle?: "solid" | "hachure"; seed?: number }
declare const rough: { svg(svg: SVGSVGElement): { path(d: string, options?: RoughOptions): SVGGElement } };
export default rough;
