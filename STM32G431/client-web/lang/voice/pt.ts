// Voice control in Português ( pt ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Português",
    locale: "pt-BR",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["parar", "pare"],                                 // stop measuring
        run: ["iniciar", "rodar"],                               // go on after a stop
        single: ["uma vez", "disparo único"],                    // take one capture
        auto: ["auto", "automático"],                            // auto set
        // Vertical
        bigger: ["ampliar", "maior"],                            // fewer volts per division: the trace grows
        smaller: ["reduzir", "menor"],                           // more volts per division
        up: ["subir", "para cima"],                              // move the trace up
        down: ["descer", "para baixo"],                          // move the trace down
        center: ["centralizar", "centro"],                       // trace and trigger to the middle
        dc: ["acoplamento contínuo"],                            // DC coupling
        ac: ["acoplamento alternado"],                           // AC coupling
        x1: ["ponta por um", "ponta por 1"],                     // probe x1
        x10: ["ponta por dez", "ponta por 10"],                  // probe x10
        // Horizontal
        stretch: ["esticar", "estique"],                         // less time per division
        squeeze: ["comprimir", "comprima"],                      // more time per division
        // Trigger
        rising: ["borda de subida"],                             // trigger on the rising edge
        falling: ["borda de descida"],                           // trigger on the falling edge
        half: ["nível médio"],                                   // trigger level to the middle of the signal
        // Readings
        what: ["o que é", "que sinal é"],                        // say what the signal is
        frequency: ["frequência"],                               // say the frequency
        voltage: ["quantos volts", "amplitude"],                 // say the voltage
        duty: ["ciclo de trabalho"],                             // say the duty cycle
        // Tools
        probeOn: ["modo ponta"],                                 // probe mode on
        probeOff: ["sair da ponta"],                             // probe mode off
        record: ["gravar referência"],                           // record a reference
        compare: ["comparar", "compare"],                        // compare with the reference
        spectrum: ["espectro"],                                  // spectrum
        save: ["salvar", "guardar"],                             // save a capture on the instrument
        genOn: ["ligar gerador", "liga o gerador"],              // generator on
        genOff: ["desligar gerador", "desliga o gerador"],       // generator off
        panelOn: ["mostrar painel", "mostra o painel", "abrir painel"],// show the panel of controls
        panelOff: ["ocultar painel", "esconder painel", "esconde o painel"],// put it away
        // Voice
        help: ["ajuda", "comandos"],                             // show the list of commands
        hintsOn: ["dicas", "mostrar dicas"],                     // show the callouts at the controls
        hintsOff: ["ocultar dicas", "esconder dicas", "sem dicas"], // hide them
        quiet: ["silêncio", "quieto"],                           // stop saying answers aloud
        aloud: ["fale"],                                         // say them again
        micOff: ["desligar microfone", "desliga o microfone"],   // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["não", "nem"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Tensão contínua", // a constant voltage
        ripple: "ondulação",
        uart: "UART",
        inverted: "invertido",
        onewire: "Barramento de um fio",
        nec: "Controle remoto infravermelho",
        square: "Onda quadrada",
        pwm: "PWM",
        duty: "ciclo", // duty cycle
        servo: "Pulso de servo",
        digital: "Sinal digital",
        sine: "Senoide",
        triangle: "Triangular",
        sawtooth: "Dente de serra",
        wave: "Sinal periódico", // a periodic signal
        irregular: "Sinal irregular",
        swing: "pico a pico", // peak to peak
        touch: "Toque um ponto com a ponta de prova", // said when the probe mode starts
    },
    nothing: "Sem sinal", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["hertz"],
        kHz: ["quilohertz"],
        MHz: ["megahertz"],
        V: ["volt", "volts"],
        mV: ["milivolt", "milivolts"],
        percent: ["por cento"],
        Bd: ["baud", "bauds"],
        ms: ["milissegundo", "milissegundos"],
        us: ["microssegundo", "microssegundos"],
        s: ["segundo", "segundos"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high, top) => `de ${low} a ${high} ${top === 1 ? "volt" : "volts"}`,
} satisfies VoicePack;
