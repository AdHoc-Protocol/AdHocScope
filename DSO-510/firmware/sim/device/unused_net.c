/* What the sockets code of the AdHoc library and of the generator names and the virtual instrument never calls: the
   firmware moves the bytes of the W5500 itself ( app/net.c ) - neither the generated port ViewerPort nor the handle of a
   WebSocket connection. The chip's linker drops what names them; the PC's asks for them all the same. */
#include <stdlib.h>
#include "network/mux.h"
#include "network/TCP/external_connection.h"
#include "gen/DSO510Link/ConnectionTCP.h"

adhoc·network·mux·MuxPick *adhoc·network·mux·MuxPick·new(
    adhoc·network·TCP·ConnectionFactory *(*call)(void *ctx, uint8_t uid), void *ctx, void (*destroy)(void *ctx)) {
    (void)call; (void)ctx; (void)destroy;
    abort();
}

gen·DSO510Link·Connection *gen·DSO510Link·Connection·seat(adhoc·network·TCP·external_connection·ExternalConnection *ext,
                                            adhoc·BytesDst *out_sink, adhoc·BytesSrc *out_source) {
    (void)ext; (void)out_sink; (void)out_source;
    abort();
}

void adhoc·network·TCP·external_connection·ExternalConnection·drop(
    adhoc·network·TCP·external_connection·ExternalConnection *self) { (void)self; abort(); }

adhoc·network·TCP·external_connection·ExternalConnection *adhoc·network·TCP·external_connection·ExternalConnection·retain(
    adhoc·network·TCP·external_connection·ExternalConnection *self) { (void)self; abort(); }

void adhoc·network·TCP·external_connection·ExternalConnection·wake_transmit(
    adhoc·network·TCP·external_connection·ExternalConnection *self) { (void)self; abort(); }

void adhoc·network·TCP·external_connection·ExternalConnection·close(
    adhoc·network·TCP·external_connection·ExternalConnection *self) { (void)self; abort(); }
