// Voice control in Deutsch ( de ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Deutsch",
    locale: "de-DE",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["stopp", "stop", "anhalten"],                     // stop measuring
        run: ["start", "weiter"],                                // go on after a stop
        single: ["einzeln", "einzelschuss"],                     // take one capture
        auto: ["auto", "automatik"],                             // auto set
        // Vertical
        bigger: ["größer"],                                      // fewer volts per division: the trace grows
        smaller: ["kleiner"],                                    // more volts per division
        up: ["höher", "nach oben"],                              // move the trace up
        down: ["tiefer", "nach unten"],                          // move the trace down
        center: ["zentrieren"],                                  // trace and trigger to the middle
        dc: ["dc kopplung", "gleichstrom kopplung"],             // DC coupling
        ac: ["ac kopplung", "wechselstrom kopplung"],            // AC coupling
        x1: ["teiler eins", "teiler 1"],                         // probe x1
        x10: ["teiler zehn", "teiler 10"],                       // probe x10
        // Horizontal
        stretch: ["dehnen", "strecken"],                         // less time per division
        squeeze: ["stauchen"],                                   // more time per division
        // Trigger
        rising: ["steigende flanke"],                            // trigger on the rising edge
        falling: ["fallende flanke"],                            // trigger on the falling edge
        half: ["pegel mitte"],                                   // trigger level to the middle of the signal
        // Readings
        what: ["was ist das", "was liegt an"],                   // say what the signal is
        frequency: ["frequenz"],                                 // say the frequency
        voltage: ["wie viel volt", "amplitude"],                 // say the voltage
        duty: ["tastverhältnis"],                                // say the duty cycle
        // Tools
        probeOn: ["tastkopf an", "tastkopf ein"],                // probe mode on
        probeOff: ["tastkopf aus"],                              // probe mode off
        record: ["referenz aufnehmen"],                          // record a reference
        compare: ["vergleichen"],                                // compare with the reference
        spectrum: ["spektrum"],                                  // spectrum
        save: ["speichern"],                                     // save a capture on the instrument
        genOn: ["generator ein", "generator an"],                // generator on
        genOff: ["generator aus"],                               // generator off
        panelOn: ["bedienfeld zeigen", "zeig das bedienfeld", "bedienfeld ein"],// show the panel of controls
        panelOff: ["bedienfeld aus", "bedienfeld weg", "bedienfeld ausblenden"],// put it away
        // Voice
        help: ["hilfe", "befehle"],                              // show the list of commands
        hintsOn: ["hinweise", "zeig hinweise", "tipps"],         // show the callouts at the controls
        hintsOff: ["hinweise aus", "hinweise weg", "keine hinweise"], // hide them
        quiet: ["ruhe", "sei still"],                            // stop saying answers aloud
        aloud: ["sprich"],                                       // say them again
        micOff: ["mikrofon aus"],                                // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["nicht", "kein"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Gleichspannung", // a constant voltage
        ripple: "Welligkeit",
        uart: "UART",
        inverted: "invertiert",
        onewire: "Ein-Draht-Bus",
        nec: "Infrarot-Fernbedienung",
        square: "Rechtecksignal",
        pwm: "PWM",
        duty: "Tastgrad", // duty cycle
        servo: "Servoimpuls",
        digital: "Digitalsignal",
        sine: "Sinus",
        triangle: "Dreieck",
        sawtooth: "Sägezahn",
        wave: "Periodisches Signal", // a periodic signal
        irregular: "Unregelmäßiges Signal",
        swing: "Spitze-Spitze", // peak to peak
        touch: "Mit der Tastspitze einen Punkt berühren", // said when the probe mode starts
    },
    nothing: "Kein Signal", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["Hertz"],
        kHz: ["Kilohertz"],
        MHz: ["Megahertz"],
        V: ["Volt"],
        mV: ["Millivolt"],
        percent: ["Prozent"],
        Bd: ["Baud"],
        ms: ["Millisekunde", "Millisekunden"],
        us: ["Mikrosekunde", "Mikrosekunden"],
        s: ["Sekunde", "Sekunden"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `${low} bis ${high} Volt`,
} satisfies VoicePack;
