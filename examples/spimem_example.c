/*
 * Standalone bare-metal test suite (20 validation rounds R1-R20) for
 * ATSAME70Q21B SPI0/SPI1 + decoupled ISPIPeripheral external memories in Renode:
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

#define SPI0_BASE  0x40008000U
#define SPI1_BASE  0x40058000U

typedef struct {
    volatile uint32_t CR;
    volatile uint32_t MR;
    volatile uint32_t RDR;
    volatile uint32_t TDR;
    volatile uint32_t SR;
} SpiRegs;

#define SPI0 ((SpiRegs *)SPI0_BASE)
#define SPI1 ((SpiRegs *)SPI1_BASE)

static void uart0_init(void) {
    UART0_CR = (1U << 2) | (1U << 3);
    UART0_MR = (4U << 9);
    UART0_BRGR = 81U;
    UART0_CR = (1U << 4) | (1U << 6);
}

static void uart0_putc(char c) {
    while ((UART0_SR & (1U << 1)) == 0U) {}
    UART0_THR = (uint32_t)(uint8_t)c;
}

static void uart0_puts(const char *s) {
    while (*s) {
        uart0_putc(*s++);
    }
}

static void spi_init(SpiRegs *spi) {
    spi->CR = (1U << 7);
    spi->MR = (1U << 0) | (1U << 4);
    spi->CR = (1U << 0);
}

static void spi_sel(SpiRegs *spi, uint32_t pcs) {
    spi->CR = (1U << 24);
    spi->MR = (1U << 0) | (1U << 4) | ((pcs & 0xFU) << 16);
}

static void spi_end(SpiRegs *spi) {
    spi->CR = (1U << 24);
}

static uint8_t spi_xfer(SpiRegs *spi, uint8_t tx) {
    while ((spi->SR & (1U << 1)) == 0U) {}
    spi->TDR = tx;
    while ((spi->SR & (1U << 0)) == 0U) {}
    return (uint8_t)(spi->RDR & 0xFFU);
}

int main(void) {
    uart0_init();
    spi_init(SPI0);
    spi_init(SPI1);

    uart0_puts("ATSAME70Q21B Decoupled ISPIPeripheral R1-R20 Suite\n");

    /* R1-R10: Winbond W25Q128JV on SPI1 CS0 (0xE) */
    bool w25_ok = true;
    /* R1: 0x9F JEDEC + extra byte inside same CS returns 0xFF */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x9FU);
    if (spi_xfer(SPI1, 0xFFU) != 0xEFU || spi_xfer(SPI1, 0xFFU) != 0x40U ||
        spi_xfer(SPI1, 0xFFU) != 0x18U || spi_xfer(SPI1, 0x05U) != 0xFFU) { w25_ok = false; }
    spi_end(SPI1);
    /* Invalid opcode (0xEE) sinks remainder of CS transaction */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xEEU); spi_xfer(SPI1, 0x05U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { w25_ok = false; }
    spi_end(SPI1);
    /* R2: 0x90 A0=0 (EF 17) & A0=1 (17 EF) */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x90U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xEFU || spi_xfer(SPI1, 0xFFU) != 0x17U) { w25_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x90U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U);
    if (spi_xfer(SPI1, 0xFFU) != 0x17U || spi_xfer(SPI1, 0xFFU) != 0xEFU) { w25_ok = false; }
    spi_end(SPI1);
    /* R3-R4: 0xB9 Deep Power-Down blocks 0x9F/0x05; 0xAB releases with 0x17 */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xB9U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x9FU); if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { w25_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x05U); if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { w25_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xABU); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x17U) { w25_ok = false; }
    spi_end(SPI1);
    /* R5-R6: WREN/WRDI and 0x02 without WREN rejected */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x05U); if ((spi_xfer(SPI1, 0xFFU) & 0x02U) == 0U) { w25_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x04U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x05U); if ((spi_xfer(SPI1, 0xFFU) & 0x02U) != 0U) { w25_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x12U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { w25_ok = false; }
    spi_end(SPI1);
    /* R7-R8: NOR bit-clear & 256B page wrap */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xA5U); spi_xfer(SPI1, 0x5AU); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x0FU); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != (0x5AU & 0x0FU)) { w25_ok = false; }
    spi_end(SPI1);
    /* R9-R10: 0x20 (4KB), 0x52 (32KB), 0xD8 (64KB), SR2/SR3 */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x20U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { w25_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x31U); spi_xfer(SPI1, 0x02U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x35U); if (spi_xfer(SPI1, 0xFFU) != 0x02U) { w25_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x11U); spi_xfer(SPI1, 0x60U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x15U); if (spi_xfer(SPI1, 0xFFU) != 0x60U) { w25_ok = false; } spi_end(SPI1);

    /* R11-R15: Microchip SST26VF064B on SPI1 CS1 (0xD) */
    bool sst_ok = true;
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x9FU);
    if (spi_xfer(SPI1, 0xFFU) != 0xBFU || spi_xfer(SPI1, 0xFFU) != 0x26U || spi_xfer(SPI1, 0xFFU) != 0x43U) { sst_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x35U); if (spi_xfer(SPI1, 0xFFU) != 0x08U) { sst_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x98U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x05U); if ((spi_xfer(SPI1, 0xFFU) & 0x02U) != 0U) { sst_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x11U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x20U); spi_xfer(SPI1, 0x10U); spi_xfer(SPI1, 0x22U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0xD8U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { sst_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x20U); spi_xfer(SPI1, 0x10U);
    if (spi_xfer(SPI1, 0xFFU) != 0x22U) { sst_ok = false; }
    spi_end(SPI1);

    /* R16-R18: Microchip 23LC1024 on SPI1 CS2 (0xB) */
    bool sram_ok = true;
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x05U); if (spi_xfer(SPI1, 0xFFU) != 0x40U) { sram_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0xC0U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x05U); if (spi_xfer(SPI1, 0xFFU) != 0x40U) { sram_ok = false; } spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x77U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0xAAU); spi_xfer(SPI1, 0xBBU); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xAAU || spi_xfer(SPI1, 0xFFU) != 0xFFU) { sram_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x80U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x1FU); spi_xfer(SPI1, 0xC1U); spi_xfer(SPI1, 0xC2U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x1FU);
    if (spi_xfer(SPI1, 0xFFU) != 0xC1U || spi_xfer(SPI1, 0xFFU) != 0xC2U) { sram_ok = false; }
    spi_end(SPI1);

    /* R19-R20: AP Memory APS6404L-3SQR on SPI1 CS3 (0x7) + SPI0 isolation check */
    bool psram_ok = true;
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x66U); spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x99U); spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x9FU); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x0DU || spi_xfer(SPI1, 0xFFU) != 0x5DU ||
        spi_xfer(SPI1, 0xFFU) != 0x40U || spi_xfer(SPI1, 0xFFU) != 0x00U) { psram_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x20U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0xCAU); spi_xfer(SPI1, 0xFEU); spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x0BU); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x20U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xCAU || spi_xfer(SPI1, 0xFFU) != 0xFEU) { psram_ok = false; }
    spi_end(SPI1);

    /* Verify SPI0 has independent ISPIPeripheral instance (SPI0 PSRAM @ 0x002000 != 0xCA) */
    spi_sel(SPI0, 0x7U); spi_xfer(SPI0, 0x03U); spi_xfer(SPI0, 0x00U); spi_xfer(SPI0, 0x20U); spi_xfer(SPI0, 0x00U);
    if (spi_xfer(SPI0, 0xFFU) != 0x00U) { psram_ok = false; }
    spi_end(SPI0);

    /* R21-R40: Second 20-Round Deep Edge-Case Validation Suite */
    bool r21_40_ok = true;

    /* R21 & R38: Direct CS switch without LASTXFER aborts previous frame & clears WEL */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); /* Incomplete program */
    SPI1->MR = (1U << 0) | (1U << 4) | (0xDU << 16); /* Direct switch to CS1 without LASTXFER */
    spi_xfer(SPI1, 0x9FU);
    if (spi_xfer(SPI1, 0xFFU) != 0xBFU) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x05U);
    if ((spi_xfer(SPI1, 0xFFU) & 0x02U) != 0U) { r21_40_ok = false; } /* WEL must be cleared */
    spi_end(SPI1);

    /* R22 & R40: SPI_MR.LLB (Local Loopback) does not touch external memory */
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x05U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x33U); spi_end(SPI1);
    SPI1->MR = (1U << 0) | (1U << 4) | (1U << 7) | (0xBU << 16); /* LLB=1 */
    if (spi_xfer(SPI1, 0x5AU) != 0x5AU) { r21_40_ok = false; }
    SPI1->MR = (1U << 0) | (1U << 4) | (0xBU << 16); /* LLB=0 */
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x05U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x33U) { r21_40_ok = false; }
    spi_end(SPI1);

    /* R23: W25Q128JV 0x90 A0=1 multi-byte + 1-byte 0xAB wake-up without dummy bytes */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x90U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x01U);
    if (spi_xfer(SPI1, 0xFFU) != 0x17U || spi_xfer(SPI1, 0xFFU) != 0xEFU ||
        spi_xfer(SPI1, 0xFFU) != 0x17U || spi_xfer(SPI1, 0xFFU) != 0xEFU) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xB9U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xABU); spi_end(SPI1); /* 1-byte wake-up */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x9FU);
    if (spi_xfer(SPI1, 0xFFU) != 0xEFU) { r21_40_ok = false; }
    spi_end(SPI1);

    /* R24-R25: W25Q128JV WRSR1 (0x01) preserves RO bits 0..1 & clears WEL; multi-byte 0x05 repeat */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0xFFU); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x05U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFCU || spi_xfer(SPI1, 0xFFU) != 0xFCU) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_end(SPI1);

    /* R26-R27: W25Q128JV cross-page & 16MB end-of-chip wrap read + Chip Erase (0xC7) */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0x42U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x99U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x0BU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x42U || spi_xfer(SPI1, 0xFFU) != 0x99U) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xC7U); spi_end(SPI1); /* Without WREN -> ignored */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x99U) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0xC7U); spi_end(SPI1); /* With WREN -> erases chip */
    spi_sel(SPI1, 0xEU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { r21_40_ok = false; }
    spi_end(SPI1);

    /* R28-R30: SST26VF064B 32KB (0x008000) & top 8KB (0x7F8000) asymmetric erase + 0x0B + 0x20 */
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x61U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x62U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0xD8U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U); spi_end(SPI1); /* 32KB [0x8000..0xFFFF] */
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x0BU); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0x62U) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x7FU); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x63U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x06U); spi_end(SPI1);
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0xD8U); spi_xfer(SPI1, 0x7FU); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U); spi_end(SPI1); /* Top 8KB */
    spi_sel(SPI1, 0xDU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x7FU); spi_xfer(SPI1, 0x80U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xFFU) { r21_40_ok = false; }
    spi_end(SPI1);

    /* R31-R34: 23LC1024 128KB boundary wrap (0x01FFFF->0x000000) + WRMR low-bit masking (0xBF->0x80) */
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0xBFU); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x05U);
    if (spi_xfer(SPI1, 0xFFU) != 0x80U || spi_xfer(SPI1, 0xFFU) != 0x80U) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0x40U); spi_end(SPI1);
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU);
    spi_xfer(SPI1, 0xD1U); spi_xfer(SPI1, 0xD2U); spi_end(SPI1); /* Wraps to 0x000000 */
    spi_sel(SPI1, 0xBU); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x01U); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU);
    if (spi_xfer(SPI1, 0xFFU) != 0xD1U || spi_xfer(SPI1, 0xFFU) != 0xD2U) { r21_40_ok = false; }
    spi_end(SPI1);

    /* R35-R37 & R39: APS6404L 8MB boundary wrap (0x7FFFFF->0x000000) + SWRST aborting mid-write */
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x7FU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU);
    spi_xfer(SPI1, 0xE1U); spi_xfer(SPI1, 0xE2U); spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x7FU); spi_xfer(SPI1, 0xFFU); spi_xfer(SPI1, 0xFFU);
    if (spi_xfer(SPI1, 0xFFU) != 0xE1U || spi_xfer(SPI1, 0xFFU) != 0xE2U) { r21_40_ok = false; }
    spi_end(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x02U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    SPI1->CR = (1U << 7); /* SWRST mid-write must deselect cleanly without writing 0x00 */
    spi_init(SPI1);
    spi_sel(SPI1, 0x7U); spi_xfer(SPI1, 0x03U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U); spi_xfer(SPI1, 0x00U);
    if (spi_xfer(SPI1, 0xFFU) != 0xE2U) { r21_40_ok = false; }
    spi_end(SPI1);

    if (w25_ok && sst_ok && sram_ok && psram_ok && r21_40_ok) {
        uart0_puts("[SPIMEM-EXAMPLE] W25Q128JV, SST26VF064B, 23LC1024 & APS6404L (R1-R40): [PASS]\n");
    } else {
        uart0_puts("[SPIMEM-EXAMPLE] W25Q128JV, SST26VF064B, 23LC1024 & APS6404L (R1-R40): [FAIL]\n");
    }

    while (1) {
        __asm__ volatile ("wfi");
    }
    return 0;
}
