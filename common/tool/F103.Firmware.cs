// A new firmware for the Blue Pill over the USB of this computer ( Dfu.cs ).

namespace AdHocScope;

public sealed partial class Stm32F103
{
    bool FirmwareCommand(IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        Dfu.Here(gateway);
        // its link has no request for the boot loader: the board is asked over USB
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        var confirmed = values.ContainsKey("confirm");
        var taken = Dfu.Command(Dfu.Of("f103"), words, values, null);
        if (taken && confirmed) // the board started anew
        {
            Leave();
            left = true;
        }
        return taken;
    }
}
