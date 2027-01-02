// Voice in 한국어. The names on the left are not to be changed. Then check: node tester/client-web/check.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "한국어",
    locale: "ko-KR",
    commands: {
        identify: ["부품 확인", "부품 식별"], what: ["다시 말해"], stop: ["정지", "멈춰"],
        resistance: ["저항 측정"], capacitance: ["용량 측정"], inductance: ["인덕턴스"],
        pair12: ["단자 일 이", "단자 1 2"], pair13: ["단자 일 삼", "단자 1 3"], pair23: ["단자 이 삼", "단자 2 3"],
        repeat: ["계속 측정"],
        counterOn: ["카운터 켜"], counterOff: ["카운터 꺼"], frequency: ["주파수"],
        record: ["기준 저장", "기준 기억"], compare: ["비교"],
        help: ["도움말", "명령"],
        hintsOn: ["힌트", "힌트 보여"], hintsOff: ["힌트 숨겨", "힌트 닫아"],
        quiet: ["조용히"], aloud: ["말해 줘", "읽어 줘"], micOff: ["마이크 꺼"],
    },
    negations: ["안", "말고"], negationsAfter: ["마"],
    words: {
        open: "개방", noCoil: "코일 없음", none: "부품 없음", below: "미만", duty: "듀티", gain: "증폭률",
        silent: "신호 없음", same: "기준과 같음", differs: "기준과 다름", deviation: "편차",
    },
    decimal: ".", comma: ", ", glued: true,
    units: {
        ohm: ["옴"], mohm: ["밀리옴"], kohm: ["킬로옴"], Mohm: ["메가옴"], pF: ["피코패럿"], nF: ["나노패럿"], uF: ["마이크로패럿"], mF: ["밀리패럿"], F: ["패럿"],
        nH: ["나노헨리"], uH: ["마이크로헨리"], mH: ["밀리헨리"], H: ["헨리"], V: ["볼트"], mV: ["밀리볼트"], pA: ["피코암페어"], nA: ["나노암페어"],
        uA: ["마이크로암페어"], mA: ["밀리암페어"], A: ["암페어"], Hz: ["헤르츠"], kHz: ["킬로헤르츠"], MHz: ["메가헤르츠"], percent: ["퍼센트"],
    },
} satisfies VoicePack;
