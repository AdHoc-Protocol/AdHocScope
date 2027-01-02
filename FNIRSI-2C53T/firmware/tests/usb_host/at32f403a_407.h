/* What sys/usb_cdc.c asks of the chip, on the PC ( tests/test_usb_cdc.c ): registers and packet memory are arrays.
   Force-included ahead of the chip's header, whose guard it takes. */
#ifndef AT32F403A_407_H
#define AT32F403A_407_H
#include <stdint.h>

typedef struct { volatile uint32_t ept[8], ctrl, intsts, devaddr, buftbl, cfg; } fake_usb_t;
typedef struct { volatile uint32_t misc1, misc3; } fake_crm_t;
typedef struct { volatile uint32_t c1, c2, c3, ctrl1; } fake_acc_t;
extern fake_usb_t fake_usb;
extern fake_crm_t fake_crm;
extern fake_acc_t fake_acc;
extern uint32_t fake_pma[256];
extern uint32_t system_core_clock;

#define USB      (&fake_usb)
#define CRM      (&fake_crm)
#define ACC      (&fake_acc)
#define PMA_BASE ((uintptr_t)fake_pma)

#define TRUE 1
#define CRM_ACC_PERIPH_CLOCK 0
#define CRM_USB_PERIPH_CLOCK 1
#define USBFS_L_CAN1_RX0_IRQn 20
#define crm_periph_clock_enable(c, on) ((void)(c))
#define nvic_irq_enable(n, p, s)       ((void)0)
#define nvic_irq_disable(n)            ((void)0)

#endif
