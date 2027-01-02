// Voice in Português. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Português",
    locale: "pt-BR",
    commands: {
        identify: ["identificar", "que componente é"], what: ["outra vez"], stop: ["parar"],
        resistance: ["medir resistência"], capacitance: ["medir capacitância"], inductance: ["medir indutância"],
        pair12: ["pontas um dois", "pontas 1 2"], pair13: ["pontas um três", "pontas 1 3"], pair23: ["pontas dois três", "pontas 2 3"],
        repeat: ["medir continuamente", "repetir"],
        counterOn: ["ligar frequencímetro"], counterOff: ["desligar frequencímetro"], frequency: ["frequência"],
        record: ["guardar referência"], compare: ["comparar"],
        help: ["ajuda", "comandos"],
        hintsOn: ["dicas", "mostrar dicas"], hintsOff: ["ocultar dicas", "fechar dicas", "sem dicas"],
        quiet: ["silêncio", "quieto"], aloud: ["fale"], micOff: ["desligar microfone"],
    },
    negations: ["não"],
    words: {
        open: "circuito aberto", noCoil: "nenhuma bobina", none: "nada encontrado", below: "menos de", duty: "ciclo de trabalho", gain: "ganho",
        silent: "sem sinal", same: "igual à referência", differs: "diferente da referência", deviation: "desvio",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["ohm", "ohms"], mohm: ["miliohm", "miliohms"], kohm: ["quilo-ohm", "quilo-ohms"], Mohm: ["mega-ohm", "mega-ohms"],
        pF: ["picofarad", "picofarads"], nF: ["nanofarad", "nanofarads"], uF: ["microfarad", "microfarads"], mF: ["milifarad", "milifarads"], F: ["farad", "farads"],
        nH: ["nanohenry", "nanohenrys"], uH: ["microhenry", "microhenrys"], mH: ["milihenry", "milihenrys"], H: ["henry", "henrys"],
        V: ["volt", "volts"], mV: ["milivolt", "milivolts"], pA: ["picoampere", "picoamperes"], nA: ["nanoampere", "nanoamperes"],
        uA: ["microampere", "microamperes"], mA: ["miliampere", "miliamperes"], A: ["ampere", "amperes"], Hz: ["hertz"], kHz: ["quilohertz"], MHz: ["megahertz"], percent: ["por cento"],
    },
} satisfies VoicePack;
