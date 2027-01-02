/* The little of FreeRTOS the compiled firmware modules name, for the virtual instrument: one thread. */
#pragma once
#include <stdint.h>
typedef uint32_t TickType_t;
typedef void *QueueHandle_t;
typedef void *TaskHandle_t;
typedef void *SemaphoreHandle_t;
typedef long BaseType_t;
#define portTICK_PERIOD_MS 1u
#define pdMS_TO_TICKS(ms)  ((TickType_t)(ms))
#define pdTRUE  1
#define pdFALSE 0
#define taskENTER_CRITICAL() ((void)0)
#define taskEXIT_CRITICAL()  ((void)0)
#include <stddef.h>
void *pvPortMalloc(size_t n);
size_t xPortGetFreeHeapSize(void);
