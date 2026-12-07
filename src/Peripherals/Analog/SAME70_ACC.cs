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
    public class SAME70_ACC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_ACC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            mr = 0;
            imr = 0;
            isr = 0;
            acr = 0;
            wpmr = 0;
            wpsr = 0;
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        private void UpdateInterrupts()
        {
            IRQ.Set((isr & imr & 0x1u) != 0);
        }

        private void EvaluateComparison()
        {
            if((mr & (1u << 8)) == 0) // ACEN == 0
            {
                isr &= ~((1u << 1) | (1u << 31));
                UpdateInterrupts();
                return;
            }
            uint selminus = mr & 0x7u;
            uint selplus = (mr >> 4) & 0x7u;
            bool sco = selplus > selminus;
            if((mr & (1u << 12)) != 0) // INV
            {
                sco = !sco;
            }
            bool prevSco = (isr & (1u << 1)) != 0;
            if(sco)
            {
                isr |= (1u << 1);
            }
            else
            {
                isr &= ~(1u << 1);
            }
            uint edgetyp = (mr >> 9) & 0x3u;
            bool edgeHit = (edgetyp == 0 && !prevSco && sco) ||
                           (edgetyp == 1 && prevSco && !sco) ||
                           (edgetyp == 2 && prevSco != sco);
            if(edgeHit)
            {
                isr |= 0x1u; // CE
            }
            UpdateInterrupts();
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // ACC_CR (Write-Only)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(((uint)val & 0x1u) != 0)
                    {
                        mr = 0;
                        imr = 0;
                        isr = 0;
                        acr = 0;
                        UpdateInterrupts();
                    }
                }, name: "ACC_CR");

            RegistersCollection.DefineRegister(0x04) // ACC_MR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) =>
                    {
                        if((wpmr & 0x1u) != 0)
                        {
                            wpsr = 0x1u | (0x04u << 8);
                            return;
                        }
                        mr = (uint)val & 0x00007777u;
                        EvaluateComparison();
                    }, name: "ACC_MR");

            RegistersCollection.DefineRegister(0x24) // ACC_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr |= (uint)val & 0x1u;
                    UpdateInterrupts();
                }, name: "ACC_IER");

            RegistersCollection.DefineRegister(0x28) // ACC_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr &= ~((uint)val & 0x1u);
                    UpdateInterrupts();
                }, name: "ACC_IDR");

            RegistersCollection.DefineRegister(0x2C) // ACC_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "ACC_IMR");

            RegistersCollection.DefineRegister(0x30) // ACC_ISR (CE bit 0 is Read-to-Clear)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr;
                    isr &= ~0x1u;
                    UpdateInterrupts();
                    return v;
                }, name: "ACC_ISR");

            RegistersCollection.DefineRegister(0x94) // ACC_ACR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => acr,
                    writeCallback: (_, val) =>
                    {
                        if((wpmr & 0x1u) != 0)
                        {
                            wpsr = 0x1u | (0x94u << 8);
                            return;
                        }
                        acr = (uint)val & 0x00000007u;
                    }, name: "ACC_ACR");

            RegistersCollection.DefineRegister(0xE4) // ACC_WPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & 0x1u,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == 0x41434300u) // "ACC"
                        {
                            wpmr = v & 0x1u;
                        }
                        else if((wpmr & 0x1u) != 0)
                        {
                            wpsr = 0x1u | (0xE4u << 8);
                        }
                    }, name: "ACC_WPMR");

            RegistersCollection.DefineRegister(0xE8) // ACC_WPSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "ACC_WPSR");

            RegistersCollection.DefineRegister(0xFC) // ACC_VER
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000110u, name: "ACC_VER");
        }

        private uint mr;
        private uint imr;
        private uint isr;
        private uint acr;
        private uint wpmr;
        private uint wpsr;
    }
}
