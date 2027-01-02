// The cut hands of the hints have every character the balloons write: `node client-web/test/fonts.test.mjs`.

import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { HANDS, fileOf, glyphs, tables, written } from "../fonts.mjs";

for (const [lang, font] of HANDS) {
    const look = glyphs(tables(readFileSync(fileOf(lang, font))).get("cmap"));
    const missing = written(lang).filter(code => !look(code)).map(code => String.fromCodePoint(code));
    assert.deepEqual(missing, [], `${lang}: run client-web/fonts.mjs, the hand lacks ${missing.join("")}`);
}
console.log(`${HANDS.length} passed`);
