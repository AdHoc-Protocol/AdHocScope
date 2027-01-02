// What the browser keeps ( core/kept.ts ), its settings file and the import of it into another browser ( core/backup.ts ),
// the move of the names of before ( page/convert-kept.ts ), the keys of the encrypted LAN link ( core/keys.ts ), the
// link itself ( core/sealed.ts ) and the way to it through the gateway ( core/gateway.ts ):
// `node test/kept.test.mjs` in viewer/, esbuild from node_modules or from ESBUILD=<folder of the package>.
// test/data/settings-1.adh is a settings file of the first release of the packs: every later viewer must read it. It was
// written once by `WRITE=1 node test/kept.test.mjs`; it is not written again when a pack is added.

import assert from "node:assert/strict";
import { readFileSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const built = await esbuild.build({
    stdin: {
        contents: `export * from "./core/kept.ts"; export * from "./core/backup.ts"; export * from "./core/keys.ts";
            export { sealedPort } from "./core/sealed.ts"; export { gatewayReach, LinkSealed, LinkInClear, acceptClear, linkChanged } from "./core/gateway.ts";
            export { convertKept } from "./page/convert-kept.ts";
            export { default as Viewer } from "../common/typescript/protocol/Viewer/gen/Viewer";
            export { default as Uint8List } from "../common/typescript/protocol/Viewer/lib/collections/Uint8List";
            export { default as Uint32List } from "../common/typescript/protocol/Viewer/lib/collections/Uint32List";
            export { default as Crypto, Noise } from "../common/typescript/protocol/Viewer/lib/Crypto";`,
        resolveDir: path.join(root, ".."), loader: "ts",
    },
    bundle: true, platform: "node", format: "esm", write: false, logLevel: "warning",
});
delete globalThis.localStorage; // the converter runs on what the test hands it, not at its import
const k = await import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].text).toString("base64"));
const { Viewer, Uint8List, Crypto, Noise } = k;
await Crypto.ready();

let passed = 0;
const test = async (name, work) => {
    // the generated runtime prints what it refuses, with a stack that holds the whole bundle - hundreds of megabytes
    // for the damaged data fed to it here
    const { log, info, warn, error, trace } = console;
    console.log = console.info = console.warn = console.error = console.trace = () => { };
    try { await work(); passed++; }
    catch (e) { error(`FAILED: ${name}`); throw e; }
    finally { Object.assign(console, { log, info, warn, error, trace }); }
};

/** A browser's storage, one an origin. */
const room = () => {
    const map = new Map();
    return {
        map, getItem: n => map.get(n) ?? null, setItem: (n, v) => void map.set(n, `${v}`), removeItem: n => void map.delete(n),
        key: i => [...map.keys()][i] ?? null, get length() { return map.size; },
    };
};
const library = () => {
    const entries = [], records = new Map();
    return {
        entries, records,
        list: async () => entries.map(e => ({ ...e })),
        read: async id => records.get(id),
        add: async (entry, record) => { const id = entries.length + 1; entries.push({ ...entry, id }); records.set(id, record.slice()); return id; },
    };
};

const pack = (kind, fill) => { const p = k.fresh(kind); fill(p); return p; };
const bytes = (n, from = 0) => Uint8Array.from({ length: n }, (_, i) => (from + i * 7) & 255);
const settings = {
    inputs: 3, lines: 0, acquire: 1, timeDiv: 7, position: 150, active: 1, digitalFocus: false, level: 1.25, source: 1, digital: false,
    edge: 1, triggerType: 0, triggerMode: 2, logicBit: 3,
    channel: [{ voltsDiv: 4, offset: -25, coupling: 0, probe: 1, smoothing: 2 }, { voltsDiv: 6, offset: 50, coupling: 1, probe: 0, smoothing: 0, threshold: 1.5 }],
};

