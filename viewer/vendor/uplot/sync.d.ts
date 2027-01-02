/** Anything that receives sync events (a uPlot instance). */
export interface SyncablePlot {
    /**
     * Receives an event: `mousemove` - cursor (x, y) in the sender's css px over its plot of size (w, h) and its hovered
     * index i; `dblclick` - scale reset; `xrange` - the sender's x range [x, y] after a pan / zoom gesture (charts with
     * `cursor.sync.x`); `setSeries` - series i (undefined: all) with `opts` { show, focus }.
     */
    pub(type: string, client: SyncablePlot, x: number, y: number, w: number, h: number, i: number | undefined, opts?: object): void;
}
export interface SyncGroup {
    key: string | undefined;
    plots: SyncablePlot[];
    sub: (plot: SyncablePlot) => void;
    unsub: (plot: SyncablePlot) => void;
    /** Relays an event from `self` to every other plot in the group. */
    pub: (type: string, self: SyncablePlot, x: number, y: number, w: number, h: number, i: number | undefined, opts?: object) => void;
}
/** The group for `key`, created on first use; an undefined key gets a private, unregistered group. */
export declare function _sync(key: string | undefined): SyncGroup;
