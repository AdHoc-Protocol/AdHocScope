// The gateways a page can reach: the one that served it and those given to it before, each with the instrument it
// holds at the moment. An address is what a gateway prints when it starts.

import { addressOf, hostOf, ownGateway, probe } from "../core/gateway.ts";
import { nameOfLink } from "./instruments.ts";
import { h, t } from "./ui";
import { fresh, load, save } from "../core/kept.ts";

const MOST = 8;

/** The gateways that were reached before, the last first. */
export const listed = (): string[] => (load("Gateways")?.addresses ?? []).filter((a): a is string => !!a);

function keep(list: string[]): void {
    const pack = fresh("Gateways");
    pack.addresses = list.slice(0, MOST).map(a => a.slice(0, 200));
    save("Gateways", pack);
}

const others = (at: string) => listed().filter(g => hostOf(g) !== hostOf(at)); // one address a host and port

/** A gateway that was reached: the first of the list from now on. */
export const rememberGateway = (at: string): void => keep([at, ...others(at)]);

export class GatewayDialog {
    private readonly rows = h("div", { class: "gateways" });
    private readonly address = h("input", { type: "text", spellcheck: false, autocomplete: "off", placeholder: "127.0.0.1:8510/…" });
    private readonly el: HTMLDialogElement;
    private readonly use: (at: string) => void;

    constructor(use: (at: string) => void, refuse: (text: string) => void) {
        this.use = use;
        this.address.ariaLabel = this.address.title = t("Gateway address");
        const form = h("form", {}, this.address,
            h("div", { class: "keys" },
                h("button", { type: "submit", class: "key", textContent: t("Connect") }),
                h("button", { type: "button", class: "key", textContent: t("Close"), onclick: () => this.el.close() })));
        form.onsubmit = e => {
            e.preventDefault();
            const at = addressOf(this.address.value);
            if (at) this.go(at);
            else refuse(t("This is not the address of a gateway"));
        };
        this.el = h("dialog", {}, h("h4", {}, t("Gateway")), this.rows,
            h("p", { class: "note" }, t("A gateway prints its address when it starts")), form);
    }

    show(): void {
        if (!this.el.isConnected) document.body.append(this.el);
        this.fill();
        if (!this.el.open) this.el.showModal();
    }

    private go(at: string): void {
        this.el.close();
        this.address.value = "";
        this.use(at);
    }

    private fill(): void {
        const own = ownGateway();
        this.rows.replaceChildren(...[...(own ? [own] : []), ...(own ? others(own) : listed())].map(at => {
            const name = h("span", { textContent: "…" });
            void probe(at).then(link => name.textContent = link === undefined ? t("no answer") : nameOfLink(link) ?? t("no instrument"));
            const reach = h("button", { type: "button", class: "key", onclick: () => this.go(at) }, `${hostOf(at)} · `, name);
            const forget = at !== own && h("button", { type: "button", class: "key", textContent: "×", title: t("Forget"),
                ariaLabel: t("Forget"), onclick: () => { keep(others(at)); this.fill(); } });
            return h("div", { class: "keys" }, reach, forget);
        }));
    }
}
