import type { uPlot } from './uPlot.js';
/** CSS color expression of each theme color, defaults included. */
export declare const themeCss: uPlot.Theme;
/** The style property of a chart's probe element each color resolves in (not `color`: that stays inherited). */
export declare const themeProps: Record<keyof uPlot.Theme, 'outlineColor' | 'borderTopColor' | 'borderRightColor' | 'borderBottomColor' | 'borderLeftColor' | 'backgroundColor'>;
/** Colors used while a chart isn't in a document (nothing to resolve against): the light theme. */
export declare const themeFallback: uPlot.Theme;
/** Calls fn (on the next frame) whenever the page theme may have changed. */
export declare function onThemeChange(fn: () => void): void;
export declare function offThemeChange(fn: () => void): void;
