//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.SD
{
    public class SAME70_HSMCI : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_HSMCI(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            InitDefaultFat32Sector();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            enabled = false;
            mr = 0;
            dtor = 0;
            sdcr = 0;
            argr = 0;
            cmdr = 0;
            blkr = 0;
            cstor = 0;
            Array.Clear(rspr, 0, rspr.Length);
            sr = 0x0000C0E5u;
            imr = 0;
            dma = 0;
            cfg = 0;
            wpmr = 0;
            wpsr = 0;
            cardAppCmd = false;
            rxIdx = SectorSize;
            txIdx = SectorSize;
            IRQ.Unset();
        }

        public long Size => 0x1000;

        public GPIO IRQ { get; }

        private void InitDefaultFat32Sector()
        {
            Array.Clear(diskStorage, 0, diskStorage.Length);
            // Valid FAT32 BPB Sector 0
            diskStorage[0] = 0xEB;
            diskStorage[1] = 0x58;
            diskStorage[2] = 0x90;
            diskStorage[11] = 0x00; // 512 bytes/sector
            diskStorage[12] = 0x02;
            diskStorage[510] = 0x55;
            diskStorage[511] = 0xAA;
        }

        private int CurrentSectorOffset => (int)((argr % NumSectors) * SectorSize);

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & 1u) != 0)
            {
                wpsr = 1u | ((offset & 0xFFFFu) << 8);
                return false;
            }
            return true;
        }

        private void UpdateInterrupts()
        {
            IRQ.Set((sr & imr) != 0);
        }

        private void ExecuteCommand(uint cmd)
        {
            if(!enabled)
            {
                // Silicon Truth: Clock-gated HSMCI (MCIEN=0) rejects commands
                sr &= ~SrCmdrdy;
                sr |= SrRtoe;
                this.Log(LogLevel.Warning, "ATSAME70 HSMCI: Command 0x{0:X2} rejected while MCIEN=0", cmd & 0x3Fu);
                UpdateInterrupts();
                return;
            }

            uint cmdIdx = cmd & 0x3Fu;
            sr &= ~(SrRtoe | SrRxrdy | SrTxrdy | SrBlke | SrXfrdone);
            sr |= SrCmdrdy | SrNotbusy;

            switch(cmdIdx)
            {
                case 0: // GO_IDLE_STATE
                    rspr[0] = 0;
                    cardAppCmd = false;
                    break;
                case 8: // SEND_IF_COND
                    rspr[0] = ((argr & 0xFFu) == 0xAAu) ? argr : 0u; // Echo voltage + check pattern (0x1AA)
                    break;
                case 55: // APP_CMD
                    cardAppCmd = true;
                    rspr[0] = 0x00000120u; // APP_CMD | READY_FOR_DATA
                    break;
                case 41: // ACMD41 (SD_SEND_OP_COND)
                    if(cardAppCmd)
                    {
                        rspr[0] = 0xC0FF8000u; // Card power up ready + CCS (SDHC)
                        cardAppCmd = false;
                    }
                    else
                    {
                        rspr[0] = 0;
                    }
                    break;
                case 2: // ALL_SEND_CID
                    rspr[0] = 0x03534453u; // MID=0x03, OID="SD"
                    rspr[1] = 0x55303847u; // PNM="U08G"
                    rspr[2] = 0x80123456u; // PRV=8.0, PSN
                    rspr[3] = 0x00018A00u; // MDT
                    break;
                case 9: // SEND_CSD
                    rspr[0] = 0x400E0032u;
                    rspr[1] = 0x5B590000u;
                    rspr[2] = 0x73A77F80u;
                    rspr[3] = 0x0A404000u;
                    break;
                case 3: // SEND_RELATIVE_ADDR
                    rspr[0] = 0x12340000u; // RCA = 0x1234
                    break;
                case 7: // SELECT_CARD
                    rspr[0] = 0x00000900u; // TRAN state
                    break;
                case 17: // READ_SINGLE_BLOCK
                case 18: // READ_MULTIPLE_BLOCK
                    rspr[0] = 0x00000900u;
                    activeSectorBase = CurrentSectorOffset;
                    rxIdx = 0;
                    sr |= SrRxrdy | (1u << 4); // RXRDY | DTIP
                    sr &= ~SrFifoempty;
                    break;
                case 24: // WRITE_BLOCK
                    rspr[0] = 0x00000900u;
                    activeSectorBase = CurrentSectorOffset;
                    txIdx = 0;
                    sr |= SrTxrdy | (1u << 4); // TXRDY | DTIP
                    sr &= ~(SrFifoempty | SrBlke);
                    break;
                default:
                    rspr[0] = 0x00000900u;
                    break;
            }
            UpdateInterrupts();
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // HSMCI_CR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & (1u << 7)) != 0) // SWRST (preserves WPMR/WPSR)
                    {
                        enabled = false;
                        mr = 0; dtor = 0; sdcr = 0; argr = 0; cmdr = 0; blkr = 0; cstor = 0;
                        System.Array.Clear(rspr, 0, rspr.Length);
                        sr = 0x0000C0E5u; imr = 0; dma = 0; cfg = 0;
                        cardAppCmd = false; rxIdx = SectorSize; txIdx = SectorSize;
                        IRQ.Unset();
                        return;
                    }
                    if((v & (1u << 0)) != 0) enabled = true;  // MCIEN
                    if((v & (1u << 1)) != 0) enabled = false; // MCIDIS
                }, name: "HSMCI_CR");

            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, valueProviderCallback: _ => mr, writeCallback: (_, v) => { if(CheckWriteProtection(0x04)) mr = (uint)v & 0x0001FFFFu; }, name: "HSMCI_MR");
            RegistersCollection.DefineRegister(0x08).WithValueField(0, 32, valueProviderCallback: _ => dtor, writeCallback: (_, v) => { if(CheckWriteProtection(0x08)) dtor = (uint)v & 0x0000007Fu; }, name: "HSMCI_DTOR");
            RegistersCollection.DefineRegister(0x0C).WithValueField(0, 32, valueProviderCallback: _ => sdcr, writeCallback: (_, v) => { if(CheckWriteProtection(0x0C)) sdcr = (uint)v & 0x000000C3u; }, name: "HSMCI_SDCR");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, valueProviderCallback: _ => argr, writeCallback: (_, v) => argr = (uint)v, name: "HSMCI_ARGR");
            RegistersCollection.DefineRegister(0x14).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { cmdr = (uint)v; ExecuteCommand(cmdr); }, name: "HSMCI_CMDR");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, valueProviderCallback: _ => blkr, writeCallback: (_, v) => { if(CheckWriteProtection(0x18)) blkr = (uint)v; }, name: "HSMCI_BLKR");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, valueProviderCallback: _ => cstor, writeCallback: (_, v) => { if(CheckWriteProtection(0x1C)) cstor = (uint)v & 0x0000007Fu; }, name: "HSMCI_CSTOR");

            for(int i = 0; i < 4; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(0x20 + idx * 4)
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => rspr[idx], name: $"HSMCI_RSPR{idx}");
            }

            RegistersCollection.DefineRegister(0x30) // HSMCI_RDR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => ReadFifoWord(), name: "HSMCI_RDR");

            RegistersCollection.DefineRegister(0x34) // HSMCI_TDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => WriteFifoWord((uint)val), name: "HSMCI_TDR");

            for(long off = 0x200; off < 0x600; off += 4)
            {
                RegistersCollection.DefineRegister(off)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => ReadFifoWord(),
                        writeCallback: (_, val) => WriteFifoWord((uint)val),
                        name: $"HSMCI_FIFO_{off:X3}");
            }

            RegistersCollection.DefineRegister(0x40).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
            {
                uint v = sr;
                sr &= ~SrBlke;
                UpdateInterrupts();
                return v;
            }, name: "HSMCI_SR");
            RegistersCollection.DefineRegister(0x44).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0xFDFF113Fu; UpdateInterrupts(); }, name: "HSMCI_IER");
            RegistersCollection.DefineRegister(0x48).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0xFDFF113Fu; UpdateInterrupts(); }, name: "HSMCI_IDR");
            RegistersCollection.DefineRegister(0x4C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "HSMCI_IMR");
            RegistersCollection.DefineRegister(0x50).WithValueField(0, 32, valueProviderCallback: _ => dma, writeCallback: (_, v) => { if(CheckWriteProtection(0x50)) dma = (uint)v & 0x00001173u; }, name: "HSMCI_DMA");
            RegistersCollection.DefineRegister(0x54).WithValueField(0, 32, valueProviderCallback: _ => cfg, writeCallback: (_, v) => { if(CheckWriteProtection(0x54)) cfg = (uint)v & 0x00001111u; }, name: "HSMCI_CFG");
            RegistersCollection.DefineRegister(0xE4).WithValueField(0, 32, valueProviderCallback: _ => wpmr & 1u, writeCallback: (_, v) => {
                if(((uint)v & 0xFFFFFF00u) == 0x4D434900u) wpmr = (uint)v & 1u;
                else if((wpmr & 1u) != 0) wpsr = (0xE4u << 8) | 1u;
            }, name: "HSMCI_WPMR");
            RegistersCollection.DefineRegister(0xE8).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => { uint v = wpsr; wpsr = 0; return v; }, name: "HSMCI_WPSR");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000310u, name: "HSMCI_VERSION");
        }

        private uint ReadFifoWord()
        {
            if(rxIdx < SectorSize)
            {
                uint v = BitConverter.ToUInt32(diskStorage, activeSectorBase + rxIdx);
                rxIdx += 4;
                if(rxIdx >= SectorSize)
                {
                    sr &= ~(SrRxrdy | (1u << 4)); // Clear RXRDY & DTIP
                    sr |= (SrBlke | SrXfrdone | SrFifoempty);
                    UpdateInterrupts();
                }
                return v;
            }
            sr |= SrFifoempty;
            return 0;
        }

        private void WriteFifoWord(uint val)
        {
            if(txIdx < SectorSize)
            {
                Buffer.BlockCopy(BitConverter.GetBytes(val), 0, diskStorage, activeSectorBase + txIdx, 4);
                txIdx += 4;
                if(txIdx >= SectorSize)
                {
                    sr &= ~(SrTxrdy | (1u << 4)); // Clear TXRDY & DTIP
                    sr |= (SrBlke | SrXfrdone | SrNotbusy | SrFifoempty);
                    UpdateInterrupts();
                }
            }
        }

        private const int SectorSize = 512;
        private const int NumSectors = 64;
        private const uint SrCmdrdy = 1u << 0;
        private const uint SrRxrdy = 1u << 1;
        private const uint SrTxrdy = 1u << 2;
        private const uint SrBlke = 1u << 3;
        private const uint SrNotbusy = 1u << 5;
        private const uint SrRtoe = 1u << 20;
        private const uint SrFifoempty = 1u << 26;
        private const uint SrXfrdone = 1u << 27;

        private bool enabled;
        private bool cardAppCmd;
        private uint mr, dtor, sdcr, argr, cmdr, blkr, cstor;
        private readonly uint[] rspr = new uint[4];
        private uint sr, imr, dma, cfg, wpmr, wpsr;
        private readonly byte[] diskStorage = new byte[SectorSize * NumSectors];
        private int activeSectorBase;
        private int rxIdx;
        private int txIdx;
    }
}
