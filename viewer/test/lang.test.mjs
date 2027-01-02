// The files of the languages hold no conflict: `node client-web/test/lang.test.mjs`. The same check runs before every
// build of the page; `node client-web/check.mjs` shows its notes too.

import assert from "node:assert/strict";
import { check } from "../check.mjs";
import { LANGS } from "../lang/index.ts";

assert.deepEqual(check().errors, []);
console.log(`${LANGS.length} passed`);
