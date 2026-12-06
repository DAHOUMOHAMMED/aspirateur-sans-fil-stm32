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
#define LOW_BAT_PCT      30u
#define DEBOUNCE_TICKS   3u     // 3 x 10 ms = 30 ms

static app_state_t state = ST_OFF;

/* Anti-rebond : renvoie 1 UNE SEULE FOIS par appui confirmé */
static uint8_t trigger_pressed_event(void)
{
    static uint8_t stable = 1;   // 1 = relâché (pull-up)
    static uint8_t count  = 0;

    uint8_t raw = (uint8_t)HAL_GPIO_ReadPin(TRIGGER_GPIO_Port, TRIGGER_Pin);

    if (raw != stable)                  // la lecture diffère de l'état stable
    {
        count++;
        if (count >= DEBOUNCE_TICKS)    // différente 3 fois de suite → changement validé
        {
            stable = raw;
            count = 0;
            if (stable == 0) return 1;  // passage à 0 = nouvel appui
        }
    }
    else
    {
        count = 0;                      // c'était un rebond : on oublie
    }
    return 0;
}

void app_step(void)
{
    uint8_t     press = trigger_pressed_event();
    bat_state_t bat   = battery_get_state();

    /* Surintensité : seulement si le moteur tourne */
    uint8_t overcurrent = (motor_get_pct() > 0u) && current_is_overcurrent();

    /* ---- 1. Transitions ---- */
    switch (state)
    {
    case ST_OFF:
        if (press && bat != BAT_EMPTY)
            state = (bat == BAT_LOW) ? ST_LOW_BAT : ST_ECO;
        break;

    case ST_ECO:
        if (overcurrent)                    // SÉCURITÉ EN PREMIER
        {
            motor_emergency_stop();         // coupure immédiate, sans rampe
            state = ST_FAULT;
        }
        else if (press || bat == BAT_EMPTY) state = ST_OFF;
        else if (bat == BAT_LOW)            state = ST_LOW_BAT;
        break;

    case ST_LOW_BAT:
        if (overcurrent)
        {
            motor_emergency_stop();
            state = ST_FAULT;
        }
        else if (press || bat == BAT_EMPTY) state = ST_OFF;
        else if (bat == BAT_OK)             state = ST_ECO;
        break;

    case ST_FAULT:
        /* Sortie seulement si l'utilisateur appuie ET que le courant est redevenu normal */
        if (press && !current_is_overcurrent()) state = ST_OFF;
        break;
    }

    /* ---- 2. Sorties ---- */
    switch (state)
    {
    case ST_OFF:     motor_set_target(0);           break;
    case ST_ECO:     motor_set_target(ECO_PCT);     break;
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
    case ST_LOW_BAT: return "LOW_BAT";
    case ST_FAULT:   return "FAULT";
    }
    return "?";
}

