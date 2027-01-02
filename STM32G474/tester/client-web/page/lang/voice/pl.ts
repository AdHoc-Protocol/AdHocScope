// Voice in Polski. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Polski",
    locale: "pl-PL",
    commands: {
        identify: ["rozpoznaj", "co to za element"], what: ["powtórz odpowiedź"], stop: ["stop", "zatrzymaj"],
        resistance: ["zmierz rezystancję"], capacitance: ["zmierz pojemność"], inductance: ["zmierz indukcyjność"],
        pair12: ["sondy jeden dwa", "sondy 1 2"], pair13: ["sondy jeden trzy", "sondy 1 3"], pair23: ["sondy dwa trzy", "sondy 2 3"],
        repeat: ["mierz ciągle"],
        counterOn: ["włącz częstościomierz"], counterOff: ["wyłącz częstościomierz"], frequency: ["częstotliwość"],
        record: ["zapamiętaj wzorzec"], compare: ["porównaj"],
        help: ["pomoc", "polecenia"],
        hintsOn: ["podpowiedzi", "pokaż podpowiedzi"], hintsOff: ["ukryj podpowiedzi", "zamknij podpowiedzi", "bez podpowiedzi"],
        quiet: ["cisza", "cicho"], aloud: ["mów"], micOff: ["wyłącz mikrofon"],
    },
    negations: ["nie"],
    words: {
        open: "przerwa", noCoil: "nie widać cewki", none: "nic nie znaleziono", below: "poniżej", duty: "wypełnienie", gain: "wzmocnienie",
        silent: "brak sygnału", same: "jak wzorzec", differs: "inaczej niż wzorzec", deviation: "odchyłka",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["om", "omy", "omów"], mohm: ["miliom", "miliomy", "miliomów"], kohm: ["kiloom", "kiloomy", "kiloomów"], Mohm: ["megaom", "megaomy", "megaomów"],
        pF: ["pikofarad", "pikofarady", "pikofaradów"], nF: ["nanofarad", "nanofarady", "nanofaradów"], uF: ["mikrofarad", "mikrofarady", "mikrofaradów"],
        mF: ["milifarad", "milifarady", "milifaradów"], F: ["farad", "farady", "faradów"], nH: ["nanohenr", "nanohenry", "nanohenrów"],
        uH: ["mikrohenr", "mikrohenry", "mikrohenrów"], mH: ["milihenr", "milihenry", "milihenrów"], H: ["henr", "henry", "henrów"],
        V: ["wolt", "wolty", "woltów"], mV: ["miliwolt", "miliwolty", "miliwoltów"], pA: ["pikoamper", "pikoampery", "pikoamperów"],
        nA: ["nanoamper", "nanoampery", "nanoamperów"], uA: ["mikroamper", "mikroampery", "mikroamperów"], mA: ["miliamper", "miliampery", "miliamperów"],
        A: ["amper", "ampery", "amperów"], Hz: ["herc", "herce", "herców"], kHz: ["kiloherc", "kiloherce", "kiloherców"],
        MHz: ["megaherc", "megaherce", "megaherców"], percent: ["procent", "procent", "procent"],
    },
    form: (x, forms) => {
        if (forms.length < 3) return forms[0];
        if (x === 1) return forms[0];
        if (!Number.isInteger(x)) return forms[1];
        const n = Math.abs(x) % 100, d = n % 10;
        return d >= 2 && d <= 4 && !(n >= 12 && n <= 14) ? forms[1] : forms[2];
    },
} satisfies VoicePack;
