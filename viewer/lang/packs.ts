// Every language at once, for the tests and the tools: they have no page whose blocks would bring them.

import enVoice from "./voice/en.ts";
import enUi from "./ui/en.ts";
import zhVoice from "./voice/zh.ts";
import zhUi from "./ui/zh.ts";
import jaVoice from "./voice/ja.ts";
import jaUi from "./ui/ja.ts";
import deVoice from "./voice/de.ts";
import deUi from "./ui/de.ts";
import zhTWVoice from "./voice/zh-TW.ts";
import zhTWUi from "./ui/zh-TW.ts";
import koVoice from "./voice/ko.ts";
import koUi from "./ui/ko.ts";
import ruVoice from "./voice/ru.ts";
import ruUi from "./ui/ru.ts";
import esVoice from "./voice/es.ts";
import esUi from "./ui/es.ts";
import ptVoice from "./voice/pt.ts";
import ptUi from "./ui/pt.ts";
import frVoice from "./voice/fr.ts";
import frUi from "./ui/fr.ts";
import itVoice from "./voice/it.ts";
import itUi from "./ui/it.ts";
import viVoice from "./voice/vi.ts";
import viUi from "./ui/vi.ts";
import plVoice from "./voice/pl.ts";
import plUi from "./ui/pl.ts";

globalThis.SCOPE_LANG = {
    en: { voice: enVoice, ui: enUi },
    zh: { voice: zhVoice, ui: zhUi },
    ja: { voice: jaVoice, ui: jaUi },
    de: { voice: deVoice, ui: deUi },
    "zh-TW": { voice: zhTWVoice, ui: zhTWUi },
    ko: { voice: koVoice, ui: koUi },
    ru: { voice: ruVoice, ui: ruUi },
    es: { voice: esVoice, ui: esUi },
    pt: { voice: ptVoice, ui: ptUi },
    fr: { voice: frVoice, ui: frUi },
    it: { voice: itVoice, ui: itUi },
    vi: { voice: viVoice, ui: viUi },
    pl: { voice: plVoice, ui: plUi },
};
