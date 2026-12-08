# ATSAME70Q21B & External SPI Memory Capabilities (Renode)

This document lists the verified capabilities of the **Microchip ATSAME70Q21B** Renode platform (`platforms/atsame70q21b.repl`) and its **4-slot external SPI Flash & RAM catalog** (`src/Peripherals/SPI/SAME70_SPI.cs`).

---

## 1. Core, Memory Map & Bus Fabric

| Component | Base Address | Size / Config | Notes |
| :--- | :--- | :--- | :--- |
| **CPU** | — | `cortex-m7` | 16 MPU regions (`numberOfMPURegions: 16`) |
| **NVIC** | `0xE000E000` | `priorityMask: 0xE0` | `systickFrequency: 300000000` (300 MHz) |
| **DWT** | `0xE0001000` | `Miscellaneous.DWT` | `frequency: 300000000` (`CYCCNT` 32-bit cycle counter) |
| **Flash (Main & Boot Alias)** | `0x00400000`, `0x00000000` | 2 MB (`0x00200000`) | Boot alias + main Flash |
| **Boot ROM** | `0x00800000` | 16 KB (`0x00004000`) | MappedMemory |
| **SRAM (Lower / Upper / Alias)** | `0x20000000`, `0x20038400`, `0x20400000` | 384 KB total | Includes `SAME70_CACHE_SRAM` @ `0x20038000` |
| **Cortex-M7 Bit-Banding** | `0x22000000` (SRAM), `0x42000000` (Periph) | 32 MB alias windows | `Miscellaneous.BitBanding` |
| **EBI CS0..CS3 & SDRAM** | `0x60000000`..`0x63000000`, `0x70000000` | 16 MB each / 2 MB SDRAM | `MappedMemory` |
| **USBHS DPRAM** | `0xA0100000` | 64 KB (`0x00010000`) | `MappedMemory` |
| **CHIPID Tags (`CIDR`/`EXID`)** | `0x400E0940`, `0x400E0944` | `0xA1020E01`, `0x00000002` | Static `sysbus` tags |

---

## 2. SoC Peripherals Included (`src/Peripherals/` & `atsame70q21b.repl`)

| Peripheral | Model Class | Base Address(es) | NVIC IRQ(s) |
| :--- | :--- | :--- | :--- |
| **PMC** | `Miscellaneous.SAME70_PMC` | `0x400E0600` | 5 |
| **WDT / RSWDT** | `Timers.SAME70_WDT` | `0x400E1850`, `0x400E1900` | 4, 63 |
| **EEFC** | `Miscellaneous.SAME70_EEFC` | `0x400E0C00` | 6 |
| **MATRIX** | `Miscellaneous.SAME70_MATRIX` | `0x40088000` | — |
| **UTMI / GPBR** | `SAME70_UTMI` / `SAME70_GPBR` | `0x400E0400`, `0x400E1890` | — |
| **RSTC / SUPC** | `SAME70_RSTC` / `SAME70_SUPC` | `0x400E1800`, `0x400E1810` | 1, 0 |
| **RTT / RTC** | `SAME70_RTT` / `SAME70_RTC` | `0x400E1830`, `0x400E1860` | 3, 2 |
| **PIOA..PIOE** | `GPIOPort.SAM4S_PIO` | `0x400E0E00`..`0x400E1600` | 10, 11, 12, 16, 17 |
| **UART0..4 & USART0..2** | `UART.SAME70_USART` | `0x400E0800`..`0x400E1E00`, `0x40024000`..`0x4002C000` | 7, 8, 44–46, 13–15 |
| **PWM0..1** | `Timers.SAME70_PWM` | `0x40020000`, `0x4005C000` | 31, 60 |
| **AFEC0..1** | `Analog.SAME70_AFEC` | `0x4003C000`, `0x40064000` | 29, 40 (+ XDMAC 35, 36) |
| **ACC** | `Analog.SAME70_ACC` | `0x40044000` | 33 |
| **DACC** | `Analog.SAME70_DACC` | `0x40040000` | 30 (+ XDMAC 30) |
| **XDMAC** | `DMA.SAME70_XDMAC` | `0x40078000` | 58 |
| **QSPI + AHB XIP** | `SPI.SAME70_QSPI` / `SAME70_QSPI_XIP` | `0x4007C000`, `0x80000000` | 43 |
| **HSMCI** | `SD.SAME70_HSMCI` | `0x40000000` | 18 |
| **USBHS** | `USB.SAME70_USBHS` | `0x40038000` | 34 |
| **MCAN0..1** | `CAN.SAME70_MCAN` | `0x40030000`, `0x40034000` | 35/36, 37/38 |
| **TRNG / AES / ICM** | `SAME70_TRNG` / `SAME70_AES` / `SAME70_ICM` | `0x40070000`, `0x4006C000`, `0x40048000` | 57, 56, 32 |
| **GMAC + PHY** | `Network.CadenceGEM` + `EthernetPhysicalLayer` | `0x40050000` | 39 |
| **SPI0..1** | `SPI.SAME70_SPI` | `0x40008000`, `0x40058000` | 21, 42 |
| **TWIHS0..2** | `I2C.SAME70_TWIHS` | `0x40018000`, `0x4001C000`, `0x40060000` | 19, 20, 41 (+ `FXOS8700 @ 0x1D`) |
| **TC0..3** | `Timers.SAM_TC` | `0x4000C000`..`0x40014000`, `0x40054000` | 23–28, 47–52 |
| **SMC / SSC / ISI / SDRAMC / I2SC0..1** | `SAME70_SMC`, `SAME70_SSC`, `SAME70_ISI`, `SAME70_SDRAMC`, `SAME70_I2SC` | `0x40080000`, `0x40004000`, `0x4004C000`, `0x40084000`, `0x4008C000`..`0x40090000` | 9, 22, 59, 62, 69, 70 |

