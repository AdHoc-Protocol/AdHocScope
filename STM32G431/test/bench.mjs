// The report of build/bench.bin ( firmware/bench/bench.c ) and the speed of the USB:
//   firmware/build/dfu.exe firmware/build/bench.bin
//   node test/bench.mjs

import { spawn } from "node:child_process";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const exe = path.join(root, "../firmware/build", process.platform === "win32" ? "pipe.exe" : "pipe");
const pipe = spawn(exe, process.argv.slice(2), { stdio: ["pipe", "pipe", "inherit"] });
const send = text => { const out = Buffer.alloc(2 + text.length); out.writeUInt16LE(text.length, 0); out.write(text, 2); pipe.stdin.write(out); };
const fail = why => { console.error(why); pipe.kill(); process.exit(1); };
pipe.on("exit", code => fail(`pipe ended: ${code}`));
setTimeout(() => fail("no whole answer in 30 s"), 30000);

const STREAM = 4 << 20;
let report = "", streamed = -1, began = 0;
pipe.stdout.on("data", bytes => {
    if (streamed < 0) {
        report += bytes;
        if (!report.endsWith("END\n")) return;
        process.stdout.write(report.slice(0, -4));
        streamed = 0;
        began = performance.now();
        send("s");
        return;
    }
    streamed += bytes.length;
    if (streamed < STREAM) return;
    const seconds = (performance.now() - began) / 1000;
    console.log(`\nUSB to the computer: ${(STREAM / seconds / 1e6).toFixed(2)} MB/s`);
    pipe.removeAllListeners("exit");
    pipe.stdin.end();
    process.exit(0);
});
send("r");
