# Known Gaps & Roadmap

This document tracks the current limitations, behavioral simplifications, and pending features in the **ATSAME70Q21B + External SPI Memory** Renode package.

---

## 1. External SPI Flash & RAM (`SAME70_SPI.cs`) Gaps

1. **Standard 1-Bit SPI Only (No Dual/Quad/QPI on `SPI0`/`SPI1`)**:
   * `SAME70_SPI` models standard single-wire SPI (`MOSI`/`MISO`) as supported by the ATSAME70 `SPI0`/`SPI1` controllers.
   * Dual/Quad opcodes (`0x3B`, `0x6B`, `0xEB`, `0x32`, `0x38`) and QPI mode switching are not implemented in `SAME70_SPI.cs`. (Quad-SPI / AHB XIP is handled separately by `SAME70_QSPI.cs`).
2. **Instantaneous Program/Erase Timing (No `BUSY`/`WIP` Latency)**:
   * Page program (`0x02`) and erase commands (`0x20`, `0x52`, `0xD8`, `0xC7`/`0x60`) complete immediately when executed, without asserting `SR1.BUSY` (`bit 0`) across virtual-time delays (`tPP`, `tSE`, `tBE`, `tCE`).
   * Firmware polling `RDSR` (`0x05`) for `BUSY == 0` will succeed on the first poll, which hides timeout bugs if real hardware timing is not tested separately.
3. **Block/Sector Write-Protection Matrix Not Enforced**:
   * `SR1`/`SR2`/`SR3` bits are stored and `SST26VF064B` `0x98` (`ULBPR`) clears `WEL`, but `BP0..BP3` / `SEC` / `TB` / `BPR` lock bits do not currently block writes or erases to protected address ranges.
4. **Volatile Host-RAM Backing (No `.bin` Persistence)**:
   * Memory arrays (`byte[] Mem`) are allocated in host RAM and reset to `0xFF` (Flash) or `0x00` (SRAM/PSRAM) on machine creation/reset. There is no automatic load/save to host `.bin` image files.
5. **No XDMAC Hardware Handshaking on `SAME70_SPI`**:
   * Unlike `SAME70_AFEC` and `SAME70_DACC`, `SAME70_SPI.cs` does not expose `DmaRequest` GPIO signals to `SAME70_XDMAC`. SPI transfers operate via `TDR`/`RDR` polling or SPI interrupts (`TDRE`, `RDRF`, `TXEMPTY`).
6. **Device-Specific Opcodes Not Yet Modeled**:
   * **W25Q128JV**: SFDP (`0x5A`), Unique ID (`0x4B`), Security Registers (`0x42`/`0x44`/`0x48`), Erase/Program Suspend (`0x75`/`0x7A`).
   * **SST26VF064B**: `RBPR` (`0x72`), `WBPR` (`0x42`), `LBPR` (`0x8D`), `nVWLDR` (`0xE8`).
   * **23LC1024**: `HOLD#` pin gating, `EDIO`/`EQIO` mode switching.
   * **APS6404L-3SQR**: Wrap-32 burst read/write (`0xC0`), `tCEM` max-CS-low refresh window enforcement.

---

## 2. SoC & Platform (`atsame70q21b.repl`) Gaps

1. **Static `CHIPID` Tags**:
   * `CHIPID_CIDR` (`0x400E0940`) and `CHIPID_EXID` (`0x400E0944`) are static `sysbus` tags rather than a dedicated register peripheral.
2. **External Pin/Timing Instrumentation**:
   * `SAME70_SPI` models register-level and protocol-level behavior; cycle-accurate SCK baud-rate timing (`CSR0..CSR3.SCBR`, `DLYBS`, `DLYBCT`) and physical logic-analyzer pin waveforms are not simulated.
3. **QSPI Catalog Separation**:
   * `SAME70_QSPI` (`0x4007C000` + `0x80000000` XIP) currently models an internal generic QSPI flash/XIP memory rather than sharing the `W25Q128JV` / `SST26VF064B` / `APS6404L` slot catalog.

---

## 3. Suggested Next Steps

* Connect `DmaRequest` TX/RX channels from `SAME70_SPI` to `SAME70_XDMAC` (DMA channels 1–4 per DS60001527D).
* Add optional virtual-time `BUSY` (`WIP`) timer modeling for Flash program/erase latency testing.
* Enforce `BP0..BP3` and `SST26VF064B` `BPR` write-protection bitmasks.
* Add host `.bin` backing file properties in `.repl` for persistent Flash contents across Renode restarts.
