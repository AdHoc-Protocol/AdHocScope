// Voice control in Polski ( pl ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Polski",
    locale: "pl-PL",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["stop", "zatrzymaj"],                             // stop measuring
        run: ["start", "uruchom"],                               // go on after a stop
        single: ["pojedynczo", "jeden raz"],                     // take one capture
        auto: ["auto", "automatycznie"],                         // auto set
        // Vertical
        bigger: ["powiększ", "większy"],                         // fewer volts per division: the trace grows
        smaller: ["pomniejsz", "mniejszy"],                      // more volts per division
        up: ["w górę", "wyżej"],                                 // move the trace up
        down: ["w dół", "niżej"],                                // move the trace down
        center: ["na środek", "wyśrodkuj"],                      // trace and trigger to the middle
        dc: ["sprzężenie stałe"],                                // DC coupling
        ac: ["sprzężenie zmienne"],                              // AC coupling
        x1: ["sonda razy jeden", "sonda razy 1"],                // probe x1
        x10: ["sonda razy dziesięć", "sonda razy 10"],           // probe x10
        // Horizontal
        stretch: ["rozciągnij"],                                 // less time per division
        squeeze: ["ściśnij"],                                    // more time per division
        // Trigger
        rising: ["zbocze narastające"],                          // trigger on the rising edge
        falling: ["zbocze opadające"],                           // trigger on the falling edge
        half: ["poziom w połowie"],                              // trigger level to the middle of the signal
        // Readings
        what: ["co to jest", "jaki to sygnał"],                  // say what the signal is
        frequency: ["częstotliwość"],                            // say the frequency
        voltage: ["ile woltów", "amplituda"],                    // say the voltage
        duty: ["jakie wypełnienie"],                             // say the duty cycle
        // Tools
        probeOn: ["tryb sondy"],                                 // probe mode on
        probeOff: ["wyłącz sondę"],                              // probe mode off
        record: ["nagraj wzorzec", "zapamiętaj wzorzec"],        // record a reference
        compare: ["porównaj"],                                   // compare with the reference
        spectrum: ["widmo"],                                     // spectrum
        save: ["zapisz"],                                        // save a capture on the instrument
        genOn: ["włącz generator"],                              // generator on
        genOff: ["wyłącz generator"],                            // generator off
        panelOn: ["pokaż panel", "otwórz panel", "wysuń panel"],  // show the panel of controls
        panelOff: ["ukryj panel", "schowaj panel", "zamknij panel"],// put it away
        // Voice
        help: ["pomoc", "polecenia"],                            // show the list of commands
        hintsOn: ["podpowiedzi", "pokaż podpowiedzi"],           // show the callouts at the controls
        hintsOff: ["ukryj podpowiedzi", "schowaj podpowiedzi", "bez podpowiedzi"], // hide them
        quiet: ["cisza", "cicho"],                               // stop saying answers aloud
        aloud: ["mów"],                                          // say them again
        micOff: ["wyłącz mikrofon"],                             // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["nie"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Napięcie stałe", // a constant voltage
        ripple: "tętnienia",
        uart: "UART",
        inverted: "odwrócony",
        onewire: "Magistrala jednoprzewodowa",
        nec: "Pilot na podczerwień",
        square: "Przebieg prostokątny",
        pwm: "PWM",
        duty: "wypełnienie", // duty cycle
        servo: "Impuls serwa",
        digital: "Sygnał cyfrowy",
        sine: "Sinusoida",
        triangle: "Trójkąt",
        sawtooth: "Piła",
        wave: "Sygnał okresowy", // a periodic signal
        irregular: "Sygnał nieregularny",
        swing: "międzyszczytowo", // peak to peak
        touch: "Dotknij sondą punktu", // said when the probe mode starts
    },
    nothing: "Brak sygnału", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["herc", "herce", "herców", "herca"],
        kHz: ["kiloherc", "kiloherce", "kiloherców", "kiloherca"],
        MHz: ["megaherc", "megaherce", "megaherców", "megaherca"],
        V: ["wolt", "wolty", "woltów", "wolta"],
        mV: ["miliwolt", "miliwolty", "miliwoltów", "miliwolta"],
        percent: ["procent", "procent", "procent", "procenta"],
        Bd: ["bod", "body", "bodów", "boda"],
        ms: ["milisekunda", "milisekundy", "milisekund", "milisekundy"],
        us: ["mikrosekunda", "mikrosekundy", "mikrosekund", "mikrosekundy"],
        s: ["sekunda", "sekundy", "sekund", "sekundy"],
    },
    // forms of a unit: of one, of two to four, of five and more, of a fraction
    form: (x, forms) => {
        if (!Number.isInteger(x)) return forms[3];
        const n = Math.abs(x), d = n % 10, tens = n % 100;
        return n === 1 ? forms[0] : d >= 2 && d <= 4 && (tens < 12 || tens > 14) ? forms[1] : forms[2];
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high, top) => `od ${low} do ${high} ${top === 1 || !Number.isInteger(top) ? "wolta" : "woltów"}`,
} satisfies VoicePack;
