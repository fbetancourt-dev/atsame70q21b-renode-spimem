//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Time;

namespace Antmicro.Renode.Peripherals.Timers
{
    public class SAME70_RTT : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_RTT(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            timer = new LimitTimer(machine.ClockSource, 32768, this, "rtt", limit: 0x8000, direction: Direction.Ascending, enabled: true, eventEnabled: true, autoUpdate: true);
            timer.LimitReached += OnTick;
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            mr = 0x00008000u; // Default RTPRES = 0x8000 (1 Hz)
            ar = 0xFFFFFFFFu;
            vr = 0;
            sr = 0;
            timer.Reset();
            timer.Limit = 0x8000;
            timer.Enabled = true;
            IRQ.Unset();
        }

        public long Size => 0x20;

        public GPIO IRQ { get; }

        private void UpdateInterrupts()
        {
            IRQ.Set(((sr & 0x3u) & (mr >> 16)) != 0);
        }

        private void OnTick()
        {
            if((mr & (1u << 20)) != 0) // RTTDIS
            {
                return;
            }
            vr++;
            sr |= (1u << 1); // RTTINC is always set on counter increment
            if(vr == ar + 1)
            {
                sr |= (1u << 0); // ALMS
            }
            UpdateInterrupts();
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mr,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & (1u << 18)) != 0) // RTTRST
                        {
                            vr = 0;
                        }
                        mr = v & 0x0113FFFFu & ~(1u << 18); // RTTRST self-clearing
                        uint pres = mr & 0xFFFFu;
                        timer.Enabled = false;
                        if((v & (1u << 18)) != 0)
                        {
                            timer.Reset();
                        }
                        timer.Limit = pres == 0 ? 0x10000u : pres;
                        timer.Enabled = (mr & (1u << 20)) == 0;
                        UpdateInterrupts();
                    }, name: "RTT_MR");

            RegistersCollection.DefineRegister(0x04)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ar,
                    writeCallback: (_, val) =>
                    {
                        ar = (uint)val;
                        if(vr == ar + 1 || vr == ar)
                        {
                            sr |= (1u << 0);
                            UpdateInterrupts();
                        }
                    },
                    name: "RTT_AR");

            RegistersCollection.DefineRegister(0x08)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => vr, name: "RTT_VR");

            RegistersCollection.DefineRegister(0x0C)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = sr;
                    sr = 0; // Read-to-Clear (RC)
                    IRQ.Unset();
                    return v;
                }, name: "RTT_SR");
        }

        private readonly LimitTimer timer;
        private uint mr;
        private uint ar;
        private uint vr;
        private uint sr;
    }
}
