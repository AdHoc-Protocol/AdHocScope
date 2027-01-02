// Menus and settings over SCPI (GitHub #333): the engine's requests to the controller (remote/menus.cpp,
// remote/settings.cpp).
#include "openosc/application/scpi_backend.hpp"
#include "openosc/application/controller.hpp"
#include "openosc/application/menu_rows.hpp"
#include "openosc/platform/board.hpp"

namespace openosc {
int16_t InstrumentBackend::menuAction(scpi::Menu menu, const char *name, bool &capture) {
    MenuRequest request; request.op = MenuRequest::Op::Write;
    capture = false; request.writer = this; request.capture = &capture;
    return application_.remoteAction(menu, name, request, Board::milliseconds());
}
} // namespace openosc
