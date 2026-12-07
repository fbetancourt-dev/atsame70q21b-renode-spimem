//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Peripherals.IRQControllers;

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_CACHE : BasicDoubleWordPeripheral, IKnownSize, ICacheMaintenanceListener
    {
        public SAME70_CACHE(IMachine machine) : base(machine)
        {
            for(int i = 0; i < NumLines; i++) lines[i] = new CacheLine();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            ctrl = 0;
            status = 0;
            dmaRdOffset = 0;
            lastInvAddr = 0;
            lastClnAddr = 0;
            for(int i = 0; i < NumLines; i++) lines[i].Reset();
        }

        public long Size => 0x100;

        public void Maintenance(uint op, uint addr)
        {
            if(addr >= CoherentBase && addr < CoherentBase + CoherentSize)
            {
                uint offset = addr - CoherentBase;
                uint lineIdx = (offset / LineSize) % NumLines;
                var l = lines[lineIdx];

                if(op == 0) // Invalidate (DCIMVAC)
                {
                    l.CpuValid = false;
                    l.CpuDirty = false;
                    l.DmaWritten = false;
                    lastInvAddr = addr;
                }
                else if(op == 1) // Clean (DCCMVAC)
                {
                    if(l.CpuDirty)
                    {
                        Array.Copy(l.CpuCache, 0, l.SramPhys, 0, LineSize);
                        l.CpuDirty = false;
                    }
                    lastClnAddr = addr;
                }
                else if(op == 2) // Clean & Invalidate (DCCIMVAC)
                {
                    if(l.CpuDirty)
                    {
                        Array.Copy(l.CpuCache, 0, l.SramPhys, 0, LineSize);
                        l.CpuDirty = false;
                    }
                    l.CpuValid = false;
                    l.DmaWritten = false;
                    lastInvAddr = addr;
                    lastClnAddr = addr;
                }
            }
        }

        internal byte ReadBufferByte(long offset)
        {
            uint bufOff = (uint)offset & (CoherentSize - 1);
            uint lineIdx = (bufOff / LineSize) % NumLines;
            uint lineOff = bufOff % LineSize;
            var l = lines[lineIdx];

            if(l.DmaWritten && l.CpuValid)
            {
                status |= SrStaleRxRead;
                return l.CpuCache[lineOff];
            }

            if(!l.CpuDirty && !l.CpuValid)
            {
                Array.Copy(l.SramPhys, 0, l.CpuCache, 0, LineSize);
                l.CpuValid = true;
                l.DmaWritten = false;
            }
            return l.CpuCache[lineOff];
        }

        internal void WriteBufferByte(long offset, byte val)
        {
            uint bufOff = (uint)offset & (CoherentSize - 1);
            uint lineIdx = (bufOff / LineSize) % NumLines;
            uint lineOff = bufOff % LineSize;
            var l = lines[lineIdx];

            if(!l.CpuValid && !l.CpuDirty)
            {
                Array.Copy(l.SramPhys, 0, l.CpuCache, 0, LineSize);
            }
            l.CpuCache[lineOff] = val;
            l.CpuDirty = true;
            l.CpuValid = true;
        }

        public void OnCacheMaintenance(uint op, uint addr)
        {
            Maintenance(op, addr);
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // CACHE_CTRL
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ctrl,
                    writeCallback: (_, val) =>
                    {
                        ctrl = (uint)val;
                        if((ctrl & (1u << 2)) != 0)
                        {
                            status = 0;
                            dmaRdOffset = 0;
                            for(int i = 0; i < NumLines; i++) lines[i].Reset();
                        }
                    }, name: "CACHE_CTRL");

            RegistersCollection.DefineRegister(0x04) // CACHE_INV
                .WithValueField(0, 32,
                    valueProviderCallback: _ => lastInvAddr,
                    writeCallback: (_, val) => Maintenance(0, (uint)val),
                    name: "CACHE_INV");

            RegistersCollection.DefineRegister(0x08) // CACHE_CLN
                .WithValueField(0, 32,
                    valueProviderCallback: _ => lastClnAddr,
                    writeCallback: (_, val) => Maintenance(1, (uint)val),
                    name: "CACHE_CLN");

            RegistersCollection.DefineRegister(0x0C) // CACHE_CLNINV
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => Maintenance(2, (uint)val), name: "CACHE_CLNINV");

            RegistersCollection.DefineRegister(0x10) // CACHE_SR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => status,
                    writeCallback: (_, val) => status &= ~(uint)val,
                    name: "CACHE_SR");

            RegistersCollection.DefineRegister(0x14) // CACHE_DMA_WR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    uint bufOff = ((v >> 16) & 0x3FFu) & (CoherentSize - 1);
                    byte b0 = (byte)(v & 0xFFu);
                    byte b1 = (byte)((v >> 8) & 0xFFu);

                    uint l0 = (bufOff / LineSize) % NumLines;
                    uint off0 = bufOff % LineSize;
                    lines[l0].SramPhys[off0] = b0;
                    lines[l0].DmaWritten = true;

                    uint bufOff1 = (bufOff + 1) & (CoherentSize - 1);
                    uint l1 = (bufOff1 / LineSize) % NumLines;
                    uint off1 = bufOff1 % LineSize;
                    lines[l1].SramPhys[off1] = b1;
                    lines[l1].DmaWritten = true;
                }, name: "CACHE_DMA_WR");

            RegistersCollection.DefineRegister(0x18) // CACHE_DMA_RD
                .WithValueField(0, 32,
                    valueProviderCallback: _ =>
                    {
                        uint bufOff = dmaRdOffset & (CoherentSize - 1);
                        uint lineIdx = (bufOff / LineSize) % NumLines;
                        var l = lines[lineIdx];
                        if(l.CpuDirty)
                        {
                            status |= SrDirtyTxRead;
                        }
                        uint word = 0;
                        for(int b = 0; b < 4; b++)
                        {
                            uint bOff = (bufOff + (uint)b) & (CoherentSize - 1);
                            uint bLine = (bOff / LineSize) % NumLines;
                            uint bIdx = bOff % LineSize;
                            word |= ((uint)lines[bLine].SramPhys[bIdx]) << (b * 8);
                        }
                        return word;
                    },
                    writeCallback: (_, val) =>
                    {
                        uint bufOff = ((uint)val & 0x3FFu) & (CoherentSize - 1);
                        dmaRdOffset = bufOff;
                        uint lineIdx = (bufOff / LineSize) % NumLines;
                        if(lines[lineIdx].CpuDirty)
                        {
                            status |= SrDirtyTxRead;
                        }
                    }, name: "CACHE_DMA_RD");
        }

        private class CacheLine
        {
            public readonly byte[] SramPhys = new byte[LineSize];
            public readonly byte[] CpuCache = new byte[LineSize];
            public bool CpuValid;
            public bool CpuDirty;
            public bool DmaWritten;

            public void Reset()
            {
                Array.Clear(SramPhys, 0, LineSize);
                Array.Clear(CpuCache, 0, LineSize);
                CpuValid = false;
                CpuDirty = false;
                DmaWritten = false;
            }
        }

        public const int CoherentSize = 1024;
        private const uint CoherentBase = 0x20038000u;
        private const int LineSize = 32;
        private const int NumLines = 32;
        private const uint SrStaleRxRead = 1u << 0;
        private const uint SrDirtyTxRead = 1u << 1;

        private readonly CacheLine[] lines = new CacheLine[NumLines];
        private uint ctrl, status, dmaRdOffset, lastInvAddr, lastClnAddr;
    }

    public class SAME70_CACHE_SRAM : IDoubleWordPeripheral, IWordPeripheral, IBytePeripheral, IKnownSize
    {
        public SAME70_CACHE_SRAM(SAME70_CACHE controller)
        {
            this.controller = controller;
        }

        public void Reset() { }

        public long Size => SAME70_CACHE.CoherentSize;

        public byte ReadByte(long offset) => controller.ReadBufferByte(offset);

        public void WriteByte(long offset, byte value) => controller.WriteBufferByte(offset, value);

        public ushort ReadWord(long offset) => (ushort)(ReadByte(offset) | (ReadByte(offset + 1) << 8));

        public void WriteWord(long offset, ushort value)
        {
            WriteByte(offset, (byte)(value & 0xFF));
            WriteByte(offset + 1, (byte)((value >> 8) & 0xFF));
        }

        public uint ReadDoubleWord(long offset) =>
            (uint)(ReadByte(offset) | (ReadByte(offset + 1) << 8) | (ReadByte(offset + 2) << 16) | (ReadByte(offset + 3) << 24));

        public void WriteDoubleWord(long offset, uint value)
        {
            WriteByte(offset, (byte)(value & 0xFF));
            WriteByte(offset + 1, (byte)((value >> 8) & 0xFF));
            WriteByte(offset + 2, (byte)((value >> 16) & 0xFF));
            WriteByte(offset + 3, (byte)((value >> 24) & 0xFF));
        }

        private readonly SAME70_CACHE controller;
    }
}
