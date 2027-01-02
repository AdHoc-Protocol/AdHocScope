// The keys of encrypted LAN links ( Noise_KK ): made here, kept with the settings of this browser ( KeptLanKey ), and
// carried to another computer in the key file of the command line tool ( adhoc_client.py ). No DOM.
// Crypto.ready() before what derives a public key.

import Crypto from "../../common/typescript/protocol/Viewer/lib/Crypto";
import { allOf, forget, fresh, hex, load, save } from "./kept.ts";

const KEY = 32, FINGERPRINT = 16;
const FORMAT = "vds3102-noise-kk-1";

/** What a viewer needs of one instrument: its own secret key and the public key of the instrument. */
export interface LanKey { secret: Uint8Array; instrument: Uint8Array; made: number }

export const ready = (): Promise<void> => Crypto.ready();

export const publicOf = (secret: Uint8Array): Uint8Array => Crypto.X25519.publicKey(new Uint8Array(KEY), secret);

/** What the instrument tells of a public key: the first bytes of its SHA-256. */
export const fingerprint = (pub: Uint8Array): Uint8Array => Crypto.Sha256.hash(new Uint8Array(32), pub).slice(0, FINGERPRINT);

export const same = (a: Uint8Array, b: Uint8Array): boolean => a.length === b.length && a.every((v, i) => v === b[i]);

/** The keys kept in this browser, the newest first. */
export const storedKeys = (): LanKey[] => allOf("LanKey")
    .flatMap(p => p.viewer_secret && p.device_public
        ? [{ secret: new Uint8Array(p.viewer_secret), instrument: new Uint8Array(p.device_public), made: p.made_ms }] : [])
    .sort((a, b) => b.made - a.made);

/** The key kept for the instrument whose public key has that fingerprint. */
export const keyFor = (instrument: Uint8Array): LanKey | undefined => storedKeys().find(k => same(fingerprint(k.instrument), instrument));

/** false - this browser did not keep it. */
export function storeKey({ secret, instrument, made }: LanKey): boolean {
    const pack = fresh("LanKey");
    pack.viewer_secret = secret.slice();
    pack.device_public = instrument.slice();
    pack.made_ms = made;
    return save("LanKey", pack) && load("LanKey", hex(instrument)) !== undefined;
}

export const dropKey = (key: LanKey): void => forget("LanKey", hex(key.instrument));

/** A new secret key of this viewer. The instrument makes its own, and only public keys are exchanged. */
export const newSecret = (): Uint8Array => Crypto.random(new Uint8Array(KEY));

export const keyFile = (key: LanKey): string => JSON.stringify(
    { format: FORMAT, client_secret: hex(key.secret), client_public: hex(publicOf(key.secret)), device_public: hex(key.instrument) }, null, 1);

/** The key of a key file; throws when it is none. */
export function fromKeyFile(text: string): LanKey {
    const refused = () => new Error("This is not a key file of the instrument");
    let file: Record<string, unknown>;
    try { file = JSON.parse(text); }
    catch { throw refused(); }
    const bytes = (name: string): Uint8Array => {
        const value = file?.[name];
        if (typeof value !== "string" || !/^[0-9a-f]{64}$/i.test(value)) throw refused();
        return Uint8Array.from({ length: KEY }, (_, i) => parseInt(value.slice(2 * i, 2 * i + 2), 16));
    };
    if (file?.format !== FORMAT) throw refused();
    const secret = bytes("client_secret"), instrument = bytes("device_public");
    if (!same(publicOf(secret), bytes("client_public"))) throw refused();
    return { secret, instrument, made: Date.now() };
}
