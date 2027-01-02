/*
 * Host test of the task kernel ( src/sys/kernel.c ): the scheduling, queues, mutex, notifications and timers, with
 * the processor replaced ( tests/kernel_host/kernel_port.h ). The Cortex-M switch itself is not tested here.
 *
 *   make test-kernel
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "FreeRTOS.h"
#include "kernel_port.h"

/* ─── the port ─── */

#ifdef _WIN32
#include <windows.h>
typedef void *fiber_t;
#else
#include <ucontext.h>
typedef ucontext_t *fiber_t;
#endif

typedef struct { void (*code)(void *); void *param; fiber_t fiber; } frame_t;
struct tcb;
extern struct tcb *volatile pxCurrentTCB;       /* its first member is the stack pointer port_frame gave */

static int masked, pending, started;
static fiber_t running_fiber;

static frame_t *frame_of(struct tcb *t) { uint32_t *sp = *(uint32_t **)t; return *(frame_t **)sp; }

static void do_switch(void)
{
    pending = 0;
    masked = 1;
    vTaskSwitchContext();
    masked = 0;
    fiber_t next = frame_of(pxCurrentTCB)->fiber;
    if (next == running_fiber) return;
#ifdef _WIN32
    running_fiber = next;
    SwitchToFiber(next);
#else
    fiber_t was = running_fiber;
    running_fiber = next;
    swapcontext(was, next);
#endif
}

uint32_t port_lock(void) { uint32_t was = (uint32_t)masked; masked = 1; return was; }
void port_unlock(uint32_t was) { masked = (int)was; if (!masked && pending && started) do_switch(); }
void port_switch(void) { pending = 1; if (!masked && started) do_switch(); }
void port_idle(void) { kernel_tick(); }         /* nothing to do: the next tick */
void port_spin_ms(uint32_t ms) { (void)ms; }

#ifdef _WIN32
static void __stdcall enter(void *p) { frame_t *f = p; f->code(f->param); }
#else
static frame_t *entering;
static void enter(void) { frame_t *f = entering; f->code(f->param); }
#endif

uint32_t *port_frame(uint32_t *top, void (*code)(void *), void *param, void (*gone)(void))
{
    (void)gone;
    frame_t *f = malloc(sizeof *f);
    f->code = code;
    f->param = param;
#ifdef _WIN32
    f->fiber = CreateFiber(1 << 16, enter, f);
#else
    f->fiber = calloc(1, sizeof(ucontext_t));
    getcontext(f->fiber);
    f->fiber->uc_stack.ss_sp = malloc(1 << 16);
    f->fiber->uc_stack.ss_size = 1 << 16;
    f->fiber->uc_link = NULL;
    makecontext(f->fiber, enter, 0);
#endif
    uint32_t *sp = top - 8;                     /* inside the task's stack, above the words that are checked */
    memcpy(sp, &f, sizeof f);
    return sp;
}

void port_start(uint32_t tick_hz)
{
    (void)tick_hz;
    started = 1;
    masked = 0;
    pending = 0;
#ifdef _WIN32
    ConvertThreadToFiber(NULL);
    running_fiber = frame_of(pxCurrentTCB)->fiber;
    SwitchToFiber(running_fiber);
#else
    static ucontext_t main_context;
    frame_t *f = frame_of(pxCurrentTCB);
    entering = f;
    running_fiber = f->fiber;
    swapcontext(&main_context, f->fiber);
#endif
    exit(2);
}

/* ─── what the kernel asks of the firmware ─── */

static int overflows, heap_failures;
void drawstat_task_out(void *t) { (void)t; }
void drawstat_task_in(void *t)
{
    (void)t;
#ifndef _WIN32
    entering = frame_of(pxCurrentTCB);          /* a fiber that starts now reads it */
#endif
}
void vApplicationStackOverflowHook(TaskHandle_t t, char *name) { (void)t; (void)name; overflows++; }
void vApplicationMallocFailedHook(void) { heap_failures++; }

/* ─── the tests ─── */

static int checks, failed;
#define CHECK(x) do { checks++; if (!(x)) { failed++; printf("FAILED line %d: %s\n", __LINE__, #x); } } while (0)

