/*
 * app.h
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#ifndef APP_H
#define APP_H



typedef enum
{
    ST_OFF = 0,
    ST_ECO,
	ST_BOOST,
    ST_LOW_BAT,
	ST_FAULT
} app_state_t;

void         app_step(void);                    // à appeler toutes les 10 ms
app_state_t  app_get_state(void);
const char  *app_state_name(app_state_t s);

#endif
