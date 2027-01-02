export type RingColumn = {
    [i: number]: number;
    readonly length: number;
};
/**
 * Columns of a ring buffer that a decoder writes row by row and a chart reads in place - the way to stream:
 * `u.setData( [ ring.x, col ], { ring, fit: false } )`. The chart takes `head` and `count` from the ring, and only the
 * rows appended or prepended since its last call count as new. After writing into a row that is already published, call
 * `changed()`.
 *
 * Live rows go to the newest end: fill slot `next` (at once or field by field as they are decoded),
 * then `append( x )` publishes it. A history block, sent oldest first, goes in front of the oldest
 * row: `reserve( n )`, fill slot `at( i )` for each item, then `prepend()`. A slot of -1 (the item
 * has no room) takes writes to a typed array and drops them. History never displaces newer rows.
 *
 * A ring holds `capacity - 1` rows: the spare slot is what `next` hands out.
 */
export declare class Ring {
    #private;
    head: number;
    count: number;
    /** Rows ever appended and prepended: a chart reads from them which rows are new since it last looked. */
    appended: number;
    prepended: number;
    /** Rises when published rows may differ from what a chart has seen (see `changed`). */
    revision: number;
    readonly capacity: number;
    readonly mask: number;
    readonly x: Float64Array;
    constructor(capacity: number);
    /** A new column of `capacity` slots that moves with the rows. */
    column<T extends RingColumn>(type: new (length: number) => T): T;
    /** The slot the next `append` publishes: free until then. */
    get next(): number;
    /** Publishes the slot `next` as the newest row and returns it. A full ring gives up its oldest row. */
    append(x: number): number;
    /** Starts a history block of `items` rows; a block not yet published is dropped. */
    reserve(items: number): void;
    /** The slot of history item `i` (0 = oldest), -1 when there is no room for it. */
    at(i: number): number;
    /**
     * Publishes the history block and returns how many rows it added. A row stays only if it is older
     * than every row already held and not newer than the block's next one, so an overlap with the live
     * end or a stray placeholder ( x <= 0 ) never breaks the order.
     */
    prepend(): number;
    /** Published rows were rewritten in place: charts read the whole window again. */
    changed(): void;
    clear(): void;
}
