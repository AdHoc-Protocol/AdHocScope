/*
 * The task kernel ( FreeRTOS.h ). A handful of tasks, so the scheduler reads the whole ring each time: the highest
 * ready priority runs, equals take turns every tick. Kernel data is guarded by BASEPRI: interrupts of priority 5 and
 * below ( numerically 5..15 ) may call the FromISR functions, those above it are never held up.
 */
#include <string.h>
#include "FreeRTOS.h"
#include "kernel_port.h"
#include "heap.h"

#define STACK_FILL 0xA5A5A5A5u

enum { READY, BLOCKED, SUSPENDED };

struct tcb {
    uint32_t   *sp;                             /* first: the switch stores it here */
    struct tcb *next;                           /* the ring of all tasks */
    uint32_t   *stack;                          /* its lowest word */
    const void *wait;                           /* what it is blocked on */
    TickType_t  wake;                           /* when to give up waiting, if timed */
    uint32_t    notified;
    uint16_t    stack_words;
    uint8_t     state, timed, priority, base_priority;
    char        name[configMAX_TASK_NAME_LEN];
};

struct queue {
    uint8_t     *items;                         /* NULL: the mutex */
    struct tcb  *owner;                         /* of the mutex */
    uint16_t     length, size, count, head;
    uint8_t      held;                          /* the mutex is taken */
};

struct timer {
    struct timer *next;
    TickType_t    period, expiry;
    TimerCallbackFunction_t callback;
    void         *id;
    uint8_t       active, reload;
};

__attribute__((used)) struct tcb *volatile pxCurrentTCB;   /* the running task: named by the switch code; drawstat watches it */
static struct tcb *ring;
static volatile TickType_t ticks;
static volatile uint8_t running, suspended, switch_due;
static uint32_t critical_depth;
static struct timer *timers;
static struct tcb *timer_task;

/* ─── Masking ───────────────────────────────────────────────────── */

void vPortEnterCritical(void) { (void)port_lock(); critical_depth++; }
/* Until the scheduler runs, what a kernel call has masked stays masked: the interrupts of the kernel's levels wait
   for the objects they post to. vTaskStartScheduler opens them. */
void vPortExitCritical(void) { if (--critical_depth == 0 && running) port_unlock(0); }
void vPortDisableInterrupts(void) { (void)port_lock(); }
void vPortYield(void) { port_switch(); }
void vPortYieldFromISR(BaseType_t woken) { if (woken && running) port_switch(); }

/* ─── Heap ──────────────────────────────────────────────────────── */

static uint64_t heap_memory[configTOTAL_HEAP_SIZE / 8u];
static uint8_t heap_ready;

/* The one way to the heap: for the kernel, the firmware and the protocol runtime ( sys/libc.c ). */
void *heap_take(size_t n)
{
    uint32_t was = port_lock();
    if (!heap_ready) { heap_init(heap_memory, sizeof(heap_memory)); heap_ready = 1; }
    void *p = heap_alloc(n);
    port_unlock(was);
    return p;
}

void heap_give(void *p)
{
    uint32_t was = port_lock();
    heap_free(p);
    port_unlock(was);
}

void *pvPortMalloc(size_t n)
{
    void *p = heap_take(n);
#if configUSE_MALLOC_FAILED_HOOK
    if (!p) { extern void vApplicationMallocFailedHook(void); vApplicationMallocFailedHook(); }
#endif
    return p;
}

void vPortFree(void *p) { heap_give(p); }
size_t xPortGetFreeHeapSize(void) { return heap_ready ? heap_unused() : sizeof(heap_memory); }
size_t xPortGetMinimumEverFreeHeapSize(void) { return heap_ready ? heap_least() : sizeof(heap_memory); }

/* ─── Tasks ─────────────────────────────────────────────────────── */

static void task_exit(void) { for (;;) vTaskSuspend(NULL); }