/** One group of every shape that is kept. */
function fillBrowser() {
    k.save("Page", pack("Page", p => { p.language = "ru"; p.voice_language = "de"; p.date = 2; p.say_aloud = false; p.open_folds = ["logger", "bode"]; p.measurements = Uint8List.RW.from([0, 2, 8]); }));
    k.save("Gateways", pack("Gateways", p => { p.addresses = ["192.168.1.7:8510/Secret_1", "127.0.0.1:8510"]; }));
    k.save("Panel", k.keptPanel("VDS3102", settings));
    k.save("Voltmeter", Viewer.Viewer_.KeptVoltmeter.New.of(true, 60, 0x35ff6a));
    k.save("Live", Viewer.Viewer_.KeptLive.New.of(1, 5000, 5));
    k.save("Watchdog", pack("Watchdog", p => { p.below = 1.5; }));
    k.save("XY", pack("XY", p => {
        const axis = c => Object.assign(new Viewer.Viewer_.XyAxis(), { choice: c, expression: "ch1/lp:10k" });
        p.instrument = "VDS3102"; p.x = axis("ch1"); p.y = axis("="); p.persistence = Infinity;
    }));
    k.save("View", pack("View", p => { p.instrument = "VDS3102"; p.shown = 2; p.cursors = [1e-6, -2e-6, 1, -1]; }));
    k.save("Sequence", pack("Sequence", p => { p.average = true; p.captures = 100000; p.circular = false; }));
}

const keyOf = seed => {
    const secret = bytes(32, seed), device = bytes(32, seed + 100);
    return { secret, instrument: k.publicOf(device), device, made: 1_800_000_000_000 + seed };
};

await test("every group comes back as it was saved", async () => {
    const browser = room();
    k.keepIn(browser);
    fillBrowser();
    const page = k.load("Page");
    assert.equal(page.language, "ru");
    assert.equal(page.say_aloud, false);
    assert.deepEqual([...page.open_folds], ["logger", "bode"]);
    assert.deepEqual([...page.measurements.array().subarray(0, page.measurements.size)], [0, 2, 8]);
    const into = structuredClone(settings);
    into.timeDiv = 0; into.channel[1].threshold = undefined;
    k.intoPanel(k.load("Panel", "VDS3102"), into);
    assert.deepEqual(into, settings);
    assert.equal(k.load("Panel", "STM32G431"), undefined);
    assert.equal(k.load("Sequence").captures, 100000);
    assert.equal(k.load("Sequence").segments, undefined);
    assert.ok([...browser.map.keys()].every(n => n.startsWith("adhocscope.kept.")));
});

await test("the colours of the beams go to another browser", async () => {
    k.keepIn(room());
    k.save("Beams", pack("Beams", p => { p.instrument = "VDS3102"; p.colors = k.Uint32List.RW.from([0, 0x6ee76e, 0x5b7cff]); }));
    const file = await k.writeSettings(k.everything());
    k.keepIn(room());
    for (const g of (await k.readSettings(file)).groups) k.save(g.kind, g.pack);
    const back = k.load("Beams", "VDS3102").colors;
    assert.deepEqual([...back.array().subarray(0, back.size)], [0, 0x6ee76e, 0x5b7cff]);
    assert.equal(k.load("Beams", "STM32G474"), undefined);
});

await test("damaged storage is as none", async () => {
    const browser = room();
    k.keepIn(browser);
    browser.setItem("adhocscope.kept.Page", "not base64 !");
    assert.equal(k.load("Page"), undefined);
    browser.setItem("adhocscope.kept.Page", "AAAA");
    assert.equal(k.load("Page"), undefined);
    k.keepIn({ ...room(), setItem() { throw new Error("full"); } });
    assert.equal(k.save("Watchdog", k.fresh("Watchdog")), false);
    k.keepIn(undefined);
    assert.equal(k.save("Watchdog", k.fresh("Watchdog")), false);
});

await test("a settings file, in the clear and under a password", async () => {
    k.keepIn(room());
    fillBrowser();
    const groups = k.everything();
    for (const password of [undefined, "correct horse"]) {
        const file = await k.writeSettings(groups, password);
        assert.equal(k.isSealed(file), !!password);
        const read = await k.readSettings(file, password);
        assert.equal(read.unknown, 0);
        assert.deepEqual(read.groups.map(g => g.kind).sort(), groups.map(g => g.kind).sort());
        if (password) {
            await assert.rejects(k.readSettings(file, "wrong"), /Wrong password/);
            await assert.rejects(k.readSettings(file), /has a password/);
            assert.ok(!Buffer.from(file).includes(Buffer.from("Secret_1")));
        }
        await assert.rejects(k.readSettings(file.subarray(0, file.length - 3), password), k.Refused);
    }
    await assert.rejects(k.readSettings(new Uint8Array(0)), /not a settings file/);
    await assert.rejects(k.readSettings(bytes(100)), k.Refused);
});

