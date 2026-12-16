// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

// @file blink.c
// @brief LaunchPad SRAM demo entered directly by GDB without C startup.

// INCLUDES ///////////////////////////////////////////////////////////////////////
// COMPILER INCLUDES
#include <stdint.h>

// DEFINES ////////////////////////////////////////////////////////////////////////
#define REG32(address) (*(volatile uint32_t *)(address))

// GLOBAL VARIABLES ///////////////////////////////////////////////////////////////
volatile uint32_t count;
volatile uint32_t led_on;

// MODULE FUNCTIONS IMPLEMENTATION ////////////////////////////////////////////////
#if defined(MSPM0G3507)
// LP-MSPM0G3507 red LED1 on PA0 via J4, active low.
static void led_init(void)
{
    REG32(0x400A0800U) = 0x26000001U; // GPIOA PWREN
    for (volatile uint32_t wait = 0U; wait < 64U; ++wait)
    {
    }
    REG32(0x400A1290U) = 1U;    // DOUTSET
    REG32(0x40428004U) = 0x81U; // PINCM1 connected to GPIOA.0
    REG32(0x400A12D0U) = 1U;    // DOESET
}

static void led_write(uint32_t on)
{
    REG32(on ? 0x400A12A0U : 0x400A1290U) = 1U; // DOUTCLR / DOUTSET
}
#elif defined(TM4C1294XL)
// EK-TM4C1294XL D1 on PN1, active high.
static void led_init(void)
{
    REG32(0x400FE608U) |= 1U << 12;                 // RCGCGPIO port N
    while ((REG32(0x400FEA08U) & (1U << 12)) == 0U) // PRGPIO
    {
    }
    REG32(0x40064008U) = 0U;  // masked DATA for PN1
    REG32(0x40064400U) |= 2U; // DIR
    REG32(0x4006451CU) |= 2U; // DEN
}

static void led_write(uint32_t on)
{
    REG32(0x40064008U) = on << 1;
}
#else
#error Select a supported LaunchPad
#endif

int main(void)
{
    count = 0U;
    led_on = 0U;
    led_init();
    for (;;)
    {
        ++count;
        led_on = count & 1U;
        led_write(led_on);
        // Visible delay at reset clock. Continue to the next ++count breakpoint.
        for (volatile uint32_t delay = 0U; delay < 500000U; ++delay)
        {
        }
    }
}

// EOF /////////////////////////////////////////////////////////////////////////////
