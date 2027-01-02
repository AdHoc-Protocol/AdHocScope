/* Forced into the library's os_file.c: the PC's linker asks for its functions, which the chip's drops, but one of them
   is the firmware's own ( fw/app/remote.c ): the library's steps aside. */
#define adhoc·os·file·exists adhoc·os·file·exists_of_library
