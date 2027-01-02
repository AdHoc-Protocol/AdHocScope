// The encrypted LAN link of the instrument, the viewer's side, as a port around a port of the bytes on the wire
// ( the /s relay of the gateway ): Noise_KK_25519_ChaChaPoly_SHA256 with the wire of the AdHoc NoiseStream, so
// that the driver above sees the same bytes as over a link in the clear.
//
//   -> [48][message 1]
//   <- [48][message 2], then records [length u16 LE][ciphertext][tag 16], the length the associated data
//   -> records; the first one, empty here, proves this side - until then the instrument gives no session
//
// The counterpart for the command line is common/tool/NoisePipe.cs.

import Crypto, { Noise } from "../../common/typescript/protocol/Viewer/lib/Crypto";
import type { Line, Port } from "./device.ts";
import type { LanKey } from "./keys.ts";

const MESSAGE = 48;                 // each handshake message: an ephemeral key and a tag
const RECORD = 16 * 1024;           // plaintext of one record at most
const TAG = 16;
const ANSWER_MS = 5000;

export function sealedPort(wire: Port, key: LanKey, answerMs = ANSWER_MS): Port {
    return {
        async open(receive, gone): Promise<Line> {
            await Crypto.ready();
            let inbox: Uint8Array = new Uint8Array(0);
            let failed: string | undefined, wake: (() => void) | undefined;
            let open: ((record: Uint8Array, length: number) => boolean) | undefined, opened = 0, sealed = 0;
            let line: Line | undefined;

            /** The records that are whole in the inbox, to the driver. */
            function drain(): void {
                while (open && !failed && inbox.length >= 2) {
                    const length = inbox[0] | inbox[1] << 8, whole = 2 + length + TAG;
                    if (length <= RECORD && inbox.length < whole) return;
                    const record = inbox.slice(0, whole);
                    if (length > RECORD || !open(record, length)) {
                        failed = "the encrypted stream is broken";
                        void line?.close();
                        gone(failed);
                        return;
                    }
                    inbox = inbox.subarray(whole);
                    if (length) receive(record.subarray(2, 2 + length));
                }
            }

            line = await wire.open(bytes => {
                const all = new Uint8Array(inbox.length + bytes.length);
                all.set(inbox);
                all.set(bytes, inbox.length);
                inbox = all;
                if (open) drain();
                else wake?.();
            }, why => {
                if (failed) return;
                failed = why;
                if (open) gone(why);
                else wake?.();
            });

            /** Waits for `n` bytes of the handshake. */
            const comes = (n: number, deadline: number) => new Promise<boolean>(done => {
                const end = (whole: boolean) => { clearTimeout(late); wake = undefined; done(whole); };
                const late = setTimeout(() => end(false), Math.max(0, deadline - Date.now()));
                wake = () => { if (inbox.length >= n) end(true); else if (failed) end(false); };
                wake();
            });

            try {
                const handshake = Noise.NK.of(Noise.NK.PATTERN_KK, true, new TextEncoder().encode("AdHoc stream 1"), key.secret, key.instrument);
                const message = new Uint8Array(1 + MESSAGE);
                message[0] = MESSAGE;
                if (handshake.writeMessage(message, 1) !== MESSAGE) throw new Error("This key is not usable");
                const deadline = Date.now() + answerMs;
                line.send(message);
                if (!await comes(1, deadline)) throw new Error("The instrument did not take the key");
                if (inbox[0] !== MESSAGE) throw new Error("The instrument answers in the clear: its link is not encrypted");
                if (!await comes(1 + MESSAGE, deadline) || handshake.readMessage(inbox.subarray(1, 1 + MESSAGE)) !== 0)
                    throw new Error("The instrument did not take the key");
                inbox = inbox.subarray(1 + MESSAGE);
                const [send, take] = handshake.split();
                handshake.wipe();
                open = (record, length) => take.open(opened++, record, 0, 2, record, 2, length);
                const seal = (plain: Uint8Array) => {
                    const record = new Uint8Array(2 + plain.length + TAG);
                    record[0] = plain.length;
                    record[1] = plain.length >> 8;
                    record.set(plain, 2);
                    send.seal(sealed++, record, 0, 2, record, 2, plain.length);
                    line!.send(record);
                };
                seal(new Uint8Array(0));
                setTimeout(drain, 0); // what came behind the answer, once the caller has the line
                return {
                    send: bytes => { for (let at = 0; at < bytes.length; at += RECORD) seal(bytes.subarray(at, at + RECORD)); },
                    close: async () => { failed ??= "closed"; await line!.close(); send.wipe(); take.wipe(); },
                };
            } catch (e) {
                failed ??= "closed";
                await line.close();
                throw e;
            }
        },
    };
}