BaseType_t xTaskCreate(TaskFunction_t code, const char *name, uint16_t stack_words, void *param,
                       UBaseType_t priority, TaskHandle_t *out)
{
    struct tcb *t = pvPortMalloc(sizeof(*t));
    uint32_t *stack = pvPortMalloc((size_t)stack_words * sizeof(uint32_t));
    if (!t || !stack) { vPortFree(t); vPortFree(stack); return pdFAIL; }
    memset(t, 0, sizeof(*t));
    for (uint32_t i = 0; i < stack_words; i++) stack[i] = STACK_FILL;
    t->stack = stack;
    t->stack_words = stack_words;
    t->priority = t->base_priority = (uint8_t)(priority < configMAX_PRIORITIES ? priority : configMAX_PRIORITIES - 1);
    strncpy(t->name, name, sizeof(t->name) - 1);

    t->sp = port_frame(stack + stack_words, code, param, task_exit);

    vPortEnterCritical();
    if (!ring) { ring = t; t->next = t; }
    else { t->next = ring->next; ring->next = t; }
    if (running && t->priority > pxCurrentTCB->priority) port_switch();
    vPortExitCritical();
    if (out) *out = t;
    return pdPASS;
}

/* Called by the switch with interrupts masked. */
__attribute__((used)) void vTaskSwitchContext(void)
{
    struct tcb *now = pxCurrentTCB;
    if (now->sp <= now->stack || now->stack[0] != STACK_FILL || now->stack[1] != STACK_FILL) {
        extern void vApplicationStackOverflowHook(TaskHandle_t, char *);
        vApplicationStackOverflowHook(now, now->name);
    }
    if (suspended) { switch_due = 1; return; }
    struct tcb *best = NULL, *t = now;
    do {
        t = t->next;                            /* from the one after the running: equals take turns */
        if (t->state == READY && (!best || t->priority > best->priority)) best = t;
    } while (t != now);
    if (best && best != now) {                  /* the idle task is always ready */
        traceTASK_SWITCHED_OUT();
        pxCurrentTCB = best;
        traceTASK_SWITCHED_IN();
    }
}

void kernel_tick(void)
{
    if (!running) return;
    uint32_t was = port_lock();
    TickType_t now = ++ticks;
    struct tcb *t = ring;
    do {
        if (t->state == BLOCKED && t->timed && (int32_t)(now - t->wake) >= 0) t->state = READY;
        t = t->next;
    } while (t != ring);
    port_switch();
    port_unlock(was);
}

static void idle_task(void *unused)
{
    (void)unused;
    for (;;) port_idle();
}

static void timers_run(void *unused);

void vTaskStartScheduler(void)
{
    xTaskCreate(idle_task, "IDLE", configMINIMAL_STACK_SIZE, NULL, 0, NULL);
    if (timers) xTaskCreate(timers_run, "Tmr Svc", configTIMER_TASK_STACK_DEPTH, NULL, configTIMER_TASK_PRIORITY, &timer_task);
    (void)port_lock();
    struct tcb *best = ring, *t = ring;
    do { if (t->priority > best->priority) best = t; t = t->next; } while (t != ring);
    pxCurrentTCB = best;
    critical_depth = 0;
    running = 1;
    port_start(configTICK_RATE_HZ);
}

TickType_t xTaskGetTickCount(void) { return ticks; }
TaskHandle_t xTaskGetCurrentTaskHandle(void) { return pxCurrentTCB; }

BaseType_t xTaskGetSchedulerState(void)
{
    if (!running) return taskSCHEDULER_NOT_STARTED;
    return suspended ? taskSCHEDULER_SUSPENDED : taskSCHEDULER_RUNNING;
}

/* The running task stops until `n` ticks pass or `what` is signalled. Called locked; the switch happens at unlock. */
static void block(const void *what, TickType_t n)
{
    struct tcb *t = pxCurrentTCB;
    t->wait = what;
    t->timed = n != portMAX_DELAY;
    t->wake = ticks + n;
    t->state = BLOCKED;
    port_switch();
}

