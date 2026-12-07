#include <stdint.h>

extern uint32_t _estack;
extern uint32_t _sdata;
extern uint32_t _edata;
extern uint32_t _etext;
extern uint32_t _sbss;
extern uint32_t _ebss;

extern int main(void);

void Reset_Handler(void)
{
    uint32_t *src = &_etext;
    uint32_t *dst = &_sdata;

    while (dst < &_edata) {
        *dst++ = *src++;
    }

    dst = &_sbss;
    while (dst < &_ebss) {
        *dst++ = 0;
    }

    /* Enable Cortex-M7 FPU (CP10 and CP11 Full Access in SCB->CPACR) */
    *(volatile uint32_t *)0xE000ED88U |= (0xFU << 20);
    /* Set SCB->VTOR to linked vector table in Flash (0x00400000) */
    extern const void * const vector_table[];
    *(volatile uint32_t *)0xE000ED08U = (uint32_t)vector_table;
    __asm__ volatile ("dsb\nisb" ::: "memory");

    main();

    while (1) {
        __asm__ volatile ("wfi");
    }
}

void Default_Handler(void)
{
    while (1);
}

void NMI_Handler(void)        __attribute__((weak, alias("Default_Handler")));
void HardFault_Handler(void)  __attribute__((weak, alias("Default_Handler")));
void MemManage_Handler(void)  __attribute__((weak, alias("Default_Handler")));
void BusFault_Handler(void)   __attribute__((weak, alias("Default_Handler")));
void UsageFault_Handler(void) __attribute__((weak, alias("Default_Handler")));
void SVC_Handler(void)        __attribute__((weak, alias("Default_Handler")));
void DebugMon_Handler(void)   __attribute__((weak, alias("Default_Handler")));
void PendSV_Handler(void)     __attribute__((weak, alias("Default_Handler")));
void SysTick_Handler(void)    __attribute__((weak, alias("Default_Handler")));
void PIOA_Handler(void)       __attribute__((weak, alias("Default_Handler")));
void TC0_Handler(void)        __attribute__((weak, alias("Default_Handler")));

__attribute__((section(".vectors"), used))
const void * const vector_table[] = {
    (void *)&_estack,
    (void *)Reset_Handler,
    (void *)NMI_Handler,        /* NMI */
    (void *)HardFault_Handler,  /* HardFault */
    (void *)MemManage_Handler,  /* MemManage */
    (void *)BusFault_Handler,   /* BusFault */
    (void *)UsageFault_Handler, /* UsageFault */
    0, 0, 0, 0,                 /* Reserved */
    (void *)SVC_Handler,        /* SVCall */
    (void *)DebugMon_Handler,   /* DebugMon */
    0,                          /* Reserved */
    (void *)PendSV_Handler,     /* PendSV */
    (void *)SysTick_Handler,    /* SysTick */
    /* External Peripheral Interrupts 0..73 (ATSAME70Q21B DS60001527D Table 14-1) */
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)PIOA_Handler,    (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)TC0_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler, (void *)Default_Handler,
    (void *)Default_Handler, (void *)Default_Handler
};
