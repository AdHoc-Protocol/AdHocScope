// Voice control in English ( en ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "English",
    locale: "en-US",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["stop", "freeze"],                                // stop measuring
        run: ["run", "start"],                                   // go on after a stop
        single: ["single", "single shot"],                       // take one capture
        auto: ["auto", "autoset", "auto set"],                   // auto set
        // Vertical
        bigger: ["zoom in", "bigger"],                           // fewer volts per division: the trace grows
        smaller: ["zoom out", "smaller"],                        // more volts per division
        up: ["move up", "higher"],                               // move the trace up
        down: ["move down", "lower"],                            // move the trace down
        center: ["center", "centre"],                            // trace and trigger to the middle
        dc: ["dc coupling", "d c coupling"],                     // DC coupling
        ac: ["ac coupling", "a c coupling"],                     // AC coupling
        x1: ["times one", "times 1", "probe one"],               // probe x1
        x10: ["times ten", "times 10", "probe ten"],             // probe x10
        // Horizontal
        stretch: ["stretch", "faster"],                          // less time per division
        squeeze: ["squeeze", "slower"],                          // more time per division
        // Trigger
        rising: ["rising edge", "rising"],                       // trigger on the rising edge
        falling: ["falling edge", "falling"],                    // trigger on the falling edge
        half: ["middle level"],                                  // trigger level to the middle of the signal
        // Readings
        what: ["what is it", "what is that", "what s that"],     // say what the signal is
        frequency: ["frequency"],                                // say the frequency
        voltage: ["how many volts", "amplitude"],                // say the voltage
        duty: ["duty cycle"],                                    // say the duty cycle
        // Tools
        probeOn: ["probe mode", "probe on"],                     // probe mode on
        probeOff: ["probe off", "exit probe"],                   // probe mode off
        record: ["record reference"],                            // record a reference
        compare: ["compare"],                                    // compare with the reference
        spectrum: ["spectrum"],                                  // spectrum
        save: ["save", "snapshot"],                              // save a capture on the instrument
        genOn: ["generator on"],                                 // generator on
        genOff: ["generator off"],                               // generator off
        panelOn: ["show panel", "show the panel", "panel on"],    // show the panel of controls
        panelOff: ["hide panel", "hide the panel", "panel off"],  // put it away
        // Voice
        help: ["help", "commands"],                              // show the list of commands
        hintsOn: ["hints", "show hints", "tips"],                // show the callouts at the controls
        hintsOff: ["hide hints", "close hints", "no hints"],     // hide them
        quiet: ["quiet", "silence"],                             // stop saying answers aloud
        aloud: ["speak"],                                        // say them again
        micOff: ["mic off", "microphone off"],                   // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["not", "don t"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Steady voltage", // a constant voltage
        ripple: "ripple",
        uart: "UART",
        inverted: "inverted",
        onewire: "1-Wire bus",
        nec: "Infrared remote",
        square: "Square wave",
        pwm: "PWM",
        duty: "duty", // duty cycle
        servo: "Servo pulse",
        digital: "Digital signal",
        sine: "Sine",
        triangle: "Triangle",
        sawtooth: "Sawtooth",
        wave: "Periodic signal", // a periodic signal
        irregular: "Irregular signal",
        swing: "swing", // peak to peak
        touch: "Touch a point with the probe", // said when the probe mode starts
    },
    nothing: "No signal", // a reading was asked for and there is none
    decimal: ".",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["hertz"],
        kHz: ["kilohertz"],
        MHz: ["megahertz"],
        V: ["volt", "volts"],
        mV: ["millivolt", "millivolts"],
        percent: ["percent"],
        Bd: ["baud"],
        ms: ["millisecond", "milliseconds"],
        us: ["microsecond", "microseconds"],
        s: ["second", "seconds"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high, top) => `${low} to ${high} ${top === 1 ? "volt" : "volts"}`,
} satisfies VoicePack;
