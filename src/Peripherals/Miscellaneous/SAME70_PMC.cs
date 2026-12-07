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

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_PMC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_PMC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            pcsr0 = 0;
            pcsr1 = 0;
            scsr = 0x01; // Processor clock enabled by default
            mckr = 0x01; // Main clock selected
            wpmr = 0;
            wpsr = 0;
            mor = 0x00000008u;  // MOSCRCEN=1 per DS60001527D §31.20.7
            uckr = 0;
            pllar = 0x3F00;
            usb = 0;
            System.Array.Clear(pck, 0, pck.Length);
            fsmr = 0;
            fspr = 0;
            slpwkSr0 = 0;
            slpwkAsr0 = 0;
            slpwkSr1 = 0;
            slpwkAsr1 = 0;
            slpwkAipr = 0;
            ocr = 0x00404040u;
            pcr = 0;
            System.Array.Clear(pcrPid, 0, pcrPid.Length);
            sr = 0x00030008u; // MOSCRCS | MOSCSELS | MCKRDY per DS60001527D §31.20.17
            imr = 0;
            UpdateInterrupts();
        }

        public long Size => 0x200;

        public GPIO IRQ { get; }

        public bool IsPeripheralClockEnabled(int peripheralId)
        {
            if(peripheralId >= 0 && peripheralId < 32)
            {
                return (pcsr0 & (1u << peripheralId)) != 0;
            }
            if(peripheralId >= 32 && peripheralId < 64)
            {
                return (pcsr1 & (1u << (peripheralId - 32))) != 0;
            }
            return false;
        }

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & WpmrWpenMask) != 0)
            {
                wpsr = WpsrWpvsMask | ((offset & 0xFFFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 PMC: Write Protect violation at offset 0x{0:X4}", offset);
                return false;
            }
            return true;
        }

        private void UpdateInterrupts()
        {
            IRQ.Set((sr & imr) != 0);
        }

        private void DefineRegisters()
        {
            Registers.SystemClockEnable.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.SystemClockEnable))
                    {
                        scsr |= (uint)val;
                    }
                }, name: "PMC_SCER");

            Registers.SystemClockDisable.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.SystemClockDisable))
                    {
                        scsr &= ~(uint)val;
                    }
                }, name: "PMC_SCDR");

            Registers.SystemClockStatus.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => scsr, name: "PMC_SCSR");

            Registers.PeripheralClockEnable0.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.PeripheralClockEnable0))
                    {
                        pcsr0 |= (uint)val;
                    }
                }, name: "PMC_PCER0");

            Registers.PeripheralClockDisable0.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.PeripheralClockDisable0))
                    {
                        pcsr0 &= ~(uint)val;
                    }
                }, name: "PMC_PCDR0");

            Registers.PeripheralClockStatus0.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => pcsr0, name: "PMC_PCSR0");

            Registers.MainOscillator.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mor & 0x0700FFFFu,
                    writeCallback: (_, val) =>
                    {
                        if(!CheckWriteProtection((uint)Registers.MainOscillator)) return;
                        uint v = (uint)val;
                        if(((v >> 16) & 0xFF) == 0x37)
                        {
                            mor = v & 0x0700FFFFu;
                            if((mor & 0x01) != 0)
                            {
                                sr |= (1u << 0); // MOSCXTS
                            }
                            else
                            {
                                sr &= ~(1u << 0);
                            }
                            if((mor & (1u << 3)) != 0)
                            {
                                sr |= (1u << 17); // MOSCRCS
                            }
                            else
                            {
                                sr &= ~(1u << 17);
                            }
                            sr |= (1u << 16); // MOSCSELS
                            UpdateInterrupts();
                        }
                    }, name: "CKGR_MOR");

            Registers.MainClockFreq.Define(this)
                .WithValueField(0, 32, FieldMode.Read,
                    valueProviderCallback: _ => (1u << 16) | 6000u,
                    name: "CKGR_MCFR");

            Registers.Plla.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => pllar,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.Plla))
                        {
                            pllar = (uint)val & 0x27FF3FFFu;
                            // DS60001527D §31.20.11: Bit 29 (ONE)=1, MULA > 0, and DIVA > 0 required to lock PLLA
                            if((pllar & (1u << 29)) != 0 && ((pllar >> 16) & 0x7FF) > 0 && (pllar & 0xFFu) > 0)
                            {
                                sr |= (1u << 1); // LOCKA
                            }
                            else
                            {
                                sr &= ~(1u << 1);
                            }
                            UpdateInterrupts();
                        }
                    }, name: "CKGR_PLLAR");

            Registers.MasterClock.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mckr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.MasterClock))
                        {
                            mckr = (uint)val & 0x00002373u;
                            sr |= (1u << 3); // MCKRDY
                            UpdateInterrupts();
                        }
                    }, name: "PMC_MCKR");

            Registers.InterruptEnable.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr = (imr | (uint)val) & 0x0027FF4Bu;
                    UpdateInterrupts();
                }, name: "PMC_IER");

            Registers.InterruptDisable.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr = (imr & ~(uint)val) & 0x0027FF4Bu;
                    UpdateInterrupts();
                }, name: "PMC_IDR");

            Registers.Status.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "PMC_SR");

            Registers.InterruptMask.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "PMC_IMR");

            Registers.WriteProtectionMode.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & WpmrWpenMask,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == WpmrWpKey)
                        {
                            wpmr = v & WpmrWpenMask;
                        }
                        else
                        {
                            if((wpmr & WpmrWpenMask) != 0)
                            {
                                wpsr = 1u | (0xE4u << 8);
                            }
                            this.Log(LogLevel.Warning, "ATSAME70 PMC: Invalid WPMR key 0x{0:X8}", v);
                        }
                    }, name: "PMC_WPMR");

            Registers.WriteProtectionStatus.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0; // Read-to-Clear (RC)
                    return v;
                }, name: "PMC_WPSR");

            Registers.PeripheralClockEnable1.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.PeripheralClockEnable1))
                    {
                        pcsr1 |= (uint)val;
                    }
                }, name: "PMC_PCER1");

            Registers.PeripheralClockDisable1.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(CheckWriteProtection((uint)Registers.PeripheralClockDisable1))
                    {
                        pcsr1 &= ~(uint)val;
                    }
                }, name: "PMC_PCDR1");

            Registers.PeripheralClockStatus1.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => pcsr1, name: "PMC_PCSR1");

            Registers.UsbClock.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => usb,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.UsbClock))
                        {
                            usb = (uint)val & 0x00000F01u;
                        }
                    }, name: "PMC_USB");

            for(int i = 0; i < 8; i++)
            {
                int idx = i;
                ((Registers)((long)Registers.ProgrammableClock0 + idx * 4)).Define(this)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => pck[idx],
                        writeCallback: (_, val) =>
                        {
                            uint off = (uint)((long)Registers.ProgrammableClock0 + idx * 4);
                            if(CheckWriteProtection(off))
                            {
                                pck[idx] = (uint)val & 0x00000FF7u;
                                sr |= (1u << (8 + idx));
                                UpdateInterrupts();
                            }
                        }, name: $"PMC_PCK{idx}");
            }

            Registers.FastStartupMode.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => fsmr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.FastStartupMode))
                        {
                            fsmr = (uint)val & 0x003FFFFFu;
                        }
                    }, name: "PMC_FSMR");

            Registers.FastStartupPolarity.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => fspr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.FastStartupPolarity))
                        {
                            fspr = (uint)val & 0x0000FFFFu;
                        }
                    }, name: "PMC_FSPR");

            Registers.PeripheralControl.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => pcr,
                    writeCallback: (_, val) =>
                    {
                        if(!CheckWriteProtection((uint)Registers.PeripheralControl))
                        {
                            return;
                        }
                        uint v = (uint)val;
                        uint pid = v & 0x7Fu;
                        if((v & (1u << 12)) != 0) // CMD = 1 writes
                        {
                            if(pid < 64)
                            {
                                pcrPid[pid] = v & ~(1u << 12);
                                if(pid < 32)
                                {
                                    if((v & (1u << 28)) != 0) pcsr0 |= (1u << (int)pid);
                                    else pcsr0 &= ~(1u << (int)pid);
                                }
                                else
                                {
                                    if((v & (1u << 28)) != 0) pcsr1 |= (1u << (int)(pid - 32));
                                    else pcsr1 &= ~(1u << (int)(pid - 32));
                                }
                            }
                            pcr = v;
                        }
                        else
                        {
                            if(pid < 64)
                            {
                                pcr = (pcrPid[pid] & ~0x7Fu) | pid;
                            }
                            else
                            {
                                pcr = pid;
                            }
                        }
                    }, name: "PMC_PCR");

            Registers.OscillatorCalibration.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ocr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.OscillatorCalibration))
                        {
                            ocr = (uint)val & 0x00FFFFFFu;
                        }
                    }, name: "PMC_OCR");

            Registers.UtmiClock.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => uckr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection((uint)Registers.UtmiClock))
                        {
                            uckr = (uint)val & 0x01F10000u; // UPLLEN(16), UPLLCOUNT(23:20), BIASEN(24)
                            if((uckr & (1u << 16)) != 0)
                            {
                                sr |= (1u << 6); // LOCKU
                            }
                            else
                            {
                                sr &= ~(1u << 6);
                            }
                            UpdateInterrupts();
                        }
                    }, name: "CKGR_UCKR");

            Registers.Version.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000401u, name: "PMC_VERSION");

            RegistersCollection.DefineRegister(0x114).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(CheckWriteProtection(0x114)) slpwkSr0 |= (uint)v; }, name: "PMC_SLPWK_ER0");
            RegistersCollection.DefineRegister(0x118).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(CheckWriteProtection(0x118)) slpwkSr0 &= ~(uint)v; }, name: "PMC_SLPWK_DR0");
            RegistersCollection.DefineRegister(0x11C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => slpwkSr0, name: "PMC_SLPWK_SR0");
            RegistersCollection.DefineRegister(0x120).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => slpwkAsr0, name: "PMC_SLPWK_ASR0");
            RegistersCollection.DefineRegister(0x134).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(CheckWriteProtection(0x134)) slpwkSr1 |= (uint)v; }, name: "PMC_SLPWK_ER1");
            RegistersCollection.DefineRegister(0x138).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(CheckWriteProtection(0x138)) slpwkSr1 &= ~(uint)v; }, name: "PMC_SLPWK_DR1");
            RegistersCollection.DefineRegister(0x13C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => slpwkSr1, name: "PMC_SLPWK_SR1");
            RegistersCollection.DefineRegister(0x140).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => slpwkAsr1, name: "PMC_SLPWK_ASR1");
            RegistersCollection.DefineRegister(0x144).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => slpwkAipr, name: "PMC_SLPWK_AIPR");
        }

        private uint scsr;
        private uint pcsr0;
        private uint pcsr1;
        private uint uckr;
        private uint mor;
        private uint pllar;
        private uint mckr;
        private uint usb;
        private readonly uint[] pck = new uint[8];
        private uint fsmr;
        private uint fspr;
        private uint slpwkSr0, slpwkAsr0, slpwkSr1, slpwkAsr1, slpwkAipr;
        private uint ocr;
        private uint pcr;
        private readonly uint[] pcrPid = new uint[64];
        private uint sr;
        private uint imr;
        private uint wpmr;
        private uint wpsr;

        private const uint WpmrWpKey = 0x504D4300u; // "PMC"
        private const uint WpmrWpenMask = 1u << 0;
        private const uint WpsrWpvsMask = 1u << 0;

        private enum Registers : long
        {
            SystemClockEnable = 0x000,
            SystemClockDisable = 0x004,
            SystemClockStatus = 0x008,
            PeripheralClockEnable0 = 0x010,
            PeripheralClockDisable0 = 0x014,
            PeripheralClockStatus0 = 0x018,
            UtmiClock = 0x01C,
            MainOscillator = 0x020,
            MainClockFreq = 0x024,
            Plla = 0x028,
            MasterClock = 0x030,
            UsbClock = 0x038,
            ProgrammableClock0 = 0x040,
            InterruptEnable = 0x060,
            InterruptDisable = 0x064,
            Status = 0x068,
            InterruptMask = 0x06C,
            FastStartupMode = 0x070,
            FastStartupPolarity = 0x074,
            WriteProtectionMode = 0x0E4,
            WriteProtectionStatus = 0x0E8,
            Version = 0x0FC,
            PeripheralClockEnable1 = 0x100,
            PeripheralClockDisable1 = 0x104,
            PeripheralClockStatus1 = 0x108,
            PeripheralControl = 0x10C,
            OscillatorCalibration = 0x110,
        }
    }
}
