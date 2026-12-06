/*
 * battery.c
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#include "battery.h"

/* --- Simulation : le potentiomètre représente le pack 6S --- */
#define ADC_MAX            4095u
#define VBAT_SIM_MIN_MV    16000u   // potentiomètre à 0   -> 16,0 V
#define VBAT_SIM_MAX_MV    26000u   // potentiomètre à fond -> 26,0 V

/* --- Seuils (pack 6S Li-ion) --- */
#define LOW_ENTER_MV       19200u   // 3,2 V/cellule : entrée en "faible"
#define LOW_EXIT_MV        19800u   // hystérésis : sortie seulement au-dessus de 19,8 V
#define EMPTY_ENTER_MV     18000u   // 3,0 V/cellule : batterie vide
#define EMPTY_EXIT_MV      21000u   // sortie de "vide" seulement après une vraie recharge

/* --- Temporisation et filtre --- */
#define CONFIRM_TICKS      200u     // 200 x 10 ms = 2 s
#define FILTER_N           16u      // moyenne sur 16 mesures

static uint16_t    samples[FILTER_N];
static uint8_t     idx = 0;
static uint32_t    sum = 0;
static uint8_t     first_sample = 1;
static uint32_t    vbat_mv = 0;
static bat_state_t state = BAT_OK;
static uint16_t    confirm_cnt = 0;

/* Conversion ADC -> tension batterie simulée (mV) */
static uint32_t raw_to_mv(uint16_t raw)
{
    return VBAT_SIM_MIN_MV + (uint32_t)raw * (VBAT_SIM_MAX_MV - VBAT_SIM_MIN_MV) / ADC_MAX;
}

/* Moyenne glissante sur FILTER_N mesures */
static uint16_t filter(uint16_t raw)
{
    if (first_sample)                       // 1re mesure : on remplit tout le buffer
    {                                       // sinon la moyenne démarrerait à 0
        for (uint8_t i = 0; i < FILTER_N; i++) samples[i] = raw;
        sum = (uint32_t)raw * FILTER_N;
        first_sample = 0;
    }
    sum -= samples[idx];                    // on retire la plus ancienne
    samples[idx] = raw;                     // on la remplace par la nouvelle
    sum += raw;
    idx = (idx + 1) % FILTER_N;             // buffer circulaire
    return (uint16_t)(sum / FILTER_N);
}

/* Hystérésis : l'état visé dépend de l'état actuel */
static bat_state_t target_state(uint32_t mv, bat_state_t current)
{
    switch (current)
    {
    case BAT_OK:
        if (mv < EMPTY_ENTER_MV) return BAT_EMPTY;
        if (mv < LOW_ENTER_MV)   return BAT_LOW;
        return BAT_OK;

    case BAT_LOW:
        if (mv < EMPTY_ENTER_MV) return BAT_EMPTY;
        if (mv > LOW_EXIT_MV)    return BAT_OK;
        return BAT_LOW;

    case BAT_EMPTY:
        if (mv > EMPTY_EXIT_MV)  return BAT_OK;
        return BAT_EMPTY;
    }
    return current;
}

void battery_update(uint16_t adc_raw)
{
    vbat_mv = raw_to_mv(filter(adc_raw));

    bat_state_t target = target_state(vbat_mv, state);

    /* Temporisation : le changement doit durer 2 s pour être validé */
    if (target != state)
    {
        confirm_cnt++;
        if (confirm_cnt >= CONFIRM_TICKS)
        {
            state = target;
            confirm_cnt = 0;
        }
    }
    else
    {
        confirm_cnt = 0;                    // condition disparue : on repart à zéro
    }
}

uint32_t    battery_get_mv(void)    { return vbat_mv; }
bat_state_t battery_get_state(void) { return state; }

const char *battery_state_name(bat_state_t s)
{
    switch (s)
    {
    case BAT_OK:    return "OK";
    case BAT_LOW:   return "LOW";
    case BAT_EMPTY: return "EMPTY";
    }
    return "?";
}


