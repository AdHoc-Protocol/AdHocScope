// USBTMC is cut ( tools/strip/strip.py ): the device no longer declares that interface, so nothing is ever received for it.
#include "openosc/scpi/tmc.hpp"

namespace openosc::scpi {
void Tmc::reset() {}
} // namespace openosc::scpi
