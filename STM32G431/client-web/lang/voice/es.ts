// Voice control in Español ( es ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Español",
    locale: "es-ES",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["parar", "alto", "detente"],                      // stop measuring
        run: ["inicia", "arranca", "adelante"],                  // go on after a stop
        single: ["una vez", "disparo único"],                    // take one capture
        auto: ["auto", "automático"],                            // auto set
        // Vertical
        bigger: ["amplía", "más grande"],                        // fewer volts per division: the trace grows
        smaller: ["reduce", "más pequeño"],                      // more volts per division
        up: ["sube", "arriba"],                                  // move the trace up
        down: ["baja", "abajo"],                                 // move the trace down
        center: ["centrar", "centra"],                           // trace and trigger to the middle
        dc: ["acoplamiento continuo"],                           // DC coupling
        ac: ["acoplamiento alterno"],                            // AC coupling
        x1: ["sonda por uno", "sonda por 1"],                    // probe x1
        x10: ["sonda por diez", "sonda por 10"],                 // probe x10
        // Horizontal
        stretch: ["estirar", "estira"],                          // less time per division
        squeeze: ["comprimir", "comprime"],                      // more time per division
        // Trigger
        rising: ["flanco de subida"],                            // trigger on the rising edge
        falling: ["flanco de bajada"],                           // trigger on the falling edge
        half: ["nivel medio"],                                   // trigger level to the middle of the signal
        // Readings
        what: ["qué es", "qué hay"],                             // say what the signal is
        frequency: ["frecuencia"],                               // say the frequency
        voltage: ["cuántos voltios", "amplitud"],                // say the voltage
        duty: ["ciclo de trabajo"],                              // say the duty cycle
        // Tools
        probeOn: ["modo sonda", "activar sonda"],                // probe mode on
        probeOff: ["salir de sonda", "desactivar sonda"],        // probe mode off
        record: ["grabar referencia", "graba la referencia"],    // record a reference
        compare: ["comparar", "compara"],                        // compare with the reference
        spectrum: ["espectro"],                                  // spectrum
        save: ["guardar", "guarda"],                             // save a capture on the instrument
        genOn: ["enciende el generador", "encender generador"],  // generator on
        genOff: ["apaga el generador", "apagar generador"],      // generator off
        panelOn: ["muestra el panel", "mostrar panel", "abre el panel"],// show the panel of controls
        panelOff: ["oculta el panel", "ocultar panel", "cierra el panel"],// put it away
        // Voice
        help: ["ayuda", "comandos"],                             // show the list of commands
        hintsOn: ["pistas", "muestra pistas"],                   // show the callouts at the controls
        hintsOff: ["oculta pistas", "quita las pistas", "sin pistas"], // hide them
        quiet: ["silencio", "cállate"],                          // stop saying answers aloud
        aloud: ["habla"],                                        // say them again
        micOff: ["apaga el micrófono", "micrófono apagado"],     // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["no"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Tensión continua", // a constant voltage
        ripple: "rizado",
        uart: "UART",
        inverted: "invertido",
        onewire: "Bus de un hilo",
        nec: "Mando infrarrojo",
        square: "Onda cuadrada",
        pwm: "PWM",
        duty: "ciclo", // duty cycle
        servo: "Pulso de servo",
        digital: "Señal digital",
        sine: "Senoidal",
        triangle: "Triangular",
        sawtooth: "Diente de sierra",
        wave: "Señal periódica", // a periodic signal
        irregular: "Señal irregular",
        swing: "pico a pico", // peak to peak
        touch: "Toque un punto con la punta", // said when the probe mode starts
    },
    nothing: "Sin señal", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["hercio", "hercios"],
        kHz: ["kilohercio", "kilohercios"],
        MHz: ["megahercio", "megahercios"],
        V: ["voltio", "voltios"],
        mV: ["milivoltio", "milivoltios"],
        percent: ["por ciento"],
        Bd: ["baudio", "baudios"],
        ms: ["milisegundo", "milisegundos"],
        us: ["microsegundo", "microsegundos"],
        s: ["segundo", "segundos"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high, top) => `de ${low} a ${high} ${top === 1 ? "voltio" : "voltios"}`,
} satisfies VoicePack;
