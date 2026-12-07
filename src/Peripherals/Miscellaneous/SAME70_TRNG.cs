//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_TRNG : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_TRNG(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            enabled = false;
            imr = 0;
            isr = 0;
            seed = 0x5A3C9617u;
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // TRNG_CR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if(((v >> 8) & 0xFFFFFFu) != 0x524E47u) // "RNG"
                    {
                        return;
                    }
                    enabled = (v & 0x01u) != 0;
                    if(enabled)
                    {
                        isr |= 0x01u; // DATRDY
                    }
                    else
                    {
                        isr &= ~0x01u;
                    }
                    IRQ.Set((isr & imr) != 0);
                }, name: "TRNG_CR");

            RegistersCollection.DefineRegister(0x10) // TRNG_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr |= (uint)v & 0x01u; IRQ.Set((isr & imr) != 0); }, name: "TRNG_IER");

            RegistersCollection.DefineRegister(0x14) // TRNG_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr &= ~((uint)v & 0x01u); IRQ.Set((isr & imr) != 0); }, name: "TRNG_IDR");

            RegistersCollection.DefineRegister(0x18) // TRNG_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "TRNG_IMR");

            RegistersCollection.DefineRegister(0x1C) // TRNG_ISR (RC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr;
                    isr = 0;
                    IRQ.Unset();
                    return v;
                }, name: "TRNG_ISR");

            RegistersCollection.DefineRegister(0x50) // TRNG_ODATA
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    if(!enabled)
                    {
                        return 0u;
                    }
                    seed ^= seed << 13;
                    seed ^= seed >> 17;
                    seed ^= seed << 5;
                    isr |= 0x01u; // Next sample ready
                    IRQ.Set((isr & imr) != 0);
                    return seed == 0 ? 0x12345678u : seed;
                }, name: "TRNG_ODATA");

            RegistersCollection.DefineRegister(0xFC) // TRNG_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000101u, name: "TRNG_VERSION");
        }

        private bool enabled;
        private uint imr;
        private uint isr;
        private uint seed;
    }
}
