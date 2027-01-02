//----------------------------------------------------------------------------------------------------------------------------------
// remote.h - the AdHoc link of the scope with its client ( common/protocol/AdHocScope.cs, link FNIRSI1013DLink ).
//
// pc_session_init and pc_poll ( pc_cmds.h ) live in remote.c. The capture code of pc_cmds.c tells it what happened
// through the three calls below.
//----------------------------------------------------------------------------------------------------------------------------------

#ifndef REMOTE_H
#define REMOTE_H

#include <stdint.h>

void remote_host_capture(void);     //the capture the client armed is done ( the session's cap )
void remote_screen_capture(void);   //a capture of the screen is done ( the session's cap )
void remote_host_aborted(void);     //the capture the client armed is given up

int  remote_screen_off(void);       //a client has the instrument: the screen is dark, nothing is drawn
int  remote_wants_captures(void);   //it subscribed to the captures: without that none is taken for the dark screen
void remote_screen_touched(void);   //a touch on the dark screen: the user's again until the client has left

#endif
