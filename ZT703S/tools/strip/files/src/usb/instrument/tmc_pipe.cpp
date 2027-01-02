// USBTMC is cut ( tools/strip/strip.py ): the bulk pipe does nothing.
#include "openosc/usb/tmc_pipe.hpp"

namespace openosc::usb {
void TmcPipe::service(uint32_t, uint32_t, TmcRecovery::Port &) {}
void TmcPipe::dispatch(uint32_t, uint32_t, TmcRecovery::Port &) {}
void TmcPipe::abortBulkOut() {}
void TmcPipe::abortBulkIn() {}
void TmcPipe::clear() {}
bool TmcPipe::bulkInQueued() const { return false; }
} // namespace openosc::usb
