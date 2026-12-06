/*
 * motor.h
 *
 *  Created on: Dec 6, 2026
 *      Author: Med Dahou
 */

#ifndef MOTOR_H
#define MOTOR_H

#include <stdint.h>

void    motor_init(void);                 // démarre la PWM
void    motor_set_target(uint8_t pct);    // consigne de vitesse (0 à 100 %)
void    motor_task(void);                 // à appeler toutes les 10 ms (rampe)
void    motor_emergency_stop(void);       // coupure immédiate (défaut)
uint8_t motor_get_pct(void);              // vitesse réellement appliquée

#endif
