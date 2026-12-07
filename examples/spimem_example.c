/*
 * Minimal bare-metal example demonstrating SPI1 (0x40058000) CS0..CS3
 * access on the ATSAME70Q21B Renode platform:
 *   CS0 (PCS=0xE): Winbond W25Q128JV (16 MB SPI NOR Flash)
 *   CS1 (PCS=0xD): Microchip SST26VF064B (8 MB SPI NOR Flash)
 *   CS2 (PCS=0xB): Microchip 23LC1024 (128 KB Serial SRAM)
 *   CS3 (PCS=0x7): AP Memory APS6404L-3SQR (8 MB SPI PSRAM)
 */

#include <stdint.h>
#include <stdbool.h>

#define SPI1_CR   (*(volatile uint32_t *)0x40058000U)
#define SPI1_MR   (*(volatile uint32_t *)0x40058004U)
#define SPI1_RDR  (*(volatile uint32_t *)0x40058008U)
#define SPI1_TDR  (*(volatile uint32_t *)0x4005800CU)
#define SPI1_SR   (*(volatile uint32_t *)0x40058010U)

static inline void spi1_init(void) {
    SPI1_CR = (1U << 7);                 /* SWRST */
    SPI1_MR = (1U << 0) | (1U << 4);     /* MSTR | MODFDIS */
    SPI1_CR = (1U << 0);                 /* SPIEN */
}

static inline void spi1_select_cs(uint32_t pcs) {
    SPI1_CR = (1U << 24); /* LASTXFER */
    SPI1_MR = (1U << 0) | (1U << 4) | ((pcs & 0xFU) << 16);
}

static inline void spi1_deselect(void) {
    SPI1_CR = (1U << 24); /* LASTXFER */
}

static inline uint8_t spi1_xfer(uint8_t tx) {
    while ((SPI1_SR & (1U << 1)) == 0U) {} /* TDRE */
    SPI1_TDR = tx;
    while ((SPI1_SR & (1U << 0)) == 0U) {} /* RDRF */
    return (uint8_t)(SPI1_RDR & 0xFFU);
}

bool spimem_probe_ids(void) {
    spi1_init();

    /* CS0 (0xE): W25Q128JV -> EF 40 18 */
    spi1_select_cs(0xEU);
    spi1_xfer(0x9FU);
    bool w25_ok = (spi1_xfer(0xFFU) == 0xEFU && spi1_xfer(0xFFU) == 0x40U && spi1_xfer(0xFFU) == 0x18U);
    spi1_deselect();

    /* CS1 (0xD): SST26VF064B -> BF 26 43 */
    spi1_select_cs(0xDU);
    spi1_xfer(0x9FU);
    bool sst_ok = (spi1_xfer(0xFFU) == 0xBFU && spi1_xfer(0xFFU) == 0x26U && spi1_xfer(0xFFU) == 0x43U);
    spi1_deselect();

    /* CS2 (0xB): 23LC1024 -> Mode Register default 0x40 (Sequential) */
    spi1_select_cs(0xBU);
    spi1_xfer(0x05U);
    bool sram_ok = (spi1_xfer(0xFFU) == 0x40U);
    spi1_deselect();

    /* CS3 (0x7): APS6404L-3SQR -> 9F + 3 addr bytes -> 0D 5D 40 00 */
    spi1_select_cs(0x7U);
    spi1_xfer(0x9FU); spi1_xfer(0x00U); spi1_xfer(0x00U); spi1_xfer(0x00U);
    bool psram_ok = (spi1_xfer(0xFFU) == 0x0DU && spi1_xfer(0xFFU) == 0x5DU && spi1_xfer(0xFFU) == 0x40U);
    spi1_deselect();

    return w25_ok && sst_ok && sram_ok && psram_ok;
}
