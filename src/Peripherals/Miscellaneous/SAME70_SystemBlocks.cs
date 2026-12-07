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
    public class SAME70_WpmrBlock : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_WpmrBlock(IMachine machine, uint wpKey, long size = 0x100) : base(machine)
        {
            this.wpKey = wpKey & 0xFFFFFF00u;
            this.Size = size;
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            System.Array.Clear(regs, 0, regs.Length);
            wpmr = 0;
            wpsr = 0;
            imr = 0;
            sr = 0;
            IRQ.Unset();
        }

        public long Size { get; }

        public GPIO IRQ { get; }

        protected void UpdateInterrupts() => IRQ.Set((sr & imr) != 0);

        protected virtual void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0xE4) // WPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & 0x1u,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == wpKey)
                        {
                            wpmr = v & 0x1u;
                        }
                        else if((wpmr & 0x1u) != 0)
                        {
                            wpsr = 0x1u | (0xE4u << 8);
                        }
                    }, name: "WPMR");

            RegistersCollection.DefineRegister(0xE8) // WPSR (Read-to-Clear)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "WPSR");
        }

        protected bool CheckWp(uint offset)
        {
            if((wpmr & 0x1u) != 0)
            {
                wpsr = 0x1u | ((offset & 0xFFFFu) << 8);
                return false;
            }
            return true;
        }

        protected readonly uint[] regs = new uint[64];
        protected uint wpmr, wpsr, imr, sr;
        private readonly uint wpKey;
    }

    public class SAME70_SMC : SAME70_WpmrBlock
    {
        public SAME70_SMC(IMachine machine) : base(machine, 0x534D4300u, 0x100)
        {
            for(int cs = 0; cs < 4; cs++)
            {
                for(int r = 0; r < 4; r++)
                {
                    int off = cs * 0x10 + r * 4;
                    int idx = off >> 2;
                    uint mask = r == 0 ? 0x3F3F3F3Fu : (r == 1 ? 0x7F7F7F7Fu : (r == 2 ? 0x01FF01FFu : 0xFFFFFFFFu));
                    RegistersCollection.DefineRegister(off)
                        .WithValueField(0, 32,
                            valueProviderCallback: _ => regs[idx],
                            writeCallback: (_, v) => { if(CheckWp((uint)off)) regs[idx] = (uint)v & mask; },
                            name: $"SMC_CS{cs}_R{r}");
                }
            }
            RegistersCollection.DefineRegister(0x80).WithValueField(0, 32, valueProviderCallback: _ => regs[0x20], writeCallback: (_, v) => { if(CheckWp(0x80)) regs[0x20] = (uint)v & 0x000F0001u; }, name: "SMC_OCMS");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000102u, name: "SMC_VERSION");
        }
    }

    public class SAME70_SSC : SAME70_WpmrBlock
    {
        public SAME70_SSC(IMachine machine) : base(machine, 0x53534300u, 0x100)
        {
            RegistersCollection.DefineRegister(0x00).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(((uint)v & 0x8000u) != 0) { System.Array.Clear(regs, 0, regs.Length); sr = 0; imr = 0; UpdateInterrupts(); } }, name: "SSC_CR");
            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, valueProviderCallback: _ => regs[1], writeCallback: (_, v) => { if(CheckWp(0x04)) regs[1] = (uint)v & 0x00000FFFu; }, name: "SSC_CMR");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, valueProviderCallback: _ => regs[4], writeCallback: (_, v) => { if(CheckWp(0x10)) regs[4] = (uint)v & 0xFFFF1FFFu; }, name: "SSC_RCMR");
            RegistersCollection.DefineRegister(0x14).WithValueField(0, 32, valueProviderCallback: _ => regs[5], writeCallback: (_, v) => { if(CheckWp(0x14)) regs[5] = (uint)v & 0xF17F0FBFu; }, name: "SSC_RFMR");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, valueProviderCallback: _ => regs[6], writeCallback: (_, v) => { if(CheckWp(0x18)) regs[6] = (uint)v & 0xFFFF0FFFu; }, name: "SSC_TCMR");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, valueProviderCallback: _ => regs[7], writeCallback: (_, v) => { if(CheckWp(0x1C)) regs[7] = (uint)v & 0xF1FF0FBFu; }, name: "SSC_TFMR");
            RegistersCollection.DefineRegister(0x40).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "SSC_SR");
            RegistersCollection.DefineRegister(0x44).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0x00000F33u; UpdateInterrupts(); }, name: "SSC_IER");
            RegistersCollection.DefineRegister(0x48).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0x00000F33u; UpdateInterrupts(); }, name: "SSC_IDR");
            RegistersCollection.DefineRegister(0x4C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "SSC_IMR");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000412u, name: "SSC_VERSION");
        }
    }

    public class SAME70_ISI : SAME70_WpmrBlock
    {
        public SAME70_ISI(IMachine machine) : base(machine, 0x49534900u, 0x100)
        {
            RegistersCollection.DefineRegister(0x00).WithValueField(0, 32, valueProviderCallback: _ => regs[0], writeCallback: (_, v) => { if(CheckWp(0x00)) regs[0] = (uint)v & 0xFFFFFF3Fu; }, name: "ISI_CFG1");
            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, valueProviderCallback: _ => regs[1], writeCallback: (_, v) => { if(CheckWp(0x04)) regs[1] = (uint)v; }, name: "ISI_CFG2");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(((uint)v & 0x4u) != 0) { System.Array.Clear(regs, 0, regs.Length); sr = 0; imr = 0; UpdateInterrupts(); } }, name: "ISI_CR");
            RegistersCollection.DefineRegister(0x14).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "ISI_SR");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0x0F030406u; UpdateInterrupts(); }, name: "ISI_IER");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0x0F030406u; UpdateInterrupts(); }, name: "ISI_IDR");
            RegistersCollection.DefineRegister(0x20).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "ISI_IMR");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000105u, name: "ISI_VERSION");
        }
    }

    public class SAME70_SDRAMC : SAME70_WpmrBlock
    {
        public SAME70_SDRAMC(IMachine machine) : base(machine, 0x53445200u, 0x100)
        {
            RegistersCollection.DefineRegister(0x00).WithValueField(0, 32, valueProviderCallback: _ => regs[0], writeCallback: (_, v) => { if(CheckWp(0x00)) regs[0] = (uint)v & 0x00000007u; }, name: "SDRAMC_MR");
            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, valueProviderCallback: _ => regs[1], writeCallback: (_, v) => { if(CheckWp(0x04)) regs[1] = (uint)v & 0x00000FFFu; }, name: "SDRAMC_TR");
            RegistersCollection.DefineRegister(0x08).WithValueField(0, 32, valueProviderCallback: _ => regs[2], writeCallback: (_, v) => { if(CheckWp(0x08)) regs[2] = (uint)v; }, name: "SDRAMC_CR");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, valueProviderCallback: _ => regs[4], writeCallback: (_, v) => { if(CheckWp(0x10)) regs[4] = (uint)v & 0x00003F73u; }, name: "SDRAMC_LPR");
            RegistersCollection.DefineRegister(0x14).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0x00000001u; UpdateInterrupts(); }, name: "SDRAMC_IER");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0x00000001u; UpdateInterrupts(); }, name: "SDRAMC_IDR");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "SDRAMC_IMR");
            RegistersCollection.DefineRegister(0x20).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "SDRAMC_ISR");
            RegistersCollection.DefineRegister(0x24).WithValueField(0, 32, valueProviderCallback: _ => regs[9], writeCallback: (_, v) => { if(CheckWp(0x24)) regs[9] = (uint)v & 0x00000003u; }, name: "SDRAMC_MDR");
            RegistersCollection.DefineRegister(0x28).WithValueField(0, 32, valueProviderCallback: _ => regs[10], writeCallback: (_, v) => { if(CheckWp(0x28)) regs[10] = (uint)v & 0x0000010Fu; }, name: "SDRAMC_CFR1");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000101u, name: "SDRAMC_VERSION");
        }
    }

    public class SAME70_I2SC : SAME70_WpmrBlock
    {
        public SAME70_I2SC(IMachine machine) : base(machine, 0x49325300u, 0x100)
        {
            RegistersCollection.DefineRegister(0x00).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if(((uint)v & 0x80u) != 0) { System.Array.Clear(regs, 0, regs.Length); sr = 0; imr = 0; UpdateInterrupts(); } }, name: "I2SC_CR");
            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, valueProviderCallback: _ => regs[1], writeCallback: (_, v) => { if(CheckWp(0x04)) regs[1] = (uint)v & 0xFF3F771Du; }, name: "I2SC_MR");
            RegistersCollection.DefineRegister(0x08).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "I2SC_SR");
            RegistersCollection.DefineRegister(0x0C).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { sr &= ~(uint)v; UpdateInterrupts(); }, name: "I2SC_SCR");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { sr |= (uint)v; UpdateInterrupts(); }, name: "I2SC_SSR");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0x00000066u; UpdateInterrupts(); }, name: "I2SC_IER");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0x00000066u; UpdateInterrupts(); }, name: "I2SC_IDR");
            RegistersCollection.DefineRegister(0x20).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "I2SC_IMR");
            RegistersCollection.DefineRegister(0xFC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000104u, name: "I2SC_VERSION");
        }
    }
}
