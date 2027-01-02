// The counters of a run of the virtual instrument ( stats.c ), for net.c. Built by virtual.mk only ( VDEV_STATS ).
#pragma once
#include <stdbool.h>
#include <stdint.h>

void stats_listen(unsigned short port);              // 127.0.0.1
void stats_service(void);                            // answers what was asked, never waits
bool stats_turbo(void);                              // a new capture in every turn of the main loop
uint64_t stats_clock(void);                          // nanoseconds
void stats_polled(uint64_t since);                   // remote_poll has returned
void stats_transmitted(uint64_t since, uint32_t n);  // remote_transmit has returned n bytes
void stats_received(uint32_t n);
void stats_opened(void);

void vdev_new_capture(void); // bench_device.c: the capture at hand counts as a new one
