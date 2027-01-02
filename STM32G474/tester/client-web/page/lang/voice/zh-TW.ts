// Voice in 繁體中文. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "繁體中文",
    locale: "zh-TW",
    commands: {
        identify: ["辨識元件", "辨識"], what: ["再說一遍"], stop: ["停止"],
        resistance: ["量電阻"], capacitance: ["量電容"], inductance: ["量電感"],
        pair12: ["探針一二"], pair13: ["探針一三"], pair23: ["探針二三"],
        repeat: ["連續量測"],
        counterOn: ["開啟計數器"], counterOff: ["關閉計數器"], frequency: ["頻率"],
        record: ["記錄參考件", "記住參考"], compare: ["比較", "比對"],
        help: ["說明", "指令"],
        hintsOn: ["提示", "顯示提示"], hintsOff: ["隱藏提示", "關閉提示"],
        quiet: ["安靜", "別說話"], aloud: ["請說話", "朗讀"], micOff: ["關閉麥克風"],
    },
    negations: ["不", "別"],
    words: {
        open: "斷路", noCoil: "未見線圈", none: "未發現元件", below: "小於", duty: "工作週期", gain: "放大倍率",
        silent: "無訊號", same: "與參考件相同", differs: "與參考件不同", deviation: "偏差",
    },
    decimal: ".", comma: "，", glued: true,
    percent: x => `百分之${x}`,
    units: {
        ohm: ["歐姆"], mohm: ["毫歐姆"], kohm: ["千歐姆"], Mohm: ["百萬歐姆"], pF: ["皮法"], nF: ["奈法"], uF: ["微法"], mF: ["毫法"], F: ["法拉"],
        nH: ["奈亨"], uH: ["微亨"], mH: ["毫亨"], H: ["亨利"], V: ["伏特"], mV: ["毫伏"], pA: ["皮安"], nA: ["奈安"], uA: ["微安"], mA: ["毫安"], A: ["安培"],
        Hz: ["赫茲"], kHz: ["千赫"], MHz: ["百萬赫"], percent: ["%"],
    },
} satisfies VoicePack;
