// USBTMC is cut ( tools/strip/strip.py ): there are no split transactions.
#include "openosc/usb/tmc_recovery.hpp"

namespace openosc::usb {
TmcRecovery tmcRecovery;
void TmcRecovery::cancel() {}
void TmcRecovery::reset(uint32_t) {}
void TmcRecovery::release(Port &) {}
} // namespace openosc::usb
