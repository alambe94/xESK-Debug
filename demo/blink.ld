/* SPDX-License-Identifier: Apache-2.0 */
ENTRY(main)
MEMORY { RAM (rwx) : ORIGIN = 0x20000000, LENGTH = 32K }
PHDRS
{
    code PT_LOAD FLAGS(5);
    variables PT_LOAD FLAGS(6);
}
SECTIONS
{
    .text : { *(.text*) *(.rodata*) } > RAM :code
    .data : { *(.data*) } > RAM :variables
    .bss (NOLOAD) : { *(.bss*) *(COMMON) } > RAM :variables
    __stack_top = ORIGIN(RAM) + LENGTH(RAM);
    ASSERT(. <= __stack_top - 1024, "Insufficient demo stack")
}
