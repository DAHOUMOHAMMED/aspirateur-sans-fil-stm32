/*
 * current.h
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#ifndef CURRENT_H
#define CURRENT_H

#include <stdint.h>

void     current_update(uint16_t adc_raw);   // à appeler toutes les 10 ms
uint32_t current_get_ma(void);               // courant en mA
uint8_t  current_is_overcurrent(void);       // 1 = surintensité confirmée

#endif
