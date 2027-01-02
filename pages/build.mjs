// Builds the site for GitHub Pages: the front page, and the one viewer as a page that starts in demo mode.
//   node build.mjs [<output folder>]        the default is pages/site
//       --repo=<folder>                     build from another copy of the repository ( default: this one )
//       --source=<address>                  the address of the repository that the site links to
// The generated code of the protocol is needed: run `AdHocAgent AdHocScope.cs` in common/protocol first.
// See README.md. Node 23 or newer.
import { spawnSync } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import path from "node:path";
import { instruments, shots } from "./instruments.mjs";
import { scenes } from "./scenes.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const option = name => args.find(a => a.startsWith(`--${name}=`))?.slice(name.length + 3);
const out = path.resolve(args.find(a => !a.startsWith("--")) ?? path.join(here, "site"));
const repo = path.resolve(option("repo") ?? path.join(here, ".."));
const source = (option("source") ?? "https://github.com/AdHoc-Protocol/AdHocScope").replace(/\/$/, "");
if (repo === out || repo.startsWith(out + path.sep)) throw new Error("the output folder cannot hold the repository");

const stop = text => { console.error(text); process.exit(1); };
const problems = []; // the site is written, but must not be published
const viewer = path.join(repo, "viewer");

const esbuildDir = [process.env.ESBUILD, path.join(here, "node_modules/esbuild"), path.join(viewer, "node_modules/esbuild")]
    .find(p => p && existsSync(path.join(p, "lib/main.js")));
if (!esbuildDir) stop("esbuild is not installed: run `npm install` in the folder pages, or set ESBUILD to the folder of the package");
const esbuild = await import(pathToFileURL(path.join(esbuildDir, "lib/main.js")).href);

const generated = path.join(repo, "common/typescript/protocol/Viewer/gen/Viewer.ts");
if (!existsSync(generated)) stop("no generated code of the protocol: run `AdHocAgent AdHocScope.cs` in common/protocol");

// ------------------------------------------------------------------------------------------------ what the sources say

/** A module of the viewer, bundled and imported: what it exports. */
async function load(file) {
    const built = await esbuild.build({ entryPoints: [file], bundle: true, format: "esm", platform: "node", write: false, logLevel: "warning" });
    return import("data:text/javascript;base64," + Buffer.from(built.outputFiles[0].contents).toString("base64"));
}

const described = [...readFileSync(generated, "utf8").matchAll(/const INSTRUMENT =\s*"([^"]*)"/g)].map(m => m[1]);
for (const name of described) if (!instruments.some(i => i.name === name)) problems.push(`${name}: in the protocol, not in instruments.mjs`);
for (const i of instruments) if (!described.includes(i.name)) problems.push(`${i.name}: in instruments.mjs, not in the protocol`);

const { PROTOCOLS } = await load(path.join(viewer, "page/protocols.ts"));
const decoders = PROTOCOLS.map(p => p.name); // as the root README counts them
const { ORDER: languages } = await import(pathToFileURL(path.join(viewer, "lang/index.ts")).href);

// the scenes of the demo: the front page may name only those the viewer has
const signalsFile = path.join(viewer, "core/demo-signals.ts");
const signals = existsSync(signalsFile) ? [...readFileSync(signalsFile, "utf8").matchAll(/\bid: "(\w+)",\s*name:/g)].map(m => m[1]) : [];
if (!signals.length) problems.push("no scenes found in viewer/core/demo-signals.ts: the signals of scenes.mjs cannot be checked");
else for (const s of scenes) if (!signals.includes(s.signal)) problems.push(`scenes.mjs: no signal "${s.signal}" in the viewer ( it has: ${signals.join(", ")} )`);

// ------------------------------------------------------------------------------------------------ the viewer