await test("items of a newer viewer are counted and left", async () => {
    k.keepIn(room());
    fillBrowser();
    const file = await k.writeSettings(k.everything());
    // an item whose pack has an id nobody knows: that id is written over the pack's own
    const newer = await k.writeSettings([{ kind: "Watchdog", pack: k.load("Watchdog") }]);
    const at = newer.length - k.bytesOf("Watchdog", k.load("Watchdog")).length;
    newer[at] = 0xfe;
    const tail = newer.subarray((await k.writeSettings([])).length);
    const read = await k.readSettings(k.join([file, tail]));
    assert.equal(read.unknown, 1);
    assert.equal(read.groups.length, k.everything().length);
});

await test("export of one browser, import into another", async () => {
    const one = room(), two = room(), records = library(), others = library();
    k.keepIn(one);
    fillBrowser();
    const key = keyOf(1);
    assert.ok(k.storeKey(key));
    await records.add({ name: "good board", made: 1_700_000_000_000, seconds: 5, edges: 12 }, bytes(200_000));

    const open = await k.readSettings(await k.writeSettings(await k.collect(records, false)));
    assert.ok(!open.groups.some(g => g.kind === "LanKey"));
    assert.deepEqual([...open.groups.find(g => g.kind === "Gateways").pack.addresses], ["192.168.1.7:8510", "127.0.0.1:8510"]);
    const full = await k.readSettings(await k.writeSettings(await k.collect(records, true), "pw"), "pw");
    assert.ok(full.groups.some(g => g.kind === "LanKey"));

    k.keepIn(two);
    k.save("Watchdog", pack("Watchdog", p => { p.below = 9; }));
    k.save("Gateways", pack("Gateways", p => { p.addresses = ["10.0.0.2:8510/own", "192.168.1.7:8510/known"]; }));
    k.save("Math", pack("Math", p => { p.instrument = "ZT703S"; p.expression = "ch1+ch2"; }));
    const without = await k.plan(open, others);
    assert.ok(without.replaced.some(g => g.kind === "Watchdog"));
    assert.ok(without.added.some(g => g.kind === "Page"));
    assert.ok(await k.apply(without, others));
    assert.equal(k.load("Watchdog").below, 1.5);
    assert.equal(k.load("Math", "ZT703S").expression, "ch1+ch2", "what the file has not stays");
    assert.deepEqual([...k.load("Gateways").addresses], ["192.168.1.7:8510/known", "127.0.0.1:8510", "10.0.0.2:8510/own"]);
    assert.equal(k.storedKeys().length, 0);
    assert.equal(others.entries.length, 1);
    assert.deepEqual(others.records.get(1), bytes(200_000));

    const again = await k.plan(open, others);
    assert.deepEqual([again.replaced.length, again.added.length, again.references.length], [0, 0, 0], "a second import changes nothing");

    assert.ok(await k.apply(await k.plan(full, others), others));
    assert.equal(k.storedKeys().length, 1);
    assert.deepEqual(k.storedKeys()[0].secret, key.secret);
    assert.equal(k.load("Gateways").addresses[0], "192.168.1.7:8510/Secret_1");

    k.freeze();
    assert.equal(k.save("Watchdog", k.fresh("Watchdog")), false, "nothing is written over what was imported");
    k.keepIn(two);
});

await test("the released settings file is still read", async () => {
    const golden = path.join(root, "data/settings-1.adh");
    if (process.env.WRITE) {
        k.keepIn(room());
        fillBrowser();
        const records = library();
        await records.add({ name: "good board", made: 1_700_000_000_000, seconds: 5, edges: 12 }, bytes(1000));
        k.storeKey(keyOf(1));
        writeFileSync(golden, await k.writeSettings(await k.collect(records, true)));
    }
    k.keepIn(room());
    const read = await k.readSettings(new Uint8Array(readFileSync(golden))), records = library();
    assert.equal(read.unknown, 0);
    assert.ok(await k.apply(await k.plan(read, records), records));
    assert.equal(k.load("Page").language, "ru");
    assert.equal(k.load("Panel", "VDS3102").time_div, 7);
    assert.equal(k.load("XY", "VDS3102").y.expression, "ch1/lp:10k");
    assert.equal(k.load("Sequence").captures, 100000);
    assert.equal(k.storedKeys().length, 1);
    assert.equal(records.entries[0].name, "good board");
});

