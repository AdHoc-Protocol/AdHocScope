// The instrument through the gateway: a WebSocket in the place of the cable, with the same bytes.

import type { Line, Port } from "./scope";

/** The gateway that served this page, else the one of this computer. */
export const gatewayAddress = (): string =>
    location.protocol.startsWith("http") && (location.hostname === "localhost" || location.hostname === "127.0.0.1") ? location.host : "127.0.0.1:8510";

export function gatewayPort(at = gatewayAddress()): Port {
    return {
        open: (receive, gone) => new Promise<Line>((opened, refused) => {
            const ws = new WebSocket(`ws://${at}/i`);
            ws.binaryType = "arraybuffer";
            let up = false, closed = false;
            ws.onmessage = e => receive(new Uint8Array(e.data as ArrayBuffer));
            ws.onopen = () => {
                up = true;
                opened({
                    send: bytes => { if (ws.readyState === WebSocket.OPEN) ws.send(bytes as Uint8Array<ArrayBuffer>); },
                    close: async () => { closed = true; ws.close(); },
                });
            };
            ws.onclose = () => {
                if (!up) refused(new Error(`no gateway at ${at}`));
                else if (!closed) { closed = true; gone("the gateway closed the connection"); }
            };
        }),
    };
}
