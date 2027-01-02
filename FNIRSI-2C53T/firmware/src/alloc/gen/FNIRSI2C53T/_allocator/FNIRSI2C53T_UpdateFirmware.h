// Takes the place of the header of the same name in the generated code, which writes the file of a path: here a new
// firmware goes to its slot in the external flash as it arrives ( remote_image_dst ). This folder is searched before the generated one.
#pragma once
#include <stdbool.h>
#include <stdint.h>
#include "lib/adhoc/vec.h"
#include "lib/adhoc_runtime.h"
#include "lib/adhoc/connection/transmitter/tx_chunked.h"
#include "lib/adhoc/connection/receiver/rx_chunked.h"
#include "gen/__/FNIRSI2C53T_UpdateFirmwareImpl.h"

typedef gen·__·FNIRSI2C53T_UpdateFirmwareImpl gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware;
ADHOC_FORCE_INLINE void gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·init( gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self ) { gen·__·FNIRSI2C53T_UpdateFirmwareImpl·init( self ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·drop( gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self ) { gen·__·FNIRSI2C53T_UpdateFirmwareImpl·drop( self ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·clone( const gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self, gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *out ) { gen·__·FNIRSI2C53T_UpdateFirmwareImpl·clone( self, out ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·move( gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self, gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *out ) { gen·__·FNIRSI2C53T_UpdateFirmwareImpl·move( self, out ); }

adhoc·connection·receiver·chunked·Sink remote_image_dst( uint64_t len );
ADHOC_FORCE_INLINE adhoc·connection·receiver·chunked·Sink gen·__·FNIRSI2C53T_UpdateFirmware·_image_dst( void *ctx, uint64_t len ) { ( void )ctx; return remote_image_dst( len ); }

ADHOC_FORCE_INLINE bool gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·eq( const gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self, const gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *_pack ) { return self == _pack; }
ADHOC_FORCE_INLINE uint64_t gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware·hash( const gen·FNIRSI2C53T·_allocator·FNIRSI2C53T_UpdateFirmware *self ) { ( void )self; return 0; }

#include "gen/__/FNIRSI2C53T_UpdateFirmware.h"
