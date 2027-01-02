#!/usr/bin/env python3
"""Cuts SCPI, OpenOSC's own protocol with a computer, out of its sources: on the USB serial port and on USBTMC.
AdHoc does its work. What is left of SCPI is one line, SYSTem:ADHoc, which hands the byte stream to a tunnel. The Wi-Fi/BLE
module stays: it passes bytes both ways, so it carries AdHoc as the USB serial port does.

    python strip.py <firmware folder>          # the root of OpenOSC: the folder with platformio.ini
    python strip.py <firmware folder> --check  # say what would be done, change nothing
    python strip.py <firmware folder> --lenient  # an older OpenOSC: cut what is there ( update.sh, for the merge base )

It works on upstream OpenOSC and on the tree with AdHoc added. Nothing is changed unless every place is found: when
upstream moved or renamed one, the script names it and stops. A tree that is already cut is left alone.
"""
import re
import shutil
import sys
from pathlib import Path

OVERLAY = Path(__file__).resolve().parent / "files"
MARK = "STRIPPED.md"

# Whole files and folders. A pattern must match something, or upstream has changed.
DELETE = [
    "src/scpi/*.cpp",                        # the SCPI engine and its command handlers
    "tools/remote_relay",                    # the server of SCPI over the internet
    "scripts/scpi_flash.py",                 # firmware upload over SCPI
    "docs/SCPI_DESKTOP.md",
    "test/test_scpi_parser",
    "test/test_usb_tmc_recovery",
]

# The methods of InstrumentBackend that only SCPI commands reached. Their declarations and definitions go, the interface's
# own defaults answer in their place, and the linker then drops what only they called.
BACKEND_HEADER = "include/openosc/application/scpi_backend.hpp"
BACKEND_SOURCES = "src/application/**/*.cpp"
METHODS = """
    menuRead menuOption menuWrite settingRead settingWrite settingKeys
    pluginStatus pluginCommand pluginId pluginField
    uploadData uploadEnd recovery recoveryInstall recoveryInstalls
    decodeReport decodeSettings configureDecode decodeExport decodeMeasure decodeRead decodeEnd decodeSave decodeSaved
    spectrumReading spectrumDistortion bodeReading frameKey
    stalls bootTimes memory meterPacket fileList
    factoryCalibration factoryRecordFormat calibrationGain calibrationZero calibrationStatus calibrationProceed calibrationSave
    coreMhz wirelessStatus wirelessSignals wirelessBuzzerStatus wirelessBuzzer
    legacyIdentity shortWindowCounter screenColumns setIdle interleaveAuto meterHold armMeterHold
""".split()


class Tree:
    """The changes are gathered first and written only when all of them were possible."""

    def __init__(self, root):
        self.root = root
        self.text = {}      # relative path -> new content
        self.gone = []      # relative paths to delete
        self.problems = []

    def read(self, path):
        if path not in self.text:
            file = self.root / path
            if not file.is_file():
                self.problems.append(f"{path}: no such file")
                return ""
            self.text[path] = file.read_bytes().decode("utf-8").replace("\r\n", "\n")
        return self.text[path]

    def replace(self, path, old, new, count=1):
        text = self.read(path)
        found = text.count(old)
        if found != count:
            self.problems.append(f"{path}: {old.strip()[:70]!r} found {found} times, {count} expected")
            return
        self.text[path] = text.replace(old, new)

    def cut_between(self, path, start, end):
        """Removes from the line that starts with `start` up to `end`, which stays."""
        text = self.read(path)
        a = text.find(start)
        b = text.find(end, a + 1) if a >= 0 else -1
        if a < 0 or b < 0:
            self.problems.append(f"{path}: the block from {start.strip()[:60]!r} to {end.strip()[:40]!r} not found")
            return
        self.text[path] = text[:a] + text[b:]


def closing_brace(text, at):
    """The index after the brace that closes the one at `at`; comments and literals are passed over."""
    depth, i, size = 0, at, len(text)
    while i < size:
        c = text[i]
        if text.startswith("//", i):
            i = text.find("\n", i)
            if i < 0:
                return -1
            continue
        if text.startswith("/*", i):
            i = text.find("*/", i) + 2
            continue
        if c == '"' or c == "'" and not (i and text[i - 1].isalnum()):  # 1'000 is a number, not a character
            i += 1
            while i < size and text[i] != c:
                i += 2 if text[i] == "\\" else 1
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if not depth:
                return i + 1
        i += 1
    return -1


