// Every instrument the screen serves: a driver for each link of ViewerPort, see ../device.ts.

import type { Driver } from "../device.ts";
import { driver as g4 } from "./g4/index.ts";
import { driver as f103 } from "./f103.ts";
import { driver as dso150 } from "./dso150.ts";
import { driver as dso510 } from "./dso510.ts";
import { driver as dsotc3 } from "./dsotc3.ts";
import { driver as dso5012h } from "./dso5012h.ts";
import { driver as f2c23t } from "./f2c23t.ts";
import { driver as f2c53t } from "./f2c53t.ts";
import { driver as hantek } from "./hantek.ts";
import { driver as zt703s } from "./zt703s.ts";
import { driver as f1013d } from "./f1013d.ts";
import { driver as vds3102 } from "./vds3102.ts";

export const drivers: readonly Driver[] = [g4, f103, zt703s, dso5012h, dso510, dsotc3, dso150, f1013d, f2c23t, f2c53t, hantek, vds3102];