/* Everyone waiting for `what` looks again; true if one of them should run now. */
static BaseType_t signal(const void *what)
{
    BaseType_t higher = pdFALSE;
    struct tcb *t = ring;
    if (!t) return pdFALSE;
    do {
        if (t->state == BLOCKED && t->wait == what) {
            t->state = READY;
            t->wait = NULL;
            if (running && t->priority > pxCurrentTCB->priority) higher = pdTRUE;
        }
        t = t->next;
    } while (t != ring);
    return higher;
}

/* What is left of a wait that began at `start`; 0 - it is over. */
static TickType_t remaining(TickType_t start, TickType_t n)
{
    if (!running || !n) return 0;
    if (n == portMAX_DELAY) return n;
    TickType_t waited = ticks - start;
    return waited < n ? n - waited : 0;
}

void vTaskDelay(TickType_t n)
{
    if (!running) {                             /* before the scheduler: spin */
        port_spin_ms(n * portTICK_PERIOD_MS);
        return;
    }
    if (!n) { port_switch(); return; }
    uint32_t was = port_lock();
    block(NULL, n);
    port_unlock(was);
}

void vTaskSuspend(TaskHandle_t task)
{
    uint32_t was = port_lock();
    struct tcb *t = task ? task : pxCurrentTCB;
    t->state = SUSPENDED;
    if (running && t == pxCurrentTCB) port_switch();
    port_unlock(was);
}

void vTaskResume(TaskHandle_t task)
{
    uint32_t was = port_lock();
    if (task && task->state == SUSPENDED) {
        task->state = READY;
        if (running && task->priority > pxCurrentTCB->priority) port_switch();
    }
    port_unlock(was);
}

void vTaskSuspendAll(void)
{
    uint32_t was = port_lock();
    suspended++;
    port_unlock(was);
}

BaseType_t xTaskResumeAll(void)
{
    uint32_t was = port_lock();
    BaseType_t switched = pdFALSE;
    if (suspended && --suspended == 0 && switch_due) {
        switch_due = 0;
        port_switch();
        switched = pdTRUE;
    }
    port_unlock(was);
    return switched;
}

UBaseType_t uxTaskGetStackHighWaterMark(TaskHandle_t task)
{
    const struct tcb *t = task ? task : pxCurrentTCB;
    UBaseType_t n = 0;
    while (n < t->stack_words && t->stack[n] == STACK_FILL) n++;
    return n;
}

BaseType_t xTaskNotifyGive(TaskHandle_t task)
{
    uint32_t was = port_lock();
    task->notified++;
    if (signal(&task->notified)) port_switch();
    port_unlock(was);
    return pdPASS;
}

uint32_t ulTaskNotifyTake(BaseType_t clear, TickType_t n)
{
    TickType_t start = ticks;
    for (;;) {
        uint32_t was = port_lock();
        struct tcb *t = pxCurrentTCB;
        uint32_t have = t->notified;
        TickType_t left = have ? 0 : remaining(start, n);
        if (have) t->notified = clear ? 0 : have - 1;
        else if (left) block(&t->notified, left);
        port_unlock(was);
        if (have || !left) return have;
    }
}

/* ─── Queues and the mutex ──────────────────────────────────────── */

QueueHandle_t xQueueCreate(UBaseType_t length, UBaseType_t item_size)
{
    struct queue *q = pvPortMalloc(sizeof(*q) + (size_t)length * item_size);
    if (!q) return NULL;
    memset(q, 0, sizeof(*q));
    q->items = item_size ? (uint8_t *)(q + 1) : NULL;
    q->length = (uint16_t)length;
    q->size = (uint16_t)item_size;
    vPortEnterCritical();
    vPortExitCritical();
    return q;
}

static int put(struct queue *q, const void *item)
{
    if (q->count == q->length) return 0;
    uint32_t at = q->head + q->count;
    if (at >= q->length) at -= q->length;
    memcpy(q->items + at * q->size, item, q->size);
    q->count++;
    return 1;
}

BaseType_t xQueueSend(QueueHandle_t q, const void *item, TickType_t n)
{
    TickType_t start = ticks;
    for (;;) {
        uint32_t was = port_lock();
        int done = put(q, item);
        TickType_t left = done ? 0 : remaining(start, n);
        if (done) { if (signal(q)) port_switch(); }
        else if (left) block(q, left);
        port_unlock(was);
        if (done || !left) return done ? pdTRUE : pdFALSE;
    }
}