def cut_function(text, head):
    """Removes every definition whose first line matches `head`, with the comment lines right above it."""
    cut = 0
    while True:
        match = re.search(head, text, re.MULTILINE)
        if not match:
            return text, cut
        start = match.start()
        open_brace = text.find("{", match.end())
        end = closing_brace(text, open_brace) if open_brace >= 0 else -1
        if end < 0:
            raise ValueError(f"the body after {match.group(0)!r} does not close")
        lines = text[:start].split("\n")[:-1]
        while lines and lines[-1].startswith("//"):
            start -= len(lines.pop()) + 1
        if text.startswith("\n", end):
            end += 1
        text = text[:start] + text[end:]
        cut += 1


def cut_methods(tree):
    header = tree.read(BACKEND_HEADER)
    sources = sorted(path for path in (p.relative_to(tree.root).as_posix() for p in tree.root.glob(BACKEND_SOURCES))
                     if path not in tree.gone)
    for name in METHODS:
        header, declared = re.subn(rf"^[ \t]+[^\n(]*\b{name}\([^\n]*\boverride\b[^\n]*\n", "", header, flags=re.MULTILINE)
        for path in sources:
            tree.text[path], _ = cut_function(tree.read(path), rf"^[^\s/#][^\n;]*\bInstrumentBackend::{name}\(")
        if not declared:  # A method defined in the header itself needs no more than this.
            tree.problems.append(f"InstrumentBackend::{name}: not found in {BACKEND_HEADER}")
    tree.text[BACKEND_HEADER] = header


def descriptor(tree, path, name):
    """Takes the USBTMC interface out of a USB configuration descriptor and renumbers the interfaces after it."""
    text = tree.read(path)
    match = re.search(rf"\b{name}\[\][^=\n]*= \{{(.*?)\n\}};", text, re.DOTALL)
    if not match:
        tree.problems.append(f"{path}: the array {name} not found")
        return
    data = [int(v, 0) for v in re.findall(r"0x[0-9a-fA-F]+|\d+", re.sub(r"//[^\n]*", "", match.group(1)))]
    parts, at = [], 0
    while at < len(data) and data[at]:
        parts.append(data[at:at + data[at]])
        at += data[at]
    kept, dropping = [], False
    for part in parts:
        if part[1] in (4, 11):
            dropping = part[1] == 4 and part[5:7] == [0xFE, 3]
        if not dropping:
            kept.append(part)
    if len(kept) == len(parts) or at != len(data) or data[2] != len(data):
        tree.problems.append(f"{path}: {name} is not the descriptor with a USBTMC interface this script knows")
        return
    number = {old: new for new, old in enumerate(sorted({p[2] for p in kept if p[1] == 4}))}
    for part in kept:
        if part[1] == 4:
            part[2] = number[part[2]]
        elif part[1] == 11:
            part[2] = number[part[2]]
        elif part[1] == 0x24 and part[2] == 1:    # CDC call management: the data interface
            part[4] = number[part[4]]
        elif part[1] == 0x24 and part[2] == 6:    # CDC union: the control and the data interface
            part[3:] = [number[i] for i in part[3:]]
    size = sum(map(len, kept))
    kept[0][2], kept[0][4] = size, len(number)
    body = ",\n".join("    " + ",".join(f"0x{v:02x}" if v > 9 else str(v) for v in part) for part in kept)
    text = text[:match.start(1)] + "\n" + body + text[match.end(1):]
    text, n = re.subn(rf"static_assert\(sizeof {name} == \d+\);", f"static_assert(sizeof {name} == {size});", text)
    if n != 1:
        tree.problems.append(f"{path}: the size check of {name} not found")
    tree.text[path] = text


def usb(tree):
    stm = "src/usb/instrument/class.cpp"
    descriptor(tree, stm, "configuration")
    tree.replace(stm, "r->wIndex < 3", "r->wIndex < 2", 2)
    tree.replace(stm, "            if (r->wIndex == 0) tmcRecovery.cancel(); // USBTMC Table 17.\n", "")
    tree.replace(stm, "if (r->wIndex == 1 && (r->bmRequest & 31)", "if (r->wIndex == 0 && (r->bmRequest & 31)")
    tree.cut_between(stm, "    // USBTMC (interface 0", "    return fail();\n}\nuint8_t dataIn")

    gd = "src/gd32h737/usb/instrument_class.cpp"
    descriptor(tree, gd, "configuration_")
    tree.replace(gd, "r.index < 3", "r.index < 2", 2)
    tree.replace(gd, "            if (r.index == 0) tmcRecovery.cancel(); // USBTMC Table 17.\n", "")
    tree.replace(gd, "if (r.index == 1 && (r.requestType & 31) == 1)", "if (r.index == 0 && (r.requestType & 31) == 1)")
    tree.cut_between(gd, "    // USBTMC (interface 0", "    return Reply::stall();\n}\n\nvoid InstrumentFunction::dataIn")

    for path in ("src/usb/instrument/descriptors.cpp", gd):
        tree.replace(path, '"USBTMC + SCPI serial"', '"AdHoc serial"')
        tree.replace(path, '"SCPI"', '"AdHoc"')


