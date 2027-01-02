// The panel put away ( page/panel.ts ): the tab, the key P, the swipes, a badge, the choice kept:
// `node client-web/test/panel.test.mjs`.
// The module imports nothing: a page that takes it takes this test with it.

import assert from "node:assert/strict";

const heard = {}, classes = new Set(), stored = new Map();
let way = "x", tabShown = true;
const element = () => ({
    attributes: {}, children: [],
    append(child) { this.children.push(child); },
    setAttribute(name, value) { this.attributes[name] = value; },
    contains(other) { return other === this; },
    closest: () => null,
    getClientRects: () => tabShown ? [{}] : [],
});
globalThis.window = globalThis;
globalThis.innerWidth = 1000;
globalThis.getComputedStyle = () => ({ getPropertyValue: () => way });
globalThis.localStorage = { getItem: k => stored.get(k) ?? null, setItem: (k, v) => void stored.set(k, v) };
globalThis.document = {
    createElement: element, createElementNS: element,
    addEventListener: (type, act) => (heard[type] ??= []).push(act),
    body: {
        classList: {
            add: c => classes.add(c), remove: c => classes.delete(c), contains: c => classes.has(c),
            toggle: (c, on) => on ? classes.add(c) : classes.delete(c),
        },
    },
};

const { Panel } = await import("../page/panel.ts");
const fresh = () => { for (const k of Object.keys(heard)) delete heard[k]; return new Panel("show it", "hide it"); };
const tell = (type, event) => { for (const act of heard[type] ?? []) act(event); };
/** A target that is, or stands in, all of `what`. */
const on = (...what) => ({ closest: selector => selector.split(", ").some(s => what.includes(s)) ? {} : null });
/** A finger ( or a mouse ) from `x0, y0` to `x1, y1`; says whether the screen under it was kept out. */
function drag(target, x0, y0, x1, y1, pointerType = "touch") {
    let kept = false;
    const event = (x, y) => ({ target, clientX: x, clientY: y, pointerId: 1, pointerType, isPrimary: true, stopPropagation: () => { kept = true; } });
    tell("pointerdown", event(x0, y0));
    tell("pointermove", event(x1, y1));
    tell("pointerup", event(x1, y1));
    return kept;
}
const press = (more = {}) => tell("keydown", { code: "KeyP", target: on(), preventDefault() { }, ...more });
let passed = 0;
const test = (name, run) => { stored.clear(); classes.clear(); way = "x"; tabShown = true; run(); passed++; console.log("ok  " + name); };

test("the tab puts the panel away and back, and the choice is kept", () => {
    const panel = fresh();
    assert.equal(panel.handle.title, "hide it (P)");
    panel.handle.onclick();
    assert.ok(panel.stowed && classes.has("stowed") && classes.has("stow-sliding"));
    assert.equal(panel.handle.title, "show it (P)");
    assert.equal(panel.handle.attributes["aria-expanded"], "false");
    assert.ok(fresh().stowed, "the next page starts as this one was left");
    panel.handle.onclick();
    assert.ok(!panel.stowed && !classes.has("stowed"));
});

test("the key P, but not with Ctrl and not where one types", () => {
    const panel = fresh();
    press({ ctrlKey: true });
    press({ target: on("input") });
    press({ target: on("dialog") });
    press({ code: "KeyO" });
    assert.ok(!panel.stowed);
    press();
    assert.ok(panel.stowed);
});

test("from the right edge leftwards the panel comes, and the screen does not move under the finger", () => {
    const panel = fresh();
    panel.set(true);
    assert.equal(drag(on(), 600, 300, 500, 300), false);
    assert.ok(panel.stowed, "a swipe in the middle of the screen is the screen's");
    drag(on(".mark"), 990, 300, 890, 300);
    assert.ok(panel.stowed, "a marker at the edge is the marker's");
    drag(on(), 990, 300, 985, 420);
    assert.ok(panel.stowed, "up and down is not this gesture");
    assert.equal(drag(on(), 990, 300, 890, 310), true);
    assert.ok(!panel.stowed);
});

test("rightwards over what is free of the panel puts it away", () => {
    const panel = fresh();
    drag(on(".stowable", "button"), 700, 300, 850, 300);
    assert.ok(!panel.stowed, "a key of the panel is a key");
    drag(on(".stowable"), 850, 300, 700, 300);
    assert.ok(!panel.stowed, "leftwards it is out already");
    drag(on(".stowable"), 700, 300, 850, 300, "mouse");
    assert.ok(!panel.stowed, "a mouse has the tab and the key");
    drag(on(".stowable"), 700, 300, 850, 300);
    assert.ok(panel.stowed);
});

test("under the screen: up and down on the tab", () => {
    const panel = fresh();
    way = "y";
    drag(panel.handle, 180, 700, 100, 705);
    assert.ok(!panel.stowed);
    drag(panel.handle, 180, 700, 185, 760);
    assert.ok(panel.stowed);
    drag(on(), 990, 300, 890, 300);
    assert.ok(panel.stowed, "no swipe from the side here");
    drag(panel.handle, 180, 700, 175, 640);
    assert.ok(!panel.stowed);
});

test("a badge brings the panel out with its card, and puts it away when the card is there", () => {
    const panel = fresh();
    let up = false, opened = 0;
    const card = { getClientRects: () => up && !panel.stowed ? [{}] : [] }, open = () => { up = true; opened++; };
    panel.press(card, open);
    assert.ok(!panel.stowed && opened === 1, "out with another card, or with none: the card comes");
    panel.press(card, open);
    assert.ok(panel.stowed && opened === 1, "its card is there: away");
    panel.press(card, open);
    assert.ok(!panel.stowed && opened === 2, "away: out again with the card");
    panel.set(true);
    panel.press(null, open);
    assert.ok(!panel.stowed && opened === 3);
});

test("no tab on the screen, no swipe", () => {
    const panel = fresh();
    tabShown = false;
    drag(on(".stowable"), 700, 300, 850, 300);
    assert.ok(!panel.stowed);
});

console.log(`${passed} passed`);
process.exit(0); // the timer of the slide is not waited for
