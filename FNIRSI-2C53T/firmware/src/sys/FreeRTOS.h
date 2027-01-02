/*
 * The instrument's task kernel ( kernel.c ): preemptive priorities with turns among equals, delays, queues, a mutex
 * with priority inheritance, task notifications and software timers. It keeps the names of FreeRTOS for the part of
 * it the firmware uses, so the code of the instrument reads as before; nothing of FreeRTOS is in it.
 * task.h, queue.h, semphr.h and timers.h all come here.
 */
#ifndef KERNEL_FREERTOS_H
#define KERNEL_FREERTOS_H

#include <stddef.h>
#include <stdint.h>
#include <stdbool.h>
#include "FreeRTOSConfig.h"

typedef long          BaseType_t;
typedef unsigned long UBaseType_t;
typedef uint32_t      TickType_t;
typedef uint32_t      StackType_t;

typedef struct tcb   *TaskHandle_t;
typedef struct queue *QueueHandle_t;
typedef struct queue *SemaphoreHandle_t;
typedef struct timer *TimerHandle_t;
typedef void (*TaskFunction_t)(void *);
typedef void (*TimerCallbackFunction_t)(TimerHandle_t);

#define pdFALSE ((BaseType_t)0)
#define pdTRUE  ((BaseType_t)1)
#define pdFAIL  pdFALSE
#define pdPASS  pdTRUE
#define errQUEUE_FULL pdFALSE

#define portMAX_DELAY      ((TickType_t)0xFFFFFFFFu)
#define portTICK_PERIOD_MS ((TickType_t)(1000u / configTICK_RATE_HZ))
#define pdMS_TO_TICKS(ms)  ((TickType_t)(((uint64_t)(ms) * configTICK_RATE_HZ) / 1000u))

void *pvPortMalloc(size_t n);                   /* one heap of configTOTAL_HEAP_SIZE, shared with malloc */
void  vPortFree(void *p);
size_t xPortGetFreeHeapSize(void);
size_t xPortGetMinimumEverFreeHeapSize(void);

/* ─── tasks ─── */

#define taskSCHEDULER_SUSPENDED   ((BaseType_t)0)
#define taskSCHEDULER_NOT_STARTED ((BaseType_t)1)
#define taskSCHEDULER_RUNNING     ((BaseType_t)2)

BaseType_t xTaskCreate(TaskFunction_t code, const char *name, uint16_t stack_words, void *param,
                       UBaseType_t priority, TaskHandle_t *out);
void vTaskStartScheduler(void) __attribute__((noreturn));
void vTaskDelay(TickType_t ticks);
TickType_t xTaskGetTickCount(void);
#define xTaskGetTickCountFromISR() xTaskGetTickCount()
void vTaskSuspend(TaskHandle_t task);
void vTaskResume(TaskHandle_t task);
void vTaskSuspendAll(void);
BaseType_t xTaskResumeAll(void);
BaseType_t xTaskGetSchedulerState(void);
TaskHandle_t xTaskGetCurrentTaskHandle(void);
UBaseType_t uxTaskGetStackHighWaterMark(TaskHandle_t task);
BaseType_t xTaskNotifyGive(TaskHandle_t task);
uint32_t ulTaskNotifyTake(BaseType_t clear, TickType_t ticks);

void vPortEnterCritical(void);
void vPortExitCritical(void);
void vPortDisableInterrupts(void);
void vPortYield(void);
void vPortYieldFromISR(BaseType_t woken);

#define taskENTER_CRITICAL()      vPortEnterCritical()
#define taskEXIT_CRITICAL()       vPortExitCritical()
#define taskDISABLE_INTERRUPTS()  vPortDisableInterrupts()
#define taskYIELD()               vPortYield()
#define portYIELD_FROM_ISR(woken) vPortYieldFromISR(woken)

/* ─── queues and the mutex ─── */

QueueHandle_t xQueueCreate(UBaseType_t length, UBaseType_t item_size);
BaseType_t xQueueSend(QueueHandle_t q, const void *item, TickType_t ticks);
BaseType_t xQueueSendFromISR(QueueHandle_t q, const void *item, BaseType_t *woken);
BaseType_t xQueueReceive(QueueHandle_t q, void *item, TickType_t ticks);
BaseType_t xQueueReset(QueueHandle_t q);
SemaphoreHandle_t xSemaphoreCreateMutex(void);
BaseType_t xSemaphoreTake(SemaphoreHandle_t m, TickType_t ticks);
BaseType_t xSemaphoreGive(SemaphoreHandle_t m);

/* ─── software timers: their callbacks run in a task of their own, at the highest priority ─── */

TimerHandle_t xTimerCreate(const char *name, TickType_t period, UBaseType_t reload, void *id,
                           TimerCallbackFunction_t callback);
BaseType_t xTimerStart(TimerHandle_t timer, TickType_t ticks);

#endif /* KERNEL_FREERTOS_H */
