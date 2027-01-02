@echo off
rem Gets the FPGA configuration images of the instrument from OpenScope-2C23T, the firmware this one is made of,
rem and packs them for flash. Run once before building the firmware. Needs curl and a C compiler of the computer
rem ( set CC=... to choose it, clang by default ).
setlocal
cd /d "%~dp0firmware"
set upstream=https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/src
if "%CC%"=="" set CC=clang

if not exist src\fpga_bitstream.c curl -fL -o src\fpga_bitstream.c %upstream%/fpga_bitstream.c || exit /b 1
if not exist src\fpga_bitstream_hw4.c curl -fL -o src\fpga_bitstream_hw4.c %upstream%/fpga_bitstream_hw4.c || exit /b 1

if not exist build mkdir build
%CC% -O2 -DIMAGE="\"../../src/fpga_bitstream.c\"" tools\fpga\pack.c -o build\pack.exe || exit /b 1
build\pack.exe > src\fpga_packed_old.c || exit /b 1
%CC% -O2 -DIMAGE="\"../../src/fpga_bitstream_hw4.c\"" tools\fpga\pack.c -o build\pack.exe || exit /b 1
build\pack.exe > src\fpga_packed_hw4.c || exit /b 1
echo Done: firmware\src\fpga_packed_old.c and fpga_packed_hw4.c.
