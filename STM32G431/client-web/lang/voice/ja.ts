// Voice control in 日本語 ( ja ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "日本語",
    locale: "ja-JP",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["ストップ", "停止"],                                    // stop measuring
        run: ["スタート", "実行"],                                     // go on after a stop
        single: ["シングル", "単発"],                                  // take one capture
        auto: ["オート", "自動"],                                     // auto set
        // Vertical
        bigger: ["拡大", "大きく"],                                   // fewer volts per division: the trace grows
        smaller: ["縮小", "小さく"],                                  // more volts per division
        up: ["上へ", "上に"],                                        // move the trace up
        down: ["下へ", "下に"],                                      // move the trace down
        center: ["中央", "センター"],                                  // trace and trigger to the middle
        dc: ["直流結合"],                                            // DC coupling
        ac: ["交流結合"],                                            // AC coupling
        x1: ["プローブ一倍", "プローブ1倍"],                                // probe x1
        x10: ["プローブ十倍", "プローブ10倍"],                              // probe x10
        // Horizontal
        stretch: ["広げて", "伸ばして"],                                // less time per division
        squeeze: ["縮めて", "圧縮"],                                  // more time per division
        // Trigger
        rising: ["立ち上がり"],                                       // trigger on the rising edge
        falling: ["立ち下がり"],                                      // trigger on the falling edge
        half: ["レベル中間"],                                         // trigger level to the middle of the signal
        // Readings
        what: ["これは何", "何の信号"],                                  // say what the signal is
        frequency: ["周波数"],                                      // say the frequency
        voltage: ["何ボルト", "振幅"],                                 // say the voltage
        duty: ["デューティ比", "デューティは"],                              // say the duty cycle
        // Tools
        probeOn: ["プローブモード"],                                    // probe mode on
        probeOff: ["プローブ終了"],                                    // probe mode off
        record: ["基準を記録", "基準記録"],                               // record a reference
        compare: ["比較"],                                         // compare with the reference
        spectrum: ["スペクトル", "スペクトラム"],                           // spectrum
        save: ["保存"],                                            // save a capture on the instrument
        genOn: ["発生器オン", "発振器オン"],                               // generator on
        genOff: ["発生器オフ", "発振器オフ"],                              // generator off
        panelOn: ["パネルを表示", "パネルを出して", "パネルを開いて"],                // show the panel of controls
        panelOff: ["パネルを隠して", "パネルを消して", "パネルを閉じて"],              // put it away
        // Voice
        help: ["ヘルプ", "コマンド"],                                   // show the list of commands
        hintsOn: ["ヒント", "ヒントを表示"],                              // show the callouts at the controls
        hintsOff: ["ヒントを消して", "ヒントを隠して", "ヒントオフ"],               // hide them
        quiet: ["静かに", "黙って"],                                   // stop saying answers aloud
        aloud: ["読み上げて", "話して"],                                 // say them again
        micOff: ["マイクオフ", "マイクを切って"],                            // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: [],
    // The same for words that come after the phrase.
    negationsAfter: ["しないで", "ないで", "するな", "しないでください"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "直流電圧", // a constant voltage
        ripple: "リップル",
        uart: "UART",
        inverted: "反転",
        onewire: "ワンワイヤバス",
        nec: "赤外線リモコン",
        square: "矩形波",
        pwm: "PWM",
        duty: "デューティ", // duty cycle
        servo: "サーボパルス",
        digital: "デジタル信号",
        sine: "正弦波",
        triangle: "三角波",
        sawtooth: "ノコギリ波",
        wave: "周期信号", // a periodic signal
        irregular: "不規則な信号",
        swing: "ピークツーピーク", // peak to peak
        touch: "プローブを測定点に当ててください", // said when the probe mode starts
    },
    nothing: "信号がありません", // a reading was asked for and there is none
    decimal: ".",
    comma: "、", // between the parts of an answer
    glued: true, // the unit sticks to the number
    units: {
        Hz: ["ヘルツ"],
        kHz: ["キロヘルツ"],
        MHz: ["メガヘルツ"],
        V: ["ボルト"],
        mV: ["ミリボルト"],
        percent: ["パーセント"],
        Bd: ["ボー"],
        ms: ["ミリ秒"],
        us: ["マイクロ秒"],
        s: ["秒"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `${low}から${high}ボルト`,
} satisfies VoicePack;
