// Voice control in 简体中文 ( zh ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "简体中文",
    locale: "zh-CN",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["停止", "暂停"],                                      // stop measuring
        run: ["运行", "开始"],                                       // go on after a stop
        single: ["单次"],                                          // take one capture
        auto: ["自动"],                                            // auto set
        // Vertical
        bigger: ["放大"],                                          // fewer volts per division: the trace grows
        smaller: ["缩小"],                                         // more volts per division
        up: ["上移"],                                              // move the trace up
        down: ["下移"],                                            // move the trace down
        center: ["居中"],                                          // trace and trigger to the middle
        dc: ["直流耦合"],                                            // DC coupling
        ac: ["交流耦合"],                                            // AC coupling
        x1: ["探头一倍"],                                            // probe x1
        x10: ["探头十倍"],                                           // probe x10
        // Horizontal
        stretch: ["展开", "拉伸"],                                   // less time per division
        squeeze: ["压缩"],                                         // more time per division
        // Trigger
        rising: ["上升沿"],                                         // trigger on the rising edge
        falling: ["下降沿"],                                        // trigger on the falling edge
        half: ["电平中间"],                                          // trigger level to the middle of the signal
        // Readings
        what: ["这是什么"],                                          // say what the signal is
        frequency: ["频率"],                                       // say the frequency
        voltage: ["多少伏", "幅度"],                                  // say the voltage
        duty: ["占空比多少"],                                         // say the duty cycle
        // Tools
        probeOn: ["探头模式"],                                       // probe mode on
        probeOff: ["退出探头"],                                      // probe mode off
        record: ["记录基准"],                                        // record a reference
        compare: ["对比", "比较"],                                   // compare with the reference
        spectrum: ["频谱"],                                        // spectrum
        save: ["保存"],                                            // save a capture on the instrument
        genOn: ["打开发生器", "打开信号源"],                               // generator on
        genOff: ["关闭发生器", "关闭信号源"],                              // generator off
        panelOn: ["显示面板", "打开面板", "弹出面板"],                        // show the panel of controls
        panelOff: ["隐藏面板", "关闭面板", "收起面板"],                       // put it away
        // Voice
        help: ["帮助", "有什么命令"],                                   // show the list of commands
        hintsOn: ["提示", "显示提示"],                                 // show the callouts at the controls
        hintsOff: ["关闭提示", "隐藏提示"],                              // hide them
        quiet: ["安静", "别说话"],                                    // stop saying answers aloud
        aloud: ["开口说"],                                          // say them again
        micOff: ["关闭麦克风"],                                       // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["不", "别", "不要"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "直流电压", // a constant voltage
        ripple: "纹波",
        uart: "串口",
        inverted: "反相",
        onewire: "单总线",
        nec: "红外遥控",
        square: "方波",
        pwm: "脉宽调制",
        duty: "占空比", // duty cycle
        servo: "舵机脉冲",
        digital: "数字信号",
        sine: "正弦波",
        triangle: "三角波",
        sawtooth: "锯齿波",
        wave: "周期信号", // a periodic signal
        irregular: "不规则信号",
        swing: "峰峰值", // peak to peak
        touch: "请用探针接触测试点", // said when the probe mode starts
    },
    nothing: "没有信号", // a reading was asked for and there is none
    decimal: ".",
    comma: "，", // between the parts of an answer
    glued: true, // the unit sticks to the number
    percent: x => `百分之${x}`,
    units: {
        Hz: ["赫兹"],
        kHz: ["千赫"],
        MHz: ["兆赫"],
        V: ["伏"],
        mV: ["毫伏"],
        percent: ["%"],
        Bd: ["波特"],
        ms: ["毫秒"],
        us: ["微秒"],
        s: ["秒"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `${low}到${high}伏`,
} satisfies VoicePack;
