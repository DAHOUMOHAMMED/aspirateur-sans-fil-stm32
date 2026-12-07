/*
 * app.c
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#include "app.h"
#include "main.h"
#include "battery.h"
#include "motor.h"
#include "current.h"

#define ECO_PCT          60u
#define BOOST_PCT        100u
#define LOW_BAT_PCT      30u
#define DEBOUNCE_TICKS   3u     // 3 x 10 ms = 30 ms

/* ---- Un bouton = sa broche + son état d'anti-rebond ---- */
typedef struct
{
    GPIO_TypeDef *port;
    uint16_t      pin;
    uint8_t       stable;      // dernier état validé (1 = relâché, pull-up)
    uint8_t       count;       // nombre de lectures différentes consécutives
} button_t;

static button_t btn_trigger = { TRIGGER_GPIO_Port, TRIGGER_Pin, 1, 0 };
static button_t btn_mode    = { MODE_GPIO_Port,    MODE_Pin,    1, 0 };

static app_state_t state = ST_OFF;

/* Anti-rebond générique : renvoie 1 UNE SEULE FOIS par appui confirmé */
static uint8_t button_pressed_event(button_t *b)
{
    uint8_t raw = (uint8_t)HAL_GPIO_ReadPin(b->port, b->pin);

    if (raw != b->stable)
    {
        b->count++;
        if (b->count >= DEBOUNCE_TICKS)     // différent 3 fois de suite → changement validé
        {
            b->stable = raw;
            b->count = 0;
            if (b->stable == 0) return 1;   // passage à 0 = nouvel appui
        }
    }
    else
    {
        b->count = 0;                       // c'était un rebond
    }
    return 0;
}

void app_step(void)
{
    uint8_t     trig = button_pressed_event(&btn_trigger);
    uint8_t     mode = button_pressed_event(&btn_mode);
    bat_state_t bat  = battery_get_state();

    /* Surintensité : seulement si le moteur tourne */
    uint8_t overcurrent = (motor_get_pct() > 0u) && current_is_overcurrent();

    /* ---- 1. Transitions ---- */
    switch (state)
    {
    case ST_OFF:
        if (trig && bat != BAT_EMPTY)                // on démarre toujours en Éco
            state = (bat == BAT_LOW) ? ST_LOW_BAT : ST_ECO;
        break;

    case ST_ECO:
        if (overcurrent)                    { motor_emergency_stop(); state = ST_FAULT; }
        else if (trig || bat == BAT_EMPTY)  state = ST_OFF;
        else if (bat == BAT_LOW)            state = ST_LOW_BAT;
        else if (mode)                      state = ST_BOOST;
        break;

    case ST_BOOST:
        if (overcurrent)                    { motor_emergency_stop(); state = ST_FAULT; }
        else if (trig || bat == BAT_EMPTY)  state = ST_OFF;
        else if (bat == BAT_LOW)            state = ST_LOW_BAT;   // Max interdit en batterie faible
        else if (mode)                      state = ST_ECO;
        break;

    case ST_LOW_BAT:                         // le bouton Mode est ignoré ici
        if (overcurrent)                    { motor_emergency_stop(); state = ST_FAULT; }
        else if (trig || bat == BAT_EMPTY)  state = ST_OFF;
        else if (bat == BAT_OK)             state = ST_ECO;
        break;

    case ST_FAULT:
        if (trig && !current_is_overcurrent()) state = ST_OFF;
        break;
    }

    /* ---- 2. Sorties ---- */
    switch (state)
    {
    case ST_OFF:     motor_set_target(0);           break;
    case ST_ECO:     motor_set_target(ECO_PCT);     break;
    case ST_BOOST:   motor_set_target(BOOST_PCT);   break;
    case ST_LOW_BAT: motor_set_target(LOW_BAT_PCT); break;
    case ST_FAULT:   motor_set_target(0);           break;
    }

    motor_task();
}

app_state_t app_get_state(void) { return state; }

const char *app_state_name(app_state_t s)
{
    switch (s)
    {
    case ST_OFF:     return "OFF";
    case ST_ECO:     return "ECO";
    case ST_BOOST:   return "BOOST";     // reconnu par l'interface C# comme "Max"
    case ST_LOW_BAT: return "LOW_BAT";
    case ST_FAULT:   return "FAULT";
    }
    return "?";
}
