/*
 * motor.c
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#include "motor.h"
#include "main.h"

extern TIM_HandleTypeDef htim3;   // créé dand main.c

#define RAMP_STEP_PCT  1u         // +1 % toutes les 10 ms → 0 à 60 % en 0,6 s

static uint8_t target_pct = 0;    // vitesse voulue
static uint8_t actual_pct = 0;    // vitesse appliquée

/* Écrit le rapport cyclique dans le registre CCR1 */
static void pwm_write(uint8_t pct)
{
    uint32_t arr = __HAL_TIM_GET_AUTORELOAD(&htim3);        // 4199
    uint32_t ccr = (uint32_t)pct * (arr + 1u) / 100u;       // ex : 60 % → 2520
    __HAL_TIM_SET_COMPARE(&htim3, TIM_CHANNEL_1, ccr);
}

void motor_init(void)
{
    pwm_write(0);
    HAL_TIM_PWM_Start(&htim3, TIM_CHANNEL_1);
}

void motor_set_target(uint8_t pct)
{
    if (pct > 100u) pct = 100u;
    target_pct = pct;
}

void motor_task(void)
{
    if (actual_pct < target_pct)
    {
        actual_pct += RAMP_STEP_PCT;
        if (actual_pct > target_pct) actual_pct = target_pct;
    }
    else if (actual_pct > target_pct)
    {
        actual_pct = (actual_pct > RAMP_STEP_PCT) ? actual_pct - RAMP_STEP_PCT : 0u;
        if (actual_pct < target_pct) actual_pct = target_pct;
    }
    pwm_write(actual_pct);
}

void motor_emergency_stop(void)   // pas de rampe : sécurité avant confort
{
    target_pct = 0;
    actual_pct = 0;
    pwm_write(0);
}

uint8_t motor_get_pct(void) { return actual_pct; }


