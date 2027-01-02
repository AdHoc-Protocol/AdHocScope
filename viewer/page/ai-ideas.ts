// What an AI can do with this instrument, for the person: a few things to ask for, each with the words to say and what
// their own hands do. Only what the connected instrument can is offered.

import type { Profile } from "../core/device.ts";
import { accessPanel } from "./access.ts";
import { h, key, t } from "./ui.ts";

interface Idea { title: string; what: string; say: string; hands: string }

/** A bare STM32 board: without a front end its pins take 0 … 3.3 V, whatever ranges the screen has. */
const bare = (profile: Profile) => String(profile.instrument.INSTRUMENT).startsWith("STM32");

/** What the instrument can, of what an idea needs. */
function ideas(profile: Profile): Idea[] {
    const two = profile.channels.filter(Boolean).length > 1;
    const sweeps = two && profile.generators.some(g => g.waveforms.includes("Square"));
    const idea = (title: string, what: string, say: string, hands: string): Idea => ({ title, what, say, hands });
    return [
        idea(t("Not sure you measure right?"), t("It explains what you see and notices a wrong probe switch, a poor ground or a wrong setting."),
            t("I am a beginner. Am I measuring this correctly?"), t("Connect the probe the way you think is right.")),
        idea(t("Repair a board from photos"), t("It looks at your photos, marks where to touch next and judges every measurement."),
            t("My board does not work. Help me find the fault."), t("Take sharp photos of both sides, then touch the marked points.")),
        idea(t("Compare with a good one"), t("It records a working unit point by point, then checks the broken one and says what differs and where."),
            t("I have a good unit and a broken one. Find the difference."), t("Touch the same points on both units, one at a time.")),
        ...(two ? [
            idea(t("Two places at once"), t("Both channels together: what gets lost on the way along a wire, what comes late."),
                t("Does this signal arrive the way it was sent?"), t("Put one probe at each end, both ground clips on ground.")),
            idea(t("Current through a resistor"), t("It subtracts one channel from the other: the current through a small resistor, or the signal between two wires."),
                t("How much current does this part draw?"), t("Put a probe tip on each end of the resistor, both ground clips on ground.")),
        ] : []),
        idea(t("Read what chips say"), t("It finds out the protocol and the speed, reads the messages and puts them in simple words."),
            t("What is on this wire? Explain it simply."), t("Touch the signal line with the tip, clip the ground.")),
        idea(t("Check the power"), t("Voltage, ripple and short dips, with a clear verdict."),
            t("Is the power of this board healthy?"), t("Touch the power output, keep the ground wire short. Low voltage only, never mains.")),
        idea(t("Catch a fault that comes and goes"), t("It watches for hours and tells you when it happened and what it looked like."),
            t("It freezes now and then. Watch this line tonight."), t("Fix the probe so that it holds by itself and leave the computer on.")),
        // 12 V and the spikes of a car are not for the pins of a bare board
        ...(!bare(profile) ? [idea(t("Car electrics"), t("Sensors, injectors, alternator, battery: it tells what is normal and what is not."),
            t("My engine stalls. Help me check it."), t("Set the probes to x10 and clip to the battery minus. Never touch the spark plug wires."))] : []),
        ...(sweeps ? [idea(t("Test a filter or an amplifier"), t("The instrument's own generator drives the circuit, and it tells what gets through at each frequency."),
            t("Which frequencies does this circuit let through?"), t("Generator output to the input of the circuit, one probe on its input, one on its output."))] : []),
    ];
}

/** The dialog of the ideas. instrument: what the connected one can, as it says by now; gateway: the one the page is joined
    to now, undefined: none. */
export function aiIdeas(instrument: () => Profile, gateway: () => string | undefined, toast: (text: string, bad?: boolean) => void): { key(): HTMLButtonElement } {
    let box: HTMLDialogElement | undefined;

    function card({ title, what, say, hands }: Idea): HTMLElement {
        const copy = navigator.clipboard && key("copy", t("Copy"), () => void navigator.clipboard.writeText(say)
            .then(() => toast(t("Copied")), (e: Error) => toast(e.message, true)));
        return h("section", {}, h("h5", {}, title), h("p", {}, what),
            h("div", { class: "say" }, h("q", {}, say), copy), h("p", { class: "note" }, `${t("You:")} ${hands}`));
    }

    function show(): void {
        const profile = instrument();
        box?.remove();
        // the secret link is where one looks for it: beside what an AI can do
        const joined = gateway(), access = accessPanel(toast);
        access.of(joined);
        const two = profile.channels.filter(Boolean).length > 1;
        box = h("dialog", { class: "ideas" },
            // the list is long: the way out stays at the top of it
            h("div", { class: "ideas-head" }, h("h4", {}, t("What an AI can do with this instrument")),
                key("close", t("Close"), () => box?.close(), undefined, "ideas-shut")),
            h("p", {}, t("You do not need to be a specialist. Say one of these to your AI: it sets up the instrument, measures and explains. You hold the probes.")),
            h("p", { class: "note" }, joined
                ? t("To connect an AI: let an AI that runs on this computer use the program adhocscope. A chat in a browser connects by a secret link (MCP).")
                : t("The AI reaches the instrument through the program adhocscope on your computer: start it as a gateway and open this page through it.")),
            access.el,
            h("p", { class: "safety" }, two
                ? t("Safety: the ground clips of both channels are one wire, connected to earth through the computer. Clip them only to the ground of what you measure, never to a live point or mains.")
                : t("Safety: the ground clip is connected to earth through the computer. Clip it only to the ground of what you measure, never to a live point or mains.")),
            bare(profile) && h("p", { class: "safety" }, t("The inputs of this board take 0 … 3.3 V without a front end: a higher voltage destroys the chip.")),
            ...ideas(profile).map(card),
            h("button", { type: "button", class: "key", textContent: t("Close"), onclick: () => box?.close() }));
        // a click beside the list closes it too: a target that is the dialog itself is its backdrop
        const dialog = box;
        dialog.addEventListener("click", e => {
            const at = dialog.getBoundingClientRect();
            if (e.target === dialog && (e.clientX < at.left || e.clientX > at.right || e.clientY < at.top || e.clientY > at.bottom)) dialog.close();
        });
        document.body.append(box);
        box.showModal();
        box.scrollTop = 0;
    }

    return { key: () => key("info", t("What an AI can do with this instrument"), show, t("What an AI can do"), "ai-ideas") };
}
