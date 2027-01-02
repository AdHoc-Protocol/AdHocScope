// PPM (P6, 8 bit) screens of the emulator -> PNG.   node png.ts IN_DIR OUT_DIR
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { crc32, deflateSync } from 'node:zlib';

function chunk( type: string, data: Buffer ): Buffer {
    const out = Buffer.alloc( 12 + data.length );
    out.writeUInt32BE( data.length, 0 );
    out.write( type, 4, 'latin1' );
    data.copy( out, 8 );
    out.writeUInt32BE( crc32( out.subarray( 4, 8 + data.length ) ), 8 + data.length );
    return out;
}

function png( ppm: Buffer ): Buffer {
    const head = /^P6\s+(\d+)\s+(\d+)\s+255\s/.exec( ppm.subarray( 0, 64 ).toString( 'latin1' ) );
    if( !head ) throw new Error( 'not a P6 file with 8 bit samples' );
    const [ width, height, row ] = [ +head[1], +head[2], +head[1] * 3 ];
    const raw = Buffer.alloc( ( row + 1 ) * height ); // filter byte 0 before every row
    for( let y = 0; y < height; y++ )
        ppm.copy( raw, y * ( row + 1 ) + 1, head[0].length + y * row, head[0].length + ( y + 1 ) * row );

    const ihdr = Buffer.alloc( 13 );
    ihdr.writeUInt32BE( width, 0 );
    ihdr.writeUInt32BE( height, 4 );
    ihdr.set( [ 8, 2 ], 8 ); // 8 bit RGB
    return Buffer.concat( [ Buffer.from( [ 137, 80, 78, 71, 13, 10, 26, 10 ] ),
                            chunk( 'IHDR', ihdr ), chunk( 'IDAT', deflateSync( raw, { level: 9 } ) ), chunk( 'IEND', Buffer.alloc( 0 ) ) ] );
}

const [ from, to ] = process.argv.slice( 2 );
if( !from || !to ) throw new Error( 'usage: node png.ts IN_DIR OUT_DIR' );
mkdirSync( to, { recursive: true } );
for( const name of readdirSync( from ).filter( f => f.endsWith( '.ppm' ) ).sort() ) {
    writeFileSync( join( to, name.slice( 0, -4 ) + '.png' ), png( readFileSync( join( from, name ) ) ) );
    console.log( '->', name.slice( 0, -4 ) + '.png' );
}
