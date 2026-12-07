//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Analog
{
    public class SAME70_DACC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_DACC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DmaRequest = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            mr = 0;
            trigr = 0;
            chsr = 0;
            cdr[0] = 0;
            cdr[1] = 0;
            imr = 0;
            isr = 0; // Reset value is 0 per DS60001527D §53.7.11
            acr = 0;
            wpmr = 0;
            wpsr = 0;
            chOutput[0] = 0;
            chOutput[1] = 0;
            IRQ.Unset();
            DmaRequest.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }
        public GPIO DmaRequest { get; }

        public ushort GetChannelOutput(int channel) => (channel >= 0 && channel < 2) ? chOutput[channel] : (ushort)0;

        private void UpdateInterrupts()
        {
            IRQ.Set((isr & imr) != 0);
        }

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & WpmrWpenMask) != 0)
            {
                wpsr = WpsrWpvsMask | ((offset & 0xFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 DACC: Write Protect violation at offset 0x{0:X2}", offset);
                return false;
            }
            return true;
        }

        private void ConvertChannel(int ch, ushort val12)
        {
            ushort masked = (ushort)(val12 & 0x0FFFu);
            chOutput[ch] = masked;
            if((mr & (1u << 23)) != 0 && ch == 0) // DACC_MR.DIFF: complementary Ch1 output
            {
                chOutput[1] = (ushort)(0x0FFFu - masked);
            }
            isr |= (ch == 0) ? (IntEoc0 | IntTxrdy0) : (IntEoc1 | IntTxrdy1);
            chsr |= (ch == 0) ? ChsrDacrdy0 : ChsrDacrdy1;
            UpdateInterrupts();
            DmaRequest.Set(true);
            DmaRequest.Set(false);
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // DACC_CR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(((uint)val & 0x1u) != 0) // SWRST (preserves WPMR/WPSR)
                    {
                        mr = 0; trigr = 0; chsr = 0; cdr[0] = 0; cdr[1] = 0;
                        imr = 0; isr = 0; acr = 0; chOutput[0] = 0; chOutput[1] = 0;
                        UpdateInterrupts();
                        DmaRequest.Unset();
                    }
                }, name: "DACC_CR");

            RegistersCollection.DefineRegister(0x04) // DACC_MR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x04))
                        {
                            uint next = (uint)val & 0x0F800033u;
                            if(chsr != 0)
                            {
                                next = (next & ~MrWord) | (mr & MrWord);
                            }
                            mr = next;
                        }
                    }, name: "DACC_MR");

            RegistersCollection.DefineRegister(0x08) // DACC_TRIGR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => trigr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x08))
                        {
                            trigr = (uint)val & 0x00770773u;
                        }
                    }, name: "DACC_TRIGR");

            RegistersCollection.DefineRegister(0x10) // DACC_CHER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & Ch0) != 0)
                    {
                        chsr |= (Ch0 | ChsrDacrdy0);
                        isr |= IntTxrdy0;
                    }
                    if((v & Ch1) != 0)
                    {
                        chsr |= (Ch1 | ChsrDacrdy1);
                        isr |= IntTxrdy1;
                    }
                    UpdateInterrupts();
                }, name: "DACC_CHER");

            RegistersCollection.DefineRegister(0x14) // DACC_CHDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & Ch0) != 0)
                    {
                        chsr &= ~(Ch0 | ChsrDacrdy0);
                        isr &= ~(IntTxrdy0 | IntEoc0);
                    }
                    if((v & Ch1) != 0)
                    {
                        chsr &= ~(Ch1 | ChsrDacrdy1);
                        isr &= ~(IntTxrdy1 | IntEoc1);
                    }
                    UpdateInterrupts();
                }, name: "DACC_CHDR");

            RegistersCollection.DefineRegister(0x18) // DACC_CHSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => chsr, name: "DACC_CHSR");

            RegistersCollection.DefineRegister(0x1C) // DACC_CDR0
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((chsr & Ch0) == 0)
                    {
                        this.Log(LogLevel.Warning, "ATSAME70 DACC: Ignored write to disabled Ch0");
                        return;
                    }
                    if((mr & MrWord) != 0)
                    {
                        // Word Transfer Mode: two 12-bit samples into Ch0 FIFO
                        ConvertChannel(0, (ushort)(v & 0x0FFFu));
                        cdr[0] = (v >> 16) & 0x0FFFu;
                        ConvertChannel(0, (ushort)cdr[0]);
                    }
                    else
                    {
                        cdr[0] = v & 0x0FFFu;
                        ConvertChannel(0, (ushort)cdr[0]);
                    }
                }, name: "DACC_CDR0");

            RegistersCollection.DefineRegister(0x20) // DACC_CDR1
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if((chsr & Ch1) == 0)
                    {
                        this.Log(LogLevel.Warning, "ATSAME70 DACC: Ignored write to disabled Ch1");
                        return;
                    }
                    uint v = (uint)val;
                    if((mr & MrWord) != 0)
                    {
                        ConvertChannel(1, (ushort)(v & 0x0FFFu));
                        cdr[1] = (v >> 16) & 0x0FFFu;
                        ConvertChannel(1, (ushort)cdr[1]);
                    }
                    else
                    {
                        cdr[1] = v & 0x0FFFu;
                        ConvertChannel(1, (ushort)cdr[1]);
                    }
                }, name: "DACC_CDR1");

            RegistersCollection.DefineRegister(0x24) // DACC_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr |= ((uint)val & 0x33u);
                    UpdateInterrupts();
                }, name: "DACC_IER");

            RegistersCollection.DefineRegister(0x28) // DACC_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr &= ~((uint)val & 0x33u);
                    UpdateInterrupts();
                }, name: "DACC_IDR");

            RegistersCollection.DefineRegister(0x2C) // DACC_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "DACC_IMR");

            RegistersCollection.DefineRegister(0x30) // DACC_ISR (EOC0/1 read-to-clear)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr;
                    isr &= ~(IntEoc0 | IntEoc1);
                    UpdateInterrupts();
                    return v;
                }, name: "DACC_ISR");

            RegistersCollection.DefineRegister(0x94) // DACC_ACR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => acr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x94))
                        {
                            acr = (uint)val & 0x0Fu;
                        }
                    }, name: "DACC_ACR");

            RegistersCollection.DefineRegister(0xE4) // DACC_WPMR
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
                            wpsr = WpsrWpvsMask | (0xE4u << 8);
                        }
                    }, name: "DACC_WPMR");

            RegistersCollection.DefineRegister(0xE8) // DACC_WPSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0; // Read-to-Clear (RC)
                    return v;
                }, name: "DACC_WPSR");

            RegistersCollection.DefineRegister(0xFC) // DACC_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000101u, name: "DACC_VERSION");
        }

        private uint mr;
        private uint trigr;
        private uint chsr;
        private readonly uint[] cdr = new uint[2];
        private uint imr;
        private uint isr;
        private uint acr;
        private uint wpmr;
        private uint wpsr;
        private readonly ushort[] chOutput = new ushort[2];

        private const uint MrWord = 1u << 4;
        private const uint Ch0 = 1u << 0;
        private const uint Ch1 = 1u << 1;
        private const uint ChsrDacrdy0 = 1u << 8;
        private const uint ChsrDacrdy1 = 1u << 9;
        private const uint IntTxrdy0 = 1u << 0;
        private const uint IntTxrdy1 = 1u << 1;
        private const uint IntEoc0 = 1u << 4;
        private const uint IntEoc1 = 1u << 5;
        private const uint WpmrWpKey = 0x44414300u; // "DAC"
        private const uint WpmrWpenMask = 1u << 0;
        private const uint WpsrWpvsMask = 1u << 0;
    }
}