await test("the names of before become packs and go", async () => {
    const browser = room();
    k.keepIn(browser);
    for (const [name, value] of Object.entries({
        "adhocscope.ui": "ru", "adhocscope.lang": "de", "adhocscope.date": "dmy.", "adhocscope.hours": "24", "adhocscope.voice": "0",
        "adhocscope.slots": "1,3,5", "panel.stowed": "1", "panel.logger": "1", "panel.bode": "0",
        "adhocscope.gateways": "127.0.0.1:8510/k\n10.0.0.2:8510", "adhocscope.instrument": "not a number",
        "adhocscope.panel.VDS3102": JSON.stringify(settings), "adhocscope.panel.broken": "{",
        "adhocscope.math.VDS3102": "ch1-ch2", "adhocscope.xy.VDS3102": "ch1\n\nch2\n\nInfinity",
        "adhocscope.voltmeter": JSON.stringify({ on: false, width: 40, color: "#102030" }), "adhocscope.live": "trend,5000,5",
        "watchdog.limits": JSON.stringify({ low: "1.5", high: "" }), "bode.reference": JSON.stringify({ hz: [10, 20], volts: [1, 2] }),
        "analysis": "uart", "analysis.uart.baud": "9600", "someone.else": "kept",
    })) browser.setItem(name, value);
    k.convertKept(browser);
    const page = k.load("Page");
    assert.deepEqual([page.language, page.voice_language, page.date, page.hours, page.say_aloud, page.panel_stowed], ["ru", "de", 2, 1, false, true]);
    assert.deepEqual([...page.open_folds], ["logger"]);
    assert.deepEqual([...page.measurements.array().subarray(0, page.measurements.size)], [1, 3, 5]);
    assert.deepEqual([...k.load("Gateways").addresses], ["127.0.0.1:8510/k", "10.0.0.2:8510"]);
    assert.equal(k.load("Panel", "VDS3102").level, 1.25);
    assert.equal(k.load("Math", "VDS3102").expression, "ch1-ch2");
    assert.equal(k.load("XY", "VDS3102").persistence, Infinity);
    assert.equal(Viewer.Viewer_.KeptVoltmeter.get.color(k.load("Voltmeter")), 0x102030);
    assert.equal(Viewer.Viewer_.KeptLive.get.rows(k.load("Live")), 5000);
    assert.equal(k.load("Watchdog").below, 1.5);
    assert.equal(k.load("Watchdog").above, undefined);
    assert.equal(k.load("BodeReference").raw_hz.size, 2);
    assert.equal(k.load("Analysis").chosen, "uart");
    assert.equal(k.load("Analysis").options[0].value, "9600");
    const left = [...browser.map.keys()].filter(n => !n.startsWith("adhocscope.kept."));
    assert.deepEqual(left.sort(), ["adhocscope.panel.broken", "panel.stowed", "someone.else"]);
});

await test("keys and the key file of the command line tool", async () => {
    k.keepIn(room());
    // the viewer makes its own secret only; the instrument makes its pair and tells the public key
    const secret = k.newSecret(), device = k.newSecret();
    assert.equal(secret.length, 32);
    assert.notDeepEqual(secret, device);
    const made = { key: { secret, instrument: k.publicOf(device), made: 1 } };
    const file = k.keyFile(made.key), told = JSON.parse(file);
    assert.deepEqual(Object.keys(told), ["format", "client_secret", "client_public", "device_public"]);
    assert.equal(told.format, "vds3102-noise-kk-1");
    const back = k.fromKeyFile(file);
    assert.deepEqual([back.secret, back.instrument], [made.key.secret, made.key.instrument]);
    for (const bad of ["", "{}", "null", file.replace("kk-1", "kk-2"), file.replace(told.client_public, told.device_public)])
        assert.throws(() => k.fromKeyFile(bad), /not a key file/);
    assert.ok(k.storeKey(made.key));
    assert.ok(k.keyFor(k.fingerprint(made.key.instrument)));
    k.dropKey(made.key);
    assert.equal(k.storedKeys().length, 0);
});

// ------------------------------------------------------------------------------------------------ the encrypted link

/** An instrument on the wire: it takes the handshake of `key`, greets with its link byte and sends back what it gets;
    with no key it is in the clear, greets and takes no notice of what comes. Returns what takes the viewer's bytes. */
