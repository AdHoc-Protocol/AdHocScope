// Voice control in 한국어 ( ko ). Edit it to your taste, then check and rebuild the page:
//   node client-web/test/lang.test.mjs
//   node client-web/build.mjs
import type { VoicePack } from "../commands.ts";

export default {
    name: "한국어",
    locale: "ko-KR",

    // What is said for each command: the name of the command on the left ( do not change it ), your phrases on the right.
    // Any of them runs the command; the first one is written in the callouts. A phrase must not be a part of a phrase of
    // another command.
    commands: {
        // Run
        stop: ["정지", "멈춰", "스톱"],                                // stop measuring
        run: ["시작", "실행"],                                       // go on after a stop
        single: ["싱글", "한 번"],                                   // take one capture
        auto: ["자동", "오토"],                                      // auto set
        // Vertical
        bigger: ["확대", "크게"],                                    // fewer volts per division: the trace grows
        smaller: ["축소", "작게"],                                   // more volts per division
        up: ["위로"],                                              // move the trace up
        down: ["아래로"],                                           // move the trace down
        center: ["가운데", "중앙"],                                   // trace and trigger to the middle
        dc: ["직류 결합"],                                           // DC coupling
        ac: ["교류 결합"],                                           // AC coupling
        x1: ["프로브 일배", "프로브 1배"],                                // probe x1
        x10: ["프로브 십배", "프로브 10배"],                              // probe x10
        // Horizontal
        stretch: ["늘려", "펼쳐"],                                   // less time per division
        squeeze: ["줄여", "압축"],                                   // more time per division
        // Trigger
        rising: ["상승 에지", "상승"],                                 // trigger on the rising edge
        falling: ["하강 에지", "하강"],                                // trigger on the falling edge
        half: ["레벨 중간"],                                         // trigger level to the middle of the signal
        // Readings
        what: ["이게 뭐야", "무슨 신호"],                                // say what the signal is
        frequency: ["주파수"],                                      // say the frequency
        voltage: ["몇 볼트", "진폭"],                                 // say the voltage
        duty: ["듀티비", "듀티 사이클"],                                 // say the duty cycle
        // Tools
        probeOn: ["프로브 모드"],                                     // probe mode on
        probeOff: ["프로브 종료"],                                    // probe mode off
        record: ["기준 기록"],                                       // record a reference
        compare: ["비교"],                                         // compare with the reference
        spectrum: ["스펙트럼"],                                      // spectrum
        save: ["저장"],                                            // save a capture on the instrument
        genOn: ["발생기 켜"],                                        // generator on
        genOff: ["발생기 꺼"],                                       // generator off
        panelOn: ["패널 보여", "패널 열어"],                              // show the panel of controls
        panelOff: ["패널 숨겨", "패널 닫아"],                             // put it away
        // Voice
        help: ["도움말", "명령어"],                                    // show the list of commands
        hintsOn: ["힌트", "힌트 보여"],                                // show the callouts at the controls
        hintsOff: ["힌트 꺼", "힌트 숨겨"],                             // hide them
        quiet: ["조용히", "말하지 마"],                                 // stop saying answers aloud
        aloud: ["말해"],                                           // say them again
        micOff: ["마이크 꺼"],                                       // stop listening
    },

    // A phrase that follows one of these words is not a command: "don't stop".
    negations: ["안"],

    // What the instrument says aloud. It must not hold a phrase of a command: the microphone hears the speaker.
    words: {
        steady: "직류 전압", // a constant voltage
        ripple: "리플",
        uart: "UART",
        inverted: "반전",
        onewire: "원와이어 버스",
        nec: "적외선 리모컨",
        square: "구형파",
        pwm: "PWM",
        duty: "듀티", // duty cycle
        servo: "서보 펄스",
        digital: "디지털 신호",
        sine: "사인파",
        triangle: "삼각파",
        sawtooth: "톱니파",
        wave: "주기 신호", // a periodic signal
        irregular: "불규칙 신호",
        swing: "피크 투 피크", // peak to peak
        touch: "프로브를 측정 지점에 대세요", // said when the probe mode starts
    },
    nothing: "신호 없음", // a reading was asked for and there is none
    decimal: ".",
    comma: ", ", // between the parts of an answer
    glued: true, // the unit sticks to the number
    units: {
        Hz: ["헤르츠"],
        kHz: ["킬로헤르츠"],
        MHz: ["메가헤르츠"],
        V: ["볼트"],
        mV: ["밀리볼트"],
        percent: ["퍼센트"],
        Bd: ["보"],
        ms: ["밀리초"],
        us: ["마이크로초"],
        s: ["초"],
    },
    // "from - to" in volts; `top` is the upper value as a number
    range: (low, high) => `${low}에서 ${high}볼트`,
} satisfies VoicePack;
