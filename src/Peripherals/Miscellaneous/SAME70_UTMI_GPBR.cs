//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_UTMI : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_UTMI(IMachine machine) : base(machine)
        {
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            ohciicr = 0;
            cktrim = 0x00010000u; // DS60001527D §20.3.2 reset
        }

        public long Size => 0x40;

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x10) // UTMI_OHCIICR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ohciicr,
                    writeCallback: (_, val) => ohciicr = (uint)val & 0x00800007u,
                    name: "UTMI_OHCIICR");

            RegistersCollection.DefineRegister(0x30) // UTMI_CKTRIM
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cktrim,
                    writeCallback: (_, val) => cktrim = (uint)val & 0x00010003u,
                    name: "UTMI_CKTRIM");
        }

        private uint ohciicr;
        private uint cktrim;
    }

    public class SAME70_GPBR : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_GPBR(IMachine machine) : base(machine)
        {
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            System.Array.Clear(gpbr, 0, gpbr.Length);
        }

        public long Size => 0x50;

        private void DefineRegisters()
        {
            for(int i = 0; i < 8; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(idx * 4)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => gpbr[idx],
                        writeCallback: (_, val) => gpbr[idx] = (uint)val,
                        name: $"SYS_GPBR{idx}");
            }
        }

        private readonly uint[] gpbr = new uint[8];
    }
}
