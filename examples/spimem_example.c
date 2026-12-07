/*
 * Standalone bare-metal example demonstrating SPI1 (0x40058000) CS0..CS3
 * access on the ATSAME70Q21B Renode platform:
 *   CS0 (PCS=0xE): Winbond W25Q128JV (16 MB SPI NOR Flash)
 *   CS1 (PCS=0xD): Microchip SST26VF064B (8 MB SPI NOR Flash)
 *   CS2 (PCS=0xB): Microchip 23LC1024 (128 KB Serial SRAM)
 *   CS3 (PCS=0x7): AP Memory APS6404L-3SQR (8 MB SPI PSRAM)
 */

#include <stdint.h>
#include <stdbool.h>

#define UART0_CR   (*(volatile uint32_t *)0x400E0800U)
#define UART0_MR   (*(volatile uint32_t *)0x400E0804U)
#define UART0_SR   (*(volatile uint32_t *)0x400E0814U)
#define UART0_THR  (*(volatile uint32_t *)0x400E081CU)
#define UART0_BRGR (*(volatile uint32_t *)0x400E0820U)

#define SPI1_CR    (*(volatile uint32_t *)0x40058000U)
#define SPI1_MR    (*(volatile uint32_t *)0x40058004U)
#define SPI1_RDR   (*(volatile uint32_t *)0x40058008U)
#define SPI1_TDR   (*(volatile uint32_t *)0x4005800CU)
#define SPI1_SR    (*(volatile uint32_t *)0x40058010U)

static void uart0_init(void) {
    UART0_CR = (1U << 2) | (1U << 3); /* RSTRX | RSTTX */
    UART0_MR = (4U << 9);             /* PAR = NO */
    UART0_BRGR = 81U;                 /* ~115200 @ 150 MHz MCK */
    UART0_CR = (1U << 4) | (1U << 6); /* RXEN | TXEN */
}

static void uart0_putc(char c) {
    while ((UART0_SR & (1U << 1)) == 0U) {} /* TXRDY */
    UART0_THR = (uint32_t)(uint8_t)c;
}

static void uart0_puts(const char *s) {
    while (*s) {
        uart0_putc(*s++);
    }
}

static void spi1_init(void) {
    SPI1_CR = (1U << 7);             /* SWRST */
    SPI1_MR = (1U << 0) | (1U << 4); /* MSTR | MODFDIS */
    SPI1_CR = (1U << 0);             /* SPIEN */
}

static void spi1_select_cs(uint32_t pcs) {
    SPI1_CR = (1U << 24); /* LASTXFER */
    SPI1_MR = (1U << 0) | (1U << 4) | ((pcs & 0xFU) << 16);
}

static void spi1_deselect(void) {
    SPI1_CR = (1U << 24); /* LASTXFER */
}

static uint8_t spi1_xfer(uint8_t tx) {
    while ((SPI1_SR & (1U << 1)) == 0U) {} /* TDRE */
    SPI1_TDR = tx;
    while ((SPI1_SR & (1U << 0)) == 0U) {} /* RDRF */
    return (uint8_t)(SPI1_RDR & 0xFFU);
}

