// The program behind the gateway: the page asks it to count and shows the answer ( common/tool/Do.cs ). Decoders,
// analyses, math and the reading of long files are the program's; nothing of them is counted here.

import { viewOf, type View } from "./view.ts";
import { urlOf } from "./gateway.ts";

export interface Argument {
    /** The key of key=value; "" - a word taken by its place. */
    key: string;
    kind: "src" | "text" | "choice";
    name: string;
    initial: string;
    values: string[];
}
export interface Command { code: string; name: string; title: string; what: string; group: string; args: Argument[] }

/** A place a report speaks of, seconds from the trigger of the capture. */
export interface Place { from: number; to: number; text: string; bad: boolean }

export interface Answer {
    /** 0 - done, 1 - failed, 2 - a check found a difference. */
    code: number;
    places: Place[];
    /** A capture the command kept, a data file at the gateway. */
    made?: string;
    /** Pictures, workbooks and tables the command wrote. */
    files: string[];
    text: string;
}

const PIECE = 512 * 1024; // of an upload: the gateway takes no longer request

async function asked(url: string, init?: RequestInit): Promise<Response> {
    const answer = await fetch(url, { cache: "no-store", ...init });
    if (!answer.ok) throw new Error(await answer.text() || `HTTP ${answer.status}`);
    return answer;
}

/** `at`: host:port, and /key behind it for a page that is not of the gateway's computer. */
export const fileUrl = (at: string, name: string): string => urlOf("http", at, `b/${name.split("/").map(encodeURIComponent).join("/")}`);

/** The commands the gateway at `at` has a form for; throws where there is no gateway, or an older one. */
export async function catalog(at: string): Promise<Command[]> {
    const text = await (await asked(urlOf("http", at, "d"), { signal: AbortSignal.timeout(2000) })).text();
    const commands: Command[] = [];
    let group = "";
    for (const line of text.split("\n")) {
        const [what, ...w] = line.split("\t");
        if (what === "group") group = w[0];
        else if (what === "cmd") commands.push({ code: w[0], name: w[1], title: w[2], what: w[3] ?? "", group, args: [] });
        else if (what === "arg") commands.at(-1)?.args.push({ key: w[0] === "-" ? "" : w[0], kind: w[1] as Argument["kind"], name: w[2], initial: w[3] ?? "", values: w[4] ? w[4].split(w[4].includes("|") ? "|" : ",") : [] });
    }
    return commands;
}

/** `on`: "file <name>" - a data file given to the gateway, "rec <name>" - a recording, "instrument". */
export async function run(at: string, on: string, words: readonly string[]): Promise<Answer> {
    const text = await (await asked(urlOf("http", at, "d"), { method: "POST", body: [on, ...words].join("\n") })).text();
    const blank = text.indexOf("\n\n"), answer: Answer = { code: 1, places: [], files: [], text: text.slice(blank + 2).trimEnd() };
    for (const line of text.slice(0, blank).split("\n")) {
        const space = line.indexOf(" "), what = line.slice(0, space), rest = line.slice(space + 1);
        if (what === "code") answer.code = Number(rest);
        else if (what === "made") answer.made = rest;
        else if (what === "file") answer.files.push(rest);
        else if (what === "place") {
            const [from, to, , , bad, told] = rest.split("\t");
            if (from !== "") answer.places.push({ from: Number(from), to: Number(to || from), bad: bad === "1", text: told ?? "" });
        }
    }
    return answer;
}

/** Gives the gateway a data file, a piece after a piece. */
export async function upload(at: string, name: string, data: Blob, progress?: (done: number) => void): Promise<void> {
    let from = 0;
    do {
        await asked(`${fileUrl(at, name)}?at=${from}`, { method: "POST", body: data.slice(from, from + PIECE) });
        from += PIECE;
        progress?.(Math.min(1, from / data.size));
    } while (from < data.size);
}

export const bytesOf = async (at: string, name: string): Promise<Uint8Array> => new Uint8Array(await (await asked(fileUrl(at, name))).arrayBuffer());

export const windowOf = async (at: string, name: string, from: number, to: number, columns: number): Promise<View> =>
    viewOf(await (await asked(`${fileUrl(at, name)}?columns=${columns}&from=${from}&to=${to}`)).arrayBuffer());

export const partOf = async (at: string, name: string, from: number, to: number): Promise<Uint8Array> =>
    new Uint8Array(await (await asked(`${fileUrl(at, name)}?part=1&from=${from}&to=${to}`)).arrayBuffer());

/** What the program tells of a command. */
export const helpOf = async (at: string, code: string): Promise<string> => (await asked(urlOf("http", at, `h/${encodeURIComponent(code)}`))).text();

/** A name a file may have at the gateway. */
export const uploadName = (name: string): string => name.replace(/[^A-Za-z0-9._ -]+/g, "_").replace(/^\.+/, "").slice(-100) || "file.adh";
