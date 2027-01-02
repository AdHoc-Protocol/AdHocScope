// Voice in 简体中文. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "简体中文",
    locale: "zh-CN",
    commands: {
        identify: ["识别元件", "识别"], what: ["再说一遍"], stop: ["停止"],
        resistance: ["测电阻"], capacitance: ["测电容"], inductance: ["测电感"],
        pair12: ["探针一二"], pair13: ["探针一三"], pair23: ["探针二三"],
        repeat: ["连续测量"],
        counterOn: ["打开计数器"], counterOff: ["关闭计数器"], frequency: ["频率"],
        record: ["记录参考件", "记住参考"], compare: ["比较", "对比"],
        help: ["帮助", "命令"],
        hintsOn: ["提示", "显示提示"], hintsOff: ["隐藏提示", "关闭提示"],
        quiet: ["安静", "别说话"], aloud: ["请说话", "朗读"], micOff: ["关闭麦克风"],
    },
    negations: ["不", "别"],
    words: {
        open: "开路", noCoil: "未见线圈", none: "未发现元件", below: "小于", duty: "占空比", gain: "放大倍数",
        silent: "无信号", same: "与参考件一致", differs: "与参考件不一致", deviation: "偏差",
    },
    decimal: ".", comma: "，", glued: true,
    percent: x => `百分之${x}`,
    units: {
        ohm: ["欧"], mohm: ["毫欧"], kohm: ["千欧"], Mohm: ["兆欧"], pF: ["皮法"], nF: ["纳法"], uF: ["微法"], mF: ["毫法"], F: ["法"],
        nH: ["纳亨"], uH: ["微亨"], mH: ["毫亨"], H: ["亨"], V: ["伏"], mV: ["毫伏"], pA: ["皮安"], nA: ["纳安"], uA: ["微安"], mA: ["毫安"], A: ["安"],
        Hz: ["赫兹"], kHz: ["千赫"], MHz: ["兆赫"], percent: ["%"],
    },
} satisfies VoicePack;
