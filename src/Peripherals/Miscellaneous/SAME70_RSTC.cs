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
    public class SAME70_RSTC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_RSTC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            sr = (3u << 8) | (1u << 16); // RSTTYP = 3 (Software Reset post-boot), NRSTL = 1
            mr = 0x01u;
            IRQ.Unset();
        }

        public long Size => 0x10;
        public GPIO IRQ { get; }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v >> 24) == 0xA5u)
                    {
                        if((v & 0x1u) != 0) // PROCRST
                        {
                            sr = (3u << 8) | (1u << 16); // RSTTYP = 3 (Software Reset), NRSTL = 1
                        }
                    }
                    else
                    {
                        this.Log(LogLevel.Warning, "ATSAME70 RSTC: Invalid CR key 0x{0:X2} (expected 0xA5)", v >> 24);
                    }
                }, name: "RSTC_CR");

            RegistersCollection.DefineRegister(0x04)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = sr;
                    sr &= ~1u; // URSTS is cleared on read per DS60001527D §16.5.2
                    return v;
                }, name: "RSTC_SR");

            RegistersCollection.DefineRegister(0x08)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v >> 24) == 0xA5u)
                        {
                            mr = v & 0x00000F11u;
                        }
                    }, name: "RSTC_MR");
        }

        private uint sr;
        private uint mr;
    }
}
