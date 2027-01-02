// Voice control in Tiếng Việt ( vi ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Tiếng Việt",
    locale: "vi-VN",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["dừng", "dừng lại"],                              // stop measuring
        run: ["chạy", "bắt đầu"],                                // go on after a stop
        single: ["một lần", "chụp một lần"],                     // take one capture
        auto: ["tự động"],                                       // auto set
        // Vertical
        bigger: ["phóng to"],                                    // fewer volts per division: the trace grows
        smaller: ["thu nhỏ"],                                    // more volts per division
        up: ["dịch lên", "lên trên"],                            // move the trace up
        down: ["dịch xuống", "xuống dưới"],                      // move the trace down
        center: ["vào giữa", "căn giữa"],                        // trace and trigger to the middle
        dc: ["ghép một chiều"],                                  // DC coupling
        ac: ["ghép xoay chiều"],                                 // AC coupling
        x1: ["que đo nhân một", "que đo nhân 1"],                // probe x1
        x10: ["que đo nhân mười", "que đo nhân 10"],             // probe x10
        // Horizontal
        stretch: ["kéo giãn", "giãn ra"],                        // less time per division
        squeeze: ["nén lại", "thu hẹp"],                         // more time per division
        // Trigger
        rising: ["sườn lên"],                                    // trigger on the rising edge
        falling: ["sườn xuống"],                                 // trigger on the falling edge
        half: ["mức ở giữa"],                                    // trigger level to the middle of the signal
        // Readings
        what: ["đây là gì", "tín hiệu gì"],                      // say what the signal is
        frequency: ["tần số"],                                   // say the frequency
        voltage: ["bao nhiêu vôn", "biên độ"],                   // say the voltage
        duty: ["độ rỗng", "chu kỳ bao nhiêu"],                   // say the duty cycle
        // Tools
        probeOn: ["chế độ que đo"],                              // probe mode on
        probeOff: ["thoát que đo"],                              // probe mode off
        record: ["ghi mẫu chuẩn"],                               // record a reference
        compare: ["so sánh"],                                    // compare with the reference
        spectrum: ["phổ tần", "phổ"],                            // spectrum
        save: ["lưu"],                                           // save a capture on the instrument
        genOn: ["bật máy phát"],                                 // generator on
        genOff: ["tắt máy phát"],                                // generator off
        panelOn: ["hiện bảng điều khiển", "mở bảng điều khiển"],  // show the panel of controls
        panelOff: ["ẩn bảng điều khiển", "đóng bảng điều khiển"], // put it away
        // Voice
        help: ["trợ giúp", "các lệnh"],                          // show the list of commands
        hintsOn: ["gợi ý", "hiện gợi ý"],                        // show the callouts at the controls
        hintsOff: ["tắt gợi ý", "ẩn gợi ý"],                     // hide them
        quiet: ["im lặng"],                                      // stop saying answers aloud
        aloud: ["nói đi"],                                       // say them again
        micOff: ["tắt micro"],                                   // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["đừng", "không"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "Điện áp một chiều", // a constant voltage
        ripple: "gợn sóng",
        uart: "UART",
        inverted: "đảo",
        onewire: "Bus một dây",
        nec: "Điều khiển hồng ngoại",
        square: "Sóng vuông",
        pwm: "PWM",
        duty: "chu kỳ xung", // duty cycle
        servo: "Xung servo",
        digital: "Tín hiệu số",
        sine: "Sóng sin",
        triangle: "Sóng tam giác",
        sawtooth: "Sóng răng cưa",
        wave: "Tín hiệu tuần hoàn", // a periodic signal
        irregular: "Tín hiệu không đều",
        swing: "đỉnh đỉnh", // peak to peak
        touch: "Chạm đầu dò vào điểm đo", // said when the probe mode starts
    },
    nothing: "Không có tín hiệu", // a reading was asked for and there is none
    decimal: ",",
    comma: ", ", // between the parts of an answer
    units: {
        Hz: ["héc"],
        kHz: ["kilô héc"],
        MHz: ["mê-ga héc"],
        V: ["vôn"],
        mV: ["mili vôn"],
        percent: ["phần trăm"],
        Bd: ["baud"],
        ms: ["mili giây"],
        us: ["micrô giây"],
        s: ["giây"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `từ ${low} đến ${high} vôn`,
} satisfies VoicePack;
