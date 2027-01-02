// Packs of several links whose file fields come here: the producers of the received ones, and what the fields need.

import Viewer from "../../common/typescript/protocol/Viewer/gen/Viewer";
import { FileIn } from "./link.ts";

/** A capture file of an instrument's drive ( CaptureData ). */
export class DriveData extends Viewer.CaptureData {
    readonly file = new FileIn();
    protected override _data_() { return this.file; }
}
Viewer._Allocator.DEFAULT.new_CaptureData = () => new DriveData();
