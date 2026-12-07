//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.DMA
{
    public class SAME70_XDMAC : BasicDoubleWordPeripheral, IKnownSize, INumberedGPIOOutput, IGPIOReceiver
    {
        public SAME70_XDMAC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            Connections = new System.Collections.Generic.Dictionary<int, IGPIO>();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            gcfg = 0;
            gwac = 0;
            gim = 0;
            gis = 0;
            gs = 0;
            grs = 0;
            gws = 0;
            grws = 0;
            gsws = 0;
            for(int i = 0; i < NumChannels; i++)
            {
                channels[i].Reset();
            }
            IRQ.Unset();
        }

        public long Size => 0x1000;

        public GPIO IRQ { get; }

        public System.Collections.Generic.IReadOnlyDictionary<int, IGPIO> Connections { get; }

        public void OnGPIO(int number, bool value)
        {
            if(value)
            {
                TriggerPeripheralRequest(number);
            }
        }

        public void TriggerPeripheralRequest(int perid)
        {
            for(int i = 0; i < NumChannels; i++)
            {
                if((gs & (1u << i)) != 0)
                {
                    uint chPerid = (channels[i].Cc >> 24) & 0x7Fu;
                    uint type = channels[i].Cc & 0x01u;
                    if(type == 1 && chPerid == (uint)perid)
                    {
                        TransferChannel(i, true);
                    }
                }
            }
        }

        private void UpdateInterrupts()
        {
            gis = 0;
            for(int i = 0; i < NumChannels; i++)
            {
                if((channels[i].Cis & channels[i].Cim) != 0)
                {
                    gis |= (1u << i);
                }
            }
            IRQ.Set((gis & gim) != 0);
        }

        private void TransferChannel(int chIdx, bool peripheralReq)
        {
            var c = channels[chIdx];
            if((gs & (1u << chIdx)) == 0)
            {
                return;
            }

            uint ublen = c.Cubc & 0x00FFFFFFu;
            if(ublen == 0 && (c.Cndc & 0x01u) != 0 && (c.Cnda & ~0x3u) != 0 && c.LinkedListDepth < 64)
            {
                uint descAddr = c.Cnda & ~0x3u;
                uint ndView = (c.Cndc >> 3) & 0x03u;
                bool ndsup = (c.Cndc & (1u << 1)) != 0;
                bool nddup = (c.Cndc & (1u << 2)) != 0;
                c.LinkedListDepth++;
                c.Cnda = machine.SystemBus.ReadDoubleWord(descAddr);
                uint w1 = machine.SystemBus.ReadDoubleWord(descAddr + 4);
                c.Cubc = w1;
                if(ndView == 0)
                {
                    uint ta = machine.SystemBus.ReadDoubleWord(descAddr + 8);
                    if(ndsup) c.Csa = ta;
                    if(nddup) c.Cda = ta;
                }
                else
                {
                    uint w2 = machine.SystemBus.ReadDoubleWord(descAddr + 8);
                    uint w3 = machine.SystemBus.ReadDoubleWord(descAddr + 12);
                    if(ndsup) c.Csa = w2;
                    if(nddup) c.Cda = w3;
                    if(ndView >= 2)
                    {
                        c.Cc = machine.SystemBus.ReadDoubleWord(descAddr + 16);
                    }
                }
                c.Cndc = (c.Cndc & ~0x1Fu) | ((w1 >> 24) & 0x1Fu);
                ublen = c.Cubc & 0x00FFFFFFu;
            }
            if(ublen == 0)
            {
                return;
            }

            uint dwidthCode = (c.Cc >> 11) & 0x03u;
            uint width = dwidthCode == 0 ? 1u : (dwidthCode == 1 ? 2u : 4u);
            uint samMode = (c.Cc >> 16) & 0x03u;
            uint damMode = (c.Cc >> 18) & 0x03u;
            uint srcInc = samMode == 1 ? width : 0u;
            uint dstInc = damMode == 1 ? width : 0u;
            uint type = c.Cc & 0x01u; // 0 = mem2mem, 1 = periph

            if(type == 1 && !peripheralReq && (c.Cc & (1u << 6)) == 0)
            {
                return;
            }

            uint transfers = type == 0 ? ublen : 1u;
            for(uint i = 0; i < transfers && ublen > 0; i++)
            {
                uint data = 0;
                if(width == 1) data = machine.SystemBus.ReadByte(c.Csa);
                else if(width == 2) data = machine.SystemBus.ReadWord(c.Csa);
                else data = machine.SystemBus.ReadDoubleWord(c.Csa);

                // Silicon Truth check: Direct DMA write into Read-Only Flash/ROM space (< 0x20000000) triggers WBE
                if(c.Cda < 0x20000000u)
                {
                    c.Cis |= CisWbe;
                    gs &= ~(1u << chIdx);
                    UpdateInterrupts();
                    return;
                }

                if(width == 1) machine.SystemBus.WriteByte(c.Cda, (byte)data);
                else if(width == 2) machine.SystemBus.WriteWord(c.Cda, (ushort)data);
                else machine.SystemBus.WriteDoubleWord(c.Cda, data);

                c.Csa += srcInc;
                c.Cda += dstInc;
                ublen--;
            }

            c.Cubc = (c.Cubc & ~0x00FFFFFFu) | ublen;
            if(ublen == 0)
            {
                c.Cis |= CisBis;
                // Linked-List Next Descriptor Fetch (CNDC.NDE == 1)
                if((c.Cndc & 0x01u) != 0 && (c.Cnda & ~0x3u) != 0 && c.LinkedListDepth < 64)
                {
                    uint descAddr = c.Cnda & ~0x3u;
                    uint ndView = (c.Cndc >> 3) & 0x03u;
                    bool ndsup = (c.Cndc & (1u << 1)) != 0;
                    bool nddup = (c.Cndc & (1u << 2)) != 0;
                    c.LinkedListDepth++;
                    uint w1 = machine.SystemBus.ReadDoubleWord(descAddr + 4);
                    c.Cnda = machine.SystemBus.ReadDoubleWord(descAddr);
                    c.Cubc = w1;
                    // Update CNDC from MBR_UBC[28:24] (NDE, NSEN, NDEN, NVIEW) per DS60001527D §36.6.2.1
                    c.Cndc = (c.Cndc & ~0x1Fu) | ((w1 >> 24) & 0x1Fu);
                    if(ndView == 0)
                    {
                        uint ta = machine.SystemBus.ReadDoubleWord(descAddr + 8);
                        if(ndsup) c.Csa = ta;
                        if(nddup) c.Cda = ta;
                    }
                    else
                    {
                        uint w2 = machine.SystemBus.ReadDoubleWord(descAddr + 8);
                        uint w3 = machine.SystemBus.ReadDoubleWord(descAddr + 12);
                        if(ndsup) c.Csa = w2;
                        if(nddup) c.Cda = w3;
                        if(ndView >= 2)
                        {
                            c.Cc = machine.SystemBus.ReadDoubleWord(descAddr + 16);
                            if(ndView == 3)
                            {
                                c.Cbc = machine.SystemBus.ReadDoubleWord(descAddr + 20);
                                c.CdsMsp = machine.SystemBus.ReadDoubleWord(descAddr + 24);
                                c.Csus = machine.SystemBus.ReadDoubleWord(descAddr + 28);
                                c.Cdus = machine.SystemBus.ReadDoubleWord(descAddr + 32);
                            }
                        }
                    }
                    c.Cis |= CisLis;
                    if((c.Cubc & 0x00FFFFFFu) > 0)
                    {
                        if((c.Cc & 0x01u) == 0)
                        {
                            TransferChannel(chIdx, peripheralReq);
                        }
                        return;
                    }
                }
                c.LinkedListDepth = 0;
                gs &= ~(1u << chIdx);
                c.Cis |= CisDis;
                UpdateInterrupts();
            }
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // XDMAC_GTYPE
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000017u, name: "XDMAC_GTYPE");
            RegistersCollection.DefineRegister(0x04) // XDMAC_GCFG
                .WithValueField(0, 32, valueProviderCallback: _ => gcfg, writeCallback: (_, val) => gcfg = (uint)val & 0x0000010Fu, name: "XDMAC_GCFG");
            RegistersCollection.DefineRegister(0x08) // XDMAC_GWAC
                .WithValueField(0, 32, valueProviderCallback: _ => gwac, writeCallback: (_, val) => gwac = (uint)val & 0x0000FFFFu, name: "XDMAC_GWAC");
            RegistersCollection.DefineRegister(0x0C) // XDMAC_GIE
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { gim = (gim | (uint)val) & 0x00FFFFFFu; UpdateInterrupts(); }, name: "XDMAC_GIE");
            RegistersCollection.DefineRegister(0x10) // XDMAC_GID
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { gim = (gim & ~(uint)val) & 0x00FFFFFFu; UpdateInterrupts(); }, name: "XDMAC_GID");
            RegistersCollection.DefineRegister(0x14) // XDMAC_GIM
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => gim, name: "XDMAC_GIM");
            RegistersCollection.DefineRegister(0x18) // XDMAC_GIS
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => gis, name: "XDMAC_GIS");

            RegistersCollection.DefineRegister(0x1C) // XDMAC_GE
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val & 0x00FFFFFFu;
                    gs |= v;
                    for(int i = 0; i < NumChannels; i++)
                    {
                        if((v & (1u << i)) != 0 && (channels[i].Cc & 0x01u) == 0)
                        {
                            TransferChannel(i, false);
                        }
                    }
                }, name: "XDMAC_GE");

            RegistersCollection.DefineRegister(0x20) // XDMAC_GD
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    for(int i = 0; i < NumChannels; i++)
                    {
                        if((v & (1u << i)) != 0)
                        {
                            gs &= ~(1u << i);
                            channels[i].Cis |= (1u << 2); // CIS_DIS
                        }
                    }
                    UpdateInterrupts();
                }, name: "XDMAC_GD");
            RegistersCollection.DefineRegister(0x24) // XDMAC_GS
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => gs, name: "XDMAC_GS");
            RegistersCollection.DefineRegister(0x28) // XDMAC_GRS
                .WithValueField(0, 32, valueProviderCallback: _ => grs, writeCallback: (_, val) => grs = (uint)val, name: "XDMAC_GRS");
            RegistersCollection.DefineRegister(0x2C) // XDMAC_GWS
                .WithValueField(0, 32, valueProviderCallback: _ => gws, writeCallback: (_, val) => gws = (uint)val, name: "XDMAC_GWS");
            RegistersCollection.DefineRegister(0x30) // XDMAC_GRWS (Write-Only)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => grws |= (uint)val, name: "XDMAC_GRWS");
            RegistersCollection.DefineRegister(0x34) // XDMAC_GRWR (Write-Only)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => grws &= ~(uint)val, name: "XDMAC_GRWR");
            RegistersCollection.DefineRegister(0x38) // XDMAC_GSWR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    gsws |= v;
                    for(int i = 0; i < NumChannels; i++)
                    {
                        if((v & (1u << i)) != 0 && (gs & (1u << i)) != 0)
                        {
                            TransferChannel(i, true);
                            gsws &= ~(1u << i);
                        }
                    }
                }, name: "XDMAC_GSWR");
            RegistersCollection.DefineRegister(0x3C) // XDMAC_GSWS
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => gsws, name: "XDMAC_GSWS");
            RegistersCollection.DefineRegister(0x40) // XDMAC_GSWF
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    for(int i = 0; i < NumChannels; i++)
                    {
                        if((v & (1u << i)) != 0)
                        {
                            channels[i].Cis |= (1u << 5); // FIS
                        }
                    }
                    UpdateInterrupts();
                }, name: "XDMAC_GSWF");

            for(int i = 0; i < NumChannels; i++)
            {
                int ch = i;
                long baseOff = 0x50 + ch * 0x40;
                RegistersCollection.DefineRegister(baseOff + 0x00)
                    .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { channels[ch].Cim = (channels[ch].Cim | (uint)val) & 0x0000007Fu; UpdateInterrupts(); }, name: $"XDMAC_CIE{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x04)
                    .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { channels[ch].Cim = (channels[ch].Cim & ~(uint)val) & 0x0000007Fu; UpdateInterrupts(); }, name: $"XDMAC_CID{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x08)
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => channels[ch].Cim, name: $"XDMAC_CIM{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x0C)
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                    {
                        uint v = channels[ch].Cis;
                        channels[ch].Cis = 0;
                        UpdateInterrupts();
                        return v;
                    }, name: $"XDMAC_CIS{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x10)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Csa, writeCallback: (_, val) => channels[ch].Csa = (uint)val, name: $"XDMAC_CSA{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x14)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cda, writeCallback: (_, val) => channels[ch].Cda = (uint)val, name: $"XDMAC_CDA{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x18)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cnda, writeCallback: (_, val) => channels[ch].Cnda = (uint)val, name: $"XDMAC_CNDA{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x1C)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cndc, writeCallback: (_, val) => channels[ch].Cndc = (uint)val & 0x0000001Fu, name: $"XDMAC_CNDC{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x20)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cubc, writeCallback: (_, val) => channels[ch].Cubc = (uint)val & 0x00FFFFFFu, name: $"XDMAC_CUBC{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x24)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cbc, writeCallback: (_, val) => channels[ch].Cbc = (uint)val & 0x00000FFFu, name: $"XDMAC_CBC{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x28)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cc, writeCallback: (_, val) => channels[ch].Cc = (uint)val & 0x7FEF7FF7u, name: $"XDMAC_CC{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x2C)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].CdsMsp, writeCallback: (_, val) => channels[ch].CdsMsp = (uint)val, name: $"XDMAC_CDSMSP{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x30)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Csus, writeCallback: (_, val) => channels[ch].Csus = (uint)val & 0x00FFFFFFu, name: $"XDMAC_CSUS{ch}");
                RegistersCollection.DefineRegister(baseOff + 0x34)
                    .WithValueField(0, 32, valueProviderCallback: _ => channels[ch].Cdus, writeCallback: (_, val) => channels[ch].Cdus = (uint)val & 0x00FFFFFFu, name: $"XDMAC_CDUS{ch}");
            }

            RegistersCollection.DefineRegister(0xFFC) // XDMAC_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000112u, name: "XDMAC_VERSION");
        }

        private class ChannelState
        {
            public uint Cim;
            public uint Cis;
            public uint Csa;
            public uint Cda;
            public uint Cnda;
            public uint Cndc;
            public uint Cubc;
            public uint Cbc;
            public uint Cc;
            public uint CdsMsp;
            public uint Csus;
            public uint Cdus;
            public int LinkedListDepth;

            public void Reset()
            {
                Cim = 0; Cis = 0; Csa = 0; Cda = 0;
                Cnda = 0; Cndc = 0; Cubc = 0; Cbc = 0;
                Cc = 0; CdsMsp = 0; Csus = 0; Cdus = 0;
                LinkedListDepth = 0;
            }
        }

        private const int NumChannels = 24;
        private const uint CisBis = 1u << 0;
        private const uint CisLis = 1u << 1;
        private const uint CisDis = 1u << 2;
        private const uint CisWbe = 1u << 5;

        private readonly ChannelState[] channels = System.Array.ConvertAll(new int[NumChannels], _ => new ChannelState());
        private uint gcfg;
        private uint gwac;
        private uint gim;
        private uint gis;
        private uint gs;
        private uint grs;
        private uint gws;
        private uint grws;
        private uint gsws;
    }
}
