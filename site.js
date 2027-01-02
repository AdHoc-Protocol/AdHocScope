// The front page: the viewer in its frame ( which instrument and which signal ), the buttons that set it, and the
// screenshots at full size.
(() => {
    const zoom = document.getElementById("zoom");
    for (const b of document.querySelectorAll(".gallery button"))
        b.addEventListener("click", () => {
            const img = b.querySelector("img");
            zoom.querySelector("img").src = img.src;
            zoom.querySelector("img").alt = img.alt;
            zoom.querySelector("p").textContent = b.querySelector("b").textContent + ": " + b.querySelector("span").textContent;
            zoom.showModal();
        });
    zoom.addEventListener("click", () => zoom.close());

    const frame = document.getElementById("viewer"), full = document.getElementById("full"), live = document.getElementById("live");
    let now = { instrument: frame.dataset.instrument, signal: "" };
    let started = false;

    const address = ({ instrument, signal }) =>
        `live/?instrument=${encodeURIComponent(instrument)}&demo` + (signal ? `&signal=${encodeURIComponent(signal)}` : "");

    const marks = () => {
        full.href = address(now);
        for (const b of document.querySelectorAll("[data-signal]"))
            b.setAttribute("aria-pressed", String(b.dataset.signal === now.signal && b.dataset.instrument === now.instrument));
    };

    /** What the viewer in the frame shows: its choosers in the top line change it without telling this page. */
    const read = () => {
        try {
            const inside = frame.contentDocument, name = inside.title.split(" · ")[1];
            const chooser = inside.querySelector(".demo-pick:not([hidden]) select:last-child");
            if (!name || !chooser) return false;
            now = { instrument: name, signal: chooser.value };
            marks();
            return true;
        } catch { return false; } // opened as a file: a frame tells nothing
    };

    /** Shows `next` in the viewer. The same instrument takes another signal without loading anew. */
    const show = next => {
        const same = started && read() && now.instrument === next.instrument && next.signal;
        now = next;
        marks();
        if (same) {
            const at = frame.contentWindow.location, page = at.href.split("#")[0];
            at.replace(page + "#");
            at.replace(page + "#signal=" + encodeURIComponent(next.signal));
            return;
        }
        frame.parentElement.classList.remove("ready");
        if (started) frame.contentWindow.location.replace(new URL(address(now), location.href));
        else { frame.src = address(now); started = true; } // the history of the page does not grow after the first
    };

    frame.addEventListener("load", () => {
        if (!started) return;
        frame.parentElement.classList.add("ready");
        try { frame.contentDocument.addEventListener("change", () => setTimeout(read)); } catch { /* as above */ }
        setTimeout(read, 1000); // another instrument chosen inside has loaded its page: its choosers are filled
    });
    full.addEventListener("pointerdown", read);
    full.addEventListener("focus", read);

    for (const b of document.querySelectorAll("button[data-instrument]"))
        b.addEventListener("click", () => {
            show({ instrument: b.dataset.instrument, signal: b.dataset.signal ?? "" });
            live.scrollIntoView({ block: "start" });
        });

    marks();
    // the text of the page stands before the viewer is read
    setTimeout(() => { if (!started) show(now); }, 50); // not by a frame of the screen: a tab in the background has none
})();
