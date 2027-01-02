// Voice in Español. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Español",
    locale: "es-ES",
    commands: {
        identify: ["identificar", "qué componente es"], what: ["otra vez"], stop: ["parar", "detener"],
        resistance: ["medir resistencia"], capacitance: ["medir capacidad"], inductance: ["medir inductancia"],
        pair12: ["puntas uno dos", "puntas 1 2"], pair13: ["puntas uno tres", "puntas 1 3"], pair23: ["puntas dos tres", "puntas 2 3"],
        repeat: ["medición continua", "repetir"],
        counterOn: ["activar frecuencímetro"], counterOff: ["apagar frecuencímetro"], frequency: ["frecuencia"],
        record: ["guardar referencia"], compare: ["comparar"],
        help: ["ayuda", "comandos"],
        hintsOn: ["pistas", "mostrar pistas"], hintsOff: ["ocultar pistas", "cerrar pistas", "sin pistas"],
        quiet: ["silencio", "cállate"], aloud: ["habla"], micOff: ["apagar micrófono"],
    },
    negations: ["no"],
    words: {
        open: "circuito abierto", noCoil: "no se ve bobina", none: "no hay nada", below: "menos de", duty: "ciclo de trabajo", gain: "ganancia",
        silent: "sin señal", same: "igual que la referencia", differs: "distinto de la referencia", deviation: "desviación",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["ohmio", "ohmios"], mohm: ["miliohmio", "miliohmios"], kohm: ["kiloohmio", "kiloohmios"], Mohm: ["megaohmio", "megaohmios"],
        pF: ["picofaradio", "picofaradios"], nF: ["nanofaradio", "nanofaradios"], uF: ["microfaradio", "microfaradios"], mF: ["milifaradio", "milifaradios"], F: ["faradio", "faradios"],
        nH: ["nanohenrio", "nanohenrios"], uH: ["microhenrio", "microhenrios"], mH: ["milihenrio", "milihenrios"], H: ["henrio", "henrios"],
        V: ["voltio", "voltios"], mV: ["milivoltio", "milivoltios"], pA: ["picoamperio", "picoamperios"], nA: ["nanoamperio", "nanoamperios"],
        uA: ["microamperio", "microamperios"], mA: ["miliamperio", "miliamperios"], A: ["amperio", "amperios"], Hz: ["hercio", "hercios"],
        kHz: ["kilohercio", "kilohercios"], MHz: ["megahercio", "megahercios"], percent: ["por ciento"],
    },
} satisfies VoicePack;
