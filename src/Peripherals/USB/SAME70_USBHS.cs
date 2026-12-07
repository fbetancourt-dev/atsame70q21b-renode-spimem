//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.USB
{
    public class SAME70_USBHS : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_USBHS(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            devctrl = 0x00000100u; // DETACH=1
            devisr = 0;
            devimr = 0;
            devept = 0;
            for(int i = 0; i < 10; i++)
            {
                deveptcfg[i] = 0;
                deveptisr[i] = 0;
                deveptimr[i] = 0;
            }
            ctrl = CtrlUimod | CtrlFrzclk | (1u << 24);
            srFlags = 0;
            IRQ.Unset();
        }

        public long Size => 0x1000;

        public GPIO IRQ { get; }

        private bool IsEnabled => (ctrl & CtrlUsbe) != 0 && (ctrl & CtrlFrzclk) == 0;

        private void UpdateInterrupts()
        {
            bool active = (ctrl & CtrlUsbe) != 0 && (devisr & devimr) != 0;
            IRQ.Set(active);
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x0000) // USBHS_DEVCTRL
                .WithValueField(0, 32,
                    valueProviderCallback: _ => devctrl,
                    writeCallback: (_, val) =>
                    {
                        if(!IsEnabled) return;
                        devctrl = (uint)val & 0x0001FFFFu;
                    }, name: "USBHS_DEVCTRL");

            RegistersCollection.DefineRegister(0x0004) // USBHS_DEVISR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => devisr, name: "USBHS_DEVISR");

            RegistersCollection.DefineRegister(0x0008) // USBHS_DEVICR (W1C)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    devisr &= ~(uint)val;
                    UpdateInterrupts();
                }, name: "USBHS_DEVICR");

            RegistersCollection.DefineRegister(0x000C) // USBHS_DEVIFR (W1S)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if(!IsEnabled) return;
                    devisr |= (uint)val;
                    UpdateInterrupts();
                }, name: "USBHS_DEVIFR");

            RegistersCollection.DefineRegister(0x0010) // USBHS_DEVIMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => devimr, name: "USBHS_DEVIMR");

            RegistersCollection.DefineRegister(0x0014) // USBHS_DEVIDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    devimr &= ~((uint)val & 0xFE3FF07Fu);
                    UpdateInterrupts();
                }, name: "USBHS_DEVIDR");

            RegistersCollection.DefineRegister(0x0018) // USBHS_DEVIER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    devimr |= ((uint)val & 0xFE3FF07Fu);
                    UpdateInterrupts();
                }, name: "USBHS_DEVIER");

            RegistersCollection.DefineRegister(0x001C) // USBHS_DEVEPT
                .WithValueField(0, 32,
                    valueProviderCallback: _ => devept,
                    writeCallback: (_, val) =>
                    {
                        if(!IsEnabled) return;
                        devept = (uint)val & 0x03FF03FFu;
                    }, name: "USBHS_DEVEPT");

            for(int i = 0; i < 10; i++)
            {
                int ep = i;
                RegistersCollection.DefineRegister(0x0100 + ep * 4) // USBHS_DEVEPTCFGx
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => deveptcfg[ep],
                        writeCallback: (_, val) =>
                        {
                            if(!IsEnabled) return;
                            deveptcfg[ep] = (uint)val & 0x00007B7Eu;
                        }, name: $"USBHS_DEVEPTCFG{ep}");

                RegistersCollection.DefineRegister(0x0130 + ep * 4) // USBHS_DEVEPTISRx
                    .WithValueField(0, 32, FieldMode.Read,
                        valueProviderCallback: _ => deveptisr[ep] | (((deveptcfg[ep] & 0x2u) != 0) ? (1u << 15) : 0u),
                        name: $"USBHS_DEVEPTISR{ep}");

                RegistersCollection.DefineRegister(0x0160 + ep * 4) // USBHS_DEVEPTICRx
                    .WithValueField(0, 32, FieldMode.Write,
                        writeCallback: (_, val) => { if(IsEnabled) deveptisr[ep] &= ~(uint)val; },
                        name: $"USBHS_DEVEPTICR{ep}");

                RegistersCollection.DefineRegister(0x0190 + ep * 4) // USBHS_DEVEPTIFRx
                    .WithValueField(0, 32, FieldMode.Write,
                        writeCallback: (_, val) => { if(IsEnabled) deveptisr[ep] |= (uint)val; },
                        name: $"USBHS_DEVEPTIFR{ep}");

                RegistersCollection.DefineRegister(0x01C0 + ep * 4) // USBHS_DEVEPTIMRx
                    .WithValueField(0, 32, FieldMode.Read,
                        valueProviderCallback: _ => deveptimr[ep],
                        name: $"USBHS_DEVEPTIMR{ep}");

                RegistersCollection.DefineRegister(0x01F0 + ep * 4) // USBHS_DEVEPTIERx
                    .WithValueField(0, 32, FieldMode.Write,
                        writeCallback: (_, val) => { if(IsEnabled) deveptimr[ep] = (deveptimr[ep] | (uint)val) & 0x000770FFu; },
                        name: $"USBHS_DEVEPTIER{ep}");

                RegistersCollection.DefineRegister(0x0220 + ep * 4) // USBHS_DEVEPTIDRx
                    .WithValueField(0, 32, FieldMode.Write,
                        writeCallback: (_, val) => { if(IsEnabled) deveptimr[ep] = (deveptimr[ep] & ~(uint)val) & 0x000770FFu; },
                        name: $"USBHS_DEVEPTIDR{ep}");
            }

            RegistersCollection.DefineRegister(0x0020) // USBHS_DEVFNUM
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0u, name: "USBHS_DEVFNUM");

            RegistersCollection.DefineRegister(0x0800) // USBHS_CTRL
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ctrl,
                    writeCallback: (_, val) =>
                    {
                        ctrl = (uint)val & 0x0300C110u;
                        if((ctrl & CtrlUsbe) == 0)
                        {
                            devctrl = 0x00000100u;
                            devisr = 0;
                            devimr = 0;
                            devept = 0;
                            for(int i = 0; i < 10; i++)
                            {
                                deveptcfg[i] = 0;
                                deveptisr[i] = 0;
                                deveptimr[i] = 0;
                            }
                        }
                        UpdateInterrupts();
                    }, name: "USBHS_CTRL");

            RegistersCollection.DefineRegister(0x0804) // USBHS_SR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint sr = 0x00000400u | srFlags; // Reset value per DS60001527D §39.6.2
                    if((ctrl & CtrlUsbe) != 0)
                    {
                        sr |= (0x1u << 12); // SPEED = 1 (High-Speed)
                        if((ctrl & CtrlFrzclk) == 0)
                        {
                            sr |= SrClkUsable;
                        }
                    }
                    return sr;
                }, name: "USBHS_SR");

            RegistersCollection.DefineRegister(0x0808) // USBHS_SCR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => srFlags &= ~(uint)val, name: "USBHS_SCR");

            RegistersCollection.DefineRegister(0x080C) // USBHS_SFR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => srFlags |= (uint)val, name: "USBHS_SFR");

            RegistersCollection.DefineRegister(0x08FC) // USBHS_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000303u, name: "USBHS_VERSION");
        }

        private uint devctrl;
        private uint devisr;
        private uint devimr;
        private uint devept;
        private readonly uint[] deveptcfg = new uint[10];
        private readonly uint[] deveptisr = new uint[10];
        private readonly uint[] deveptimr = new uint[10];
        private uint ctrl;
        private uint srFlags;

        private const uint CtrlFrzclk = 1u << 14;
        private const uint CtrlUsbe = 1u << 15;
        private const uint CtrlUimod = 1u << 25;
        private const uint SrClkUsable = 1u << 14;
    }
}
