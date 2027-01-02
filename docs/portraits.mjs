// Draws the pictures of the instruments in pencil: <instrument folder>/docs/device.svg.
//   node docs/portraits.mjs
// One file for each instrument in docs/portraits/, named after its folder: it exports `title` and `draw( pencil )`,
// see pencil.mjs. The credits of the pictures are in docs/PHOTOS.md.

import { readdirSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { sheet } from "./pencil.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));

for (const file of readdirSync(path.join(here, "portraits")).filter(f => f.endsWith(".mjs"))) {
    const folder = file.slice(0, -4), { title, draw } = await import(pathToFileURL(path.join(here, "portraits", file)).href);
    const pencil = sheet(7);
    draw(pencil);
    writeFileSync(path.join(here, "..", folder, "docs", "device.svg"), pencil.svg(title));
}
