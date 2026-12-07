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
    public class SAME70_AFEC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_AFEC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DmaRequest = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            cr = 0;
            mr = 0;
            emr = 0;
            seq1r = 0;
            seq2r = 0;
            chsr = 0;
            lcdr = 0;
            imr = 0;
            isr = 0;
            over = 0;
            cwr = 0;
            cgr = 0;
            shmr = 0;
            diffr = 0;
            cselr = 0;
            tempmr = 0;
            tempcwr = 0;
            acr = 0x00000100u; // IBCTL = 1 per DS60001527D §52.7.19
            cosr = 0;
            cvr = 0;
            ceocfr = 0;
            System.Array.Clear(cocr, 0, cocr.Length);
            for(int i = 0; i < NumChannels; i++) cdr[i] = 0;
            wpen = 0;
            wpsr = 0;
            IRQ.Unset();
            DmaRequest.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        public GPIO DmaRequest { get; }

        private void UpdateInterrupts()
        {
            IRQ.Set((isr & imr) != 0);
        }

        private bool CheckWriteProtection(uint offset)
        {
            if(wpen != 0)
            {
                wpsr = ((offset & 0xFFFFu) << 8) | 1u;
                this.Log(LogLevel.Warning, "ATSAME70 AFEC: Write Protection violation at offset 0x{0:X2}", offset);
                return false;
            }
            return true;
        }

        private void ExecuteConversion()
        {
            if((isr & IsrDrdy) != 0)
            {
                isr |= (1u << 25); // GOVRE per DS60001527D §52.6.4
            }
            for(int ch = 0; ch < NumChannels; ch++)
            {
                if((chsr & (1u << ch)) != 0)
                {
                    if((isr & (1u << ch)) != 0)
                    {
                        over |= (1u << ch);
                    }
                    ushort sample = ch == 0 ? (ushort)0x07F8 : (ch == 1 ? (ushort)0x0BF0 : (ushort)0x0800);
                    cdr[ch] = sample;
                    lcdr = sample | ((emr & (1u << 24)) != 0 ? ((uint)ch << 24) : 0u); // CHNB[27:24] when TAG=1
                    isr |= (1u << ch); // EOC[ch]
                }
            }
            isr |= IsrDrdy;
            UpdateInterrupts();
            DmaRequest.Set();
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // AFEC_CR (WO per DS60001527D §52.7.1)
                .WithValueField(0, 32, FieldMode.Write,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        cr = v;
                        if((v & 0x01u) != 0) // SWRST (preserves WPMR/WPSR)
                        {
                            uint savedWpen = wpen;
                            uint savedWpsr = wpsr;
                            Reset();
                            wpen = savedWpen;
                            wpsr = savedWpsr;
                            return;
                        }
                        if((v & 0x02u) != 0) // START
                        {
                            ExecuteConversion();
                        }
                    }, name: "AFEC_CR");

            RegistersCollection.DefineRegister(0x04) // AFEC_MR
                .WithValueField(0, 32, valueProviderCallback: _ => mr, writeCallback: (_, val) => { if(CheckWriteProtection(0x04)) mr = (uint)val & 0xBF8FFFEEu; }, name: "AFEC_MR");
            RegistersCollection.DefineRegister(0x08) // AFEC_EMR
                .WithValueField(0, 32, valueProviderCallback: _ => emr, writeCallback: (_, val) => { if(CheckWriteProtection(0x08)) emr = (uint)val & 0x330732FBu; }, name: "AFEC_EMR");
            RegistersCollection.DefineRegister(0x0C) // AFEC_SEQ1R
                .WithValueField(0, 32, valueProviderCallback: _ => seq1r, writeCallback: (_, val) => { if(CheckWriteProtection(0x0C)) seq1r = (uint)val; }, name: "AFEC_SEQ1R");
            RegistersCollection.DefineRegister(0x10) // AFEC_SEQ2R
                .WithValueField(0, 32, valueProviderCallback: _ => seq2r, writeCallback: (_, val) => { if(CheckWriteProtection(0x10)) seq2r = (uint)val & 0x0000FFFFu; }, name: "AFEC_SEQ2R");
            RegistersCollection.DefineRegister(0x14) // AFEC_CHER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { if(CheckWriteProtection(0x14)) chsr |= ((uint)val & 0xFFFu); }, name: "AFEC_CHER");
            RegistersCollection.DefineRegister(0x18) // AFEC_CHDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { if(CheckWriteProtection(0x18)) chsr &= ~((uint)val & 0xFFFu); }, name: "AFEC_CHDR");
            RegistersCollection.DefineRegister(0x1C) // AFEC_CHSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => chsr, name: "AFEC_CHSR");

            RegistersCollection.DefineRegister(0x20) // AFEC_LCDR (RO)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = lcdr;
                    isr &= ~IsrDrdy;
                    DmaRequest.Unset();
                    UpdateInterrupts();
                    return v;
                }, name: "AFEC_LCDR");

            RegistersCollection.DefineRegister(0x24) // AFEC_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { imr |= (uint)val; UpdateInterrupts(); }, name: "AFEC_IER");
            RegistersCollection.DefineRegister(0x28) // AFEC_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { imr &= ~(uint)val; UpdateInterrupts(); }, name: "AFEC_IDR");
            RegistersCollection.DefineRegister(0x2C) // AFEC_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "AFEC_IMR");
            RegistersCollection.DefineRegister(0x30) // AFEC_ISR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr;
                    isr &= ~(1u << 25); // GOVRE cleared on read
                    UpdateInterrupts();
                    return v;
                }, name: "AFEC_ISR");

            // Official SVD offsets: OVER=0x4C, CWR=0x50, CGR=0x54, DIFFR=0x60, CSELR=0x64, CDR=0x68, COCR=0x6C
            RegistersCollection.DefineRegister(0x4C) // AFEC_OVER
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = over;
                    over = 0;
                    return v;
                }, name: "AFEC_OVER");
            RegistersCollection.DefineRegister(0x50) // AFEC_CWR
                .WithValueField(0, 32, valueProviderCallback: _ => cwr, writeCallback: (_, val) => { if(CheckWriteProtection(0x50)) cwr = (uint)val & 0x0FFF0FFFu; }, name: "AFEC_CWR");
            RegistersCollection.DefineRegister(0x54) // AFEC_CGR
                .WithValueField(0, 32, valueProviderCallback: _ => cgr, writeCallback: (_, val) => { if(CheckWriteProtection(0x54)) cgr = (uint)val & 0x00FFFFFFu; }, name: "AFEC_CGR");
            RegistersCollection.DefineRegister(0x58) // AFEC_SHMR
                .WithValueField(0, 32, valueProviderCallback: _ => shmr, writeCallback: (_, val) => { if(CheckWriteProtection(0x58)) shmr = (uint)val & 0x00000FFFu; }, name: "AFEC_SHMR");
            RegistersCollection.DefineRegister(0x60) // AFEC_DIFFR
                .WithValueField(0, 32, valueProviderCallback: _ => diffr, writeCallback: (_, val) => { if(CheckWriteProtection(0x60)) diffr = (uint)val & 0x00000FFFu; }, name: "AFEC_DIFFR");
            RegistersCollection.DefineRegister(0x64) // AFEC_CSELR (Errata 2.1: NOT write-protected)
                .WithValueField(0, 32, valueProviderCallback: _ => cselr, writeCallback: (_, val) => cselr = (uint)val & 0xFu, name: "AFEC_CSELR");
            RegistersCollection.DefineRegister(0x68) // AFEC_CDR (RO, multiplexed by CSELR)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    int ch = (int)(cselr & 0xFu);
                    if(ch >= NumChannels) return 0u;
                    isr &= ~(1u << ch);
                    UpdateInterrupts();
                    return cdr[ch];
                }, name: "AFEC_CDR");
            RegistersCollection.DefineRegister(0x6C) // AFEC_COCR (multiplexed by CSELR)
                .WithValueField(0, 32,
                    valueProviderCallback: _ =>
                    {
                        int ch = (int)(cselr & 0xFu);
                        return (ch < NumChannels) ? cocr[ch] : 0u;
                    },
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x6C))
                        {
                            int ch = (int)(cselr & 0xFu);
                            if(ch < NumChannels) cocr[ch] = (uint)val & 0x3FFu;
                        }
                    }, name: "AFEC_COCR");

            RegistersCollection.DefineRegister(0x70) // AFEC_TEMPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => tempmr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x70)) tempmr = (uint)val & 0x31u; },
                    name: "AFEC_TEMPMR");

            RegistersCollection.DefineRegister(0x74) // AFEC_TEMPCWR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => tempcwr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x74)) tempcwr = (uint)val & 0x0FFF0FFFu; },
                    name: "AFEC_TEMPCWR");

            RegistersCollection.DefineRegister(0x94) // AFEC_ACR (protected by WPEN)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => acr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x94)) acr = (uint)val & 0x00000303u; },
                    name: "AFEC_ACR");

            RegistersCollection.DefineRegister(0xD0) // AFEC_COSR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cosr,
                    writeCallback: (_, val) => cosr = (uint)val & 0x1Fu,
                    name: "AFEC_COSR");

            RegistersCollection.DefineRegister(0xD4) // AFEC_CVR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cvr,
                    writeCallback: (_, val) => cvr = (uint)val & 0x0FFF0FFFu,
                    name: "AFEC_CVR");

            RegistersCollection.DefineRegister(0xD8) // AFEC_CEOCFR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ceocfr,
                    writeCallback: (_, val) => ceocfr = (uint)val & 0xFFFu,
                    name: "AFEC_CEOCFR");

            RegistersCollection.DefineRegister(0xE4) // AFEC_WPMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpen,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if(((v >> 8) & 0xFFFFFFu) == WpKey)
                        {
                            wpen = v & 0x01u;
                        }
                        else if(wpen != 0)
                        {
                            wpsr = (0xE4u << 8) | 1u;
                        }
                    }, name: "AFEC_WPMR");

            RegistersCollection.DefineRegister(0xE8) // AFEC_WPSR (RO, RC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "AFEC_WPSR");

            RegistersCollection.DefineRegister(0xFC) // AFEC_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000102u, name: "AFEC_VERSION");
        }

        private uint cr, mr, emr, seq1r, seq2r, chsr, lcdr, imr, isr;
        private uint over, cwr, cgr, shmr, diffr, cselr, tempmr, tempcwr, acr, cosr, cvr, ceocfr;
        private readonly uint[] cocr = new uint[NumChannels];
        private readonly uint[] cdr = new uint[NumChannels];
        private uint wpen, wpsr;

        private const int NumChannels = 12;
        private const uint WpKey = 0x414443u; // "ADC"
        private const uint IsrDrdy = 1u << 24;
    }
}
