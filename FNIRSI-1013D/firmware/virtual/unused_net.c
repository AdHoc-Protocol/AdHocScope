//What the sockets code of the AdHoc library names and the virtual instrument never calls: its link is the port of
//virt_hal.c. The instrument's linker drops the reference with the unused function; the computer's asks for it anyway.
#include <stdlib.h>
#include "network/TCP/external_connection.h"

void adhoc·network·TCP·external_connection·keyring_doors(const adhoc·Keyring·Doors *doors) { (void)doors; abort(); }