function instrument(key, send, close) {
    if (!key) {
        setTimeout(() => send(Uint8Array.of(12)), 5);
        return () => { };
    }
    let inbox = new Uint8Array(0), seal, open, sent = 0, got = 0;
    const viewer = k.publicOf(key.secret);
    const record = plain => {
        const r = new Uint8Array(2 + plain.length + 16);
        r[0] = plain.length; r[1] = plain.length >> 8; r.set(plain, 2);
        seal.seal(sent++, r, 0, 2, r, 2, plain.length);
        return r;
    };
    return data => {
        inbox = k.join([inbox, data]);
        if (!seal) {
            if (inbox.length < 49) return;
            const handshake = Noise.NK.of(Noise.NK.PATTERN_KK, false, new TextEncoder().encode("AdHoc stream 1"), key.device, viewer);
            if (inbox[0] !== 48 || handshake.readMessage(inbox.subarray(1, 49)) !== 0) return close();
            const answer = new Uint8Array(49);
            answer[0] = 48;
            assert.equal(handshake.writeMessage(answer, 1), 48);
            [seal, open] = handshake.split();
            inbox = inbox.subarray(49);
            send(k.join([answer, record(Uint8Array.of(12))]));
        }
        while (inbox.length >= 2) {
            const n = inbox[0] | inbox[1] << 8;
            if (inbox.length < n + 18) return;
            const r = inbox.slice(0, n + 18);
            assert.ok(open.open(got++, r, 0, 2, r, 2, n), "a record of the viewer opens");
            inbox = inbox.subarray(n + 18);
            if (n) send(record(r.subarray(2, 2 + n)));
        }
    };
}

/** A port whose other side is that instrument. */
const wire = key => ({
    async open(receive, gone) {
        let dead = false;
        const take = instrument(key, b => queueMicrotask(() => { if (!dead) receive(b.slice()); }), () => queueMicrotask(() => { dead = true; gone("closed"); }));
        return { send: b => take(b.slice()), close: async () => { dead = true; } };
    },
});

const soon = (ms = 30) => new Promise(r => setTimeout(r, ms));

await test("the sealed port: bytes both ways, long ones in records", async () => {
    const key = keyOf(3), got = [];
    const line = await k.sealedPort(wire(key), key).open(b => got.push(...b), () => assert.fail("gone"));
    await soon();
    assert.deepEqual(got, [12], "the greeting");
    got.length = 0;
    const long = bytes(40_000);
    line.send(long);
    await soon();
    assert.deepEqual(Uint8Array.from(got), long);
    await line.close();
});

await test("the sealed port: another key, a link in the clear", async () => {
    await assert.rejects(k.sealedPort(wire(keyOf(3)), keyOf(4), 200).open(() => { }, () => { }), /did not take the key/);
    await assert.rejects(k.sealedPort(wire(undefined), keyOf(4), 200).open(() => { }, () => { }), /in the clear/);
});

/** The gateway as a WebSocket: `sealed` - it has /s; the instrument's key, undefined: in the clear. `over`: what
    /n says of the way to the instrument; `quiet` - /i says nothing although the link is in the clear. */
function gateway(sealed, key, seen, drops, over = sealed, quiet = false) {
    globalThis.fetch = async url => { seen.push(url.split("/").pop()); return { ok: true, text: async () => over ? "network" : "direct" }; };
    globalThis.WebSocket = class {
        static OPEN = 1;
        readyState = 0;
        constructor(url) {
            const path = url.split("/").pop();
            seen.push(path);
            setTimeout(() => {
                if (path === "s" && !sealed) { this.readyState = 3; this.onerror?.(); this.onclose?.(); return; }
                this.readyState = 1;
                const send = b => setTimeout(() => this.onmessage?.({ data: b.slice().buffer }), 1);
                if (path === "i" && (key || quiet)) this.take = () => { }; // the gateway itself says nothing to a sealed one
                else this.take = instrument(key, send, () => setTimeout(() => this.close(), 1));
                this.onopen?.();
                if (drops && path === "i") setTimeout(() => this.close(), 10); // the instrument let the gateway go
            }, 1);
        }
        send(b) { this.take(b.slice()); }
        close() { if (this.readyState === 3) return; this.readyState = 3; setTimeout(() => this.onclose?.(), 1); }
    };
}

