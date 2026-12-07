//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Timers
{
    public class SAME70_RTC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_RTC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            cr = 0;
            mr = 0;
            timr = 0;
            calr = 0x01E11320u; // Rev B reset value per DS60001527D §28.6.4
            timalr = 0;
            calalr = 0x01010000u;
            sr = 0;
            imr = 0;
            ver = 0;
            wpmr = 0;
            IRQ.Unset();
        }

        public long Size => 0x30;

        public GPIO IRQ { get; }

        private void UpdateInterrupts()
        {
            IRQ.Set((sr & imr) != 0);
        }

        private static bool IsValidBcdTime(uint val)
        {
            uint secU = val & 0xFu;
            uint secT = (val >> 4) & 0x7u;
            uint minU = (val >> 8) & 0xFu;
            uint minT = (val >> 12) & 0x7u;
            uint hrU = (val >> 16) & 0xFu;
            uint hrT = (val >> 20) & 0x3u;

            if(secU > 9 || secT > 5) return false;
            if(minU > 9 || minT > 5) return false;
            if(hrU > 9 || hrT > 2) return false;
            if(hrT == 2 && hrU > 3) return false;
            return true;
        }

        private static bool IsValidBcdCalendar(uint val)
        {
            uint centU = val & 0xFu;
            uint centT = (val >> 4) & 0x7u;
            uint yrU = (val >> 8) & 0xFu;
            uint yrT = (val >> 12) & 0xFu;
            uint moU = (val >> 16) & 0xFu;
            uint moT = (val >> 20) & 0x1u;
            uint dtU = (val >> 24) & 0xFu;
            uint dtT = (val >> 28) & 0x3u;

            if(centU > 9 || centT > 2) return false;
            if(yrU > 9 || yrT > 9) return false;
            uint month = moT * 10u + moU;
            uint date = dtT * 10u + dtU;
            if(moU > 9 || month < 1 || month > 12) return false;
            if(dtU > 9 || date < 1 || date > 31) return false;
            return true;
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cr,
                    writeCallback: (_, val) =>
                    {
                        if((wpmr & 1u) != 0) return;
                        cr = (uint)val & 0x00030303u;
                        if((cr & 0x03u) != 0) // UPDTIM or UPDCAL
                        {
                            sr |= (1u << 0); // ACKUPD
                            UpdateInterrupts();
                        }
                    }, name: "RTC_CR");

            RegistersCollection.DefineRegister(0x04)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) => { if((wpmr & 1u) == 0) mr = (uint)val & 0x3777FF13u; },
                    name: "RTC_MR");

            RegistersCollection.DefineRegister(0x08)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => timr,
                    writeCallback: (_, val) =>
                    {
                        timr = (uint)val;
                        if(!IsValidBcdTime(timr))
                        {
                            ver |= (1u << 0); // NVTIM
                        }
                        else
                        {
                            ver &= ~(1u << 0);
                        }
                    }, name: "RTC_TIMR");

            RegistersCollection.DefineRegister(0x0C)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => calr,
                    writeCallback: (_, val) =>
                    {
                        calr = (uint)val;
                        if(!IsValidBcdCalendar(calr))
                        {
                            ver |= (1u << 1); // NVCAL
                        }
                        else
                        {
                            ver &= ~(1u << 1);
                        }
                    }, name: "RTC_CALR");

            RegistersCollection.DefineRegister(0x10)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => timalr,
                    writeCallback: (_, val) => { if((wpmr & 1u) == 0) timalr = (uint)val; },
                    name: "RTC_TIMALR");

            RegistersCollection.DefineRegister(0x14)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => calalr,
                    writeCallback: (_, val) => { if((wpmr & 1u) == 0) calalr = (uint)val; },
                    name: "RTC_CALALR");

            RegistersCollection.DefineRegister(0x18)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "RTC_SR");

            RegistersCollection.DefineRegister(0x1C)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    sr &= ~((uint)val & 0x3Fu);
                    UpdateInterrupts();
                }, name: "RTC_SCCR");

            RegistersCollection.DefineRegister(0x20)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr |= ((uint)val & 0x3Fu);
                    UpdateInterrupts();
                }, name: "RTC_IER");

            RegistersCollection.DefineRegister(0x24)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    imr &= ~((uint)val & 0x3Fu);
                    UpdateInterrupts();
                }, name: "RTC_IDR");

            RegistersCollection.DefineRegister(0x28)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "RTC_IMR");

            RegistersCollection.DefineRegister(0x2C)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => ver, name: "RTC_VER");
        }

        private uint cr;
        private uint mr;
        private uint timr;
        private uint calr;
        private uint timalr;
        private uint calalr;
        private uint sr;
        private uint imr;
        private uint ver;
        private uint wpmr;
    }
}
