// A chat in a browser reaches the instrument by a secret link: the gateway's server for outside, with its MCP server. All
// of its settings are here and nowhere else; the gateway keeps them, and takes them from a page of its own computer only
// ( /c ). From the internet that server is reached only by a tunnel the person runs; from the local network only when the
// person chooses that. The panel stands where it is looked for: in the AI card
// of the System sheet ( the AI key of the top line leads there ) and in "What an AI can do".

import { h, key, named, t } from "./ui.ts";

/** A box of settings; of: shows it for the gateway the page is joined to ( host:port, perhaps /key ), undefined: none.
    A gateway that does not let this page set them shows nothing. */
export function accessPanel(toast: (text: string, bad?: boolean) => void,
    changed: (open: boolean) => void = () => { }): { el: HTMLElement; of(gateway: string | undefined): void } {
    let at: string | undefined;
    let said = new Map<string, string>();

    const failed = (e: unknown) => toast((e as Error).message, true);
    const copy = (text: string) => void navigator.clipboard?.writeText(text).then(() => toast(t("Copied")), failed);
    const value = (name: string) => said.get(name) ?? "";
    const is = (name: string) => value(name) === "on";

    const note = (text = "") => h("p", { class: "note", textContent: text });
    const field = (title: string, control: HTMLElement) => h("label", { class: "entry" }, h("span", { textContent: title }), control);
    const tick = (title: string, change: (on: boolean) => void) => {
        const input = h("input", { type: "checkbox" });
        input.onchange = () => change(input.checked);
        return { el: h("label", { class: "flag" }, input, h("span", { textContent: title })), input };
    };

    const on = tick(t("Open access from outside"), wanted => {
        if (wanted && !confirm(is("lan") ? plain() : t("Open a second server of the gateway? Whoever learns the secret address can control the instrument and read the recordings."))) {
            on.input.checked = false;
            return;
        }
        change(`access=${wanted ? "on" : "off"}`);
    });
    const plain = () => t("Open to the local network? Everything, the secret too, crosses it as plain text (HTTP): who listens to that network can control the instrument.");
    const state = note();

    const whom = h("select", {}, h("option", { value: "off", textContent: t("This computer only (for a tunnel)") }), h("option", { value: "on", textContent: t("Local network") }));
    whom.onchange = () => {
        // a server that is off opens nothing: the question comes when it is switched on
        if (whom.value === "on" && is("access") && !confirm(plain())) { whom.value = "off"; return; }
        change(`lan=${whom.value}`);
    };
    const port = h("input", { type: "number", min: "1", max: "65535", step: "1" });
    port.onchange = () => change(`port=${port.value}`);

    const secret = named(h("input", { type: "password", spellcheck: false, autocomplete: "off" }), t("Secret"));
    secret.onchange = () => change(`secret=${secret.value.trim()}`);
    const renew = key("refresh", t("New secret"), () => {
        if (confirm(t("Replace the secret? All who came by the old address are disconnected."))) change("secret=new");
    }, t("New secret"));
    const link = named(h("input", { type: "password", readOnly: true, spellcheck: false }), t("Address for a chat and a browser"));
    const reveal = tick(t("Show the secret"), shown => { secret.type = link.type = shown ? "text" : "password"; });

    const address = h("input", { type: "url", placeholder: "https://….trycloudflare.com" });
    address.onchange = () => change(`address=${address.value.trim()}`);
    const command = h("code");
    const tunnel = h("div", {}, field(t("Public address of the tunnel"), address),
        note(t("Tunnel, for example Cloudflare:")), h("div", { class: "pasted" }, command, key("copy", t("Copy"), () => copy(command.textContent ?? ""))));

    const addresses = note();
    const network = h("div", {}, addresses,
        note(t("If another computer cannot open the address, let the gateway through the firewall of this computer.")));

    const here = h("code");
    const settings = h("div", {},
        on.el, state,
        field(t("Open to"), whom), field(t("Port"), port),
        field(t("Secret"), secret), h("div", { class: "keys" }, reveal.el, renew),
        tunnel, network,
        note(t("Address for a chat and a browser")), h("div", { class: "pasted" }, link, key("copy", t("Copy"), () => copy(link.value))),
        h("p", { class: "safety", textContent: t("Whoever knows this address controls the instrument: keep it like a password.") }),
        note(t("A chat program on this computer needs no secret:")),
        h("div", { class: "pasted" }, here, key("copy", t("Copy"), () => copy(here.textContent ?? ""))));

    const box = h("details", { class: "access", hidden: true, open: true },
        h("summary", { textContent: t("AI in a browser: access by a secret link (MCP)") }),
        note(t("A chat in a browser (Claude, ChatGPT, Gemini, Grok) connects to this link as to an MCP server. Switch the access on, start a tunnel and add the link to the chat.")),
        settings);
    box.ontoggle = () => { if (box.open) void ask().catch(() => { }); };

    /** Where the chat and the browser far away go: at the tunnel once its address is told, else at the port; in a local
        network at this computer's first address. */
    function outside(): string {
        if (is("lan")) return `http://${value("here").split(" ")[0] || "127.0.0.1"}:${value("port")}/${value("secret")}/`;
        const from = value("address");
        return `${!from ? `http://127.0.0.1:${value("port")}` : from.includes("://") ? from : `https://${from}`}/${value("secret")}/`;
    }

    /** The lines `name=value` the gateway answers with. */
    function show(text: string): void {
        said = new Map(text.split("\n").filter(Boolean).map(l => [l.slice(0, l.indexOf("=")), l.slice(l.indexOf("=") + 1)] as const));
        on.input.checked = is("access");
        state.textContent = !is("access") ? t("Off")
            : !is("listening") ? t("On, but not listening: the port is taken")
                : is("lan") ? `${t("Listening on every address of this computer, port")} ${value("port")}`
                    : `${t("Listening on")} 127.0.0.1:${value("port")}`;
        whom.value = is("lan") ? "on" : "off";
        // what is being typed is not written over
        for (const [input, name] of [[port, "port"], [secret, "secret"], [address, "address"]] as const)
            if (document.activeElement !== input) input.value = value(name);
        link.value = outside();
        command.textContent = `cloudflared tunnel --url http://127.0.0.1:${value("port")}`;
        tunnel.hidden = is("lan");
        network.hidden = !is("lan");
        addresses.textContent = value("here") && `${t("Addresses of this computer:")} ${value("here")}`;
        here.textContent = `http://${at!.split("/")[0]}/m`;
        box.hidden = false;
        changed(is("access"));
    }

    async function ask(body?: string): Promise<void> {
        const where = at;
        if (!where) return;
        // a body of text makes a plain request, with nothing asked of the gateway before it
        const answer = await fetch(`http://${where}/c`, body === undefined ? { cache: "no-store" } : { method: "POST", body });
        const text = await answer.text();
        if (!answer.ok) throw new Error(text);
        if (where === at) show(text);
    }

    const change = (body: string) => void ask(body).catch(e => { failed(e); void ask().catch(() => { }); });

    function of(gateway: string | undefined): void {
        if (gateway === at) return;
        at = gateway;
        box.hidden = true;
        changed(false);
        if (at) void ask().catch(() => { });
    }

    return { el: box, of };
}