async function reach(at, sealed, key, keys, drops, over, quiet) {
    const seen = [], got = [];
    gateway(sealed, key, seen, drops, over, quiet);
    // the silences the line waits for are wide enough for a busy computer: with 60 and 40 ms a late timer failed the test
    const line = await k.gatewayReach(at, () => keys, 400, 300).open(b => got.push(...b), () => { });
    await soon(120);
    await line.close();
    return { seen, got };
}

await test("through the gateway: in the clear, encrypted, without the key", async () => {
    let r = await reach("a:1", true, undefined, []);
    assert.deepEqual([r.seen, r.got], [["i"], [12]]);
    const key = keyOf(5);
    r = await reach("b:1", true, key, [keyOf(6), key]);
    assert.deepEqual(r.got, [12]);
    assert.deepEqual(r.seen, ["i", "s", "s", "s"], "the silence, the probe, a key that fails, the right one");
    r = await reach("b:1", true, key, [key]);
    assert.deepEqual(r.seen, ["s"], "no waiting the next time");
    await assert.rejects(reach("c:1", true, key, []), e => e instanceof k.LinkSealed && /import the key/.test(e.message));
    await assert.rejects(reach("d:1", true, key, [keyOf(7)]), e => e instanceof k.LinkSealed && /did not take/.test(e.message));
    r = await reach("f:1", true, key, [key], true);
    assert.deepEqual(r.got, [12], "let go while silent: still found to be encrypted");
    r = await reach("e:1", false, key, [key]); // a gateway without /s: the line of before stays
    assert.deepEqual([r.seen, r.got], [["i", "s"], []]);
    r = await reach("b:1", true, undefined, [key]).catch(e => e); // the encryption was turned off since
    assert.match(r.message, /in the clear/);
    // a key is held and the network speaks in the clear: the person is asked, once for the page
    await assert.rejects(reach("b:1", true, undefined, [key]), e => e instanceof k.LinkInClear && /posing/.test(e.message));
    k.acceptClear("b:1");
    r = await reach("b:1", true, undefined, [key]);
    assert.deepEqual([r.seen, r.got], [["i"], [12]]);
    await assert.rejects(reach("g:1", true, undefined, [key], false, undefined, true), e => e instanceof k.LinkInClear,
        "an open link that speaks late, through /s, is asked about too");
    r = await reach("h:1", false, undefined, [key]); // the gateway has the instrument on its cable
    assert.deepEqual([r.seen, r.got], [["i", "n"], [12]]);
});

await test("keys changed from the page over the network: the next dial goes straight the new way", async () => {
    const key = keyOf(8);
    await reach("i:1", true, undefined, []);
    k.linkChanged(true); // encryption was turned on from this page
    let r = await reach("i:1", true, key, [key]);
    assert.deepEqual([r.seen, r.got], [["s"], [12]], "no waiting for a greeting in the clear");
    k.linkChanged(false); // and off again: the open line is taken without a question, although a key is kept
    r = await reach("i:1", true, undefined, [key]);
    assert.deepEqual([r.seen, r.got], [["i"], [12]]);
});

await test("the zoom windows of an instrument, saved and in a settings file", async () => {
    k.keepIn(room());
    const zoom = k.fresh("Zoom");
    zoom.instrument = "VDS3102";
    zoom.windows = [1, 4].map(n => {
        const w = new Viewer.Viewer_.ZoomWindow();
        Object.assign(w, { Number: n, from_s: -2.5e-7 * n, to_s: 1.25e-3, view_from: 0.25, view_to: 0.75, x: 0.5, y: 0.25, width: 0.375, height: 0.25 });
        return w;
    });
    assert.ok(k.save("Zoom", zoom));
    const back = k.load("Zoom", "VDS3102");
    assert.equal(back.windows.length, 2);
    assert.deepEqual([back.windows[1].Number, back.windows[1].from_s, back.windows[1].to_s, back.windows[1].view_to, back.windows[1].width], [4, -1e-6, 1.25e-3, 0.75, 0.375]);
    const read = await k.readSettings(await k.writeSettings(k.everything()));
    assert.deepEqual(read.groups.map(g => g.kind), ["Zoom"]);
    assert.equal(read.groups[0].pack.windows[0].from_s, -2.5e-7);
});

console.log(`${passed} passed`);
