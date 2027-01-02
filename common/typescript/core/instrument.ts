// Which instrument is on the line, and what it can. The link the instrument chose names it ( port.ts ), the constants of
// that name in the viewer's host of the description say the rest: the instrument tells nothing about itself.

import Viewer from "../protocol/Viewer/gen/Viewer";
import STM32F103Link from "../protocol/Viewer/gen/STM32F103Link/Connection";
import STM32G474Link from "../protocol/Viewer/gen/STM32G474Link/Connection";
import STM32G431Link from "../protocol/Viewer/gen/STM32G431Link/Connection";
import ZT703SLink from "../protocol/Viewer/gen/ZT703SLink/Connection";
import DSO5012HLink from "../protocol/Viewer/gen/DSO5012HLink/Connection";
import DSO510Link from "../protocol/Viewer/gen/DSO510Link/Connection";
import DSOTC3Link from "../protocol/Viewer/gen/DSOTC3Link/Connection";
import DSO150Link from "../protocol/Viewer/gen/DSO150Link/Connection";
import FNIRSI1013DLink from "../protocol/Viewer/gen/FNIRSI1013DLink/Connection";
import FNIRSI2C23TLink from "../protocol/Viewer/gen/FNIRSI2C23TLink/Connection";
import FNIRSI2C53TLink from "../protocol/Viewer/gen/FNIRSI2C53TLink/Connection";
import Hantek2xx2Link from "../protocol/Viewer/gen/Hantek2xx2Link/Connection";
import VDS3102Link from "../protocol/Viewer/gen/VDS3102Link/Connection";

/** The set of constants of one instrument. A name that is absent: the instrument has no such thing. */
export interface Instrument {
    readonly INSTRUMENT: string;
    readonly CHANNELS: readonly string[];
    readonly LINES?: readonly string[];
    readonly UV_PER_DIV?: readonly number[];                 // ranges as volts per division, microvolts
    readonly INPUT_RANGE_UV?: readonly number[];             // or as the span of the converter; one of the two is there
    readonly PROBE_TENTHS: readonly number[];
    readonly COUPLINGS?: readonly string[];
    readonly PS_PER_DIV: readonly number[];
    readonly DIVISIONS_X: number;
    readonly DIVISIONS_Y: number;
    readonly RECORD_LENGTHS: readonly number[];
    readonly MAX_RATE_HZ: number;
    readonly MAX_STREAM_HZ: number;                          // 0: no stream
    readonly TRIGGER_MODES: readonly string[];
    readonly TRIGGER_TYPES: readonly string[];
    readonly SLOPES: readonly string[];
    readonly WAVEFORMS?: readonly string[];
    readonly GEN_MIN_MHZ?: number;                           // millihertz
    readonly GEN_MAX_MHZ?: number;
    readonly GEN_MIN_AMPLITUDE_MV?: number;
    readonly GEN_MAX_AMPLITUDE_MV?: number;
    readonly METER_FUNCTIONS?: readonly string[];
    readonly KEYS?: readonly string[];
    readonly FORCE_TRIGGER: boolean;
    readonly AUTO_SET: boolean;
    readonly SAVE_SETTINGS: boolean;
    readonly FIRMWARE_UPDATE: boolean;
    readonly PAIRING: boolean;
    readonly SCREEN_IMAGE: boolean;
    readonly DRIVE: boolean;
    readonly BATTERY: boolean;
    readonly COUNTER: boolean;
}

const of = Viewer.Viewer_.Instruments;

/** Every link of ViewerPort with the constants of its instrument. */
export const instruments = [
    [STM32F103Link, of.STM32F103], [STM32G474Link, of.STM32G474], [STM32G431Link, of.STM32G431], [ZT703SLink, of.ZT703S],
    [DSO5012HLink, of.DSO5012H], [DSO510Link, of.DSO510], [DSOTC3Link, of.DSOTC3], [DSO150Link, of.DSO150],
    [FNIRSI1013DLink, of.FNIRSI1013D], [FNIRSI2C23TLink, of.FNIRSI2C23T], [FNIRSI2C53TLink, of.FNIRSI2C53T],
    [Hantek2xx2Link, of.Hantek2xx2], [VDS3102Link, of.VDS3102],
] as const satisfies readonly (readonly [new () => { readonly id: number }, Instrument])[];

/** The constants of the instrument of a link: of a connection `port` seated, or of its id. */
export function instrumentOf(link: { readonly id: number } | number): Instrument | undefined {
    const id = typeof link === "number" ? link : link.id;
    return instruments.find(([Link]) => new Link().id === id)?.[1];
}

/** The constants by the name a data file gives in its Signature. */
export const instrumentNamed = (name: string): Instrument | undefined =>
    instruments.find(([, set]) => set.INSTRUMENT === name)?.[1];
