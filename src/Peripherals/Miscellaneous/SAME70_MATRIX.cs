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
    public class SAME70_MATRIX : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_MATRIX(IMachine machine) : base(machine)
        {
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            for(int i = 0; i < MaxMasters; i++) mcfg[i] = (i == 0) ? 1u : 0u;
            for(int i = 0; i < MaxSlaves; i++)
            {
                scfg[i] = 0x000001FFu;
                pras[i] = (i <= 2) ? 0x00000222u : 0u;
                prbs[i] = 0;
            }
            mrcr = 0;
            ccfgCan0 = 0x2040019Du;
            ccfgSysio = 0x20400000u;
            ccfgPccr = 0x00022224u;
            ccfgDynckg = 0x00000000u;
            ccfgUsbmr = 0;
            ccfgSmcnfcs = 0;
            wpmr = 0;
            wpsr = 0;
        }

        public long Size => 0x1000;

        public uint Can0DmaBaseAddress => ccfgCan0 & 0xFFFF0000u;

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & WpmrWpenMask) != 0)
            {
                wpsr = WpsrWpvsMask | ((offset & 0xFFFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 MATRIX: Write Protection violation at offset 0x{0:X4}", offset);
                return false;
            }
            return true;
        }

        private void DefineRegisters()
        {
            for(int i = 0; i < MaxMasters; i++)
            {
                int idx = i;
                long off = 0x000 + idx * 4;
                RegistersCollection.DefineRegister(off)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => mcfg[idx],
                        writeCallback: (_, val) =>
                        {
                            if(CheckWriteProtection((uint)off)) mcfg[idx] = (uint)val;
                        }, name: $"MATRIX_MCFG{idx}");
            }

            for(int i = 0; i < MaxSlaves; i++)
            {
                int idx = i;
                long scfgOff = 0x040 + idx * 4;
                RegistersCollection.DefineRegister(scfgOff)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => scfg[idx],
                        writeCallback: (_, val) =>
                        {
                            if(CheckWriteProtection((uint)scfgOff)) scfg[idx] = (uint)val & 0x003F01FFu;
                        }, name: $"MATRIX_SCFG{idx}");

                long prasOff = 0x080 + idx * 8;
                RegistersCollection.DefineRegister(prasOff)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => pras[idx],
                        writeCallback: (_, val) =>
                        {
                            if(CheckWriteProtection((uint)prasOff)) pras[idx] = (uint)val & 0x33333333u;
                        }, name: $"MATRIX_PRAS{idx}");

                long prbsOff = 0x084 + idx * 8;
                RegistersCollection.DefineRegister(prbsOff)
                    .WithValueField(0, 32,
                        valueProviderCallback: _ => prbs[idx],
                        writeCallback: (_, val) =>
                        {
                            if(CheckWriteProtection((uint)prbsOff)) prbs[idx] = (uint)val;
                        }, name: $"MATRIX_PRBS{idx}");
            }

            RegistersCollection.DefineRegister(0x100)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mrcr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x100)) mrcr = (uint)val;
                    }, name: "MATRIX_MRCR");

            RegistersCollection.DefineRegister(0x110)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgCan0,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x110)) ccfgCan0 = ((uint)val & 0xFFFF0000u) | (ccfgCan0 & 0x0000FFFFu);
                    }, name: "CCFG_CAN0");

            RegistersCollection.DefineRegister(0x114)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgSysio,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x114)) ccfgSysio = (uint)val;
                    }, name: "CCFG_SYSIO");

            RegistersCollection.DefineRegister(0x118)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgPccr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x118)) ccfgPccr = (uint)val;
                    }, name: "CCFG_PCCR");

            RegistersCollection.DefineRegister(0x11C)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgDynckg,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x11C)) ccfgDynckg = (uint)val & 0x00000007u;
                    }, name: "CCFG_DYNCKG");

            RegistersCollection.DefineRegister(0x120)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgUsbmr,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x120)) ccfgUsbmr = (uint)val & 0x00000001u;
                    }, name: "CCFG_USBMR");

            RegistersCollection.DefineRegister(0x124)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => ccfgSmcnfcs,
                    writeCallback: (_, val) =>
                    {
                        if(CheckWriteProtection(0x124)) ccfgSmcnfcs = (uint)val & 0x0000001Fu;
                    }, name: "CCFG_SMCNFCS");

            RegistersCollection.DefineRegister(0x1E4)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & WpmrWpenMask,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == WpmrWpKey)
                        {
                            wpmr = v & WpmrWpenMask;
                        }
                        else if((wpmr & WpmrWpenMask) != 0)
                        {
                            wpsr = WpsrWpvsMask | (0x1E4u << 8);
                            this.Log(LogLevel.Warning, "ATSAME70 MATRIX: WPMR invalid key violation 0x{0:X8}", v);
                        }
                    }, name: "MATRIX_WPMR");

            RegistersCollection.DefineRegister(0x1E8)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0; // Read-to-Clear (RC)
                    return v;
                }, name: "MATRIX_WPSR");

            RegistersCollection.DefineRegister(0x1FC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000333u, name: "MATRIX_VERSION");
        }

        private readonly uint[] mcfg = new uint[MaxMasters];
        private readonly uint[] scfg = new uint[MaxSlaves];
        private readonly uint[] pras = new uint[MaxSlaves];
        private readonly uint[] prbs = new uint[MaxSlaves];
        private uint mrcr;
        private uint ccfgCan0;
        private uint ccfgSysio;
        private uint ccfgPccr;
        private uint ccfgDynckg;
        private uint ccfgUsbmr;
        private uint ccfgSmcnfcs;
        private uint wpmr;
        private uint wpsr;

        private const int MaxMasters = 16;
        private const int MaxSlaves = 16;
        private const uint WpmrWpKey = 0x4D415400u; // "MAT"
        private const uint WpmrWpenMask = 1u << 0;
        private const uint WpsrWpvsMask = 1u << 0;
    }
}