static char trace[64];
static int traced;
static void mark(char c) { if (traced < (int)sizeof trace - 1) trace[traced++] = c; }
static void trace_reset(void) { traced = 0; memset(trace, 0, sizeof trace); }

/* The running task computes for `n` ticks. */
static void work(int n) { while (n--) kernel_tick(); }

static QueueHandle_t q;
static SemaphoreHandle_t mutex;
static TaskHandle_t controller;
static volatile int stop;
static int spins[2];

static void sender(void *p)
{
    (void)p;
    for (uint32_t v = 1; v <= 4; v++) { xQueueSend(q, &v, portMAX_DELAY); mark('s'); }
    vTaskSuspend(NULL);
}

static void spinner(void *p)
{
    int k = (int)(intptr_t)p;
    while (!stop) { spins[k]++; work(1); }
    vTaskSuspend(NULL);
}

static void low_holder(void *p)
{
    (void)p;
    xSemaphoreTake(mutex, portMAX_DELAY);
    mark('L');
    work(5);                                    /* the high one wakes meanwhile and waits */
    mark('l');
    xSemaphoreGive(mutex);
    mark('z');
    vTaskSuspend(NULL);
}

static void medium_busy(void *p)
{
    (void)p;
    vTaskDelay(3);
    mark('M');
    vTaskSuspend(NULL);
}

static void high_taker(void *p)
{
    (void)p;
    vTaskDelay(2);
    mark('H');
    xSemaphoreTake(mutex, portMAX_DELAY);
    mark('h');
    xSemaphoreGive(mutex);
    vTaskSuspend(NULL);
}

static void notified(void *p)
{
    uint32_t *got = p;
    for (;;) { *got = ulTaskNotifyTake(pdTRUE, portMAX_DELAY); mark('n'); }
}

static void waker(void *p)                      /* lowest: posts from "an interrupt" */
{
    (void)p;
    uint32_t v = 77;
    BaseType_t woken = pdFALSE;
    xQueueSendFromISR(q, &v, &woken);
    mark(woken ? 'w' : 'x');
    vPortYieldFromISR(woken);
    mark('a');
    vTaskSuspend(NULL);
}

static void receiver(void *p)
{
    uint32_t *got = p;
    xQueueReceive(q, got, portMAX_DELAY);
    mark('r');
    vTaskSuspend(NULL);
}

static int periodic, once;
static void on_periodic(TimerHandle_t t) { (void)t; periodic++; }
static void on_once(TimerHandle_t t) { (void)t; once++; }
static TimerHandle_t t_periodic, t_once;

static void deep(void *p)
{
    (void)p;
    vTaskDelay(1);
    vTaskSuspend(NULL);
}

