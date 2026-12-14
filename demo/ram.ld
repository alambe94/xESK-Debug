/* SPDX-License-Identifier: Apache-2.0 */
ENTRY(main)
MEMORY { RAM (rwx) : ORIGIN = 0x20000000, LENGTH = 32K }
SECTIONS
{
    .text : { *(.text*) *(.rodata*) } > RAM
    .data : { *(.data*) } > RAM
    .bss (NOLOAD) : { *(.bss*) } > RAM
    __stack_top = ORIGIN(RAM) + LENGTH(RAM);
    ASSERT(. <= __stack_top - 1024, "Insufficient demo stack")
}
