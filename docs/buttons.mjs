// Draws the hand that invites the reader to open a folded part of the README files: docs/open-hand.svg.
//   node docs/buttons.mjs
// GitHub does not let a page style the triangle of a folded part, so a picture with its own animation stands next to it.
// The hand points to the right, turns down and comes back, again and again: a picture cannot know if the part is open.
// The middle of the drawn hand is not where the text anchor and the baseline are. MIDDLE is measured in Segoe UI Emoji,
// in parts of the font size, and the character is placed so that this point is the middle of the turn.

import { writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const SIZE = 30, MIDDLE = { x: 0.0175, y: -0.315 };
const x = (24 - MIDDLE.x * SIZE).toFixed(2), y = (24 - MIDDLE.y * SIZE).toFixed(2);

const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48" width="48" height="48"><title>open</title>
<style>
.hand { transform-origin: 24px 24px; animation: turn 2s ease-in-out infinite; }
@keyframes turn { 0%, 20% { transform: rotate(0deg); } 45%, 80% { transform: rotate(90deg); } 100% { transform: rotate(0deg); } }
</style>
<g class="hand"><text x="${x}" y="${y}" font-size="${SIZE}" text-anchor="middle" font-family="Segoe UI Emoji, Apple Color Emoji, Noto Color Emoji, sans-serif">👉</text></g>
</svg>
`;
writeFileSync(path.join(path.dirname(fileURLToPath(import.meta.url)), "open-hand.svg"), svg);
