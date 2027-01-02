// Voice control in 繁體中文 ( zh-TW ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "繁體中文",
    locale: "zh-TW",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["停止", "暫停"],                                      // stop measuring
        run: ["執行", "開始"],                                       // go on after a stop
        single: ["單次"],                                          // take one capture
        auto: ["自動"],                                            // auto set
        // Vertical
        bigger: ["放大"],                                          // fewer volts per division: the trace grows
        smaller: ["縮小"],                                         // more volts per division
        up: ["上移", "往上"],                                        // move the trace up
        down: ["下移", "往下"],                                      // move the trace down
        center: ["置中"],                                          // trace and trigger to the middle
        dc: ["直流耦合"],                                            // DC coupling
        ac: ["交流耦合"],                                            // AC coupling
        x1: ["探棒一倍"],                                            // probe x1
        x10: ["探棒十倍"],                                           // probe x10
        // Horizontal
        stretch: ["展開", "拉伸"],                                   // less time per division
        squeeze: ["壓縮"],                                         // more time per division
        // Trigger
        rising: ["上升緣"],                                         // trigger on the rising edge
        falling: ["下降緣"],                                        // trigger on the falling edge
        half: ["中間電位"],                                          // trigger level to the middle of the signal
        // Readings
        what: ["這是什麼"],                                          // say what the signal is
        frequency: ["頻率"],                                       // say the frequency
        voltage: ["幾伏特", "振幅"],                                  // say the voltage
        duty: ["工作週期多少"],                                        // say the duty cycle
        // Tools
        probeOn: ["探棒模式"],                                       // probe mode on
        probeOff: ["退出探棒"],                                      // probe mode off
        record: ["記錄基準"],                                        // record a reference
        compare: ["比對", "比較"],                                   // compare with the reference
        spectrum: ["頻譜"],                                        // spectrum
        save: ["儲存"],                                            // save a capture on the instrument
        genOn: ["打開訊號源", "開啟訊號源"],                               // generator on
        genOff: ["關閉訊號源"],                                       // generator off
        panelOn: ["顯示面板", "打開面板", "彈出面板"],                        // show the panel of controls
        panelOff: ["隱藏面板", "關閉面板", "收起面板"],                       // put it away
        // Voice
        help: ["說明", "有什麼指令"],                                   // show the list of commands
        hintsOn: ["提示", "顯示提示"],                                 // show the callouts at the controls
        hintsOff: ["關閉提示", "隱藏提示"],                              // hide them
        quiet: ["安靜", "別說話"],                                    // stop saying answers aloud
        aloud: ["開口說"],                                          // say them again
        micOff: ["關閉麥克風"],                                       // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["不", "別", "不要"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "直流電壓", // a constant voltage
        ripple: "漣波",
        uart: "串列埠",
        inverted: "反相",
        onewire: "單匯流排",
        nec: "紅外線遙控",
        square: "方波",
        pwm: "脈寬調變",
        duty: "工作週期", // duty cycle
        servo: "伺服脈衝",
        digital: "數位訊號",
        sine: "正弦波",
        triangle: "三角波",
        sawtooth: "鋸齒波",
        wave: "週期訊號", // a periodic signal
        irregular: "非週期訊號",
        swing: "峰對峰值", // peak to peak
        touch: "請用探棒接觸測試點", // said when the probe mode starts
    },
    nothing: "沒有訊號", // a reading was asked for and there is none
    decimal: ".",
    comma: "，", // between the parts of an answer
    glued: true, // the unit sticks to the number
    percent: x => `百分之${x}`,
    units: {
        Hz: ["赫茲"],
        kHz: ["千赫茲"],
        MHz: ["兆赫"],
        V: ["伏特"],
        mV: ["毫伏特"],
        percent: ["%"],
        Bd: ["鮑"],
        ms: ["毫秒"],
        us: ["微秒"],
        s: ["秒"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `${low}到${high}伏特`,
} satisfies VoicePack;