def others(tree):
    tree.replace("platformio.ini", "    +<scpi/parser.cpp>\n", "")
    tree.replace("platformio.ini", "    +<scpi/header.cpp>\n", "")
    test = "test/test_probe_type_exports/test_probe_type_exports.cpp"
    tree.replace(test, '#include "openosc/scpi/header.hpp"\n', "")
    text, n = cut_function(tree.read(test), r"^void test_scpi_reads_amperes\(")
    tree.text[test] = text
    if not n:
        tree.problems.append(f"{test}: test_scpi_reads_amperes not found")
    text, n = re.subn(r"[ \t]*RUN_TEST\(test_scpi_reads_amperes\);[ \t]*\n?", "", tree.text[test])
    tree.text[test] = text
    if n != 1:
        tree.problems.append(f"{test}: its RUN_TEST not found")


NOTE = ("> **In this tree SCPI and USBTMC are cut** by `tools/strip/strip.py`: the instrument talks to the computer with\n"
        "> the AdHoc protocol. What this document says about SCPI does not hold here.\n\n")


def note(tree):
    text = tree.read("README.md")
    if not text.startswith(NOTE):
        tree.text["README.md"] = NOTE + text


def main():
    args = [a for a in sys.argv[1:] if a not in ("--check", "--lenient")]
    check = "--check" in sys.argv
    lenient = "--lenient" in sys.argv
    if len(args) != 1 or not (Path(args[0]) / "platformio.ini").is_file():
        sys.exit(__doc__)
    root = Path(args[0]).resolve()
    if (root / MARK).exists():
        print(f"{root}: already cut ( {MARK} ), nothing to do")
        return
    tree = Tree(root)
    overlay = {p.relative_to(OVERLAY).as_posix(): p for p in OVERLAY.rglob("*") if p.is_file()}
    for pattern in DELETE:
        found = sorted(root.glob(pattern))
        if not found:
            tree.problems.append(f"{pattern}: nothing to delete there")
        tree.gone += [p.relative_to(root).as_posix() for p in found]
    cut_methods(tree)
    usb(tree)
    others(tree)
    note(tree)
    if tree.problems:
        list_ = "\n  ".join(tree.problems)
        if not lenient:
            sys.exit("nothing was changed, upstream differs from what the script knows:\n  " + list_)
        print("not there, passed over:\n  " + list_, file=sys.stderr)

    # The line ends of the tree stay: CRLF in a checkout on Windows.
    crlf = b"\r\n" in (root / "platformio.ini").read_bytes()

    def write(path, text):
        file = root / path
        ends = b"\r\n" in file.read_bytes() if file.is_file() else crlf
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes((text.replace("\n", "\r\n") if ends else text).encode("utf-8"))

    changed = [p for p, t in tree.text.items()
               if p not in overlay and (root / p).is_file() and t != (root / p).read_bytes().decode("utf-8").replace("\r\n", "\n")]
    if not check:
        for path in tree.gone:
            target = root / path
            if path in overlay:
                continue
            shutil.rmtree(target) if target.is_dir() else target.unlink()
        for path in changed:
            write(path, tree.text[path])
        for path, source in overlay.items():
            write(path, source.read_bytes().decode("utf-8").replace("\r\n", "\n"))
        write(MARK, "SCPI ( USB serial, USBTMC ) of OpenOSC is cut out of this tree by `tools/strip/strip.py`. The serial\n"
                    "port and the Wi-Fi/BLE module know one line of it, `SYSTem:ADHoc`. The documents of OpenOSC in this\n"
                    "folder still describe what was cut.\n")
    for path in tree.gone:
        if path not in overlay:
            print("delete ", path)
    for path in sorted(changed):
        print("edit   ", path)
    for path in sorted(overlay):
        print("replace" if (root / path).is_file() else "add    ", path)


if __name__ == "__main__":
    main()
