// Voice in 日本語. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "日本語",
    locale: "ja-JP",
    commands: {
        identify: ["部品を調べて", "判別"], what: ["もう一度"], stop: ["停止", "ストップ"],
        resistance: ["抵抗を測る"], capacitance: ["容量を測る"], inductance: ["インダクタンス"],
        pair12: ["端子一二"], pair13: ["端子一三"], pair23: ["端子二三"],
        repeat: ["連続測定"],
        counterOn: ["カウンタをオン"], counterOff: ["カウンタをオフ"], frequency: ["周波数"],
        record: ["基準を記録", "基準を登録"], compare: ["比較"],
        help: ["ヘルプ", "コマンド"],
        hintsOn: ["ヒント", "ヒントを表示"], hintsOff: ["ヒントを消して", "ヒントを閉じて"],
        quiet: ["静かに", "黙って"], aloud: ["話して", "読み上げて"], micOff: ["マイクをオフ"],
    },
    negations: [], negationsAfter: ["ないで"],
    words: {
        open: "開放", noCoil: "コイルなし", none: "部品がありません", below: "未満", duty: "デューティ", gain: "増幅率",
        silent: "信号なし", same: "基準と同じ", differs: "基準と違う", deviation: "偏差",
    },
    decimal: ".", comma: "、", glued: true,
    units: {
        ohm: ["オーム"], mohm: ["ミリオーム"], kohm: ["キロオーム"], Mohm: ["メガオーム"], pF: ["ピコファラド"], nF: ["ナノファラド"], uF: ["マイクロファラド"],
        mF: ["ミリファラド"], F: ["ファラド"], nH: ["ナノヘンリー"], uH: ["マイクロヘンリー"], mH: ["ミリヘンリー"], H: ["ヘンリー"], V: ["ボルト"], mV: ["ミリボルト"],
        pA: ["ピコアンペア"], nA: ["ナノアンペア"], uA: ["マイクロアンペア"], mA: ["ミリアンペア"], A: ["アンペア"], Hz: ["ヘルツ"], kHz: ["キロヘルツ"], MHz: ["メガヘルツ"],
        percent: ["パーセント"],
    },
} satisfies VoicePack;
