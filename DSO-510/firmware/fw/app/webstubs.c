/* The WebSocket codec of the AdHoc library ( network/TCP/web_socket.c ) names these; nothing here calls what names them.
   Its pages lie in memory, the instrument's page lies on the drive ( webfile.h ), so the codec is given none. */
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include "network/TCP/web_socket/pages.h"

void adhoc·network·TCP·web_socket·Pages·read(adhoc·network·TCP·web_socket·Codec *ws, const uint8_t *lines, size_t lines_n) {
    (void)ws; (void)lines; (void)lines_n;
}

bool adhoc·network·TCP·web_socket·Pages·answer(adhoc·network·TCP·web_socket·Codec *ws) {
    (void)ws;
    return false;
}