const built = path.join(viewer, "dist/AdHocScope.html");
const start = Date.now() - 2000; // the clock of a file system is coarse
const run = spawnSync(process.execPath, [path.join(viewer, "build.mjs")], {
    cwd: viewer, env: { ...process.env, ESBUILD: esbuildDir }, stdio: "inherit",
});
if (run.status !== 0 || !existsSync(built) || statSync(built).mtimeMs < start) stop(`viewer/build.mjs did not write the page ( exit ${run.status} )`);

// A published page has no gateway and, for a visitor, no instrument: it opens in demo mode whatever its address says -
// except while the page changes its screen to the instrument of a cable or a gateway. Opened by itself, not in the
// frame of the front page, it gets a way back there at the left of its top bar.
const BY = ["adhocscope.cable", "adhocscope.gateway"];
const mainSource = readFileSync(path.join(viewer, "page/main.ts"), "utf8");
for (const key of BY) if (!mainSource.includes(`"${key}"`)) problems.push(`the viewer no longer keeps "${key}": see the demo start in build.mjs`);
const DEMO = `<script>(() => {
    const at = new URL(location.href);
    let real = false;
    try { real = ${BY.map(key => `sessionStorage.getItem("${key}") !== null`).join(" || ")}; } catch { }
    if (real ? at.searchParams.has("demo") : !at.searchParams.has("demo")) {
        real ? at.searchParams.delete("demo") : at.searchParams.set("demo", "");
        history.replaceState(null, "", at);
    }
    if (window === top) addEventListener("load", () => {
        const bar = document.querySelector("header");
        if (!bar) return;
        const home = document.createElement("a");
        home.href = "../"; home.title = home.ariaLabel = "AdHocScope: the front page"; home.textContent = "⌂"; home.className = "key";
        home.style.cssText = "display:inline-flex;align-items:center;justify-content:center;min-width:40px;text-decoration:none;font-size:20px";
        bar.prepend(home);
    });
})();</script>`;

const page = readFileSync(built, "utf8");
const charset = page.indexOf(`charset="utf-8">`), head = charset < 0 ? 0 : page.indexOf("\n", charset) + 1;
if (!head) stop(`the page has no line with charset="utf-8": the demo start cannot be put in`);
for (const part of ["live", "img"]) rmSync(path.join(out, part), { recursive: true, force: true }); // nothing old must pass for new
mkdirSync(path.join(out, "live"), { recursive: true });
mkdirSync(path.join(out, "img"), { recursive: true });
writeFileSync(path.join(out, "live/index.html"), page.slice(0, head) + DEMO + "\n" + page.slice(head));

// ------------------------------------------------------------------------------------------------ licenses

