"""Adds the tap of the wire ( Receiver.wireTap ) to the C# runtime of AdHoc, in every copy of AdHoc.cs given.

The gateway reads the packs that pass it with this tap, and the runtime the generator gives does not have it yet. Once
it does, this file and its call in apps.sh go."""
import io
import re
import sys


def once(text, old, new):
    n = text.count(old)
    if n != 1:
        raise SystemExit(f"expected once, found {n}: {old[:90]!r}")
    return text.replace(old, new)


def patch(path):
    raw = io.open(path, encoding="utf-8-sig", newline="").read()
    if "wireTap" in raw:
        print("has the tap already", path)
        return
    bom = io.open(path, "rb").read(3) == b"\xef\xbb\xbf"
    crlf = "\r\n" in raw
    s = raw.replace("\r\n", "\n")

    # ------------------------------------------------- BytesCopy = a tap + a pack that can be broadcast
    start = s.index("            ///<summary>\n            ///Defines an interface for intercepting raw bytes")
    end = s.index("                ///<summary>\n                ///A high-performance buffer manager that implements <see cref=\"BytesCopy\"/>")
    old = s[start:end]
    members = old[old.index("                ///<summary>\n                ///Called when the <see cref=\"Receiver.Write\"/>"):]
    head = old[:old.index("            public interface BytesCopy : Transmitter.Broadcastable{")]

    tap = (
        "            ///<summary>\n"
        "            ///What takes the raw bytes of packs as a <see cref=\"Receiver\"/> reads them, in as many pieces as the writes\n"
        "            ///bring them: <see cref=\"pass\"/> for a part of a pack a write ends in the middle of, <see cref=\"last\"/> for its\n"
        "            ///end, <see cref=\"fail\"/> when the pack in progress is dropped. A pack that is whole in one write is one call of\n"
        "            ///<see cref=\"last\"/>. The bytes are borrowed: they are gone when the call returns.\n"
        "            ///<para>Two places take one: <see cref=\"Receiver.bytesCopy\"/>, for the body of the pack being received, and\n"
        "            ///<see cref=\"Receiver.wireTap\"/>, for every pack as it is on the wire.</para>\n"
        "            ///</summary>\n"
        "            public interface BytesTap{\n"
        + members.rstrip()
        + "\n            }\n\n"
    )
    s = s[:start] + tap + head + "            public interface BytesCopy : BytesTap, Transmitter.Broadcastable{\n" + s[end:]

    # ------------------------------------------------- the fields of the tap
    s = once(s,
             "            public int bytesCopyOffset;\n\n",
             "            public int bytesCopyOffset;\n\n"
             "            ///<summary>\n"
             "            ///The tap of the wire: every pack whole, as it came - the pack id, the transport headers and the body - for one\n"
             "            ///that forwards or stores packs without serializing them again. Unlike <see cref=\"bytesCopy\"/> it is set once and\n"
             "            ///stays, needs no id written back and loses no header. <see cref=\"wireId\"/> is the id of the pack whose bytes it\n"
             "            ///is given ( not yet, while a write ends within the id itself ). The packs of a nested chain are not taken: their\n"
             "            ///bytes are decoded ones, not those of the wire.\n"
             "            ///</summary>\n"
             "            public BytesTap? wireTap;\n\n"
             "            ///<summary>The id of the pack being received.</summary>\n"
             "            public int wireId;\n\n"
             "            int wireStart; //where the bytes of that pack begin in the buffer being written\n\n")

    # everything below is of the Receiver: the Transmitter has a reset() and a capture of its own
    cut = s.index("        public abstract class Transmitter : Base_.Transmitter")
    s, transmitter = s[:cut], s[cut:]

    # ------------------------------------------------- Write
    s = once(s,
             "                if( top && 0 <= bytesCopyOffset ) //a nested chain writes its decoded bytes: not the wire, the capture is not of them\n"
             "                    bytesCopyOffset = src_byte;\n",
             "                if( top && 0 <= bytesCopyOffset ) //a nested chain writes its decoded bytes: not the wire, the capture is not of them\n"
             "                    bytesCopyOffset = src_byte;\n"
             "                if( top )\n"
             "                    wireStart = src_byte; //a pack in progress goes on here; a new one moves it\n")

    s = once(s,
             "                                if( bytes_left == id_bytes )\n"
             "                                    packClear = inClear; //a new pack: the kind of the record its id begins in\n",
             "                                if( bytes_left == id_bytes )\n"
             "                                {\n"
             "                                    packClear = inClear; //a new pack: the kind of the record its id begins in\n"
             "                                    if( top )\n"
             "                                        wireStart = byte_;\n"
             "                                }\n")

    s = once(s,
             "                                bytesCopyOffset = byte_;         //the pack id is consumed: the capture starts here, unless _OnReceiving defers it\n",
             "                                wireId          = (int)u4;\n"
             "                                bytesCopyOffset = byte_;         //the pack id is consumed: the capture starts here, unless _OnReceiving defers it\n")

    # a streamed pack: what this write consumed of it goes to the tap before the write returns
    s = once(s,
             "                                if( level == streaming_level )\n"
             "                                    return exit(top, int.MinValue); //streamed body complete\n",
             "                                if( level == streaming_level )\n"
             "                                {\n"
             "                                    tapPart(top);\n"
             "                                    return exit(top, int.MinValue); //streamed body complete\n"
             "                                }\n")

    s = once(s,
             "                    dispatched:\n"
             "                    if( bytesCopy != null )\n"
             "                        if( 0 <= bytesCopyOffset )\n",
             "                    dispatched:\n"
             "                    if( top && wireTap != null )\n"
             "                    {\n"
             "                        wireTap.last(this, wireStart, byte_ - wireStart);\n"
             "                        wireStart = byte_;\n"
             "                    }\n\n"
             "                    if( bytesCopy != null )\n"
             "                        if( 0 <= bytesCopyOffset )\n")

    s = once(s,
             "                    bytesCopy.pass(this, bytesCopyOffset, byte_ - bytesCopyOffset);\n"
             "                buffer = null;\n\n"
             "                return exit(top, byte_ - entry);\n"
             "            }\n",
             "                    bytesCopy.pass(this, bytesCopyOffset, byte_ - bytesCopyOffset);\n"
             "                tapPart(top);\n"
             "                buffer = null;\n\n"
             "                return exit(top, byte_ - entry);\n"
             "            }\n\n"
             "            //what the write consumed of a pack it does not end\n"
             "            void tapPart(bool top)\n"
             "            {\n"
             "                if( !top || wireTap == null || byte_ <= wireStart )\n"
             "                    return;\n"
             "                wireTap.pass(this, wireStart, byte_ - wireStart);\n"
             "                wireStart = byte_;\n"
             "            }\n")

    # ------------------------------------------------- the pack in progress is dropped
    s = once(s,
             "            protected virtual void reset()\n"
             "            {\n"
             "                release_unstaged();\n"
             "                if( at < 0 )\n",
             "            protected virtual void reset()\n"
             "            {\n"
             "                release_unstaged();\n"
             "                wireTap?.fail(this); //also a pack id read in part, before the first slot\n"
             "                if( at < 0 )\n")

    s += transmitter

    if crlf:
        s = s.replace("\n", "\r\n")
    io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="").write(s)
    print("patched", path)


for p in sys.argv[1:]:
    patch(p)
