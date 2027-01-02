// The instrument for Node: Node has no USB of its own, the bytes go through a helper on stdin and stdout -
// usb-pipe ( usb_pipe.c ) for the board, or the simulator of the firmware ( ../firmware/sim ) which speaks the same way.

import { spawn } from "node:child_process";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { Port } from "./link.ts";

const beside = (name: string) => path.join(path.dirname(fileURLToPath(import.meta.url)), name + (process.platform === "win32" ? ".exe" : ""));

/** `serial`: the serial number of the board, when more than one is connected. */
export const nodeUsb = (serial = ""): Port => helper(beside("usb-pipe"), serial ? [serial] : []);

/** The firmware on this computer with the parts of `netlist` on its probes. */
export const simulator = (netlist: string[]): Port => helper(beside("tester-sim"), netlist);

/** Bytes of one record to the helper, at most: what the link sends at once. */
const RECORD = 4096;

function helper(exe: string, args: string[]): Port {
    return {
        async open(receive, gone) {
            const child = spawn(exe, args);
            let why = "the line closed", open = true;
            const end = (text: string) => { if (open) { open = false; gone(text); } };
            child.stdout.on("data", receive);                   // a Buffer is a Uint8Array
            child.stderr.on("data", d => why = String(d).trim());
            child.stdin.on("error", () => { });
            child.on("error", e => end(e.message));
            child.on("close", () => end(why));                  // after "exit" and after what it said on stderr
            // what goes to the helper: a length and that many bytes to send. A buffer is used again once it is written
            const free: Buffer[] = [];
            const record = (body: Uint8Array) => {
                const out = free.pop() ?? Buffer.allocUnsafe(2 + RECORD);
                out.writeUInt16LE(body.length, 0);
                out.set(body, 2);
                child.stdin.write(out.subarray(0, 2 + body.length), () => free.push(out));
            };
            return {
                send: b => {
                    if (b.length <= RECORD) return record(b);
                    for (let at = 0; at < b.length; at += RECORD) record(b.subarray(at, at + RECORD));
                },
                close: () => new Promise<void>(done => {       // end of input: the helper tells the instrument
                    open = false;
                    const stuck = setTimeout(() => { child.kill(); done(); }, 500), over = () => { clearTimeout(stuck); done(); };
                    if (child.exitCode !== null || child.signalCode !== null || child.pid === undefined) return over();
                    child.once("exit", over);
                    child.stdin.end();
                }),
            };
        },
    };
}
