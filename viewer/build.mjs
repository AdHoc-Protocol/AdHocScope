// Builds the web page ( one file, everything inside ) into dist/.
//   node build.mjs            esbuild from node_modules ( npm install ), or from ESBUILD=<folder of the package>
// The protocol is the common one, generated into common/typescript ( common/protocol/AdHocScope.cs ). Node 23 or newer.
import { readFileSync, writeFileSync, mkdirSync, existsSync } from "node:fs";
import { pathToFileURL, fileURLToPath } from "node:url";
import path from "node:path";
import { check } from "./check.mjs";
import { ORDER } from "./lang/index.ts";

const root = path.dirname(fileURLToPath(import.meta.url));
const esbuild = await import(process.env.ESBUILD ? pathToFileURL(path.join(process.env.ESBUILD, "lib/main.js")).href : "esbuild");
const out = path.join(root, "dist");
mkdirSync(path.join(out, "web"), { recursive: true }); // alone in its folder: what a server of pages takes

// ------------------------------------------------------------------------------------------------ the page

const { errors, notes } = check();
if (errors.length) {
    for (const error of errors) console.error("error  " + error);
    console.error(`the page is not built: ${errors.length} conflicts in the files of the languages`);
    process.exit(1);
}
if (notes.length) console.log(`${notes.length} notes on the words of the languages: node viewer/check.mjs shows them`);

const script = async entry => (await esbuild.build({
    ...entry, bundle: true, platform: "browser", format: "iife", target: "es2022", minify: true, charset: "utf8",
    write: false, outdir: out, logLevel: "warning",
})).outputFiles[0].text.replaceAll("</script", "<\\/script");
const style = async file => (await esbuild.build({
    entryPoints: [file], loader: { ".woff2": "dataurl", ".woff": "dataurl" }, // the hands of the callouts go with the page
    bundle: true, minify: true, charset: "utf8", write: false, outdir: out, logLevel: "warning",
})).outputFiles[0].text;

const main = await script({ entryPoints: [path.join(root, "page/boot.ts")] });
const css = await style(path.join(root, "page/style.css"));
const blocks = [];
for (const lang of ORDER) {
    const hand = path.join(root, `lang/hand/${lang}.css`);
    const pack = await script({ stdin: {
        contents: `import voice from "./voice/${lang}.ts"; import ui from "./ui/${lang}.ts"; (globalThis.SCOPE_LANG ??= {})[${JSON.stringify(lang)}] = { voice, ui };`,
        resolveDir: path.join(root, "lang"), loader: "ts",
    } });
    blocks.push({ style: existsSync(hand) ? `<style data-lang="${lang}">${await style(hand)}</style>` : "", script: `<script data-lang="${lang}">${pack}</script>` });
}
const page = readFileSync(path.join(root, "page/index.html"), "utf8")
    .replace("/*STYLE*/", () => css)
    .replace("<!--HANDS-->", () => blocks.map(b => b.style).filter(Boolean).join("\n"))
    .replace("<!--PACKS-->", () => blocks.map(b => b.script).join("\n"))
    .replace("/*SCRIPT*/", () => main);
writeFileSync(path.join(out, "web/index.html"), page);
writeFileSync(path.join(out, "AdHocScope.html"), page); // to copy to a phone and open there as a file
console.log(`dist/web/index.html ${Buffer.byteLength(page)} bytes, the same as dist/AdHocScope.html`);
