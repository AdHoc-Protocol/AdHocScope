// Voice in Italiano. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Italiano",
    locale: "it-IT",
    commands: {
        identify: ["identifica", "che componente è"], what: ["ripeti risposta"], stop: ["ferma", "stop"],
        resistance: ["misura resistenza"], capacitance: ["misura capacità"], inductance: ["misura induttanza"],
        pair12: ["puntali uno due", "puntali 1 2"], pair13: ["puntali uno tre", "puntali 1 3"], pair23: ["puntali due tre", "puntali 2 3"],
        repeat: ["misura continua"],
        counterOn: ["accendi frequenzimetro"], counterOff: ["spegni frequenzimetro"], frequency: ["frequenza"],
        record: ["salva riferimento"], compare: ["confronta"],
        help: ["aiuto", "comandi"],
        hintsOn: ["suggerimenti", "mostra suggerimenti"], hintsOff: ["nascondi suggerimenti", "chiudi suggerimenti", "senza suggerimenti"],
        quiet: ["silenzio", "zitto"], aloud: ["parla"], micOff: ["spegni microfono"],
    },
    negations: ["non"],
    words: {
        open: "circuito aperto", noCoil: "nessuna bobina", none: "non trovo nulla", below: "meno di", duty: "ciclo di lavoro", gain: "guadagno",
        silent: "nessun segnale", same: "come il riferimento", differs: "diverso dal riferimento", deviation: "scarto",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["ohm"], mohm: ["milliohm"], kohm: ["chiloohm"], Mohm: ["megaohm"], pF: ["picofarad"], nF: ["nanofarad"], uF: ["microfarad"], mF: ["millifarad"], F: ["farad"],
        nH: ["nanohenry"], uH: ["microhenry"], mH: ["millihenry"], H: ["henry"], V: ["volt"], mV: ["millivolt"], pA: ["picoampere"], nA: ["nanoampere"],
        uA: ["microampere"], mA: ["milliampere"], A: ["ampere"], Hz: ["hertz"], kHz: ["chilohertz"], MHz: ["megahertz"], percent: ["percento"],
    },
} satisfies VoicePack;
