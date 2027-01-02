// Takes the pictures of the viewer for the front page, from a built site: one for each instrument
// ( pages/thumbs/<folder>.png ) and one for each thing to try ( thumbs/try-<signal>.png ).
// Run it after build.mjs when the viewer changed, then build again.
//   node thumbs.mjs [<built site>]           the default is pages/site. Needs Edge or Chrome ( BROWSER=<path> ).
// The browser is driven over its debugging port: a picture is taken when the screen has drawn and lived for a while.
import { spawn } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { fileURLToPath, pathToFileURL } from "node:url";
import path from "node:path";
import { instruments } from "./instruments.mjs";
import { scenes } from "./scenes.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const site = path.resolve(process.argv[2] ?? path.join(here, "site"));
const browser = [process.env.BROWSER,
    "C:/Program Files/Google/Chrome/Application/chrome.exe", "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
    "/usr/bin/google-chrome", "/usr/bin/chromium", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
].find(p => p && existsSync(p));
if (!browser) throw new Error("no browser found: set BROWSER to Edge or Chrome");
const page = path.join(site, "live/index.html");
if (!existsSync(page)) throw new Error(`no ${page}: run build.mjs first`);

const wanted = [
    ...instruments.map(i => [i.folder, { instrument: i.name }]),
    ...scenes.map(s => ["try-" + s.signal, { instrument: s.instrument, signal: s.signal }]),
];

const pause = ms => new Promise(done => setTimeout(done, ms));

const profile = mkdtempSync(path.join(tmpdir(), "thumbs-"));
const run = spawn(browser, ["--headless=new", "--disable-gpu", "--no-first-run", "--hide-scrollbars", "--lang=en-US", "--accept-lang=en-US",
    `--user-data-dir=${profile}`, "--remote-debugging-port=0", "about:blank"], { stdio: "ignore" });

/** The port the browser chose, from the file it writes into its profile. */
async function port() {
    const file = path.join(profile, "DevToolsActivePort");
    for (let i = 0; i < 200; i++) {
        if (existsSync(file)) { const text = readFileSync(file, "utf8").split("\n"); if (text.length > 1) return text[0]; }
        await pause(100);
    }
    throw new Error("the browser did not open its debugging port");
}

let missing = 0;
try {
    const targets = await (await fetch(`http://127.0.0.1:${await port()}/json/list`)).json();
    const socket = new WebSocket(targets.find(t => t.type === "page").webSocketDebuggerUrl);
    await new Promise((open, fail) => { socket.onopen = open; socket.onerror = fail; });
    const waiting = new Map();
    let last = 0;
    socket.onmessage = e => { const m = JSON.parse(e.data); waiting.get(m.id)?.(m); waiting.delete(m.id); };
    const send = (method, params = {}) => new Promise((done, fail) => {
        const id = ++last;
        waiting.set(id, m => m.error ? fail(new Error(`${method}: ${m.error.message}`)) : done(m.result));
        socket.send(JSON.stringify({ id, method, params }));
    });
    // half the scale: a page of 1280 by 800, a picture of 640 by 400
    await send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 0.5, mobile: false });
    mkdirSync(path.join(here, "thumbs"), { recursive: true });
    for (const [name, { instrument, signal }] of wanted) {
        const picture = path.join(here, "thumbs", name + ".png");
        rmSync(picture, { force: true });
        await send("Page.navigate", { url: "about:blank" });
        await pause(200);
        await send("Page.navigate", { url: `${pathToFileURL(page).href}?instrument=${encodeURIComponent(instrument)}&demo${signal ? `&signal=${encodeURIComponent(signal)}` : ""}` });
        await pause(3000);
        const title = (await send("Runtime.evaluate", { expression: "document.title", returnByValue: true })).result.value;
        if (!title.includes(instrument)) { console.log(`${name}: NO PICTURE, the page shows "${title}"`); missing++; continue; }
        writeFileSync(picture, Buffer.from((await send("Page.captureScreenshot", { format: "png" })).data, "base64"));
        console.log(`${name}: ok`);
    }
    await send("Browser.close").catch(() => { });
} finally {
    await pause(500);
    run.kill();
    try { rmSync(profile, { recursive: true, force: true }); } catch { /* the browser still holds it: the system cleans its own folder */ }
}
if (missing) process.exitCode = 1;
