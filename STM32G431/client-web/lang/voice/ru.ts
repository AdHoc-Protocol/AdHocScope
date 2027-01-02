// Voice control in Русский ( ru ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Русский",
    locale: "ru-RU",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["стоп", "остановить", "замри"],                   // stop measuring
        run: ["пуск", "старт", "запусти"],                       // go on after a stop
        single: ["однократно", "один раз", "сингл"],             // take one capture
        auto: ["авто", "настройся", "автонастройка"],            // auto set
        // Vertical
        bigger: ["крупнее"],                                     // fewer volts per division: the trace grows
        smaller: ["мельче"],                                     // more volts per division
        up: ["выше", "вверх"],                                   // move the trace up
        down: ["ниже", "вниз"],                                  // move the trace down
        center: ["по центру", "центр"],                          // trace and trigger to the middle
        dc: ["постоянка", "открытый вход"],                      // DC coupling
        ac: ["переменка", "закрытый вход"],                      // AC coupling
        x1: ["делитель один", "делитель 1", "делитель на один"], // probe x1
        x10: ["делитель десять", "делитель 10", "делитель на десять"], // probe x10
        // Horizontal
        stretch: ["растяни", "растянуть"],                       // less time per division
        squeeze: ["сожми", "сжать"],                             // more time per division
        // Trigger
        rising: ["по фронту"],                                   // trigger on the rising edge
        falling: ["по спаду"],                                   // trigger on the falling edge
        half: ["уровень на середину", "середина"],               // trigger level to the middle of the signal
        // Readings
        what: ["что там", "что это"],                            // say what the signal is
        frequency: ["частота"],                                  // say the frequency
        voltage: ["сколько вольт", "амплитуда"],                 // say the voltage
        duty: ["скважность", "какое заполнение"],                // say the duty cycle
        // Tools
        probeOn: ["включи щуп", "режим щупа"],                   // probe mode on
        probeOff: ["выключи щуп", "хватит"],                     // probe mode off
        record: ["запиши эталон", "запись эталона"],             // record a reference
        compare: ["сравни", "сравнить"],                         // compare with the reference
        spectrum: ["спектр"],                                    // spectrum
        save: ["сохрани", "снимок"],                             // save a capture on the instrument
        genOn: ["включи генератор"],                             // generator on
        genOff: ["выключи генератор"],                           // generator off
        panelOn: ["покажи панель", "открой панель", "выдвинь панель"],// show the panel of controls
        panelOff: ["убери панель", "скрой панель", "спрячь панель"],// put it away
        // Voice
        help: ["команды", "что говорить", "помощь"],             // show the list of commands
        hintsOn: ["подсказки", "покажи подсказки", "обучение"],  // show the callouts at the controls
        hintsOff: ["убери подсказки", "скрой подсказки", "выключи подсказки", "закрой подсказки"], // hide them
        quiet: ["тихо", "молчи", "не болтай"],                   // stop saying answers aloud
        aloud: ["говори", "озвучивай"],                          // say them again
        micOff: ["выключи микрофон", "не слушай"],               // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["не"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Постоянное напряжение", // a constant voltage
        ripple: "пульсации",
        uart: "Ю-арт",
        inverted: "инверсный",
        onewire: "Шина уан вайр",
        nec: "Инфракрасный пульт",
        square: "Меандр",
        pwm: "ШИМ",
        duty: "заполнение", // duty cycle
        servo: "Импульс сервопривода",
        digital: "Цифровой сигнал",
        sine: "Синус",
        triangle: "Треугольник",
        sawtooth: "Пила",
        wave: "Периодический сигнал", // a periodic signal
        irregular: "Непериодический сигнал",
        swing: "размах", // peak to peak
        touch: "Коснитесь щупом точки", // said when the probe mode starts
    },
    nothing: "Нет сигнала", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["герц", "герца", "герц"],
        kHz: ["килогерц", "килогерца", "килогерц"],
        MHz: ["мегагерц", "мегагерца", "мегагерц"],
        V: ["вольт", "вольта", "вольт"],
        mV: ["милливольт", "милливольта", "милливольт"],
        percent: ["процент", "процента", "процентов"],
        Bd: ["бод", "бода", "бод"],
        ms: ["миллисекунда", "миллисекунды", "миллисекунд"],
        us: ["микросекунда", "микросекунды", "микросекунд"],
        s: ["секунда", "секунды", "секунд"],
    },
    // forms of a unit: of one, of two to four ( and of a fraction ), of five and more
    form: (x, forms) => {
        if (!Number.isInteger(x)) return forms[1];
        const n = Math.abs(x) % 100, d = n % 10;
        return n > 10 && n < 20 || d === 0 || d > 4 ? forms[2] : d === 1 ? forms[0] : forms[1];
    },
    // "from - to" in volts; `top` is the upper value as a number
    // the genitive: "от 1 до 4 вольт", "до 21 вольта", "до 3,3 вольта"
    range: (low, high, top) => `от ${low} до ${high} ${Number.isInteger(top) && !(Math.abs(top) % 10 === 1 && Math.abs(top) % 100 !== 11) ? "вольт" : "вольта"}`,
} satisfies VoicePack;
