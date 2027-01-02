// Voice control in Français ( fr ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Français",
    locale: "fr-FR",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["stop", "arrête"],                                // stop measuring
        run: ["démarre", "marche"],                              // go on after a stop
        single: ["une fois", "monocoup"],                        // take one capture
        auto: ["auto", "automatique"],                           // auto set
        // Vertical
        bigger: ["agrandis", "agrandir"],                        // fewer volts per division: the trace grows
        smaller: ["réduis", "réduire"],                          // more volts per division
        up: ["monte", "plus haut"],                              // move the trace up
        down: ["descends", "plus bas"],                          // move the trace down
        center: ["centre", "centrer"],                           // trace and trigger to the middle
        dc: ["couplage continu"],                                // DC coupling
        ac: ["couplage alternatif"],                             // AC coupling
        x1: ["sonde un", "sonde 1"],                             // probe x1
        x10: ["sonde dix", "sonde 10"],                          // probe x10
        // Horizontal
        stretch: ["étire", "étirer"],                            // less time per division
        squeeze: ["comprime", "compresser"],                     // more time per division
        // Trigger
        rising: ["front montant"],                               // trigger on the rising edge
        falling: ["front descendant"],                           // trigger on the falling edge
        half: ["niveau moyen"],                                  // trigger level to the middle of the signal
        // Readings
        what: ["c est quoi", "qu est ce que c est"],             // say what the signal is
        frequency: ["fréquence"],                                // say the frequency
        voltage: ["combien de volts", "amplitude"],              // say the voltage
        duty: ["quel rapport cyclique"],                         // say the duty cycle
        // Tools
        probeOn: ["mode sonde", "active la sonde"],              // probe mode on
        probeOff: ["quitte la sonde", "coupe la sonde"],         // probe mode off
        record: ["enregistre la référence", "mémorise la référence"], // record a reference
        compare: ["compare", "comparer"],                        // compare with the reference
        spectrum: ["spectre"],                                   // spectrum
        save: ["sauvegarde"],                                    // save a capture on the instrument
        genOn: ["allume le générateur", "active le générateur"], // generator on
        genOff: ["éteins le générateur", "coupe le générateur"], // generator off
        panelOn: ["montre le panneau", "affiche le panneau", "ouvre le panneau"],// show the panel of controls
        panelOff: ["cache le panneau", "masque le panneau", "ferme le panneau"],// put it away
        // Voice
        help: ["aide", "commandes"],                             // show the list of commands
        hintsOn: ["astuces", "montre les astuces", "indices"],   // show the callouts at the controls
        hintsOff: ["cache les astuces", "sans astuces", "cache les indices"], // hide them
        quiet: ["silence", "tais toi"],                          // stop saying answers aloud
        aloud: ["parle"],                                        // say them again
        micOff: ["coupe le micro", "micro coupé"],               // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["ne", "pas"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Tension continue", // a constant voltage
        ripple: "ondulation",
        uart: "UART",
        inverted: "inversé",
        onewire: "Bus un fil",
        nec: "Télécommande infrarouge",
        square: "Signal carré",
        pwm: "PWM",
        duty: "rapport", // duty cycle
        servo: "Impulsion servo",
        digital: "Signal numérique",
        sine: "Sinusoïde",
        triangle: "Triangle",
        sawtooth: "Dents de scie",
        wave: "Signal périodique", // a periodic signal
        irregular: "Signal irrégulier",
        swing: "crête à crête", // peak to peak
        touch: "Touchez un point avec la pointe", // said when the probe mode starts
    },
    nothing: "Pas de signal", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["hertz"],
        kHz: ["kilohertz"],
        MHz: ["mégahertz"],
        V: ["volt", "volts"],
        mV: ["millivolt", "millivolts"],
        percent: ["pour cent"],
        Bd: ["baud", "bauds"],
        ms: ["milliseconde", "millisecondes"],
        us: ["microseconde", "microsecondes"],
        s: ["seconde", "secondes"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high, top) => `de ${low} à ${high} ${top === 1 ? "volt" : "volts"}`,
} satisfies VoicePack;
