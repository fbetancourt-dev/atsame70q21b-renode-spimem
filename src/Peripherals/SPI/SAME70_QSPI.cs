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

namespace Antmicro.Renode.Peripherals.SPI
{
    public class SAME70_QSPI : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_QSPI(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            XipFlash = new byte[XipSize];
            Array.Fill(XipFlash, (byte)0xFF);
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            mr = 0;
            rdr = 0;
            tdr = 0;
            sr = 0; // Reset value per DS60001527D §42.7.5; QSPIENS=0
            imr = 0;
            scr = 0;
            iar = 0;
            icr = 0;
            ifr = 0;
            smr = 0;
            skr = 0;
            wpmr = 0;
            wpsr = 0;
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        public bool IsEnabled => (sr & SrQspiens) != 0;

        public bool IsSerialMemoryMode => (mr & MrSmm) != 0;

        internal byte[] XipFlash { get; }

        public const int XipSize = 16 * 1024 * 1024;

        private void UpdateInterrupts()
        {
            IRQ.Set((sr & imr & IntMask) != 0);
        }

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & WpmrWpenMask) != 0)
            {
                wpsr = WpsrWpvsMask | ((offset & 0xFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 QSPI: Write Protect violation at offset 0x{0:X2}", offset);
                return false;
            }
            return true;
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // QSPI_CR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & CrSwrst) != 0)
                    {
                        uint savedWpmr = wpmr;
                        uint savedWpsr = wpsr;
                        Reset();
                        wpmr = savedWpmr;
                        wpsr = savedWpsr;
                        return;
                    }
                    if((v & CrQspien) != 0)
                    {
                        sr |= (SrQspiens | SrTdre | SrTxempty | SrCss);
                    }
                    if((v & CrQspidis) != 0)
                    {
                        sr &= ~(SrQspiens | SrTdre | SrTxempty);
                    }
                    if((v & CrLastxfer) != 0 && (sr & SrQspiens) != 0)
                    {
                        sr |= (SrCsr | SrCss);
                    }
                    UpdateInterrupts();
                }, name: "QSPI_CR");

            RegistersCollection.DefineRegister(0x04) // QSPI_MR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x04)) mr = (uint)val & 0xFFFF0F37u;
                    }, name: "QSPI_MR");

            RegistersCollection.DefineRegister(0x08) // QSPI_RDR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = rdr;
                    sr &= ~SrRdrf; // Cleared by reading RDR
                    UpdateInterrupts();
                    return v;
                }, name: "QSPI_RDR");

            RegistersCollection.DefineRegister(0x0C) // QSPI_TDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    tdr = (uint)val & 0xFFFFu;
                    if(IsEnabled)
                    {
                        if((sr & SrRdrf) != 0)
                        {
                            sr |= (1u << 3); // OVRES
                        }
                        if((mr & MrLlb) != 0) // Local Loopback
                        {
                            rdr = tdr;
                            sr |= (SrRdrf | SrTdre | SrTxempty);
                        }
                        else
                        {
                            rdr = 0xFFu;
                            sr |= (SrRdrf | SrTdre | SrTxempty);
                        }
                        UpdateInterrupts();
                    }
                }, name: "QSPI_TDR");

            RegistersCollection.DefineRegister(0x10) // QSPI_SR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = sr;
                    // Silicon Truth: OVRES (3), CSR (8), INSTRE (10) cleared on read SR; RDRF is NOT cleared here
                    sr &= ~SrClearMask;
                    UpdateInterrupts();
                    return v;
                }, name: "QSPI_SR");

            RegistersCollection.DefineRegister(0x14) // QSPI_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr |= ((uint)val & IntMask);
                    UpdateInterrupts();
                }, name: "QSPI_IER");

            RegistersCollection.DefineRegister(0x18) // QSPI_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr &= ~((uint)val & IntMask);
                    UpdateInterrupts();
                }, name: "QSPI_IDR");

            RegistersCollection.DefineRegister(0x1C) // QSPI_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "QSPI_IMR");

            RegistersCollection.DefineRegister(0x20) // QSPI_SCR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => scr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x20)) scr = (uint)val & 0x00FFFF03u;
                    }, name: "QSPI_SCR");

            RegistersCollection.DefineRegister(0x30) // QSPI_IAR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => iar,
                    writeCallback: (_, val) => iar = (uint)val, name: "QSPI_IAR");

            RegistersCollection.DefineRegister(0x34) // QSPI_ICR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => icr,
                    writeCallback: (_, val) => icr = (uint)val & 0x00FF00FFu, name: "QSPI_ICR");

            RegistersCollection.DefineRegister(0x38) // QSPI_IFR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ifr,
                    writeCallback: (_, val) =>
                    {
                        ifr = (uint)val;
                        if(IsEnabled)
                        {
                            // Trigger instruction frame completion
                            sr |= (SrInstre | SrCsr | SrCss);
                            UpdateInterrupts();
                        }
                    }, name: "QSPI_IFR");

            RegistersCollection.DefineRegister(0x40) // QSPI_SMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => smr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x40)) smr = (uint)val & 0x00000003u;
                    }, name: "QSPI_SMR");

            RegistersCollection.DefineRegister(0x44) // QSPI_SKR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection(0x44)) skr = (uint)val;
                }, name: "QSPI_SKR");

            RegistersCollection.DefineRegister(0xE4) // QSPI_WPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & WpmrWpenMask,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == WpmrWpKey)
                        {
                            wpmr = v & WpmrWpenMask;
                        }
                        else if((wpmr & WpmrWpenMask) != 0)
                        {
                            wpsr = (0xE4u << 8) | 1u;
                        }
                    }, name: "QSPI_WPMR");

            RegistersCollection.DefineRegister(0xE8) // QSPI_WPSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0; // Read-to-Clear
                    return v;
                }, name: "QSPI_WPSR");

            RegistersCollection.DefineRegister(0xFC) // QSPI_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000110u, name: "QSPI_VERSION");
        }

        private uint mr;
        private uint rdr;
        private uint tdr;
        private uint sr;
        private uint imr;
        private uint scr;
        private uint iar;
        private uint icr;
        private uint ifr;
        private uint smr;
        private uint skr;
        private uint wpmr;
        private uint wpsr;

        private const uint CrQspien = 1u << 0;
        private const uint CrQspidis = 1u << 1;
        private const uint CrSwrst = 1u << 7;
        private const uint CrLastxfer = 1u << 24;

        private const uint MrSmm = 1u << 0;
        private const uint MrLlb = 1u << 1;

        private const uint SrRdrf = 1u << 0;
        private const uint SrTdre = 1u << 1;
        private const uint SrTxempty = 1u << 2;
        private const uint SrCsr = 1u << 8;
        private const uint SrCss = 1u << 9;
        private const uint SrInstre = 1u << 10;
        private const uint SrQspiens = 1u << 24;
        private const uint SrClearMask = 0x00000508u; // OVRES, CSR, INSTRE
        private const uint IntMask = 0x0000070Fu;

        private const uint WpmrWpKey = 0x51535000u; // "QSP"
        private const uint WpmrWpenMask = 1u << 0;
        private const uint WpsrWpvsMask = 1u << 0;
    }

    public class SAME70_QSPI_XIP : IDoubleWordPeripheral, IWordPeripheral, IBytePeripheral, IKnownSize
    {
        public SAME70_QSPI_XIP(SAME70_QSPI controller)
        {
            this.controller = controller;
        }

        public void Reset()
        {
        }

        public long Size => SAME70_QSPI.XipSize;

        public uint ReadDoubleWord(long offset)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode)
            {
                return 0u;
            }
            if(offset < 0 || offset + 3 >= controller.XipFlash.Length) return 0u;
            return (uint)(controller.XipFlash[offset] |
                          (controller.XipFlash[offset + 1] << 8) |
                          (controller.XipFlash[offset + 2] << 16) |
                          (controller.XipFlash[offset + 3] << 24));
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode)
            {
                return;
            }
            if(offset < 0 || offset + 3 >= controller.XipFlash.Length) return;
            controller.XipFlash[offset] = (byte)(value & 0xFF);
            controller.XipFlash[offset + 1] = (byte)((value >> 8) & 0xFF);
            controller.XipFlash[offset + 2] = (byte)((value >> 16) & 0xFF);
            controller.XipFlash[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        public ushort ReadWord(long offset)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode) return 0;
            if(offset < 0 || offset + 1 >= controller.XipFlash.Length) return 0;
            return (ushort)(controller.XipFlash[offset] | (controller.XipFlash[offset + 1] << 8));
        }

        public void WriteWord(long offset, ushort value)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode) return;
            if(offset < 0 || offset + 1 >= controller.XipFlash.Length) return;
            controller.XipFlash[offset] = (byte)(value & 0xFF);
            controller.XipFlash[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        public byte ReadByte(long offset)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode) return 0;
            if(offset < 0 || offset >= controller.XipFlash.Length) return 0;
            return controller.XipFlash[offset];
        }

        public void WriteByte(long offset, byte value)
        {
            if(!controller.IsEnabled || !controller.IsSerialMemoryMode) return;
            if(offset < 0 || offset >= controller.XipFlash.Length) return;
            controller.XipFlash[offset] = value;
        }

        private readonly SAME70_QSPI controller;
    }
}
