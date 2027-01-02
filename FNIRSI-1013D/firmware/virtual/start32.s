# The entry point of the virtual instrument on a 64-bit Linux that has the 32-bit C library to run with ( /lib32 ) but
# not the one to build with ( no multilib: no crt1.o, no stubs-32.h ), as in the tester image. build.mjs links it only
# there; it does what glibc's i386 start.S does. NOT PART OF THE FIRMWARE.

    .section .rodata
    .align 4
    .globl _IO_stdin_used           # without it glibc takes the program for one of its oldest stdio
    .type _IO_stdin_used, @object
    .size _IO_stdin_used, 4
_IO_stdin_used:
    .long 0x20001

    .text
    .globl _start
    .type _start, @function
_start:
    xorl %ebp, %ebp
    popl %esi                       # argc
    movl %esp, %ecx                 # argv
    andl $-16, %esp
    pushl %eax                      # padding
    pushl %esp                      # stack_end
    pushl %edx                      # rtld_fini
    pushl $0                        # fini
    pushl $0                        # init
    pushl %ecx
    pushl %esi
    pushl $main
    call __libc_start_main
    hlt
    .size _start, . - _start

    .section .note.GNU-stack,"",@progbits
