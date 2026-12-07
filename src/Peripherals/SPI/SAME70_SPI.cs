//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.SPI
{
    public class SAME70_SPI : SimpleContainer<ISPIPeripheral>, IDoubleWordPeripheral, IKnownSize
    {
        public SAME70_SPI(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            registers = new DoubleWordRegisterCollection(this);
            for(int i = 0; i < 4; i++)
            {
                slots[i] = new SpiMemSlot();
            }
            DefineRegisters();
            Reset();
        }

        public uint ReadDoubleWord(long offset)
        {
            return registers.Read(offset);
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            registers.Write(offset, value);
        }

        public override void Reset()
        {
            registers.Reset();
            foreach(var dev in ChildCollection.Values)
            {
                dev.Reset();
            }
            mr = 0;
            rdr = 0;
            sr = 0; // Reset value is 0 per DS60001527D §41.8.5
            imr = 0;
            for(int i = 0; i < 4; i++) csr[i] = 0;
            wpmr = 0;
            wpsr = 0;
            activeCs = -1;
            InitSlots();
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        private enum MemType
        {
            None = 0,
            W25Q128JV,
            SST26VF064B,
            Sram23LC1024,
            PsramAPS6404L,
        }

        private class SpiMemSlot
        {
            public MemType Type;
            public byte[] Mem;
            public uint MemSize;
            public byte Cmd;
            public byte State;
            public uint Addr;
            public uint Pos;
            public byte Status;
            public byte Status2;
            public byte Status3;
            public byte ModeReg;
            public bool DeepPd;
            public bool ResetEn;
        }

        private void InitSlots()
        {
            var types = new[] { MemType.W25Q128JV, MemType.SST26VF064B, MemType.Sram23LC1024, MemType.PsramAPS6404L };
            var sizes = new uint[] { 16u * 1024u * 1024u, 8u * 1024u * 1024u, 128u * 1024u, 8u * 1024u * 1024u };
            for(int i = 0; i < 4; i++)
            {
                slots[i].Type = types[i];
                slots[i].MemSize = sizes[i];
                slots[i].Cmd = 0;
                slots[i].State = 0;
                slots[i].Addr = 0;
                slots[i].Pos = 0;
                slots[i].Status = 0;
                slots[i].Status2 = (byte)((types[i] == MemType.SST26VF064B) ? 0x08 : 0x00);
                slots[i].Status3 = 0;
                slots[i].ModeReg = 0x40;
                slots[i].DeepPd = false;
                slots[i].ResetEn = false;
                if(slots[i].Mem != null)
                {
                    Array.Fill(slots[i].Mem, IsFlash(types[i]) ? (byte)0xFF : (byte)0x00);
                }
            }
        }

        private static bool IsFlash(MemType type) => type == MemType.W25Q128JV || type == MemType.SST26VF064B;

        private static uint Sst26BlockSize(uint addr)
        {
            if(addr < 0x008000u || addr >= 0x7F8000u) return 0x2000u;
            if(addr < 0x010000u || addr >= 0x7F0000u) return 0x8000u;
            return 0x10000u;
        }

        private static int DecodeCs(uint pcs)
        {
            switch(pcs & 0xFu)
            {
                case 0x0u:
                case 0xEu:
                    return 0;
                case 0x1u:
                case 0xDu:
                    return 1;
                case 0x2u:
                case 0xBu:
                    return 2;
                case 0x3u:
                case 0x7u:
                    return 3;
                default:
                    return -1;
            }
        }

        private static void EnsureMem(SpiMemSlot slot)
        {
            if(slot.Mem == null && slot.MemSize > 0)
            {
                slot.Mem = new byte[slot.MemSize];
                if(IsFlash(slot.Type))
                {
                    Array.Fill(slot.Mem, (byte)0xFF);
                }
            }
        }

        private static void DeselectSlot(SpiMemSlot slot)
        {
            if(IsFlash(slot.Type) && (slot.Cmd == 0x02 || slot.Cmd == 0x20 || slot.Cmd == 0x52 ||
                                      slot.Cmd == 0xD8 || slot.Cmd == 0xC7 || slot.Cmd == 0x01 ||
                                      slot.Cmd == 0x31 || slot.Cmd == 0x11 || slot.Cmd == 0x98))
            {
                slot.Status = (byte)(slot.Status & ~0x02);
            }
            slot.State = 0;
            slot.Pos = 0;
            slot.Cmd = 0;
        }

        private static byte XferSlot(SpiMemSlot slot, byte tx)
        {
            if(slot.Type == MemType.None || slot.MemSize == 0)
            {
                return 0xFF;
            }
            EnsureMem(slot);
            bool isFlash = IsFlash(slot.Type);

            if(slot.State == 0)
            {
                if(slot.Type == MemType.W25Q128JV && slot.DeepPd && tx != 0xAB)
                {
                    return 0xFF;
                }
                if(slot.Type == MemType.PsramAPS6404L && tx != 0x99)
                {
                    slot.ResetEn = (tx == 0x66);
                }
                slot.Cmd = tx;
                slot.Pos = 0;
                slot.Addr = 0;
                switch(tx)
                {
                    case 0x06:
                        if(isFlash) slot.Status |= 0x02;
                        return 0xFF;
                    case 0x04:
                        if(isFlash) slot.Status = (byte)(slot.Status & ~0x02);
                        return 0xFF;
                    case 0xB9:
                        if(slot.Type == MemType.W25Q128JV) slot.DeepPd = true;
                        return 0xFF;
                    case 0xAB:
                        if(slot.Type == MemType.W25Q128JV)
                        {
                            slot.DeepPd = false;
                            slot.State = 1;
                        }
                        return 0xFF;
                    case 0x98:
                        if(slot.Type == MemType.SST26VF064B && (slot.Status & 0x02) != 0)
                        {
                            slot.Status = (byte)(slot.Status & ~0x02);
                        }
                        return 0xFF;
                    case 0x66:
                        return 0xFF;
                    case 0x99:
                        if(slot.Type == MemType.PsramAPS6404L && slot.ResetEn) slot.ResetEn = false;
                        return 0xFF;
                    case 0x05:
                    case 0x35:
                    case 0x15:
                    case 0x01:
                    case 0x31:
                    case 0x11:
                        slot.State = 5;
                        return 0xFF;
                    case 0x9F:
                        slot.State = (byte)((slot.Type == MemType.PsramAPS6404L) ? 1 : 5);
                        return 0xFF;
                    case 0x90:
                        if(slot.Type == MemType.W25Q128JV) slot.State = 1;
                        return 0xFF;
                    case 0xC7:
                    case 0x60:
                        if(isFlash && (slot.Status & 0x02) != 0)
                        {
                            Array.Fill(slot.Mem, (byte)0xFF);
                            slot.Status = (byte)(slot.Status & ~0x02);
                        }
                        return 0xFF;
                    case 0x03:
                    case 0x0B:
                    case 0x02:
                    case 0x20:
                    case 0x52:
                    case 0xD8:
                        slot.State = 1;
                        return 0xFF;
                    default:
                        return 0xFF;
                }
            }

            if(slot.State >= 1 && slot.State <= 3)
            {
                slot.Addr = (slot.Addr << 8) | tx;
                slot.State++;
                if(slot.State == 4)
                {
                    uint addrBase = slot.Addr % slot.MemSize;
                    if(slot.Cmd == 0x20 && isFlash)
                    {
                        if((slot.Status & 0x02) != 0)
                        {
                            uint sec = addrBase & ~0xFFFu;
                            uint len = Math.Min(0x1000u, slot.MemSize - sec);
                            Array.Fill(slot.Mem, (byte)0xFF, (int)sec, (int)len);
                            slot.Status = (byte)(slot.Status & ~0x02);
                        }
                        slot.State = 6;
                    }
                    else if(slot.Cmd == 0x52 && slot.Type == MemType.W25Q128JV)
                    {
                        if((slot.Status & 0x02) != 0)
                        {
                            uint blk = addrBase & ~0x7FFFu;
                            uint len = Math.Min(0x8000u, slot.MemSize - blk);
                            Array.Fill(slot.Mem, (byte)0xFF, (int)blk, (int)len);
                            slot.Status = (byte)(slot.Status & ~0x02);
                        }
                        slot.State = 6;
                    }
                    else if(slot.Cmd == 0xD8 && isFlash)
                    {
                        if((slot.Status & 0x02) != 0)
                        {
                            uint bsz = (slot.Type == MemType.SST26VF064B) ? Sst26BlockSize(addrBase) : 0x10000u;
                            uint blk = addrBase & ~(bsz - 1u);
                            uint len = Math.Min(bsz, slot.MemSize - blk);
                            Array.Fill(slot.Mem, (byte)0xFF, (int)blk, (int)len);
                            slot.Status = (byte)(slot.Status & ~0x02);
                        }
                        slot.State = 6;
                    }
                    else if(slot.Cmd == 0x0B)
                    {
                        slot.State = 4;
                    }
                    else
                    {
                        slot.State = 5;
                    }
                }
                return 0xFF;
            }

            if(slot.State == 4)
            {
                slot.State = 5;
                return 0xFF;
            }

            if(slot.State == 6)
            {
                return 0xFF;
            }

            if(slot.Cmd == 0x9F)
            {
                byte[] id = { 0xFF, 0xFF, 0xFF, 0xFF };
                if(slot.Type == MemType.W25Q128JV) { id[0] = 0xEF; id[1] = 0x40; id[2] = 0x18; }
                else if(slot.Type == MemType.SST26VF064B) { id[0] = 0xBF; id[1] = 0x26; id[2] = 0x43; }
                else if(slot.Type == MemType.PsramAPS6404L) { id[0] = 0x0D; id[1] = 0x5D; id[2] = 0x40; id[3] = 0x00; }
                byte res = (slot.Pos < 4) ? id[slot.Pos] : (byte)0xFF;
                slot.Pos++;
                if(slot.Type != MemType.PsramAPS6404L && slot.Pos >= 3)
                {
                    slot.State = 6;
                    slot.Pos = 0;
                }
                return res;
            }

            if(slot.Cmd == 0x90 && slot.Type == MemType.W25Q128JV)
            {
                return (byte)((((slot.Pos++ + (slot.Addr & 1u)) & 1u) == 0) ? 0xEF : 0x17);
            }

            if(slot.Cmd == 0xAB && slot.Type == MemType.W25Q128JV)
            {
                return 0x17;
            }

            if(slot.Cmd == 0x05)
            {
                return isFlash ? slot.Status : (byte)(slot.ModeReg & 0xC0u);
            }
            if(slot.Cmd == 0x35 && isFlash) return slot.Status2;
            if(slot.Cmd == 0x15 && slot.Type == MemType.W25Q128JV) return slot.Status3;

            if(slot.Cmd == 0x01)
            {
                if(!isFlash)
                {
                    byte m = (byte)(tx & 0xC0u);
                    if(m != 0xC0) slot.ModeReg = m;
                }
                else if((slot.Status & 0x02) != 0)
                {
                    slot.Status = (byte)((slot.Status & 0x03) | (tx & ~0x03));
                    slot.Status = (byte)(slot.Status & ~0x02);
                }
                slot.State = 6;
                return 0xFF;
            }
            if(slot.Cmd == 0x31 && isFlash)
            {
                if((slot.Status & 0x02) != 0) { slot.Status2 = tx; slot.Status = (byte)(slot.Status & ~0x02); }
                slot.State = 6;
                return 0xFF;
            }
            if(slot.Cmd == 0x11 && slot.Type == MemType.W25Q128JV)
            {
                if((slot.Status & 0x02) != 0) { slot.Status3 = tx; slot.Status = (byte)(slot.Status & ~0x02); }
                slot.State = 6;
                return 0xFF;
            }

            if(slot.Cmd == 0x03 || slot.Cmd == 0x0B)
            {
                if(slot.Type == MemType.Sram23LC1024)
                {
                    byte m = (byte)(slot.ModeReg & 0xC0u);
                    if(m == 0x00)
                    {
                        byte v = (slot.Pos == 0) ? slot.Mem[slot.Addr % slot.MemSize] : (byte)0xFF;
                        slot.Pos++;
                        return v;
                    }
                    else if(m == 0x80)
                    {
                        uint pbase = (slot.Addr % slot.MemSize) & ~0x1Fu;
                        uint pIdx = pbase | ((slot.Addr + slot.Pos++) & 0x1Fu);
                        return slot.Mem[pIdx];
                    }
                }
                uint idx = (slot.Addr + slot.Pos++) % slot.MemSize;
                return slot.Mem[idx];
            }

            if(slot.Cmd == 0x02)
            {
                if(isFlash)
                {
                    if((slot.Status & 0x02) != 0)
                    {
                        uint pageBase = (slot.Addr % slot.MemSize) & ~0xFFu;
                        uint idx = pageBase | ((slot.Addr + slot.Pos) & 0xFFu);
                        slot.Mem[idx] &= tx;
                    }
                }
                else if(slot.Type == MemType.Sram23LC1024)
                {
                    byte m = (byte)(slot.ModeReg & 0xC0u);
                    if(m == 0x00)
                    {
                        if(slot.Pos == 0) slot.Mem[slot.Addr % slot.MemSize] = tx;
                    }
                    else if(m == 0x80)
                    {
                        uint pbase = (slot.Addr % slot.MemSize) & ~0x1Fu;
                        uint pIdx = pbase | ((slot.Addr + slot.Pos) & 0x1Fu);
                        slot.Mem[pIdx] = tx;
                    }
                    else
                    {
                        uint idx = (slot.Addr + slot.Pos) % slot.MemSize;
                        slot.Mem[idx] = tx;
                    }
                }
                else
                {
                    uint idx = (slot.Addr + slot.Pos) % slot.MemSize;
                    slot.Mem[idx] = tx;
                }
                slot.Pos++;
                return 0xFF;
            }

            return 0xFF;
        }

        private void DeselectCs(int cs)
        {
            if(cs < 0 || cs >= 4) return;
            if(TryGetByAddress(cs, out var dev))
            {
                dev.FinishTransmission();
            }
            else
            {
                DeselectSlot(slots[cs]);
            }
        }

        private byte TransferCs(int cs, byte tx)
        {
            if(cs < 0 || cs >= 4) return 0xFF;
            if(TryGetByAddress(cs, out var dev))
            {
                return dev.Transmit(tx);
            }
            return XferSlot(slots[cs], tx);
        }

        private void UpdateInterrupts()
        {
            IRQ.Set((sr & imr) != 0);
        }

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & 0x01u) != 0)
            {
                wpsr = 0x01u | ((offset & 0xFFFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 SPI: Write Protection violation at offset 0x{0:X4}", offset);
                return false;
            }
            return true;
        }

        private void DefineRegisters()
        {
            registers.DefineRegister(0x00) // SPI_CR (WO)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if((wpmr & (1u << 2)) != 0) // WPCREN
                    {
                        wpsr = (0x00u << 8) | 0x01u;
                        return;
                    }
                    uint v = (uint)val;
                    if((v & (1u << 7)) != 0) // SWRST
                    {
                        mr = 0;
                        rdr = 0;
                        sr = 0;
                        imr = 0;
                        for(int i = 0; i < 4; i++)
                        {
                            csr[i] = 0;
                            DeselectCs(i);
                        }
                        activeCs = -1;
                        IRQ.Unset();
                        return;
                    }
                    if((v & (1u << 24)) != 0) // LASTXFER
                    {
                        DeselectCs(activeCs);
                        activeCs = -1;
                    }
                    if((v & (1u << 0)) != 0) // SPIEN
                    {
                        sr |= (SrSpiens | SrTdre | SrTxempty);
                    }
                    if((v & (1u << 1)) != 0) // SPIDIS
                    {
                        DeselectCs(activeCs);
                        activeCs = -1;
                        sr &= ~(SrSpiens | SrTdre | SrTxempty);
                    }
                    UpdateInterrupts();
                }, name: "SPI_CR");

            registers.DefineRegister(0x04) // SPI_MR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x04)) mr = (uint)val & 0xFF0F00B7u; },
                    name: "SPI_MR");

            registers.DefineRegister(0x08) // SPI_RDR (RO)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = rdr;
                    sr &= ~SrRdrf;
                    UpdateInterrupts();
                    return v;
                }, name: "SPI_RDR");

            registers.DefineRegister(0x0C) // SPI_TDR (WO)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if((sr & SrSpiens) == 0) return;
                    if((sr & SrRdrf) != 0)
                    {
                        sr |= (1u << 3); // OVRES
                    }
                    uint tx = (uint)val & 0xFFFFu;
                    uint pcs = ((mr & (1u << 1)) != 0) ? (((uint)val >> 16) & 0xFu) : ((mr >> 16) & 0xFu);
                    if((mr & (1u << 7)) != 0) // LLB (Local Loopback)
                    {
                        rdr = tx | (pcs << 16);
                        DeselectCs(activeCs);
                        activeCs = -1;
                    }
                    else
                    {
                        int cs = DecodeCs(pcs);
                        if(cs != activeCs)
                        {
                            DeselectCs(activeCs);
                            activeCs = cs;
                        }
                        byte rx = TransferCs(cs, (byte)(tx & 0xFFu));
                        rdr = (uint)rx | (pcs << 16);
                    }
                    sr |= (SrRdrf | SrTdre | SrTxempty);
                    UpdateInterrupts();
                }, name: "SPI_TDR");

            registers.DefineRegister(0x10) // SPI_SR (RO, OVRES RC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint val = sr;
                    sr &= ~(1u << 3); // Clear OVRES on read per DS60001527D §41.8.5
                    UpdateInterrupts();
                    return val;
                }, name: "SPI_SR");

            registers.DefineRegister(0x14) // SPI_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) =>
                {
                    if((wpmr & (1u << 1)) != 0) { wpsr = 0x01u | (0x14u << 8); return; }
                    imr |= (uint)v & 0x0000070Fu;
                    UpdateInterrupts();
                }, name: "SPI_IER");

            registers.DefineRegister(0x18) // SPI_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) =>
                {
                    if((wpmr & (1u << 1)) != 0) { wpsr = 0x01u | (0x18u << 8); return; }
                    imr &= ~((uint)v & 0x0000070Fu);
                    UpdateInterrupts();
                }, name: "SPI_IDR");

            registers.DefineRegister(0x1C) // SPI_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "SPI_IMR");

            for(int i = 0; i < 4; i++)
            {
                int idx = i;
                registers.DefineRegister(0x30 + idx * 4)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => csr[idx],
                        writeCallback: (_, val) => { if(CheckWriteProtection((uint)(0x30 + idx * 4))) csr[idx] = (uint)val; },
                        name: $"SPI_CSR{idx}");
            }

            registers.DefineRegister(0xE4) // SPI_WPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if(((v >> 8) & 0xFFFFFFu) == 0x535049u) // "SPI"
                        {
                            wpmr = v & 0x07u;
                        }
                        else if((wpmr & 0x07u) != 0)
                        {
                            wpsr = (0xE4u << 8) | 0x01u;
                        }
                    }, name: "SPI_WPMR");

            registers.DefineRegister(0xE8) // SPI_WPSR (RC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "SPI_WPSR");

            registers.DefineRegister(0xFC) // SPI_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000232u, name: "SPI_VERSION");
        }

        private const uint SrRdrf = 1u << 0;
        private const uint SrTdre = 1u << 1;
        private const uint SrTxempty = 1u << 9;
        private const uint SrSpiens = 1u << 16;

        private readonly DoubleWordRegisterCollection registers;
        private uint mr, rdr, sr, imr, wpmr, wpsr;
        private readonly uint[] csr = new uint[4];
        private readonly SpiMemSlot[] slots = new SpiMemSlot[4];
        private int activeCs;
    }
}