BaseType_t xQueueSendFromISR(QueueHandle_t q, const void *item, BaseType_t *woken)
{
    uint32_t was = port_lock();
    int done = put(q, item);
    if (done && signal(q) && woken) *woken = pdTRUE;
    port_unlock(was);
    return done ? pdTRUE : pdFALSE;
}

BaseType_t xQueueReceive(QueueHandle_t q, void *item, TickType_t n)
{
    TickType_t start = ticks;
    for (;;) {
        uint32_t was = port_lock();
        int done = q->count != 0;
        TickType_t left = done ? 0 : remaining(start, n);
        if (done) {
            memcpy(item, q->items + (size_t)q->head * q->size, q->size);
            q->head = (uint16_t)(q->head + 1u == q->length ? 0 : q->head + 1u);
            q->count--;
            if (signal(q)) port_switch();
        } else if (left) block(q, left);
        port_unlock(was);
        if (done || !left) return done ? pdTRUE : pdFALSE;
    }
}

BaseType_t xQueueReset(QueueHandle_t q)
{
    uint32_t was = port_lock();
    q->count = q->head = 0;
    if (signal(q)) port_switch();
    port_unlock(was);
    return pdPASS;
}

SemaphoreHandle_t xSemaphoreCreateMutex(void) { return xQueueCreate(1, 0); }

BaseType_t xSemaphoreTake(SemaphoreHandle_t m, TickType_t n)
{
    TickType_t start = ticks;
    for (;;) {
        uint32_t was = port_lock();
        int done = !m->held;
        TickType_t left = done ? 0 : remaining(start, n);
        if (done) {
            m->held = 1;
            m->owner = pxCurrentTCB;
        } else if (left) {
            if (m->owner && pxCurrentTCB->priority > m->owner->priority) m->owner->priority = pxCurrentTCB->priority;
            block(m, left);
        }
        port_unlock(was);
        if (done || !left) return done ? pdTRUE : pdFALSE;
    }
}

BaseType_t xSemaphoreGive(SemaphoreHandle_t m)
{
    uint32_t was = port_lock();
    BaseType_t held = m->held;
    if (held) {
        if (m->owner) m->owner->priority = m->owner->base_priority;
        m->owner = NULL;
        m->held = 0;
        if (signal(m)) port_switch();
    }
    port_unlock(was);
    return held;
}

/* ─── Software timers ───────────────────────────────────────────── */

TimerHandle_t xTimerCreate(const char *name, TickType_t period, UBaseType_t reload, void *id,
                           TimerCallbackFunction_t callback)
{
    (void)name;
    struct timer *t = pvPortMalloc(sizeof(*t));
    if (!t) return NULL;
    memset(t, 0, sizeof(*t));
    t->period = period;
    t->reload = reload != 0;
    t->id = id;
    t->callback = callback;
    t->next = timers;
    timers = t;
    return t;
}

BaseType_t xTimerStart(TimerHandle_t t, TickType_t n)
{
    (void)n;
    uint32_t was = port_lock();
    t->expiry = ticks + t->period;
    t->active = 1;
    port_unlock(was);
    if (timer_task) xTaskNotifyGive(timer_task);
    return pdPASS;
}

static void timers_run(void *unused)
{
    (void)unused;
    for (;;) {
        TickType_t sleep = portMAX_DELAY;
        for (struct timer *t = timers; t; t = t->next) {
            if (!t->active) continue;
            if ((int32_t)(ticks - t->expiry) >= 0) {
                if (t->reload) t->expiry += t->period;
                else t->active = 0;
                t->callback(t);
                if (!t->active) continue;
            }
            int32_t left = (int32_t)(t->expiry - ticks);
            TickType_t wait = left > 0 ? (TickType_t)left : 0;
            if (wait < sleep) sleep = wait;
        }
        if (sleep) (void)ulTaskNotifyTake(pdTRUE, sleep);
    }
}
