// The page as an app: a file of your own. A browser gives the microphone and the USB only to https or to a file, so a
// page a server hands over http has neither. On a computer the saved file is opened from Downloads. An Android phone's
// Chrome must be given its file:// address: what is opened from Downloads or a file manager there ( content:// ) has
// neither the microphone nor USB.

import { carriedChoices, download, h, t } from "./ui";
import { chosenDate, chosenHours } from "./when";

const FILE_META = "adhocscope-file";
const FOLDER = "file:///sdcard/Download/"; // where Android's Chrome saves
const android = navigator.userAgent.includes("Android");

const kept = () => document.querySelector<HTMLMetaElement>(`meta[name="${FILE_META}"]`);

export const fromServer = (): boolean => location.protocol === "http:" || location.protocol === "https:";

/** Downloads this page, and answers the name of the file. */
async function saveAsApp(): Promise<string> {
    // a name of its own each time: Chrome would rename a second "AdHocScope.html", and the address told would be the old one's
    const name = `AdHocScope-${new Date().toTimeString().slice(0, 8).replaceAll(":", "")}.html`;
    const answer = await fetch(location.origin + location.pathname);
    if (!answer.ok) throw new Error(`${answer.status} ${answer.statusText}`);
    const page = await answer.text(), at = page.indexOf("<title>"); // the page is one file, everything inside
    const meta = h("meta", { name: FILE_META, content: name });
    download(name, page.slice(0, at) + meta.outerHTML + carriedChoices(`${chosenDate()},${chosenHours()}`).outerHTML + page.slice(at), "text/html");
    return name;
}

/** Tells how to get an app of the page, and makes the file of it where the page comes from a server. */
export class AppDialog {
    private readonly text = h("p");
    private readonly address = h("p", { class: "address" });
    private readonly after = h("p", { class: "note" });
    private readonly save = h("button", { type: "button", class: "key", textContent: t("Save this page as an app") });
    private readonly copy = h("button", { type: "button", class: "key", textContent: t("Copy the address") });
    readonly el = h("dialog", {}, this.text, this.save, this.after, this.address,
        h("div", { class: "keys" }, this.copy, h("button", { type: "button", class: "key", textContent: t("Close"), onclick: () => this.el.close() })));
    private saved = ""; // the name of the file saved from this page

    constructor(toast: (text: string, bad?: boolean) => void) {
        this.save.onclick = () => {
            saveAsApp().then(name => { this.saved = name; this.show(); toast(t("Saved: the file is in Downloads")); }, e => toast((e as Error).message, true));
        };
        this.copy.onclick = () => { // the clipboard of a page over http is reached only this way
            getSelection()?.selectAllChildren(this.address);
            if (document.execCommand("copy")) toast(t("Copied"));
        };
    }

    show(): void {
        if (!this.el.isConnected) document.body.append(this.el);
        const served = fromServer();
        this.text.textContent = t(served ? "The page as a file of your own: it works without a server, and the voice and USB work in it - a browser gives them only to https or to a file."
            : "Opened through a file manager the page gets neither the microphone nor USB. Open this address in Chrome:");
        const name = served ? this.saved : kept()?.content ?? "AdHocScope.html";
        this.save.hidden = !served;
        this.address.hidden = this.copy.hidden = !name || (served && !android); // a computer opens the file by a click
        this.address.textContent = FOLDER + name;
        this.after.textContent = !served || !name ? "" : t(android
            ? "Now close this page and paste this address into the address bar of Chrome: a file opened from Downloads works neither with the voice nor with USB. Keep it in the bookmarks."
            : "Now open the file from Downloads.");
        if (!this.el.open) this.el.showModal();
    }
}
