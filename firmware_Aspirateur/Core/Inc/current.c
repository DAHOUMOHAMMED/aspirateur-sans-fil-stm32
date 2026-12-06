/*
 * current.c
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#include "current.h"

#define ADC_MAX            4095u
#define CURRENT_MAX_MA     30000u   // potentiomètre à fond = 30 A
#define OVERCURRENT_MA     20000u   // seuil : 20 A
#define CONFIRM_TICKS      5u       // 5 x 10 ms = 50 ms

static uint32_t current_ma  = 0;
static uint8_t  over_count  = 0;
static uint8_t  overcurrent = 0;

void current_update(uint16_t adc_raw)
{
    current_ma = (uint32_t)adc_raw * CURRENT_MAX_MA / ADC_MAX;

    if (current_ma > OVERCURRENT_MA)
    {
        if (over_count < CONFIRM_TICKS) over_count++;
        if (over_count >= CONFIRM_TICKS) overcurrent = 1;   // dépassement confirmé 50 ms
    }
    else
    {
        over_count  = 0;          // le courant est redescendu
        overcurrent = 0;
    }
}

uint32_t current_get_ma(void)         { return current_ma; }
uint8_t  current_is_overcurrent(void) { return overcurrent; }


