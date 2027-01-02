// The page with the simulator in place of the board, to look at it in a browser:
//   node tester/client-web/test/bridge.mjs <folder of the build> [port]          the folder has index.html and tester-sim
//   http://127.0.0.1:8647/?parts=NPN:1:2:3:250                           the parts on the probes, see firmware/sim/sim.h
//     &ask                                                               the board is not allowed yet: press Connect
//     &plain                                                             no device given: the page as it is
// The page itself is served as it is built. A script put before it gives it a navigator.usb whose device is the
// simulator: so the page's own code for WebUSB ( core/usb.web.ts ) is what runs. It listens on 127.0.0.1 only and
// has no dependencies.

import { createServer } from "node:http";
import { spawn } from "node:child_process";
import { readFileSync } from "node:fs";
import path from "node:path";

const folder = path.resolve(process.argv[2] ?? "dist"), port = Number(process.argv[3] ?? 8647);
const exe = path.join(folder, "tester-sim" + (process.platform === "win32" ? ".exe" : ""));
const lines = new Map(); // id → { child, out: chunks not yet taken, take: the response that streams them }
let last = 0;

/** In the page: navigator.usb with one device, the simulator behind this server. */
function fake(parts, ask) {
    let allowed = !ask, line, queue = [], waiting = [];
    const give = () => { while (waiting.length && queue.length) waiting.shift()(queue.shift()); };
    const device = {
        vendorId: 0x1209, productId: 0x0003, serialNumber: "SIM", configuration: {},
        async open() {
            const id = await (await fetch("/usb/open?parts=" + encodeURIComponent(parts), { method: "POST" })).text();
            const mine = line = { id, sent: Promise.resolve() };
            queue = [];
            waiting = [];
            const reader = (await fetch("/usb/in?id=" + id)).body.getReader();
            void (async () => {
                for (;;) {
                    const { value, done } = await reader.read();
                    if (done || line !== mine) return;
                    for (let at = 0; at < value.length; at += 4096) queue.push(value.slice(at, at + 4096));
                    give();
                }
            })();
        },
        async selectConfiguration() { },
        async claimInterface() { },
        async clearHalt() { },
        async controlTransferOut() { return { status: "ok" }; },
        transferIn() {
            return new Promise(done => { waiting.push(bytes => done({ status: "ok", data: new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength) })); give(); });
        },
        transferOut(endpoint, data) {
            const mine = line, body = data.slice();
            mine.sent = mine.sent.then(() => fetch("/usb/out?id=" + mine.id, { method: "POST", body })).then(r => r.arrayBuffer());
            return mine.sent.then(() => ({ status: "ok" }));
        },
        async close() {
            const mine = line;
            line = undefined;
            if (mine) await fetch("/usb/close?id=" + mine.id, { method: "POST" });
        },
    };
    Object.defineProperty(navigator, "usb", {
        configurable: true,
        value: { getDevices: async () => allowed ? [device] : [], requestDevice: async () => { allowed = true; return device; } },
    });
}

function close(id) {
    const line = lines.get(id);
    if (!line) return;
    lines.delete(id);
    line.take?.end();
    line.child.stdin.end();
    const stuck = setTimeout(() => line.child.kill(), 500);
    line.child.once("exit", () => clearTimeout(stuck));
}

createServer((request, response) => {
    const url = new URL(request.url, "http://127.0.0.1"), id = url.searchParams.get("id");
    // asked for by another name ( a page of the net that resolves to this computer ) it does nothing
    if (request.headers.host !== `127.0.0.1:${port}`) { response.writeHead(403).end(); return; }
    if (request.method === "GET" && (url.pathname === "/" || url.pathname === "/index.html")) {
        const page = readFileSync(path.join(folder, "index.html"), "utf8");
        const script = `<script>(${fake})(${JSON.stringify(url.searchParams.get("parts") ?? "R:1:2:4700")},${url.searchParams.has("ask")})</script>`;
        response.writeHead(200, { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" });
        response.end(url.searchParams.has("plain") ? page : page.replace("<head>", () => "<head>\n" + script));
    } else if (request.method === "POST" && url.pathname === "/usb/open") {
        // one board: the one before is taken off
        for (const old of [...lines.keys()]) close(old);
        const parts = (url.searchParams.get("parts") ?? "").split(" ").filter(Boolean);
        const child = spawn(exe, parts, { env: { ...process.env, TESTER_SIM_CAL: path.join(folder, "sim.cal") } });
        const line = { child, out: [], take: undefined };
        const name = String(++last);
        lines.set(name, line);
        child.stdout.on("data", d => line.take ? line.take.write(d) : line.out.push(d));
        child.stdin.on("error", () => { });
        child.on("error", e => console.error(e.message));
        child.on("exit", () => line.take?.end());
        response.end(name);
    } else if (lines.has(id) && url.pathname === "/usb/in") {
        const line = lines.get(id);
        response.writeHead(200, { "Content-Type": "application/octet-stream", "Cache-Control": "no-store" });
        response.flushHeaders();
        line.take = response;
        for (const d of line.out.splice(0)) response.write(d);
    } else if (lines.has(id) && request.method === "POST" && url.pathname === "/usb/out") {
        const chunks = [];
        request.on("data", d => chunks.push(d));
        request.on("end", () => {
            const body = Buffer.concat(chunks);
            // what the helper of the command line is given: a length and that many bytes
            for (let at = 0; at < body.length; at += 4096) {
                const part = body.subarray(at, at + 4096), head = Buffer.from([part.length & 255, part.length >> 8]);
                lines.get(id)?.child.stdin.write(Buffer.concat([head, part]));
            }
            response.end();
        });
    } else if (url.pathname === "/usb/close") {
        close(id);
        response.end();
    } else response.writeHead(404).end();
}).listen(port, "127.0.0.1", () => console.log(`http://127.0.0.1:${port}/ serves ${folder}`));