// what esbuild puts into the page, so that the list cannot fall behind the viewer
const inputs = new Set();
for (const entry of ["page/boot.ts", "page/style.css",
    ...readdirSync(path.join(viewer, "lang/hand")).map(f => "lang/hand/" + f),
    ...languages.flatMap(l => [`lang/ui/${l}.ts`, `lang/voice/${l}.ts`])]) {
    if (!existsSync(path.join(viewer, entry))) continue;
    const result = await esbuild.build({
        entryPoints: ["viewer/" + entry], absWorkingDir: repo, bundle: true, write: false, metafile: true, outdir: "out",
        loader: { ".woff2": "dataurl", ".woff": "dataurl" }, platform: "browser", format: "iife", target: "es2022", logLevel: "silent",
    });
    for (const input of Object.keys(result.metafile.inputs)) inputs.add(input.replaceAll("\\", "/"));
}
for (const input of inputs) if (input.includes("node_modules/")) problems.push(`licenses: the page holds a package that licenses.html does not name: ${input}`);
const vendors = [...new Set([...inputs].map(i => /^viewer\/vendor\/([^/]+)\//.exec(i)?.[1]).filter(Boolean))].sort();
const NAMES = {
    uplot: "AdHoc-uPlot", roughjs: "Rough.js", "coming-soon": "Coming Soon (handwritten font)", neucha: "Neucha (font)",
    yomogi: "Yomogi (font)", gaegu: "Gaegu (font)", "lxgw-wenkai-tc": "LXGW WenKai TC (font)", "ma-shan-zheng": "Ma Shan Zheng (font)",
};

const escape = text => text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");

/** Each distinct text once, under the names of all that use it. */
const texts = new Map();
const license = (title, file) => {
    if (!existsSync(file)) return problems.push(`licenses: ${path.relative(repo, file)} is not there`);
    const text = readFileSync(file, "utf8").replaceAll("\r\n", "\n").trim();
    texts.set(text, (texts.get(text) ?? new Set()).add(title));
};
const lib = "common/typescript/protocol/Viewer/lib";
if ([...inputs].some(i => i.startsWith(lib + "/"))) {
    license("AdHoc protocol runtime library: notice", path.join(repo, lib, "NOTICE"));
    license("AdHoc protocol runtime library: license", path.join(repo, lib, "LICENSE.md"));
} else problems.push(`licenses: the runtime library is not under ${lib} any more`);
license("Code generated from the protocol description: grant", path.join(repo, lib, "../LICENSE-GRANT.md"));
for (const v of vendors) license(NAMES[v] ?? v, path.join(viewer, "vendor", v, "LICENSE"));
license("Pictures of the instruments", path.join(repo, "docs/PHOTOS.md"));

// ------------------------------------------------------------------------------------------------ the front page

const template = path.join(here, "template");
const fill = (text, values) => text.replace(/\{\{([A-Z_]+)\}\}/g, (all, key) => values[key] ?? stop(`template: nothing for ${all}`));
const picture = i => `img/${i.folder}${path.extname(i.picture)}`;

/** A picture of the viewer taken by thumbs.mjs, or nothing when there is none yet. */
const thumb = (name, alt, cls) => {
    const file = path.join(here, "thumbs", name + ".png");
    if (!existsSync(file)) { problems.push(`no picture thumbs/${name}.png: run thumbs.mjs, then build again`); return ""; }
    copyFileSync(file, path.join(out, "img", name + "-view.png"));
    return `<img${cls ? ` class="${cls}"` : ""} src="img/${name}-view.png" alt="${escape(alt)}" width="640" height="400" loading="lazy">`;
};
const demo = i => `live/?instrument=${encodeURIComponent(i.name)}&amp;demo`;

const card = i => {
    copyFileSync(path.join(repo, i.folder, "docs", i.picture), path.join(out, picture(i)));
    const [rate, ...rest] = i.specs.split(", ");
    return `    <li class="card">
      <a class="screen" href="${demo(i)}" title="Open the demo of the ${escape(i.title)}">
        ${thumb(i.folder, `The viewer with the screen of the ${i.title}`, "view")}
        <img class="device" src="${picture(i)}" alt="The ${escape(i.title)}" loading="lazy">
        <span class="rate">${rate}</span>
      </a>
      <div class="body">
        <h3>${escape(i.title)}${i.real ? '<span title="The firmware ran on a real device">✓ real hardware</span>' : ""}</h3>
        <p>${escape(i.line)}</p>
        <p class="specs">${escape(rest.join(", ") || i.specs)}</p>
        <div class="go"><a class="play" href="${demo(i)}">▶ Live demo</a><button type="button" data-instrument="${escape(i.name)}">Show above</button><a href="${source}/tree/HEAD/${i.folder}">Firmware, docs →</a></div>
      </div>
    </li>`;
};

const tried = scenes.map(s => {
    const i = instruments.find(i => i.name === s.instrument);
    if (!i) stop(`scenes.mjs: no instrument "${s.instrument}"`);
    return `    <li><button type="button" data-instrument="${escape(s.instrument)}" data-signal="${escape(s.signal)}" aria-pressed="false">
      ${thumb("try-" + s.signal, s.title)}
      <b>${escape(s.title)}</b><span>${escape(s.text)}</span><em>${escape(i.title)} ↑</em>
    </button></li>`;
});

const shot = ([file, title, text]) => {
    const name = file.split("/")[0] + "-" + path.basename(file);
    copyFileSync(path.join(repo, file), path.join(out, "img", name));
    return `    <button type="button"><img src="img/${name}" alt="${escape(title)}" loading="lazy"><b>${escape(title)}</b><span>${escape(text)}</span></button>`;
};

const first = scenes[0]?.instrument ?? "STM32G431";
for (const name of ["site.css", "hero.js", "site.js"]) copyFileSync(path.join(template, name), path.join(out, name));
const front = fill(readFileSync(path.join(template, "index.html"), "utf8"), {
    SOURCE: source,
    INSTRUMENTS: String(instruments.length),
    DECODERS: String(decoders.length),
    BUSES: escape(decoders.join(", ")),
    LANGUAGES: String(languages.length),
    FIRST: escape(first),
    TRY: tried.join("\n"),
    CARDS: instruments.map(card).join("\n"),
    SHOTS: shots.map(shot).join("\n"),
});
writeFileSync(path.join(out, "index.html"), front);

writeFileSync(path.join(out, "licenses.html"), `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>AdHocScope: licenses and picture credits</title>
<link rel="icon" href="data:,">
<link rel="stylesheet" href="site.css">
</head>
<body class="plain">
<h1>Licenses and picture credits</h1>
<p><a href="./">← AdHocScope</a></p>
<p>The live viewer of this site is compiled code: the viewer, the code that the AdHoc generator writes from the protocol
description, the AdHoc protocol runtime library, ${escape(vendors.map(v => NAMES[v] ?? v).join(", "))}. The licenses of
the firmware of each instrument are described in the <a href="${source}#licenses">repository</a>; the site holds no
firmware.</p>
${[...texts].map(([text, titles]) => `<h2>${escape([...titles].join(", "))}</h2>\n<pre>${escape(text)}</pre>`).join("\n")}
</body>
</html>
`);
writeFileSync(path.join(out, ".nojekyll"), ""); // GitHub Pages serves the files as they are

// ------------------------------------------------------------------------------------------------ the links

/** The anchors GitHub gives the headings of a text. */
const anchors = file => new Set(readFileSync(file, "utf8").split("\n").filter(l => /^#{1,6} /.test(l))
    .map(l => l.replace(/^#+ /, "").trim().toLowerCase().replace(/[^\p{L}\p{N} _-]/gu, "").replaceAll(" ", "-")));
for (const name of ["index.html", "licenses.html"]) {
    const text = readFileSync(path.join(out, name), "utf8");
    for (const [, link] of text.matchAll(/(?:href|src)="([^"]*)"/g)) {
        if (link.startsWith(source)) { // into the repository: the file and the heading must be there
            const [file, anchor] = link.slice(source.length).replace(/^\/(tree|blob)\/HEAD/, "").split("#");
            const target = path.join(repo, file.replace(/\.git$/, ""));
            if (!existsSync(target)) problems.push(`${name}: the repository has no ${file}`);
            else if (anchor && !anchors(statSync(target).isDirectory() ? path.join(target, "README.md") : target).has(anchor))
                problems.push(`${name}: no heading for #${anchor} in ${file || "README.md"}`);
        } else if (!/^(https?:|data:)/.test(link)) {
            const [file, anchor] = link.split("?")[0].split("#");
            const target = path.join(out, file || name, !file || !file.endsWith("/") ? "" : "index.html");
            if (!existsSync(target)) problems.push(`${name}: ${link} leads nowhere`);
            else if (anchor && !readFileSync(statSync(target).isDirectory() ? path.join(target, "index.html") : target, "utf8").includes(`id="${anchor}"`))
                problems.push(`${name}: ${link}: no such place`);
        }
    }
}

console.log(`\nthe site is in ${out}: ${instruments.length} instruments, ${scenes.length} things to try, ${decoders.length} decoders, ${vendors.length} third-party parts`);
if (problems.length) {
    console.error("NOT ready to publish:\n  " + [...new Set(problems)].join("\n  "));
    process.exitCode = 1;
}