static void run(void *unused)                   /* priority 3 */
{
    (void)unused;
    CHECK(xTaskGetSchedulerState() == taskSCHEDULER_RUNNING);

    /* delays are exact */
    TickType_t t0 = xTaskGetTickCount();
    vTaskDelay(7);
    CHECK(xTaskGetTickCount() - t0 == 7);

    /* a receive gives up after its time */
    q = xQueueCreate(2, sizeof(uint32_t));
    uint32_t v = 0;
    t0 = xTaskGetTickCount();
    CHECK(xQueueReceive(q, &v, 5) == pdFALSE);
    CHECK(xTaskGetTickCount() - t0 == 5);
    CHECK(xQueueReceive(q, &v, 0) == pdFALSE);

    /* a full queue holds the sender; the items come in order */
    trace_reset();
    xTaskCreate(sender, "send", 256, NULL, 2, NULL);
    vTaskDelay(2);
    CHECK(strcmp(trace, "ss") == 0);
    for (uint32_t want = 1; want <= 4; want++) {
        CHECK(xQueueReceive(q, &v, 10) == pdTRUE && v == want);
        vTaskDelay(1);
    }
    CHECK(strcmp(trace, "ssss") == 0);
    v = 9;
    CHECK(xQueueSend(q, &v, 0) == pdTRUE && xQueueSend(q, &v, 0) == pdTRUE && xQueueSend(q, &v, 0) == pdFALSE);
    xQueueReset(q);
    CHECK(xQueueReceive(q, &v, 0) == pdFALSE);

    /* a post from an interrupt wakes a higher task at once */
    trace_reset();
    uint32_t got = 0;
    xTaskCreate(receiver, "recv", 256, &got, 2, NULL);
    xTaskCreate(waker, "wake", 256, NULL, 1, NULL);
    vTaskDelay(3);
    CHECK(got == 77 && strcmp(trace, "wra") == 0);

    /* equals take turns by the tick; a lower one gets nothing meanwhile */
    TaskHandle_t a, b;
    xTaskCreate(spinner, "a", 256, (void *)0, 2, &a);
    xTaskCreate(spinner, "b", 256, (void *)1, 2, &b);
    vTaskDelay(20);
    CHECK(spins[0] >= 8 && spins[1] >= 8 && abs(spins[0] - spins[1]) <= 2);
    stop = 1;
    vTaskDelay(5);

    /* the holder of the mutex runs ahead of the middle one while a higher one waits for it */
    trace_reset();
    mutex = xSemaphoreCreateMutex();
    xTaskCreate(low_holder, "low", 256, NULL, 1, NULL);
    xTaskCreate(medium_busy, "mid", 256, NULL, 2, NULL);
    xTaskCreate(high_taker, "high", 256, NULL, 4, NULL);
    vTaskDelay(20);
    CHECK(strcmp(trace, "LHlhMz") == 0);
    CHECK(xSemaphoreTake(mutex, 0) == pdTRUE && xSemaphoreTake(mutex, 3) == pdFALSE && xSemaphoreGive(mutex) == pdTRUE);

    /* notifications count up and are cleared by the take */
    trace_reset();
    uint32_t count = 0;
    TaskHandle_t n;
    xTaskCreate(notified, "note", 256, &count, 2, &n);
    vTaskDelay(2);
    vTaskSuspendAll();
    xTaskNotifyGive(n);
    xTaskNotifyGive(n);
    xTaskNotifyGive(n);
    CHECK(trace[0] == 0 && xTaskGetSchedulerState() == taskSCHEDULER_SUSPENDED);
    xTaskResumeAll();
    vTaskDelay(2);
    CHECK(count == 3 && strcmp(trace, "n") == 0);
    CHECK(ulTaskNotifyTake(pdTRUE, 4) == 0);

    /* suspend and resume */
    vTaskSuspend(n);
    xTaskNotifyGive(n);
    vTaskDelay(2);
    CHECK(strcmp(trace, "n") == 0);
    vTaskResume(n);
    vTaskDelay(2);
    CHECK(count == 1 && strcmp(trace, "nn") == 0);

    /* timers: one repeats, one fires once */
    periodic = once = 0;
    xTimerStart(t_periodic, 0);
    xTimerStart(t_once, 0);
    vTaskDelay(105);
    CHECK(periodic == 10 && once == 1);

    /* stacks and the heap */
    CHECK(uxTaskGetStackHighWaterMark(NULL) > 0 && overflows == 0);
    size_t before = xPortGetFreeHeapSize();
    void *p = pvPortMalloc(1000);
    CHECK(p && xPortGetFreeHeapSize() < before - 1000u);
    vPortFree(p);
    CHECK(xPortGetFreeHeapSize() == before && xPortGetMinimumEverFreeHeapSize() <= before - 1000u);
    CHECK(pvPortMalloc(1u << 20) == NULL && heap_failures == 1);
    TaskHandle_t d;
    CHECK(xTaskCreate(deep, "deep", 256, NULL, 4, &d) == pdPASS);
    printf("test_kernel\n%d/%d checks passed\n", checks - failed, checks);
    exit(failed ? 1 : 0);
}

int main(void)
{
    t_periodic = xTimerCreate("p", 10, pdTRUE, NULL, on_periodic);
    t_once = xTimerCreate("o", 25, pdFALSE, NULL, on_once);
    xTaskCreate(run, "run", 512, NULL, 3, &controller);
    vTaskStartScheduler();
}