---

## 3. Standalone External SPI Flash & RAM Catalog (`ISPIPeripheral`) — 20 Validated Rounds

The four external memory devices are implemented as standalone `ISPIPeripheral` models (`Winbond_W25Q128JV`, `Microchip_SST26VF064B`, `Microchip_23LC1024`, `APMemory_APS6404L`) and attached to `SAME70_SPI` (`SimpleContainer<ISPIPeripheral>`) on `CS0..CS3` in `atsame70q21b.repl`. They were validated across **20 datasheet edge-case rounds (`R1–R20`)** with full parity against QEMU 11.1.3:

| Round | Device | Verified Behavior |
| :--- | :--- | :--- |
| **R1** | `W25Q128JV` (`CS0`) | `0x9F` JEDEC ID (`EF 40 18`) + post-ID bytes within same CS return `0xFF` (`State = 6` sink) |
| **R2** | `W25Q128JV` (`CS0`) | `0x90` Manufacturer/Device ID with `A0=0` (`EF 17`) and `A0=1` (`17 EF`) |
| **R3** | `W25Q128JV` (`CS0`) | `0xB9` Deep Power-Down blocks `0x9F` and `0x05` (returns `0xFF`) |
| **R4** | `W25Q128JV` (`CS0`) | `0xAB` Release from DPD + 3 dummy bytes returns `0x17` and restores `0x9F` |
| **R5** | `W25Q128JV` (`CS0`) | `0x06` (`WREN`) sets `WEL`; `0x04` (`WRDI`) clears `WEL` |
| **R6** | `W25Q128JV` (`CS0`) | `0x02` Page Program without `WREN` is rejected (`0xFF` unchanged) |
| **R7** | `W25Q128JV` (`CS0`) | NOR bit-clear rule (`Mem[idx] &= tx`, only `1 -> 0` transitions) |
| **R8** | `W25Q128JV` (`CS0`) | 256-byte page wrap on `0x02` (`0x0010FF` wraps to `0x001000`) |
| **R9** | `W25Q128JV` (`CS0`) | `0x20` (4 KB Sector Erase) and `0x52` (32 KB Block Erase) |
| **R10** | `W25Q128JV` (`CS0`) | `0xD8` (64 KB Block Erase) + `SR2` (`0x31`/`0x35`) and `SR3` (`0x11`/`0x15`) |
| **R11** | `SST26VF064B` (`CS1`) | `0x9F` JEDEC ID (`BF 26 43`) |
| **R12** | `SST26VF064B` (`CS1`) | `0x35` (`RDCR`) defaults to `0x08` (`IOC=1`) |
| **R13** | `SST26VF064B` (`CS1`) | `0x98` (`ULBPR`) requires `WREN` and clears `WEL` on deselect |
| **R14** | `SST26VF064B` (`CS1`) | `0xD8` asymmetric 8 KB erase at `0x000000` clears `0x000100` while preserving `0x002010` |
| **R15** | `SST26VF064B` (`CS1`) | `0xD8` asymmetric 64 KB erase in middle region (`0x010000`) |
| **R16** | `23LC1024` (`CS2`) | `0x05` defaults to `0x40` (Sequential); `0x01 0xC0` (reserved) is rejected |
| **R17** | `23LC1024` (`CS2`) | `0x01 0x00` **Byte mode**: writes 1 byte only; 2nd read byte returns `0xFF` |
| **R18** | `23LC1024` (`CS2`) | `0x01 0x80` **32-byte Page-wrap mode**: wraps `0x00011F -> 0x000100` on both read and write |
| **R19** | `APS6404L-3SQR` (`CS3`) | `0x9F` + 3 addr bytes -> `0D 5D 40 00`, `0x03` Read, and `0x0B` Fast Read (+1 dummy byte) |
| **R20** | `APS6404L-3SQR` (`CS3`) | Consecutive `0x66 -> 0x99` Reset vs interrupted `0x66 -> 0x05 -> 0x99` |
| **R21–R22** | `SAME70_SPI` + `CS0..CS2` | Direct CS switch without `LASTXFER` aborts frame & clears `WEL`; `SPI_MR.LLB` (Local Loopback) isolates external slots |
| **R23–R27** | `W25Q128JV` (`CS0`) | `0x90` (`A0=1`) multi-byte repeat, 1-byte `0xAB` wake-up, `WRSR1` RO protection (`0xFF -> 0xFC`), 16 MB end-of-chip wrap read, `0xC7` Chip Erase (WREN-gated) |
| **R28–R30** | `SST26VF064B` (`CS1`) | Asymmetric 32 KB (`0x008000`) & top 8 KB (`0x7F8000`) erase, `0x0B` Fast Read (+1 dummy), boundary isolation |
| **R31–R34** | `23LC1024` (`CS2`) | `WRMR` low-bit masking (`0xBF -> 0x80`), multi-byte `0x05` repeat, 128 KB boundary wrap (`0x01FFFF -> 0x000000`) |
| **R35–R40** | `APS6404L-3SQR` & `SPI0/1` | 8 MB boundary wrap (`0x7FFFFF -> 0x000000`), `SWRST` mid-write abort without memory corruption, `SPI0` vs `SPI1` instance isolation |
| **R41–R43** | `SAME70_SPI` | Variable Peripheral Select (`SPI_MR.PS=1` via `TDR[19:16]`), `IER`/`IDR`/`IMR` IRQ mask, `WPMR`/`WPSR` Write Protection lock & clear-on-read |
| **R44–R49** | `SST26VF064B` (`CS1`) | 2-byte vs 1-byte `WRSR` (`0x01`), top 32 KB (`0x7F0000`) erase, 256 B page-wrap, NOR `&=`, 8 MB boundary wrap read (`0x7FFFFF -> 0x000000`) |
| **R50–R55** | `W25Q128JV` (`CS0`) | `WRSR1/2/3` without `WREN` rejected, `0x60` Chip Erase alias, cross-64 KB Fast Read, `0x52`/`0xD8` block boundary isolation |
| **R56–R58** | `23LC1024` (`CS2`) | Byte-mode 3-byte read (`[data, 0xFF, 0xFF]`), aligned 32 B page-wrap (`0x0220..0x023F`), Sequential 4 KB boundary crossing |
| **R59–R60** | `APS6404L-3SQR` & Multi-MCU | `0x66 -> 0x02` interrupts `resetEn`, post-`0x99` sink, and live multi-MCU attachment onto `SPI.Cadence_SPI` (`Address 0..3`) |
