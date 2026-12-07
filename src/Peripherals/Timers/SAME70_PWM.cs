//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Timers
{
    public class SAME70_PWM : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_PWM(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            clk = 0;
            sr = 0;
            imr1 = 0;
            isr1 = 0;
            imr2 = 0;
            isr2 = 0;
            wpcr = 0;
            wpsr = 0;
            scm = 0;
            scuc = 0;
            scup = 0;
            os = 0;
            oov = 0;
            fmr = 0;
            fsr = 0;
            fpv1 = 0;
            fpe = 0;
            elmr0 = 0;
            elmr1 = 0;
            fpv2 = 0;
            System.Array.Clear(cmpv, 0, cmpv.Length);
            System.Array.Clear(cmpm, 0, cmpm.Length);
            for(int i = 0; i < 4; i++)
            {
                cmr[i] = 0;
                cdty[i] = 0;
                cprd[i] = 0;
                ccnt[i] = 0;
                dt[i] = 0;
            }
            IRQ.Unset();
        }

        public long Size => 0x480;

        public GPIO IRQ { get; }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // PWM_CLK
                .WithValueField(0, 32,
                    valueProviderCallback: _ => clk,
                    writeCallback: (_, val) =>
                    {
                        if((wpcr & 0x01u) != 0)
                        {
                            wpsr = (1u << 7) | (0x00u << 16);
                            this.Log(LogLevel.Warning, "ATSAME70 PWM: write to PWM_CLK blocked by WP");
                            return;
                        }
                        clk = (uint)val & 0x0FFF0FFFu;
                    }, name: "PWM_CLK");

            RegistersCollection.DefineRegister(0x04) // PWM_ENA
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    sr |= v;
                    for(int i = 0; i < 4; i++)
                    {
                        if((v & (1u << i)) != 0 && cprd[i] > 0)
                        {
                            ccnt[i] = 1;
                            isr1 |= (1u << i);
                            IRQ.Set((isr1 & imr1) != 0);
                        }
                    }
                }, name: "PWM_ENA");

            RegistersCollection.DefineRegister(0x08) // PWM_DIS
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    sr &= ~(uint)val;
                }, name: "PWM_DIS");

            RegistersCollection.DefineRegister(0x0C) // PWM_SR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "PWM_SR");

            RegistersCollection.DefineRegister(0x10) // PWM_IER1
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr1 = (imr1 | (uint)val) & 0x000F000Fu;
                    IRQ.Set((isr1 & imr1) != 0);
                }, name: "PWM_IER1");

            RegistersCollection.DefineRegister(0x14) // PWM_IDR1
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr1 = (imr1 & ~(uint)val) & 0x000F000Fu;
                    IRQ.Set((isr1 & imr1) != 0);
                }, name: "PWM_IDR1");

            RegistersCollection.DefineRegister(0x18) // PWM_IMR1
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr1, name: "PWM_IMR1");

            RegistersCollection.DefineRegister(0x1C) // PWM_ISR1
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr1;
                    isr1 = 0;
                    IRQ.Set((isr2 & imr2) != 0);
                    return v;
                }, name: "PWM_ISR1");

            RegistersCollection.DefineRegister(0x34) // PWM_IER2
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr2 = (imr2 | (uint)val) & 0x00FFFF09u;
                    IRQ.Set(((isr1 & imr1) | (isr2 & imr2)) != 0);
                }, name: "PWM_IER2");

            RegistersCollection.DefineRegister(0x38) // PWM_IDR2
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr2 = (imr2 & ~(uint)val) & 0x00FFFF09u;
                    IRQ.Set(((isr1 & imr1) | (isr2 & imr2)) != 0);
                }, name: "PWM_IDR2");

            RegistersCollection.DefineRegister(0x3C) // PWM_IMR2
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr2, name: "PWM_IMR2");

            RegistersCollection.DefineRegister(0x40) // PWM_ISR2
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr2;
                    isr2 = 0;
                    IRQ.Set((isr1 & imr1) != 0);
                    return v;
                }, name: "PWM_ISR2");

            RegistersCollection.DefineRegister(0xFC) // PWM_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000511u, name: "PWM_VERSION");

            RegistersCollection.DefineRegister(0x20).WithValueField(0, 32, valueProviderCallback: _ => scm, writeCallback: (_, v) => { if((wpcr & 0x01u) != 0) { wpsr = (1u << 7) | (0x20u << 16); return; } scm = (uint)v & 0x00F3000Fu; }, name: "PWM_SCM");
            RegistersCollection.DefineRegister(0x28).WithValueField(0, 32, valueProviderCallback: _ => scuc, writeCallback: (_, v) => scuc = (uint)v & 0x1u, name: "PWM_SCUC");
            RegistersCollection.DefineRegister(0x2C).WithValueField(0, 32, valueProviderCallback: _ => scup, writeCallback: (_, v) => scup = (uint)v & 0xFFu, name: "PWM_SCUP");
            RegistersCollection.DefineRegister(0x30).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => scup = (scup & 0xF0u) | ((uint)v & 0x0Fu), name: "PWM_SCUPUPD");
            RegistersCollection.DefineRegister(0x44).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => os |= ((uint)v & 0x000F000Fu), name: "PWM_OSS");
            RegistersCollection.DefineRegister(0x48).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => os &= ~((uint)v & 0x000F000Fu), name: "PWM_OSC");
            RegistersCollection.DefineRegister(0x4C).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => os |= ((uint)v & 0x000F000Fu), name: "PWM_OSSUPD");
            RegistersCollection.DefineRegister(0x50).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => os &= ~((uint)v & 0x000F000Fu), name: "PWM_OSCUPD");
            RegistersCollection.DefineRegister(0x54).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => os, name: "PWM_OS");
            RegistersCollection.DefineRegister(0x58).WithValueField(0, 32, valueProviderCallback: _ => oov, writeCallback: (_, v) => oov = (uint)v & 0x000F000Fu, name: "PWM_OOV");
            RegistersCollection.DefineRegister(0x5C).WithValueField(0, 32, valueProviderCallback: _ => fmr, writeCallback: (_, v) => { if((wpcr & 0x20u) != 0) { wpsr = (1u << 7) | (0x5Cu << 16); return; } fmr = (uint)v & 0x00FFFFFFu; }, name: "PWM_FMR");
            RegistersCollection.DefineRegister(0x60).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => fsr, name: "PWM_FSR");
            RegistersCollection.DefineRegister(0x64).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => fsr &= ~(uint)v, name: "PWM_FCR");
            RegistersCollection.DefineRegister(0x68).WithValueField(0, 32, valueProviderCallback: _ => fpv1, writeCallback: (_, v) => { if((wpcr & 0x20u) != 0) { wpsr = (1u << 7) | (0x68u << 16); return; } fpv1 = (uint)v & 0x000F000Fu; }, name: "PWM_FPV1");
            RegistersCollection.DefineRegister(0x6C).WithValueField(0, 32, valueProviderCallback: _ => fpe, writeCallback: (_, v) => { if((wpcr & 0x20u) != 0) { wpsr = (1u << 7) | (0x6Cu << 16); return; } fpe = (uint)v; }, name: "PWM_FPE");
            RegistersCollection.DefineRegister(0x7C).WithValueField(0, 32, valueProviderCallback: _ => elmr0, writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | (0x7Cu << 16); return; } elmr0 = (uint)v & 0x000000FFu; }, name: "PWM_ELMR0");
            RegistersCollection.DefineRegister(0x80).WithValueField(0, 32, valueProviderCallback: _ => elmr1, writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | (0x80u << 16); return; } elmr1 = (uint)v & 0x000000FFu; }, name: "PWM_ELMR1");
            RegistersCollection.DefineRegister(0xC0).WithValueField(0, 32, valueProviderCallback: _ => fpv2, writeCallback: (_, v) => { if((wpcr & (1u << 4)) != 0) { wpsr = (1u << 7) | (0xC0u << 16); return; } fpv2 = (uint)v & 0x000F000Fu; }, name: "PWM_FPV2");

            for(int u = 0; u < 8; u++)
            {
                int idx = u;
                long cmpBase = 0x130 + idx * 0x10;
                RegistersCollection.DefineRegister(cmpBase + 0x00).WithValueField(0, 32, valueProviderCallback: _ => cmpv[idx], writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | ((uint)(cmpBase + 0x00) << 16); return; } cmpv[idx] = (uint)v & 0x0100FFFFu; }, name: $"PWM_CMPV{idx}");
                RegistersCollection.DefineRegister(cmpBase + 0x04).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | ((uint)(cmpBase + 0x04) << 16); return; } cmpv[idx] = (uint)v & 0x0100FFFFu; }, name: $"PWM_CMPVUPD{idx}");
                RegistersCollection.DefineRegister(cmpBase + 0x08).WithValueField(0, 32, valueProviderCallback: _ => cmpm[idx], writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | ((uint)(cmpBase + 0x08) << 16); return; } cmpm[idx] = (uint)v & 0x000F0FF1u; }, name: $"PWM_CMPM{idx}");
                RegistersCollection.DefineRegister(cmpBase + 0x0C).WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { if((wpcr & (1u << 1)) != 0) { wpsr = (1u << 7) | ((uint)(cmpBase + 0x0C) << 16); return; } cmpm[idx] = (uint)v & 0x000F0FF1u; }, name: $"PWM_CMPMUPD{idx}");
            }

            RegistersCollection.DefineRegister(0xE4) // PWM_WPCR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & 0xFFFFFF00u) == WpKey)
                    {
                        uint cmd = v & 0x03u;
                        uint groups = (v >> 2) & 0x3Fu;
                        if(cmd == 1) wpcr |= groups;
                        else if(cmd == 0) wpcr &= ~groups;
                    }
                    else if((wpcr & 0x3Fu) != 0)
                    {
                        wpsr = (1u << 7) | (0xE4u << 16);
                        this.Log(LogLevel.Warning, "ATSAME70 PWM: invalid WPKEY in WPCR write: 0x{0:X8}", v);
                    }
                }, name: "PWM_WPCR");

            RegistersCollection.DefineRegister(0xE8) // PWM_WPSR (WPVS/WPVSRC RC, WPSWS/WPHWS live)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = (wpcr & 0x3Fu) | (wpsr & 0xFFFF0080u);
                    wpsr = 0;
                    return v;
                }, name: "PWM_WPSR");

            for(int i = 0; i < 4; i++)
            {
                int ch = i;
                long baseOff = 0x200 + ch * 0x20;
                RegistersCollection.DefineRegister(baseOff + 0x00)
                    .WithValueField(0, 32, valueProviderCallback: _ => cmr[ch], writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 2)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x00) << 16); return; }
                        cmr[ch] = (uint)val & 0x000F3F0Fu;
                    }, name: $"PWM_CMR{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x04)
                    .WithValueField(0, 32, valueProviderCallback: _ => cdty[ch], writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 3)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x04) << 16); return; }
                        cdty[ch] = (uint)val & 0x0000FFFFu;
                    }, name: $"PWM_CDTY{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x08)
                    .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 3)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x08) << 16); return; }
                        cdty[ch] = (uint)val & 0x0000FFFFu;
                    }, name: $"PWM_CDTYUPD{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x0C)
                    .WithValueField(0, 32, valueProviderCallback: _ => cprd[ch], writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 3)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x0C) << 16); return; }
                        cprd[ch] = (uint)val & 0x0000FFFFu;
                    }, name: $"PWM_CPRD{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x10)
                    .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 3)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x10) << 16); return; }
                        cprd[ch] = (uint)val & 0x0000FFFFu;
                    }, name: $"PWM_CPRDUPD{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x14)
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                    {
                        if((sr & (1u << ch)) != 0 && cprd[ch] > 0)
                        {
                            ccnt[ch] = (ccnt[ch] + 1u) % cprd[ch];
                            if(ccnt[ch] == 0)
                            {
                                isr1 |= (1u << ch);
                                IRQ.Set((isr1 & imr1) != 0);
                            }
                        }
                        return ccnt[ch];
                    }, name: $"PWM_CCNT{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x18)
                    .WithValueField(0, 32, valueProviderCallback: _ => dt[ch], writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 4)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x18) << 16); return; }
                        dt[ch] = (uint)val & 0x0FFF0FFFu;
                    }, name: $"PWM_DT{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x1C)
                    .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                    {
                        if((wpcr & (1u << 4)) != 0) { wpsr = (1u << 7) | ((uint)(baseOff + 0x1C) << 16); return; }
                        dt[ch] = (uint)val & 0x0FFF0FFFu;
                    }, name: $"PWM_DTUPD{ch}");
            }
        }

        private uint clk;
        private uint sr;
        private uint imr1;
        private uint isr1;
        private uint imr2;
        private uint isr2;
        private uint wpcr;
        private uint wpsr;
        private uint scm, scuc, scup, os, oov, fmr, fsr, fpv1, fpe, elmr0, elmr1, fpv2;
        private readonly uint[] cmpv = new uint[8];
        private readonly uint[] cmpm = new uint[8];
        private readonly uint[] cmr = new uint[4];
        private readonly uint[] cdty = new uint[4];
        private readonly uint[] cprd = new uint[4];
        private readonly uint[] ccnt = new uint[4];
        private readonly uint[] dt = new uint[4];

        private const uint WpKey = 0x50574D00u; // "PWM"
    }
}
