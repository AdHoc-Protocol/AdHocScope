// The whole build of this folder. Needs Node and, per target, one compiler; no make, shell, git or packages.
//   node build.mjs              the instrument's image    build/fnirsi_1013d.bin        ( arm-none-eabi-gcc )
//   node build.mjs virtual      the virtual instrument    build/dso1013-virtual[.exe]   ( clang )
//   node build.mjs test         the unit tests of the firmware's pure modules           ( clang )
// The last two on Windows and on 64-bit Linux, there with or without the 32-bit C library to build with ( multilib;
// without it the virtual instrument is built by gcc ).
// Environment: CROSS_COMPILE ( "arm-none-eabi-" ), CLANG ( "clang" ), PC_FW_BUILD ( 8 hex digits, the build identity ),
// SOURCE_DATE_EPOCH ( build time, also the clock's default ), BUILD_DIR ( where the results go, default build ),
// GEN_DIR ( the generated protocol, default ../../common/protocol/AdHocScope/InC/FNIRSI1013D ), JOBS ( compilers at a time: all processors, on Windows no more than 4 by default ).
import { spawn } from "node:child_process";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { availableParallelism } from "node:os";
import { basename, dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = dirname(fileURLToPath(import.meta.url));
const SCOPE = join(ROOT, "scope");
const TEST = join(ROOT, "test");
const OUT = resolve(process.env.BUILD_DIR ?? join(ROOT, "build"));
const CROSS = process.env.CROSS_COMPILE ?? "arm-none-eabi-";
const CLANG = process.env.CLANG ?? "clang";

/** Runs a program; its output is shown only when it fails ( or always with `show` ). */
function run(program, args, cwd = ROOT, show = false) {
    return new Promise((resolve, reject) => {
        const child = spawn(program, args, { cwd, stdio: ["ignore", "pipe", "pipe"] });
        const output = [];
        child.stdout.on("data", (d) => output.push(d));
        child.stderr.on("data", (d) => output.push(d));
        child.on("error", reject);
        child.on("close", (code) => {
            const text = Buffer.concat(output).toString();
            if (code !== 0) reject(new Error(`${basename(program)} exited with ${code} ${args.at(-1) ?? ""}\n${text}`));
            else {
                if (show && text) process.stdout.write(text);
                resolve(text);
            }
        });
    });
}

// On Windows 4 by default: the computer of the sources is shared with other work
const JOBS = Number(process.env.JOBS) || Math.min(availableParallelism(), process.platform === "win32" ? 4 : Infinity);

/** `jobs` run JOBS at a time. */
async function parallel(jobs) {
    let next = 0;
    const worker = async () => {
        while (next < jobs.length) await jobs[next++]();
    };
    await Promise.all(Array.from({ length: JOBS }, worker));
}

/** The files under `dir` ( to the depth given ) whose names end with `ending`. */
function files(dir, ending, depth = 0) {
    const found = [];
    for (const e of readdirSync(dir, { withFileTypes: true }))
        if (e.isDirectory()) { if (depth > 0) found.push(...files(join(dir, e.name), ending, depth - 1)); }
        else if (e.name.endsWith(ending)) found.push(join(dir, e.name));
    return found.sort();
}

// The linker script names the start object "*start.o": the extension is replaced, not extended
const objectOf = (dir, source) => {
    const under = source.startsWith(PROTOCOL) ? join("protocol", relative(PROTOCOL, source)) : relative(ROOT, source);
    return join(dir, under.slice(0, under.lastIndexOf(".")).replaceAll("\\", "_").replaceAll("/", "_") + ".o");
};

function buildTimeHeader(dir) {
    const t = new Date(process.env.SOURCE_DATE_EPOCH ? Number(process.env.SOURCE_DATE_EPOCH) * 1000 : Date.now());
    const defines = {
        COMPILE_YEAR: t.getUTCFullYear() % 100, COMPILE_MONTH: t.getUTCMonth() + 1, COMPILE_DAY: t.getUTCDate(),
        COMPILE_HOUR: t.getUTCHours(), COMPILE_MIN: t.getUTCMinutes(), COMPILE_SEC: t.getUTCSeconds(),
        PC_FW_BUILD: `0x${process.env.PC_FW_BUILD ?? "00000000"}u`,
    };
    mkdirSync(dir, { recursive: true });
    writeFileSync(join(dir, "build_time.h"),
        "#ifndef BUILD_TIME_H\n#define BUILD_TIME_H\n" +
        Object.entries(defines).map(([name, value]) => `#define ${name} ${value}\n`).join("") + "#endif\n");
}

// The generated code and its library. The chip takes the parts that need neither sockets nor an operating system; the
// computer also takes the library's Windows layer and the processor's CRC ( `keep` names what else it takes ). The
// code is made of common/protocol/AdHocScope.cs ( AdHocAgent ), not kept in git.
const PROTOCOL = resolve(process.env.GEN_DIR ?? join(ROOT, "../../common/protocol/AdHocScope/InC/FNIRSI1013D"));
const generated = () => files(join(PROTOCOL, "gen"), ".c", 1).filter((f) => !f.endsWith("ConnectionTCP.c"));
const library = (keep = []) => [
    ...files(join(PROTOCOL, "lib"), ".c"),
    ...files(join(PROTOCOL, "lib", "adhoc"), ".c"),
    ...files(join(PROTOCOL, "lib", "adhoc", "connection"), ".c", 2),
    ...files(join(PROTOCOL, "lib", "collections"), ".c"),
    join(PROTOCOL, "lib", "network", "failure.c"),
].filter((f) => {
    const name = basename(f);
    return keep.some((k) => name.startsWith(k)) || !name.startsWith("os_") && name !== "dns.c" &&
        !["_file.c", "_framing.c", "_avx2.c", "_sse2.c", "_sse42.c"].some((e) => name.endsWith(e));
});
// The computer builds take the library's OS files; the "does the file exist" the generated code asks is remote.c's
const flagsOf = (source) => basename(source) === "os_file.c" ? ["-Dadhoc·os·file·exists=os_file_exists_of_the_host"] : [];
const protocolIncludes = ["-I", PROTOCOL, "-I", join(PROTOCOL, "lib"), "-I", join(PROTOCOL, "lib", "collections")];

// ------------------------------------------------------------------------------------------------- the instrument
// Sources built for speed: capture, drawing, the signal maths and the link. The rest - menus, screens of settings and
// diagnostics, files - is built for size: it runs on a touch, and the smaller code leaves the instruction cache alone.
const HOT = new Set(("acal_live acal_track acq_view adc_cal bode_dsp cap_stage cdc_class diskio display_lib enc_heal " +
    "fpga_bus fpga_control fpga_log fx_fft fx_fft_tables interrupt live pc_decim pc_logring pc_mmu pc_seq pc_seq_hw " +
    "pc_transport pc_usbw peak_bars phos_map phosphor remote roll roll_view scope_functions sd_card_interface " +
    "sinc_view sinc_view_lut spectrum tb_view timer usb_interface").split(" "));

async function firmware() {
    const dir = join(OUT, "fw");
    rmSync(dir, { recursive: true, force: true });
    buildTimeHeader(dir);

    const cpu = ["-mcpu=arm926ej-s", "-mfloat-abi=soft"];
    const common = [...cpu, "-Wall", "-Wno-write-strings", "-Wno-char-subscripts", "-fno-stack-protector", "-DNO_STDLIB=1",
        "-ffunction-sections", "-fdata-sections", "-DPC_DEBUG=0", "-DPC_FORCE_CDC=1", "-DPC_FIFO_MAP=0", "-DPC_MMU=1",
        "-DPC_MMU_SRAM=1", "-I", dir, "-I", join(SCOPE, "adhoc"), ...protocolIncludes];
    const own = files(SCOPE, ".c").concat(files(join(SCOPE, "adhoc"), ".c"));
    const theirs = [...generated(), ...library()];
    const assembly = files(SCOPE, ".s");
    const objects = [];
    const compile = (source, flags) => {
        const object = objectOf(dir, source);
        objects.push(object);
        return async () => { await run(CROSS + "gcc", [...flags, "-c", "-o", object, source]); };
    };

    await parallel([
        ...own.map((f) => compile(f, [...common, HOT.has(basename(f, ".c")) ? "-O3" : "-Os"])),
        // The generated code is C17; its warnings are the generator's
        ...theirs.map((f) => compile(f, [...common, "-O3", "-std=gnu17", "-w", "-DNDEBUG"])),
        ...assembly.map((f) => compile(f, [...cpu, "-mthumb", "-x", "assembler-with-cpp", "-DPC_MMU=1", "-DPC_MMU_SRAM=1"])),
    ]);

    // strlen and strcpy come out of an archive: a source may define its own
    const support = join(dir, "libsupport.a");
    const members = objects.filter((o) => ["strlen", "strcpy"].some((n) => o.endsWith("_" + n + ".o")));
    await run(CROSS + "ar", ["rcs", support, ...members]);

    const elf = join(OUT, "fnirsi_1013d.elf");
    const raw = join(dir, "raw.bin");
    const bin = join(OUT, "fnirsi_1013d.bin");
    await run(CROSS + "gcc", [...cpu, "-nostdlib", "-T", join(SCOPE, "fnirsi_1013d.ld"), "-Wl,--gc-sections",
        `-Wl,-Map=${join(OUT, "fnirsi_1013d.map")}`, "-o", elf, ...objects.filter((o) => !members.includes(o)).sort(), support, "-lgcc"]);
    await run(CROSS + "objcopy", ["-O", "binary", elf, raw]);
    writeFileSync(bin, bootImage(readFileSync(raw)));
    await run(CROSS + "size", ["-A", "-d", elf], ROOT, false).then((text) => {
        for (const line of text.split("\n")) {
            const [section, size] = line.split(" ").filter(Boolean);
            if ([".text", ".data", ".bss", ".logring"].includes(section)) console.log(`${section.padEnd(9)}${size.padStart(9)}`);
        }
    });
    console.log(`image    ${String(readFileSync(bin).length).padStart(9)}  ${relative(process.cwd(), bin)}`);
}

/**
 * The Allwinner eGON boot image of a raw one: padded to 512 bytes, the header's length ( u32 at 16 ) rounded up to 512
 * and its checksum ( u32 at 12 ) - the sum of the words of that length with 0x5F0A6C39 in the checksum's place.
 */
function bootImage(raw) {
    const align = (v) => Math.ceil(v / 512) * 512;
    const image = Buffer.alloc(align(raw.length));
    raw.copy(image);
    const length = align(image.readUInt32LE(16));
    if (raw.length <= 96 || length > image.length) throw new Error("the image does not match its boot header");
    image.writeUInt32LE(length, 16);
    image.writeUInt32LE(0x5F0A6C39, 12);
    let sum = 0;
    for (let i = 0; i < length; i += 4) sum = (sum + image.readUInt32LE(i)) >>> 0;
    image.writeUInt32LE(sum, 12);
    return image;
}

// ------------------------------------------------------------------------------------------------- on the computer
const WINDOWS = process.platform === "win32";
const EXE = WINDOWS ? ".exe" : "";
// What the AdHoc library's sockets, locks and certificates name: the Windows SDK's own libraries, or those of Linux
const SYSTEM_LIBRARIES = WINDOWS ? ["-lws2_32", "-lwinmm", "-ladvapi32", "-lbcrypt", "-lcrypt32"] : ["-lm", "-lpthread"];
// A 64-bit Linux that can run 32-bit programs but has not the headers and start files to build them ( no multilib, as
// the tester image ): the headers of the 64-bit library serve both, virtual/start32.s is the entry point, and the
// program is linked with the 32-bit libraries it runs with
const NO_MULTILIB = !WINDOWS && ["x86_64-linux-gnu/", ""].every((d) => !existsSync(`/usr/include/${d}gnu/stubs-32.h`));
// 32 bit, so that the structures have the sizes they have on the chip.
const host = (dir) => [CLANG, ["-m32", "-std=gnu17", "-g", "-D_CRT_SECURE_NO_WARNINGS", "-DPC_DEBUG=0", "-DPC_FORCE_CDC=0",
    "-Wno-macro-redefined", "-iquote", SCOPE, "-iquote", TEST, "-I", dir]];

/** The firmware's session, heap, AdHoc layer and generated protocol with a mock of the hardware, over TCP. */
async function virtualInstrument() {
    const dir = join(OUT, "virtual");
    rmSync(dir, { recursive: true, force: true });
    buildTimeHeader(dir);
    const [clang, flags] = host(dir);
    // without multilib there is no 32-bit libatomic either, which clang asks for its 64-bit atomics: gcc does not
    const cc = NO_MULTILIB && !process.env.CLANG ? "gcc" : clang;
    const common = [...flags, "-O1", "-I", join(SCOPE, "adhoc"), ...protocolIncludes];
    if (NO_MULTILIB) {
        // the one header only multilib has: it lists the functions glibc does not have, none
        mkdirSync(join(dir, "include", "gnu"), { recursive: true });
        writeFileSync(join(dir, "include", "gnu", "stubs-32.h"), "");
        common.push("-I", join(dir, "include"), "-idirafter", "/usr/include/x86_64-linux-gnu", "-fno-pie", "-fno-stack-protector");
    }
    // The AdHoc layer gets the instrument's own heap, as on the chip: running out of it shows here
    const heap = ["malloc", "calloc", "realloc", "free", "aligned_alloc", "abort"].map((f) => `-D${f}=fw_${f}`);
    heap.push("-D_aligned_malloc=fw_aligned_malloc", "-D_aligned_free=fw_free",
        "-D_aligned_recalloc=fw_aligned_recalloc");    // the names Windows gives them
    // What the hardware mock implements and virt_hal.c makes real is renamed out of the way in the mock
    const mocked = ("ms delay_ms arm rx_read link_take_events tx_buffer tx_busy tx_submit tx_pump tx_idle_ms tx_abort dtr " +
        "enter_fel rx_pending rx_lend settings_reset reboot acq_poll force screen screen_bytes screen_rows").split(" ").map((f) => `-Dpc_hal_${f}=mock_hal_${f}`);
    const session = ("pc_cmds gen_pat enc_heal cap_stage pc_decim pc_seq adc_cal acal_track pc_ident pc_report pc_life " +
        "pc_logring disp_rate ui_fmt pc_protocol").split(" ").map((f) => join(SCOPE, f + ".c"));
    const adhoc = [join(SCOPE, "adhoc", "remote.c"), join(SCOPE, "adhoc", "logic.c"), join(SCOPE, "adhoc", "live.c"), join(SCOPE, "adhoc", "libc_shim.c"), ...generated(), ...library(["os_"])];
    const objects = [];
    const compile = (source, extra) => {
        const object = objectOf(dir, source);
        objects.push(object);
        return async () => { await run(cc, [...common, ...extra, ...flagsOf(source), "-c", "-o", object, source]); };
    };

    // an older tree's HAL hands the received bytes over by copy ( the measurements' "before": docker/run.mjs )
    const hal = readFileSync(join(SCOPE, "pc_hal.h"), "utf8");
    const older = hal.includes("pc_hal_rx_read(uint8_t") ? ["-DPC_RX_COPIES"] : [];
    if (hal.includes("pc_hal_screen(")) older.push("-DPC_DARK_SCREEN");

    await parallel([
        ...session.map((f) => compile(f, ["-w"])),
        ...adhoc.map((f) => compile(f, ["-w", ...heap])),
        compile(join(TEST, "mock_hal.c"), ["-w", ...mocked]),
        compile(join(ROOT, "virtual", "virt_hal.c"), ["-Wall", "-Wno-pointer-sign", ...older]),
        compile(join(ROOT, "virtual", "unused_net.c"), ["-w"]),
    ]);
    const exe = join(OUT, "dso1013-virtual" + EXE);
    await run(cc, NO_MULTILIB
        ? ["-m32", "-nostdlib", "-no-pie", join(ROOT, "virtual", "start32.s"), ...objects,
            "/lib32/libm.so.6", "/lib32/libc.so.6", "/lib32/libgcc_s.so.1", "-Wl,--dynamic-linker,/lib/ld-linux.so.2", "-o", exe]
        : ["-m32", ...objects, ...SYSTEM_LIBRARIES, "-o", exe]);
    console.log(relative(process.cwd(), exe));
}

// Each test and the firmware sources it checks; "model" is the FPGA's bus model, "mock" the hardware mock.
const UI = "bode_ui bode_dsp fx_fft fx_fft_tables ui_fmt ui_menu ui_settings ui_ctrl ui_meas disp_rate font_2 font_3 font_5";
const BUS = "model fpga_bus fpga_counter fpga_log pc_logring";
const TESTS = {
    test_spec_fmt: "spec_fmt",
    test_adc_cal: "adc_cal pc_decim",
    test_acal_track: "acal_track adc_cal",
    test_cal_wizard: "cal_wiz cap_stage adc_cal ui_fmt font_2 font_3 font_5",
    test_enc_heal: "enc_heal",
    test_cap_stage: "cap_stage adc_cal",
    test_cap_hw: "cap_stage adc_cal",
    test_fpga_bus: "model fpga_bus fpga_counter pc_decim gen_pat",
    test_ui: UI,
    test_ui_diag: "ui_diag enc_heal cap_stage adc_cal ui_fmt font_2 font_3 font_5",
    test_touch_pick: "touch_pick",
    test_tb_view: "tb_view",
    test_slider_ov: "slider_ov slider_ov_draw tb_view " + UI,
    test_acq_view: "acq_view tb_view slider_ov",
    test_sinc_view: "sinc_view sinc_view_lut",
    test_spec_zoom: "spec_ladder",
    test_trig_ui: "trig_ui",
    test_peak_bars: "peak_bars phos_map pc_decim ui_ctrl",
    test_log: BUS,
    test_roll: BUS + " roll",
    test_seq: "pc_seq",
    test_phosphor: "phos_map",
    test_mmu: "pc_mmu",
    test_usbw: "pc_usbw",
    test_logic: "adhoc/logic",
    test_live: "adhoc/live",
    test_diag: "settings_check gen_pat enc_heal cap_stage pc_life pc_ident adc_cal mock pc_cmds pc_decim pc_seq acal_track " +
        "pc_report pc_protocol pc_logring disp_rate ui_fmt adhoc",
    test_settings: "settings_check adc_cal gen_pat",
    test_bode_sweep: "bode_sweep bode_dsp fx_fft fx_fft_tables",
};

async function tests() {
    const dir = join(OUT, "test");
    rmSync(dir, { recursive: true, force: true });
    buildTimeHeader(dir);
    const [cc, [, ...flags]] = host(dir);    // without -m32: the models use 128 bit integers
    // one command builds a test: the file with flags of its own is compiled once before
    const os = join(PROTOCOL, "lib", "adhoc", "os_file.c"), osObject = join(dir, "os_file.o");
    await run(cc, [...flags, "-O2", "-w", ...protocolIncludes, ...flagsOf(os), "-c", "-o", osObject, os]);
    const sources = {
        model: join(TEST, "fpga_model.c"), mock: join(TEST, "mock_hal.c"),
        adhoc: [join(SCOPE, "adhoc", "remote.c"), join(SCOPE, "adhoc", "logic.c"), join(SCOPE, "adhoc", "live.c"), ...generated(), ...library(["os_", "crc32c_sse42.c"]).filter((f) => f !== os), osObject, join(ROOT, "virtual", "unused_net.c")],
    };
    const failed = [];
    let passed = 0;

    await parallel(Object.entries(TESTS).map(([name, list]) => async () => {
        const exe = join(dir, name + EXE);
        try {
            await run(cc, [...flags, "-O2", "-w", "-DPC_HOST_TEST", "-o", exe, join(TEST, name + ".c"),
                "-I", join(SCOPE, "adhoc"), ...protocolIncludes,
                ...list.split(" ").flatMap((s) => sources[s] ?? join(SCOPE, s + ".c")),
                ...(!WINDOWS || list.includes("adhoc") ? SYSTEM_LIBRARIES : [])]);    // Linux: libm for every one
            await run(exe, [], TEST);
            passed++;
        } catch (e) {
            failed.push(`${name}: ${e.message.split("\n").slice(0, 12).join("\n")}`);
        }
    }));
    for (const f of failed) console.log(f);
    console.log(`${passed} of ${Object.keys(TESTS).length} tests passed`);
    if (failed.length) process.exitCode = 1;
}

const targets = { firmware, virtual: virtualInstrument, test: tests };
const target = targets[process.argv[2] ?? "firmware"];
if (!target) {
    console.error(`usage: node build.mjs [${Object.keys(targets).join(" | ")}]`);
    process.exit(2);
}
try {
    await target();
} catch (e) {
    console.error(e.message);
    process.exitCode = 1;
}
