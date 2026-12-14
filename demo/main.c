// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

// @file main.c
// @brief Standalone Cortex-M4 SRAM stepping example for the xESK debug package.

// INCLUDES ///////////////////////////////////////////////////////////////////////
// COMPILER INCLUDES
#include <stdint.h>

// MODULE FUNCTIONS IMPLEMENTATION ////////////////////////////////////////////////
int main(void)
{
    volatile uint32_t count = 0U;
    for (;;)
    {
        ++count;
    }
}

// EOF /////////////////////////////////////////////////////////////////////////////
