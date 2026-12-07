//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_SUPC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_SUPC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            smmr = 0;
            mr = 0x00005A00u;
            wumr = 0;
            wuir = 0;
            sr = 0;
            IRQ.Unset();
        }

        public long Size => 0x20;
        public GPIO IRQ { get; }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // SUPC_CR (WO)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v >> 24) == 0xA5u)
                    {
                        if((v & (1u << 3)) != 0) // XTALSEL
                        {
                            sr |= (1u << 7); // OSCSEL = 1
                        }
                    }
                    else
                    {
                        this.Log(LogLevel.Warning, "ATSAME70 SUPC: Invalid CR key 0x{0:X2} (expected 0xA5)", v >> 24);
                    }
                }, name: "SUPC_CR");

            RegistersCollection.DefineRegister(0x04) // SUPC_SMMR
                .WithValueField(0, 32, valueProviderCallback: _ => smmr, writeCallback: (_, v) => smmr = (uint)v & 0x0000370Fu, name: "SUPC_SMMR");

            RegistersCollection.DefineRegister(0x08) // SUPC_MR
                .WithValueField(0, 32, valueProviderCallback: _ => mr, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v >> 24) == 0xA5u)
                    {
                        mr = v & 0x00FFFFFFu;
                    }
                }, name: "SUPC_MR");

            RegistersCollection.DefineRegister(0x0C) // SUPC_WUMR
                .WithValueField(0, 32, valueProviderCallback: _ => wumr, writeCallback: (_, v) => wumr = (uint)v & 0x000770EEu, name: "SUPC_WUMR");

            RegistersCollection.DefineRegister(0x10) // SUPC_WUIR
                .WithValueField(0, 32, valueProviderCallback: _ => wuir, writeCallback: (_, v) => wuir = (uint)v & 0x3FFF3FFFu, name: "SUPC_WUIR");

            RegistersCollection.DefineRegister(0x14) // SUPC_SR (RO, RC bits 0,1,3,4,6 -> 0x5B)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = sr;
                    sr &= ~0x5Bu;
                    IRQ.Unset();
                    return v;
                }, name: "SUPC_SR");
        }

        private uint smmr, mr, wumr, wuir, sr;
    }
}
