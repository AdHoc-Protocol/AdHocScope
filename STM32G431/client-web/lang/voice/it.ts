// Voice control in Italiano ( it ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Italiano",
    locale: "it-IT",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["ferma", "stop", "fermati"],                      // stop measuring
        run: ["avvia", "parti"],                                 // go on after a stop
        single: ["una volta", "colpo singolo"],                  // take one capture
        auto: ["auto", "automatico"],                            // auto set
        // Vertical
        bigger: ["ingrandisci", "più grande"],                   // fewer volts per division: the trace grows
        smaller: ["riduci", "più piccolo"],                      // more volts per division
        up: ["sali", "in alto"],                                 // move the trace up
        down: ["scendi", "in basso"],                            // move the trace down
        center: ["al centro", "centra"],                         // trace and trigger to the middle
        dc: ["accoppiamento continuo"],                          // DC coupling
        ac: ["accoppiamento alternato"],                         // AC coupling
        x1: ["sonda per uno", "sonda per 1"],                    // probe x1
        x10: ["sonda per dieci", "sonda per 10"],                // probe x10
        // Horizontal
        stretch: ["allunga", "dilata"],                          // less time per division
        squeeze: ["comprimi"],                                   // more time per division
        // Trigger
        rising: ["fronte di salita"],                            // trigger on the rising edge
        falling: ["fronte di discesa"],                          // trigger on the falling edge
        half: ["livello medio"],                                 // trigger level to the middle of the signal
        // Readings
        what: ["che cos è", "che segnale è"],                    // say what the signal is
        frequency: ["frequenza"],                                // say the frequency
        voltage: ["quanti volt", "ampiezza"],                    // say the voltage
        duty: ["ciclo di lavoro"],                               // say the duty cycle
        // Tools
        probeOn: ["modo sonda"],                                 // probe mode on
        probeOff: ["esci dalla sonda"],                          // probe mode off
        record: ["registra riferimento", "registra il riferimento"], // record a reference
        compare: ["confronta", "confrontare"],                   // compare with the reference
        spectrum: ["spettro"],                                   // spectrum
        save: ["salva"],                                         // save a capture on the instrument
        genOn: ["accendi il generatore", "accendi generatore"],  // generator on
        genOff: ["spegni il generatore", "spegni generatore"],   // generator off
        panelOn: ["mostra il pannello", "mostra pannello", "apri il pannello"],// show the panel of controls
        panelOff: ["nascondi il pannello", "nascondi pannello", "chiudi il pannello"],// put it away
        // Voice
        help: ["aiuto", "comandi"],                              // show the list of commands
        hintsOn: ["suggerimenti", "mostra suggerimenti"],        // show the callouts at the controls
        hintsOff: ["nascondi suggerimenti", "nascondi i suggerimenti", "senza suggerimenti"], // hide them
        quiet: ["silenzio", "zitto"],                            // stop saying answers aloud
        aloud: ["parla"],                                        // say them again
        micOff: ["spegni il microfono", "microfono spento"],     // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["non"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Tensione continua", // a constant voltage
        ripple: "ondulazione",
        uart: "UART",
        inverted: "invertito",
        onewire: "Bus a un filo",
        nec: "Telecomando a infrarossi",
        square: "Onda quadra",
        pwm: "PWM",
        duty: "rapporto", // duty cycle
        servo: "Impulso servo",
        digital: "Segnale digitale",
        sine: "Sinusoide",
        triangle: "Triangolare",
        sawtooth: "Dente di sega",
        wave: "Segnale periodico", // a periodic signal
        irregular: "Segnale irregolare",
        swing: "picco-picco", // peak to peak
        touch: "Tocca un punto con la sonda", // said when the probe mode starts
    },
    nothing: "Nessun segnale", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["hertz"],
        kHz: ["kilohertz"],
        MHz: ["megahertz"],
        V: ["volt"],
        mV: ["millivolt"],
        percent: ["per cento"],
        Bd: ["baud"],
        ms: ["millisecondo", "millisecondi"],
        us: ["microsecondo", "microsecondi"],
        s: ["secondo", "secondi"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `da ${low} a ${high} volt`,
} satisfies VoicePack;
