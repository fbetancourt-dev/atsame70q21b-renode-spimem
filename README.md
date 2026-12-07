# ATSAME70Q21B + External SPI Flash & RAM for Renode

Standalone Renode peripheral models, platform description (`.repl`), launch script (`.resc`), and documentation for the **Microchip ATSAME70Q21B** (Cortex-M7 @ 300 MHz, SAM E70 Xplained Ultra) with an integrated **4-slot external SPI Flash & RAM catalog** on `SPI0` (`0x40008000`) and `SPI1` (`0x40058000`).

## External SPI Memory Catalog (`CS0..CS3`)

Both `SAME70_SPI` instances (`spi0` and `spi1`) wire four external memory devices across `CS0..CS3` (supporting both decoded/standard `0xE/0xD/0xB/0x7` and raw `0x0..0x3` `MR.PCS` encoding):

| Chip Select | `MR.PCS` | Device | Type | Size | Key Features Modeled |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **CS0** | `0xE` / `0x0` | **Winbond W25Q128JV** | SPI NOR Flash | 16 MB | JEDEC `EF 40 18`, `0x90` (`A0` parity), `0xB9`/`0xAB` Deep Power-Down, `0x06`/`0x04` WREN/WRDI, `0x20`/`0x52`/`0xD8`/`0xC7` erase, 256B page-wrap NOR `&=`, `SR1/2/3` |
| **CS1** | `0xD` / `0x1` | **Microchip SST26VF064B** | SPI NOR Flash | 8 MB | JEDEC `BF 26 43`, `0x35` RDCR (`0x08` IOC=1), `0x98` ULBPR (WREN-gated), asymmetric `0xD8` block erase (8KB / 32KB / 64KB), 256B page-wrap NOR `&=`, `WREN` |
| **CS2** | `0xB` / `0x2` | **Microchip 23LC1024** | Serial SRAM | 128 KB | `0x05`/`0x01` Mode Reg (`0x40` Sequential default, `0x00` Byte, `0x80` 32B Page-wrap, rejects `0xC0`), direct RAM overwrite (no erase required) |
| **CS3** | `0x7` / `0x3` | **AP Memory APS6404L-3SQR** | SPI PSRAM | 8 MB | `0x9F` + 3 addr bytes (`0D 5D 40 00`), `0x03` Read, `0x0B` Fast Read (+1 dummy byte), `0x02` Write, consecutive `0x66 -> 0x99` Reset sequence |

## Repository Structure

```text
.
├── README.md
├── docs/
│   ├── CAPABILITIES.md          # Complete SoC & SPI memory capability matrix (R1-R20)
│   └── GAPS_AND_ROADMAP.md      # Known gaps, simplifications, and future work
├── platforms/
│   └── atsame70q21b.repl        # Full ATSAME70Q21B platform description for Renode
├── scripts/
│   └── atsame70q21b_spimem.resc # Renode startup script
├── examples/
│   ├── Makefile                 # Builds standalone bare-metal Cortex-M7 ELF
│   ├── same70q21b.ld            # Linker script (2 MB Flash @ 0x00400000, 384 KB RAM @ 0x20000000)
│   ├── startup.c                # Minimal Cortex-M7 vector table & reset handler
│   └── spimem_example.c         # Bare-metal example exercising SPI1 CS0..CS3 & UART0
└── src/
    └── Peripherals/             # 26 C# Renode peripheral models (SAME70_*.cs)
```

## Build & Run the Example

```bash
make -C examples
renode -e 'include @scripts/atsame70q21b_spimem.resc; runMacro $reset; start'
```

## Integration into Renode

Copy `src/Peripherals/` into your Renode source tree under:
`src/Infrastructure/src/Emulator/Peripherals/Peripherals/`

Then rebuild Renode (`./build.sh --no-gui`) and launch with your own firmware ELF:

```bash
renode -e '$elf=@/path/to/your_firmware.elf; include @scripts/atsame70q21b_spimem.resc; runMacro $reset; start'
```

## Documentation

* [Capability Matrix & R1–R20 Validations](docs/CAPABILITIES.md)
* [Gaps & Roadmap (What Is Missing)](docs/GAPS_AND_ROADMAP.md)
