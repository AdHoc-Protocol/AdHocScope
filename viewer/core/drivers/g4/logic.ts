// The packs of the digital stream ( Logic ) back into the states of the port, one for each instant. No imports: the
// check runs it without the protocol.

export const LOGIC_PACKED = 0, LOGIC_EDGES = 1;

/** Writes `instants` states into out[0 ..]: bit n is PBn, the lines of `mask` mean something. `first` - the lines at the
    first instant, `edges` - the records of Edges, `order` - of the exp-Golomb codes of their gaps.
    firmware/src/logic_enc.c makes them. */
export function decodeLogic(code: number, instants: number, first: number, edges: number, order: number, data: Uint8Array,
    mask: number, out: Uint16Array): void {
    const pins: number[] = [];
    for (let m = mask; m; m &= m - 1) pins.push(31 - Math.clz32(m & -m));
    const lines = pins.length;
    let at = 0, acc = 0, fill = 0;
    const read = (bits: number): number => {            // up to 24 bits, the lowest first
        while (fill < bits) { acc |= data[at++] << fill; fill += 8; }
        const v = acc & ((1 << bits) - 1);
        acc >>>= bits;
        fill -= bits;
        return v;
    };
    if (code === LOGIC_PACKED) {
        const low = (mask & mask + 1) === 0;            // the lines are PB0 .. PBk: their bits are the states
        for (let i = 0; i < instants; i++) {
            const v = read(lines);
            if (low) { out[i] = v; continue; }
            let state = 0;
            for (let k = 0; k < lines; k++) state |= (v >>> k & 1) << pins[k];
            out[i] = state;
        }
        return;
    }
    const lineBits = lines > 1 ? 32 - Math.clz32(lines - 1) : 0;
    let state = first & mask, from = 0;
    for (let e = 0; e < edges; e++) {
        const line = read(lineBits);
        let size = 0;
        while (!read(1) && size < 16) size++;           // zeros up to a one: the size of the gap
        const gap = ((1 << size | read(size)) - 1) * (1 << order) + read(order);
        if (gap) {
            out.fill(state, from, from + gap);
            from += gap;
        }
        state ^= 1 << pins[line];
    }
    out.fill(state, from, instants);
}