int main(void) {
    uart0_init();
    spi1_init();

    uart0_puts("ATSAME70Q21B SPI External Flash & RAM Test\n");

    /* CS0 (0xE): Winbond W25Q128JV */
    spi1_select_cs(0xEU);
    spi1_xfer(0x9FU);
    uint8_t w_m = spi1_xfer(0xFFU), w_t = spi1_xfer(0xFFU), w_c = spi1_xfer(0xFFU);
    spi1_deselect();

    spi1_select_cs(0xEU); spi1_xfer(0x06U); spi1_deselect();
    spi1_select_cs(0xEU);
    spi1_xfer(0x02U); spi1_xfer(0x00U); spi1_xfer(0x10U); spi1_xfer(0x00U);
    spi1_xfer(0xA5U); spi1_xfer(0x5AU);
    spi1_deselect();

    spi1_select_cs(0xEU);
    spi1_xfer(0x03U); spi1_xfer(0x00U); spi1_xfer(0x10U); spi1_xfer(0x00U);
    uint8_t w_r0 = spi1_xfer(0xFFU), w_r1 = spi1_xfer(0xFFU);
    spi1_deselect();

    bool w25_ok = (w_m == 0xEFU && w_t == 0x40U && w_c == 0x18U && w_r0 == 0xA5U && w_r1 == 0x5AU);

    /* CS1 (0xD): Microchip SST26VF064B */
    spi1_select_cs(0xDU);
    spi1_xfer(0x9FU);
    uint8_t s_m = spi1_xfer(0xFFU), s_t = spi1_xfer(0xFFU), s_c = spi1_xfer(0xFFU);
    spi1_deselect();

    spi1_select_cs(0xDU); spi1_xfer(0x35U);
    uint8_t s_cr = spi1_xfer(0xFFU);
    spi1_deselect();

    bool sst_ok = (s_m == 0xBFU && s_t == 0x26U && s_c == 0x43U && s_cr == 0x08U);

    /* CS2 (0xB): Microchip 23LC1024 */
    spi1_select_cs(0xBU); spi1_xfer(0x05U);
    uint8_t l_mr = spi1_xfer(0xFFU);
    spi1_deselect();

    spi1_select_cs(0xBU);
    spi1_xfer(0x02U); spi1_xfer(0x00U); spi1_xfer(0x01U); spi1_xfer(0x00U);
    spi1_xfer(0x12U); spi1_xfer(0x34U);
    spi1_deselect();

    spi1_select_cs(0xBU);
    spi1_xfer(0x03U); spi1_xfer(0x00U); spi1_xfer(0x01U); spi1_xfer(0x00U);
    uint8_t l_r0 = spi1_xfer(0xFFU), l_r1 = spi1_xfer(0xFFU);
    spi1_deselect();

    bool sram_ok = (l_mr == 0x40U && l_r0 == 0x12U && l_r1 == 0x34U);

    /* CS3 (0x7): AP Memory APS6404L-3SQR */
    spi1_select_cs(0x7U);
    spi1_xfer(0x9FU); spi1_xfer(0x00U); spi1_xfer(0x00U); spi1_xfer(0x00U);
    uint8_t p_m = spi1_xfer(0xFFU), p_k = spi1_xfer(0xFFU), p_d = spi1_xfer(0xFFU);
    spi1_deselect();

    spi1_select_cs(0x7U);
    spi1_xfer(0x02U); spi1_xfer(0x00U); spi1_xfer(0x20U); spi1_xfer(0x00U);
    spi1_xfer(0xCAU); spi1_xfer(0xFEU);
    spi1_deselect();

    spi1_select_cs(0x7U);
    spi1_xfer(0x0BU); spi1_xfer(0x00U); spi1_xfer(0x20U); spi1_xfer(0x00U); spi1_xfer(0x00U);
    uint8_t p_r0 = spi1_xfer(0xFFU), p_r1 = spi1_xfer(0xFFU);
    spi1_deselect();

    bool psram_ok = (p_m == 0x0DU && p_k == 0x5DU && p_d == 0x40U && p_r0 == 0xCAU && p_r1 == 0xFEU);

    if (w25_ok && sst_ok && sram_ok && psram_ok) {
        uart0_puts("[SPIMEM-EXAMPLE] W25Q128JV, SST26VF064B, 23LC1024 & APS6404L: [PASS]\n");
    } else {
        uart0_puts("[SPIMEM-EXAMPLE] W25Q128JV, SST26VF064B, 23LC1024 & APS6404L: [FAIL]\n");
    }

    while (1) {
        __asm__ volatile ("wfi");
    }
    return 0;
}
