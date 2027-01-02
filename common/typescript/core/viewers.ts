// The viewers that meet at the gateway, as a page takes part ( /v of the gateway; the connection DataFile of
// common/protocol/AdHocScope.cs ): what one of them says reaches all the others, whole packs in every message.
//   .  a viewer that records takes Record, StopRecording and ListRecordings, and tells Recording and Recordings;
//   .  a Note is a place pointed at: by an AI, or by a person;
//   .  what a person shows is a data file with the Note at its end.

import AdHoc from "../protocol/Viewer/lib/AdHoc";
import DataFile from "../protocol/Viewer/gen/DataFile/Connection";
import DataFile_Actor0 from "../protocol/Viewer/gen/DataFile/Actor0";
import Viewer from "../protocol/Viewer/gen/Viewer";
import { readFile, type DataContent } from "./files.ts";

export interface Heard {
    recording(state: Viewer.Viewer_.Recording): void;
    recordings?(list: Viewer.Viewer_.Recordings): void;
    /** What another viewer refused or could not do. */
    problem(text: string): void;
    note(note: Viewer.Note): void;
    /** The data the notes that follow are about, when it came with them: the bytes of a data file. */
    shown?(file: Uint8Array, content: DataContent): void;
    /** The line to the gateway is there, or gone. */
    link(up: boolean): void;
}

export interface Viewers {
    record(name?: string, seconds?: number): void;
    stop(): void;
    list(): void;
    /** Shows the others the bytes of a data file ( a capture ) and says about it. */
    show(file: Uint8Array, note: Viewer.Note): void;
    note(note: Viewer.Note): void;
    close(): void;
}

function offline(): DataFile {
    const link = new DataFile();
    link.External({
        isOpen: true, transmitTimeout: 0, receiveTimeout: 0, WakeTransmit(): void { },
        abort(): void { throw new Error("not packs"); },
    } as unknown as AdHoc.Connection.External);
    return link;
}

let hearing: Heard | undefined; // whose message is being read: the handlers of the packs are those of data files too
let listening = false;

function listen(): void {
    if (listening) return;
    listening = true;
    const on = DataFile_Actor0.Start.OnReceived;
    on.Viewer_Recording.handlers.subscribe((r: Viewer.Viewer_.Recording) => hearing?.recording(r));
    on.Viewer_Recordings.handlers.subscribe((r: Viewer.Viewer_.Recordings) => hearing?.recordings?.(r));
    on.Problem.handlers.subscribe((p: Viewer.Problem) => hearing?.problem(p.text ?? `problem ${p.fault}`));
    on.Note.handlers.subscribe((n: Viewer.Note) => hearing?.note(n));
}

/** Joins the viewers of the gateway at `at` ( host:port ); dials again when the line is lost, until close(). */
export function viewers(at: string, heard: Heard): Viewers {
    listen();
    let socket: WebSocket | undefined, closed = false, retry: ReturnType<typeof setTimeout> | undefined;
    let wire = offline();
    const dial = () => {
        const ws = socket = new WebSocket(`ws://${at}/v`);
        ws.binaryType = "arraybuffer";
        ws.onopen = () => { wire = offline(); heard.link(true); };
        ws.onmessage = e => {
            const bytes = new Uint8Array(e.data as ArrayBuffer);
            let shown: DataContent | undefined;
            try { shown = readFile(bytes); } catch { /* not a data file: packs of the viewers */ }
            if (shown) {
                const notes = shown.items.flatMap(item => "note" in item ? [item.note] : []);
                if (notes.length) heard.shown?.(bytes, shown);
                for (const note of notes) heard.note(note);
                return;
            }
            hearing = heard;
            try { wire.receiver.write(new DataView(e.data as ArrayBuffer), 0, bytes.byteLength); }
            catch { wire = offline(); } // a viewer of another format
            finally { hearing = undefined; }
        };
        ws.onclose = () => {
            if (socket !== ws) return;
            socket = undefined;
            heard.link(false);
            if (!closed) retry = setTimeout(dial, 2000);
        };
    };
    const say = (bytes: Uint8Array<ArrayBuffer>) => { if (socket?.readyState === WebSocket.OPEN) socket.send(bytes); };
    /** The bytes of the pack `send` queued. */
    const bytesOf = (send: (link: DataFile) => boolean) => {
        const link = offline(), chunk = new Uint8Array(1 << 16), view = new DataView(chunk.buffer);
        let at = 0;
        if (send(link))
            for (let n; at < chunk.length && (n = link.transmitter.read(view, at, chunk.length - at) as number) > 0;) at += n;
        return chunk.slice(0, at);
    };
    const pack = (send: (link: DataFile) => boolean) => say(bytesOf(send));
    const api = DataFile_Actor0.Start;
    dial();
    return {
        record(name, seconds) {
            const p = new Viewer.Viewer_.Record();
            p.name = name;
            p.seconds = seconds;
            pack(link => api.send_Viewer_Record(p, link));
        },
        stop: () => pack(link => api.send_Viewer_StopRecording(link)),
        list: () => pack(link => api.send_Viewer_ListRecordings(link)),
        show(file, note) {
            const said = bytesOf(link => api.send_Note(note, link)), all = new Uint8Array(file.length + said.length);
            all.set(file);
            all.set(said, file.length);
            say(all);
        },
        note: note => pack(link => api.send_Note(note, link)),
        close() {
            closed = true;
            clearTimeout(retry);
            socket?.close();
        },
    };
}
