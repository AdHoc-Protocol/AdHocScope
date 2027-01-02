// What every driver does alike: the events, the greeting that names the link, and a send queue that keeps the latest
// wish of each kind while the connection has no room. The packs of a link follow one another with nothing around them
// ( no AdHoc framing, docs/framing.md ): bytes that do not parse drop the line, and the page dials it again.

import type AdHoc from "../../common/typescript/protocol/Viewer/lib/AdHoc";
import { port as named } from "../../common/typescript/core/port.ts";
import type { Events, Line, Port } from "./device.ts";

/** A generated connection of a link, as far as this is concerned. */
export interface Conn {
    readonly id: number;
    External(external: AdHoc.Connection.External): void;
    readonly receiver: unknown;
    readonly transmitter: unknown;
}

/** Arrays filled again instead of made anew, three of each in turn: the one on the screen and the one that waits are
    never written over. keep() holds the last filled. */
export class Rooms {
    private readonly held: Float32Array[][] = [[], [], []];
    private last = 0;
    private kept = -1;
    /** The next frame begins. */
    next(): void {
        let n = (this.last + 1) % 3;
        if (n === this.kept) n = (n + 1) % 3;
        this.last = n;
    }
    of(slot: number, length: number): Float32Array {
        let a = this.held[this.last][slot];
        if (!a || a.buffer.byteLength < length * 4) a = this.held[this.last][slot] = new Float32Array(length);
        return a.length === length ? a : new Float32Array(a.buffer, 0, length);
    }
    keep(): void { this.kept = this.last; }
}

/** The bytes of a file a pack carries, for the field of the pack that sends it. */
export function bytesSrc(data: Uint8Array, progress?: (share: number) => void): AdHoc.BytesSrc {
    let at = 0;
    return {
        size: () => data.length,
        isOpen: true,
        close() { },
        read(dst: DataView, byte: number, bytes: number): number {
            if (at >= data.length) return -1;
            const n = Math.min(bytes, data.length - at);
            new Uint8Array(dst.buffer, dst.byteOffset + byte, n).set(data.subarray(at, at + n));
            at += n;
            progress?.(at / data.length);
            return n;
        },
    };
}

/** Takes the bytes of a file field of a pack as they come. */
export class FileIn implements AdHoc.BytesDst {
    private readonly parts: Uint8Array[] = [];
    private size = 0;
    readonly isOpen = true;
    write(src: DataView, byte: number, bytes: number): number {
        this.parts.push(new Uint8Array(src.buffer, src.byteOffset + byte, bytes).slice());
        this.size += bytes;
        return bytes;
    }
    close(): void { }
    get bytes(): Uint8Array {
        const all = new Uint8Array(this.size);
        let at = 0;
        for (const part of this.parts) { all.set(part, at); at += part.length; }
        return all;
    }
}

/** Whether an image begins as the vectors of a Cortex-M firmware: a stack in SRAM, a reset in the flash. */
export function cortexImage(image: Uint8Array): boolean {
    if (image.length < 8) return false;
    const v = new DataView(image.buffer, image.byteOffset, 8), stack = v.getUint32(0, true), reset = v.getUint32(4, true);
    return stack >>> 20 === 0x200 && reset >>> 24 === 0x08 && (reset & 1) === 1;
}

/** CRC-32 ( IEEE ), as the headers of a firmware image carry it. */
export function crc32(data: Uint8Array): number {
    let c = -1;
    for (let i = 0; i < data.length; i++) {
        c ^= data[i]!;
        for (let k = 0; k < 8; k++) c = c >>> 1 ^ 0xEDB88320 & -(c & 1);
    }
    return ~c >>> 0;
}

export abstract class LinkDevice<C extends Conn = Conn> {
    connected = false;
    /** The connection of the line that is open. */
    protected conn: C | undefined;
    private line: Line | undefined;
    private port: Port | undefined;
    private readonly listeners: { [E in keyof Events]?: Events[E][] } = {};
    private readonly pending = new Map<string, () => boolean>();
    private timer: ReturnType<typeof setTimeout> | undefined;
    protected readonly rooms = new Rooms();
    /** performance.now() of the last bytes of the instrument, or of the moment the link opened. */
    heard = 0;
    /** Requests that wait for their answers, one of a kind. */
    private readonly waits = new Map<string, { done(value: unknown): void; fail(why: Error): void; timer: ReturnType<typeof setTimeout> }>();

    constructor(private readonly Link: new () => C) { }

    on<E extends keyof Events>(event: E, listener: Events[E]): () => void {
        const all = this.listeners as { [name: string]: Events[E][] | undefined };
        if (!all[event]?.includes(listener)) all[event] = [...all[event] ?? [], listener];
        return () => { all[event] = all[event]?.filter(l => l !== listener); };
    }
    protected emit<E extends keyof Events>(event: E, ...args: Parameters<Events[E]>): void;
    protected emit(event: keyof Events, a?: unknown, b?: unknown): void {
        const list = this.listeners[event] as ((a: unknown, b: unknown) => void)[] | undefined;
        if (list) for (let i = 0; i < list.length; i++) list[i](a, b);
    }

    keep(): void { this.rooms.keep(); }

