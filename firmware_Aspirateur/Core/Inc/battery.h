/*
 * battery.h
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#ifndef BATTERY_H
#define BATTERY_H

#include <stdint.h>

typedef enum
{
    BAT_OK = 0,
    BAT_LOW,
    BAT_EMPTY
} bat_state_t;

void         battery_update(uint16_t adc_raw);  // à appeler toutes les 10 ms
uint32_t     battery_get_mv(void);              // tension filtrée, en mV
bat_state_t  battery_get_state(void);           // état confirmé
const char  *battery_state_name(bat_state_t s); // texte pour l'UART

#endif
