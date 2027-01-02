// Takes the place of the header of the same name in the generated code, which sends the file of a path: here the bytes
// come from the drive as remote.c reads them ( remote_data_src ). This folder is searched before the generated one.
#pragma once
#include <stdbool.h>
#include <stdint.h>
#include "lib/adhoc/vec.h"
#include "lib/adhoc_runtime.h"
#include "lib/adhoc/connection/transmitter/tx_chunked.h"
#include "lib/adhoc/connection/receiver/rx_chunked.h"
#include "gen/__/CaptureDataImpl.h"

typedef gen·__·CaptureDataImpl gen·FNIRSI2C23T·_allocator·CaptureData;
ADHOC_FORCE_INLINE void gen·FNIRSI2C23T·_allocator·CaptureData·init( gen·FNIRSI2C23T·_allocator·CaptureData *self ) { gen·__·CaptureDataImpl·init( self ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C23T·_allocator·CaptureData·drop( gen·FNIRSI2C23T·_allocator·CaptureData *self ) { gen·__·CaptureDataImpl·drop( self ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C23T·_allocator·CaptureData·clone( const gen·FNIRSI2C23T·_allocator·CaptureData *self, gen·FNIRSI2C23T·_allocator·CaptureData *out ) { gen·__·CaptureDataImpl·clone( self, out ); }
ADHOC_FORCE_INLINE void gen·FNIRSI2C23T·_allocator·CaptureData·move( gen·FNIRSI2C23T·_allocator·CaptureData *self, gen·FNIRSI2C23T·_allocator·CaptureData *out ) { gen·__·CaptureDataImpl·move( self, out ); }

void remote_data_src( adhoc·connection·transmitter·chunked·TxRead *out, uint64_t *len );
ADHOC_FORCE_INLINE void gen·__·CaptureData·_data_src( void *ctx, adhoc·connection·transmitter·chunked·TxRead *out_src, uint64_t *out_len ) { ( void )ctx; remote_data_src( out_src, out_len ); }
ADHOC_FORCE_INLINE bool gen·__·CaptureData·_data_exists( const gen·FNIRSI2C23T·_allocator·CaptureData *self ) { ( void )self; return true; }

ADHOC_FORCE_INLINE bool gen·FNIRSI2C23T·_allocator·CaptureData·eq( const gen·FNIRSI2C23T·_allocator·CaptureData *self, const gen·FNIRSI2C23T·_allocator·CaptureData *_pack ) { return self == _pack; }
ADHOC_FORCE_INLINE uint64_t gen·FNIRSI2C23T·_allocator·CaptureData·hash( const gen·FNIRSI2C23T·_allocator·CaptureData *self ) { ( void )self; return 0; }

#include "gen/__/CaptureData.h"
