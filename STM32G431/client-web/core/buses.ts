// I2C and SPI off the logic lines: a number a sample, a line a bit. The page and the command line stand on this.

export interface I2cMessage {
    at: number; address: number; read: boolean; data: number[]; nak: boolean[]; restart: boolean; stopped: boolean;
    /** The samples each byte took, its acknowledge bit with it; the address byte first. */
    places: [number, number][];
    /** The sample of the stop condition. */
    end?: number;
}

export const bit = (logic: ArrayLike<number>, i: number, line: number): number => logic[i] >> line & 1;
export const hex = (b: number, digits = 2): string => b.toString(16).toUpperCase().padStart(digits, "0");

/** `at` - the sample of the start condition. The address byte is not part of data. */
export function i2c(logic: ArrayLike<number>, scl: number, sda: number): I2cMessage[] {
    const out: I2cMessage[] = [];
    let c = bit(logic, 0, scl), d = bit(logic, 0, sda), bits = 0, byte = 0, from = 0;
    let open: { at: number; bytes: number[]; nak: boolean[]; restart: boolean; places: [number, number][] } | undefined;
    const close = (end: number | undefined) => {
        if (open?.bytes.length) {
            const [first, ...data] = open.bytes;
            out.push({ at: open.at, address: first >> 1, read: (first & 1) === 1, data, nak: open.nak, restart: open.restart, stopped: end !== undefined, places: open.places, end });
        }
        open = undefined;
    };
    for (let i = 1; i < logic.length; i++) {
        const cc = bit(logic, i, scl), dd = bit(logic, i, sda);
        if (c && cc && d !== dd) {          // SDA moves while SCL is high: a start or a stop
            if (!dd) {
                const restart = open !== undefined;
                close(undefined);
                open = { at: i, bytes: [], nak: [], restart, places: [] };
                bits = byte = 0;
            } else close(i);
        } else if (!c && cc && open) {      // SCL rises: a bit
            if (bits === 8) { open.bytes.push(byte); open.nak.push(dd === 1); open.places.push([from, i]); bits = byte = 0; }
            else { if (!bits) from = i; byte = byte << 1 | dd; bits++; }
        }
        c = cc; d = dd;
    }
    close(undefined);
    return out;
}

/** "3C W 00 AF", "!" marks a byte that was not acknowledged ( the address one included ). */
export function i2cText(m: I2cMessage): string {
    return `${hex(m.address)}${m.nak[0] ? "!" : ""} ${m.read ? "R" : "W"}` + m.data.map((b, i) => " " + hex(b) + (m.nak[i + 1] && !(m.read && i === m.data.length - 1) ? "!" : "")).join("") + (m.stopped ? "" : " …no stop");
}

export interface SpiOptions { clk: number; mosi?: number; miso?: number; cs?: number; mode?: number; lsbFirst?: boolean }
export interface SpiTransfer { at: number; mosi: number[]; miso: number[]; places: [number, number][] }

/**
 * Words of 8 bits, the high one first unless lsbFirst. mode: CPOL * 2 + CPHA; not given: CPOL from the level the clock
 * rests at, CPHA 0. A transfer ends when CS rises, or without CS when the clock rests four times its own period.
 */
export function spi(logic: ArrayLike<number>, o: SpiOptions): { mode: number; transfers: SpiTransfer[] } {
    let ones = 0;
    for (let i = 0; i < logic.length; i++) ones += bit(logic, i, o.clk);
    const mode = o.mode ?? (ones > logic.length / 2 ? 2 : 0), cpol = mode >> 1, cpha = mode & 1;
    const sampleTo = cpol ^ cpha ? 0 : 1;   // the level the clock turns to at the sampling edge
    const at: number[] = [];
    for (let i = 1; i < logic.length; i++) if (bit(logic, i, o.clk) !== bit(logic, i - 1, o.clk) && bit(logic, i, o.clk) === sampleTo) at.push(i);
    const gaps = at.slice(1).map((x, i) => x - at[i]).sort((a, b) => a - b), pause = gaps.length ? gaps[gaps.length >> 1] * 4 : Infinity;
    const transfers: SpiTransfer[] = [];
    let now: SpiTransfer | undefined, a = 0, b = 0, bits = 0, prev = -1, from = 0;
    for (const i of at) {
        if (o.cs !== undefined && bit(logic, i, o.cs)) continue;
        let fresh = !now || o.cs === undefined && i - prev > pause;
        if (!fresh && o.cs !== undefined) for (let k = prev; k < i; k++) if (bit(logic, k, o.cs)) { fresh = true; break; }
        if (fresh) { transfers.push(now = { at: i, mosi: [], miso: [], places: [] }); a = b = bits = 0; }
        if (!bits) from = i;
        const x = o.mosi === undefined ? 0 : bit(logic, i, o.mosi), y = o.miso === undefined ? 0 : bit(logic, i, o.miso);
        if (o.lsbFirst) { a |= x << bits; b |= y << bits; } else { a = a << 1 | x; b = b << 1 | y; }
        if (++bits === 8) {
            if (o.mosi !== undefined) now!.mosi.push(a);
            if (o.miso !== undefined) now!.miso.push(b);
            now!.places.push([from, i]);
            a = b = bits = 0;
        }
        prev = i;
    }
    return { mode, transfers: transfers.filter(t => t.mosi.length || t.miso.length) };
}

export const spiText = (t: SpiTransfer): string =>
    [t.mosi.length ? "mosi " + t.mosi.map(hex2).join(" ") : "", t.miso.length ? "miso " + t.miso.map(hex2).join(" ") : ""].filter(Boolean).join(" | ");
const hex2 = (b: number) => hex(b);