    /** Device.fresh: false unless a driver can tell that nobody has set the instrument. */
    get fresh(): boolean { return false; }

    /** The line can rest: nothing read for a while, `Line.rest`. */
    protected get canRest(): boolean { return !!this.line?.rest; }
    protected rest(ms: number): Promise<void> { return this.line?.rest?.(ms) ?? Promise.resolve(); }

    /** The line is open and the instrument named its link: ask for its state. */
    protected abstract opened(): void;
    /** The line is gone. */
    protected closed(): void { }

    async connect(port: Port): Promise<void> {
        this.disconnect();
        this.port = port;
        let conn: C | undefined;
        const chunk = new Uint8Array(1 << 16), view = new DataView(chunk.buffer);
        let asked = false, from: AdHoc.BytesSrc | undefined;
        // what is sent at once is what the connection has: whole packs, but for one longer than a piece - the gateway
        // passes a pack on when it has all of it
        const pump = () => {
            asked = false;
            while (conn !== undefined && this.conn === conn && this.line !== undefined) {
                let at = 0;
                for (let n; at < chunk.length && (n = from!.read(view, at, chunk.length - at) as number) > 0;) at += n;
                if (at === 0) return;
                this.line.send(chunk.slice(0, at));
            }
        };
        const wake = () => { if (!asked) { asked = true; queueMicrotask(pump); } };
        const broken = () => queueMicrotask(() => { if (this.conn === conn) this.drop("corrupted bytes from the instrument"); });
        const external = { isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit: wake, abort: broken, close: broken } as unknown as AdHoc.Connection.External;
        let known!: (ours: boolean) => void;
        const name = new Promise<boolean>(done => { known = done; });
        const receive = named([this.Link], found => {
            if (this.port !== port) { known(false); return () => { }; }
            conn = this.conn = found;
            found.External(external);
            const into = found.receiver as AdHoc.BytesDst;
            from = found.transmitter as AdHoc.BytesSrc;
            known(true);
            return bytes => {
                if (this.conn !== found) return;
                this.heard = performance.now();
                into.write(new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), 0, bytes.byteLength);
            };
        }, () => known(false));
        const line = await port.open(receive, why => { known(false); if (this.port === port) this.drop(why); });
        if (this.port !== port) { void line.close(); return; }
        this.line = line;
        const late = setTimeout(() => known(false), 3000);
        const ours = await name;
        clearTimeout(late);
        if (this.port !== port) return;
        if (!ours) { this.drop("the instrument did not name its link"); return; }
        this.connected = true;
        this.heard = performance.now();
        wake();
        this.emit("link", true);
        this.opened();
    }

    protected drop(why: string): void {
        this.emit("failure", why);
        this.disconnect();
    }

    disconnect(): void {
        const line = this.line, was = this.connected;
        this.port = undefined;
        this.conn = undefined;
        this.line = undefined;
        this.pending.clear();
        this.refuse("Disconnected");
        if (this.timer !== undefined) clearTimeout(this.timer);
        this.timer = undefined;
        void line?.close();
        this.connected = false;
        if (was) { this.closed(); this.emit("link", false); }
    }

    /** Sends and waits for what `answer` of the same `kind` gives; a refusal of the instrument rejects. */
    protected ask<T = void>(kind: string, make: (conn: C) => boolean, ms = 10_000): Promise<T> {
        if (!this.connected) return Promise.reject(new Error("Disconnected"));
        this.settle(kind)?.fail(new Error("Asked again"));
        return new Promise<T>((done, fail) => {
            const timer = setTimeout(() => this.settle(kind)?.fail(new Error("The instrument does not answer")), ms);
            this.waits.set(kind, { done: done as (value: unknown) => void, fail, timer });
            this.send(kind, make);
        });
    }
    private settle(kind: string) {
        const waiting = this.waits.get(kind);
        if (waiting) { clearTimeout(waiting.timer); this.waits.delete(kind); }
        return waiting;
    }
    /** The answer of `kind` has come; false - nobody waits for it. */
    protected answer(kind: string, value?: unknown): boolean {
        const waiting = this.settle(kind);
        waiting?.done(value);
        return !!waiting;
    }
    /** The instrument refused what `kind` asked: that wait alone gets it. False - nobody waits for it. */
    protected deny(kind: string, why: string): boolean {
        const waiting = this.settle(kind);
        waiting?.fail(new Error(why));
        return !!waiting;
    }
    /** The instrument refused, or the link is gone: what waits gets that. False - nothing waited. */
    protected refuse(why: string): boolean {
        const waiting = [...this.waits.keys()];
        for (const kind of waiting) this.settle(kind)?.fail(new Error(why));
        return waiting.length > 0;
    }

    /** Sends what `make` gives when the connection has room; a later wish of the same `kind` takes its place. */
    protected send(kind: string, make: (conn: C) => boolean): void {
        this.pending.set(kind, () => this.conn !== undefined && make(this.conn));
        this.flush();
    }
    private flush(): void {
        if (!this.connected) return;
        for (const [kind, make] of this.pending) if (make()) this.pending.delete(kind);
        if (this.pending.size && this.timer === undefined)
            this.timer = setTimeout(() => { this.timer = undefined; this.flush(); }, 10);
    }
}
