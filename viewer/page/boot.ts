// The start of the page. The instrument first: everything else is made for it, see instruments.ts.

import "./convert-kept.ts";
import { first } from "./instruments.ts";
import "./main.ts";

document.title = `AdHocScope · ${first.profile.instrument.INSTRUMENT}`;
