// Builds everything the computer needs into dist/:
//   index.html      the page, one file with everything inside ( Chrome and Edge, a computer or an Android phone )
//   tester.mjs      the command line
//   test.mjs        the check of the whole chain against the simulator
//   usb-pipe        the helper of the command line for the board
//   tester-sim      the firmware on this computer against a simulated part ( ../firmware/sim )
//   bench.mjs       what the console costs, per operation ( node --expose-gc )
//   board.mjs       what can be checked on the real board over USB
//   swd.mjs         and what shows only from inside the chip, with an ST-Link
// OUT=<folder> puts it all elsewhere. PARTS=js - the JavaScript only, PARTS=c - the two programs in C only; where there
// is no esbuild, only they are built. CFLAGS=<options> are added to those of the compiler ( sanitizers ).
//
//   node build.mjs      esbuild from node_modules ( npm install ), or from ESBUILD=<folder of the package>
// The protocol must be generated first ( ../protocol/G474Tester.cs ). Node 23 or newer, clang or gcc for the two programs.

import { readFileSync, writeFileSync, mkdirSync, existsSync, readdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { pathToFileURL, fileURLToPath } from "node:url";
import path from "node:path";

const root = path.dirname(fileURLToPath(import.meta.url));
const wanted = (process.env.PARTS || "js,c").split(",");
const out = process.env.OUT ? path.resolve(process.env.OUT) : path.join(root, "dist");
mkdirSync(out, { recursive: true });
const esbuild = wanted.includes("js") ? await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild")
    .catch(e => {
        // asked for by name and not found is an error; otherwise this is a place with no esbuild at all
        if (process.env.PARTS || process.env.ESBUILD || e.code !== "ERR_MODULE_NOT_FOUND") throw e;
        console.log("no esbuild: only the programs in C are built");
    }) : undefined;
if (esbuild) await scripts();

// ------------------------------------------------------------------------------------------------ the page and the command line

async function scripts() {
    // the files of the languages of the page; a copy of the sources without check.mjs ( the container ) has none to ask
    const checker = path.join(root, "check.mjs");
    if (existsSync(checker)) {
        const { errors } = (await import(pathToFileURL(checker).href)).check();
        if (errors.length) {
            for (const error of errors) console.error("error  " + error);
            console.error(`the page is not built: ${errors.length} conflicts in the files of the languages`);
            process.exit(1);
        }
    }
    const bundle = async (entry, extra) => (await esbuild.build({
        entryPoints: [path.join(root, entry)], bundle: true, minify: true, charset: "utf8", write: false, outdir: out, logLevel: "warning", ...extra,
    })).outputFiles[0].text;

    const script = (await bundle("page/main.ts", { platform: "browser", format: "iife", target: "es2022" })).replaceAll("</script", "<\\/script");
    const style = await bundle("page/style.css", {});
    const page = readFileSync(path.join(root, "page/index.html"), "utf8")
        .replace("/*STYLE*/", () => style)
        .replace("/*SCRIPT*/", () => script);
    writeFileSync(path.join(out, "index.html"), page);
    console.log(`dist/index.html ${Buffer.byteLength(page)} bytes`);

    for (const [entry, name] of [["cli.ts", "tester.mjs"], ["test.ts", "test.mjs"], ["bench.ts", "bench.mjs"], ["test/board.ts", "board.mjs"], ["test/swd.ts", "swd.mjs"]]) {
        await esbuild.build({
            entryPoints: [path.join(root, entry)], bundle: true, platform: "node", format: "esm", target: "node22",
            outfile: path.join(out, name), charset: "utf8", logLevel: "warning",
        });
        console.log("dist/" + name);
    }
}

// ------------------------------------------------------------------------------------------------ the programs in C

const exe = name => path.join(out, name + (process.platform === "win32" ? ".exe" : ""));
const compiler = wanted.includes("c") ? [process.env.CC, "clang", "gcc", "cc"].find(c => c && spawnSync(c, ["--version"]).status === 0) : undefined;
const extra = (process.env.CFLAGS ?? "").split(" ").filter(Boolean);

function compile(name, args) {
    const r = spawnSync(compiler, [...args, ...extra, "-o", exe(name)], { stdio: "inherit" });
    // a program that is running cannot be written over: the one that is there stays
    if (r.status !== 0 && !existsSync(exe(name))) process.exit(1);
    if (r.status === 0) console.log("dist/" + path.basename(exe(name)));
}

if (wanted.includes("c") && !compiler) console.log("no C compiler: usb-pipe and tester-sim are not built");
else if (compiler) {
    console.log(`C: ${compiler} ${extra.join(" ")}`);
    compile("usb-pipe", ["-O2", "-Wall", path.join(root, "usb_pipe.c"),
        ...(process.platform === "win32" ? ["-lsetupapi", "-lwinusb", "-lwinmm"] : [])]);

    // the simulator: the firmware as it is, with the circuit in place of the chip
    const firmware = path.join(root, "../firmware"), device = path.join(root, "../protocol/G474Tester/InC/Device");
    const sources = (dir, deep = false) => readdirSync(dir, { recursive: deep }).map(String).filter(f => f.endsWith(".c")).map(f => path.join(dir, f));
    const library = ["lib", "lib/adhoc", "lib/collections"].flatMap(d => sources(path.join(device, d)))
        .concat(sources(path.join(device, "lib/adhoc/connection"), true), path.join(device, "lib/network/failure.c"))
        .filter(f => !/crc32c_arm\.c$/.test(f));
    const generated = sources(path.join(device, "gen"), true).filter(f => !f.endsWith("ConnectionTCP.c"));
    compile("tester-sim", ["-O2", "-w", "-DNDEBUG", "-D_CRT_SECURE_NO_WARNINGS", "-Dmain=firmware_main", "-ffunction-sections", "-fdata-sections",
        // as on the board, what nothing calls is dropped: the parts of the library for an OS are not linked
        ...(process.platform === "win32" ? ["-Wl,/OPT:REF", "-Wl,/FORCE:UNRESOLVED", "-lws2_32", "-lcrypt32", "-liphlpapi", "-lbcrypt", "-ladvapi32"] : ["-Wl,--gc-sections"]),
        "-I" + path.join(firmware, "src"), "-I" + path.join(firmware, "platform"), "-I" + path.join(firmware, "sim"),
        "-I" + device, "-I" + path.join(device, "lib"), "-I" + path.join(device, "lib/collections"),
        ...[...generated, ...library], path.join(firmware, "src/app.c"), path.join(firmware, "src/tester.c"),
        path.join(firmware, "platform/heap.c"), path.join(firmware, "sim/hw_sim.c"), path.join(firmware, "sim/sim_main.c"),
        // after what needs it: GNU ld takes the libraries in the order they are named
        ...(process.platform === "win32" ? [] : ["-lm"])]);
}
