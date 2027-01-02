// The page as an app: a file of its own that works without the server it came from ( the cable and the voice go
// with a file too ). An Android phone's Chrome must be given its file:// address: what is opened from a file manager
// there ( content:// ) reaches neither the cable nor the microphone.

import { carriedChoices, download, h, t } from "./ui.ts";

const FOLDER = "file:///sdcard/Download/"; // where Android's Chrome saves
const android = navigator.userAgent.includes("Android");
const NAME_META = "tester-file";

export const fromServer = (): boolean => location.protocol === "http:" || location.protocol === "https:";

export class AppDialog {
    private readonly address = h("p", { class: "address" });
    private readonly copy = h("button", { type: "button", class: "key", textContent: t("Copy the address") });
    readonly el = h("dialog", {}, h("p", { textContent: t("Open this address in Chrome:") }), this.address,
        h("div", { class: "keys" }, this.copy, h("button", { type: "button" as const, class: "key", textContent: t("Close"), onclick: () => this.el.close() })));

    constructor(toast: (text: string, bad?: boolean) => void) {
        this.copy.onclick = () => {
            getSelection()?.selectAllChildren(this.address);
            if (document.execCommand("copy")) toast(t("Copied"));
        };
    }

    /** Downloads this page. */
    async save(toast: (text: string, bad?: boolean) => void): Promise<void> {
        // a name of its own each time: Chrome would rename a second file, and the address told would be the old one's
        const name = `tester-G474-${new Date().toTimeString().slice(0, 8).split(":").join("")}.html`;
        const answer = await fetch(location.origin + location.pathname);
        if (!answer.ok) throw new Error(`${answer.status} ${answer.statusText}`);
        const page = await answer.text(), at = page.indexOf("<title>"); // the page is one file, everything inside
        const meta = h("meta", { name: NAME_META, content: name });
        download(name, page.slice(0, at) + meta.outerHTML + carriedChoices().outerHTML + page.slice(at), "text/html");
        toast(t("Saved: the file is in Downloads"));
        if (android) this.show(name);
    }

    show(name = document.querySelector<HTMLMetaElement>(`meta[name="${NAME_META}"]`)?.content ?? "tester.html"): void {
        this.address.textContent = FOLDER + name;
        if (!this.el.open) this.el.showModal();
    }
}
