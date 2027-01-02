// The demo as the page runs it: two choosers in the top line, the instrument and the signal on its inputs. A link names
// both ( ?instrument=<name>&demo&signal=<id> ); on a page that is open already #signal=<id> changes the signal. Entered
// from a connected instrument ( the signals are in the tools sheet too ), a third control goes back to it. In a
// frame of another page it takes neither the keyboard nor the wheel before it was touched.

import { DemoDevice } from "../core/demo.ts";
import { scenesOf } from "../core/demo-signals.ts";
import { settle, type Panel, type Settings } from "../core/panel.ts";
import { chooser, nameOfLink } from "./instruments.ts";
import { h, key, named, t } from "./ui";
import type { IconName } from "./icons.ts";

/** What the demo needs of the page. */
export interface DemoPage {
    panel(): Panel;
    /** The panel was set as a whole: the screen starts anew with it, and the instrument is told. */
    applied(): void;
    spectrum(on: boolean): void;
    /** The protocol the signal is read as; "" - the page tells it itself. */
    read(protocol: string): void;
}

const inHash = () => new URLSearchParams(location.hash.slice(1)).get("signal");

export class Demoing {
    private readonly signal = named(h("select"), t("Demo signal"));
    private readonly instrument = chooser(t("Instrument"));
    readonly el = h("div", { class: "demo-pick", hidden: true }, this.instrument, this.signal);
    private back: HTMLButtonElement | undefined;
    private demo: DemoDevice | undefined;
    private before: Settings | undefined; // the panel as it was before the demo: it is the user's
    private readonly page: DemoPage;

    constructor(page: DemoPage) {
        this.page = page;
        this.instrument.onchange = () => { // the page of that instrument comes, its demo running
            const url = new URL(location.href);
            url.hash = "";
            url.searchParams.set("instrument", nameOfLink(+this.instrument.value)!);
            url.searchParams.set("demo", "");
            url.searchParams.set("signal", this.signal.value);
            location.replace(url);
        };
        this.signal.onchange = () => {
            this.choose(this.signal.value);
            const url = new URL(location.href);
            url.hash = ""; // the same hash set again is a change again
            if (window.top === window && url.searchParams.has("demo")) url.searchParams.set("signal", this.signal.value);
            history.replaceState(null, "", url);
        };
        addEventListener("hashchange", () => { const id = inHash(); if (id && this.demo) this.choose(id); });
        if (window.top !== window && new URLSearchParams(location.search).has("demo")) framed();
    }

    /**
     * The demo begins on `device`, with `signal`, or with the one the link names. `from`: the instrument it was entered
     * from, and how to get back to it. Called before the device is started.
     */
    start(device: DemoDevice, signal?: string, from?: { symbol: IconName; back(): void }): void {
        this.back?.remove();
        this.back = from && key(from.symbol, t("Back to the instrument"), () => from.back(), t("Back"));
        if (this.back) this.el.append(this.back);
        this.before ??= structuredClone(this.page.panel().settings);
        this.demo = device;
        device.on("link", up => {
            if (device !== this.demo) return;
            this.el.hidden = !up;
            document.body.classList.toggle("demo", up);
            if (!up) this.end();
        });
        this.signal.replaceChildren(...scenesOf(device.profile).map(s => h("option", { value: s.id, textContent: t(s.name) })));
        this.choose(signal ?? inHash() ?? new URLSearchParams(location.search).get("signal") ?? this.signal.options[0]!.value);
    }

    private choose(id: string): void {
        const play = this.demo!.show(id), panel = this.page.panel();
        Object.assign(panel.settings, structuredClone(play.panel));
        settle(panel.settings);
        this.signal.value = play.id;
        this.page.read(play.protocol ?? "");
        this.page.applied();
        this.page.spectrum(!!play.spectrum);
    }

    private end(): void {
        this.demo = undefined;
        if (this.before) Object.assign(this.page.panel().settings, this.before);
        this.before = undefined;
        this.page.read("");
        this.page.spectrum(false);
        this.page.applied();
    }
}

/** In a frame: until it is touched the wheel scrolls the page around it. ( The keys go there anyway: nothing here asks
    for the focus. ) */
function framed(): void {
    document.documentElement.classList.add("framed");
    let touched = false;
    addEventListener("pointerdown", () => { touched = true; }, true);
    addEventListener("blur", () => { touched = false; });
    addEventListener("wheel", e => { if (!touched) e.stopImmediatePropagation(); }, { capture: true, passive: true });
}
