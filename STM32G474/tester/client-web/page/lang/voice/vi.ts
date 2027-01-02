// Voice in Tiếng Việt. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "Tiếng Việt",
    locale: "vi-VN",
    commands: {
        identify: ["nhận dạng", "linh kiện gì"], what: ["nói lại"], stop: ["dừng"],
        resistance: ["đo điện trở"], capacitance: ["đo điện dung"], inductance: ["đo độ tự cảm"],
        pair12: ["que một hai", "que 1 2"], pair13: ["que một ba", "que 1 3"], pair23: ["que hai ba", "que 2 3"],
        repeat: ["đo liên tục"],
        counterOn: ["bật máy đếm"], counterOff: ["tắt máy đếm"], frequency: ["tần số"],
        record: ["lưu mẫu chuẩn"], compare: ["so sánh"],
        help: ["trợ giúp", "lệnh"],
        hintsOn: ["gợi ý", "hiện gợi ý"], hintsOff: ["ẩn gợi ý", "đóng gợi ý"],
        quiet: ["im lặng"], aloud: ["hãy nói", "đọc to"], micOff: ["tắt micro"],
    },
    negations: ["không", "đừng"],
    words: {
        open: "hở mạch", noCoil: "không thấy cuộn cảm", none: "không tìm thấy", below: "dưới", duty: "chu kỳ làm việc", gain: "hệ số khuếch đại",
        silent: "không có tín hiệu", same: "giống mẫu chuẩn", differs: "khác mẫu chuẩn", deviation: "lệch",
    },
    decimal: ",", comma: ", ",
    units: {
        ohm: ["ôm"], mohm: ["mili ôm"], kohm: ["ki lô ôm"], Mohm: ["mê ga ôm"], pF: ["pi cô fara"], nF: ["na nô fara"], uF: ["micro fara"], mF: ["mili fara"], F: ["fara"],
        nH: ["na nô henry"], uH: ["micro henry"], mH: ["mili henry"], H: ["henry"], V: ["vôn"], mV: ["mili vôn"], pA: ["pi cô ampe"], nA: ["na nô ampe"],
        uA: ["micro ampe"], mA: ["mili ampe"], A: ["ampe"], Hz: ["héc"], kHz: ["ki lô héc"], MHz: ["mê ga héc"], percent: ["phần trăm"],
    },
} satisfies VoicePack;
