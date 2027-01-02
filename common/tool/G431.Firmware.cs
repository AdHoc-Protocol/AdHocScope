// A new firmware for the STM32G431 or STM32G474 over the USB of this computer ( Dfu.cs ).

namespace AdHocScope;

public abstract partial class Stm32G4
{
    bool FirmwareCommand(IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        Dfu.Here(gateway);
        // where the board is held by the gateway, the request for the boot loader goes over the link, as `boot` sends it
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        var confirmed = values.ContainsKey("confirm");
        var taken = Dfu.Command(Dfu.Of(Chip.Board), words, values, Bootloader);
        if (taken && confirmed) // the board started anew
        {
            session.Disconnect();
            left = true;
        }
        return taken;
    }
}
