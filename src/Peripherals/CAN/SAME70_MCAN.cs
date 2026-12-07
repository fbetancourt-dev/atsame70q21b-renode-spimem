//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.CAN
{
    public class SAME70_MCAN : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_MCAN(IMachine machine) : base(machine)
        {
            IRQ0 = new GPIO();
            IRQ1 = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            crel = 0x32150320u;
            endn = 0x87654321u;
            dbtp = 0x00000A33u;
            test = 0;
            rwd = 0;
            cccr = 0x00000001u; // INIT=1
            nbtp = 0x06000A03u;
            tscc = 0;
            tscv = 0;
            tocc = 0xFFFF0000u;
            tocv = 0xFFFFu;
            ecr = 0;
            psr = 0x0707u;
            tdcr = 0;
            ir = 0;
            ie = 0;
            ils = 0;
            ile = 0;
            rxf0c = 0;
            rxf0s = 0;
            rxf0a = 0;
            rxbc = 0;
            rxf1c = 0;
            rxf1s = 0;
            rxf1a = 0;
            txbc = 0;
            txfqs = 0u;
            txbar = 0;
            txbcr = 0;
            txbto = 0;
            txbcf = 0;
            txbtie = 0;
            gfc = 0;
            sidfc = 0;
            xidfc = 0;
            xidam = 0x1FFFFFFFu;
            hpms = 0;
            ndat1 = 0;
            ndat2 = 0;
            rxesc = 0;
            txesc = 0;
            txbcie = 0;
            txefc = 0;
            txefs = 0;
            txefa = 0;
            Array.Clear(msgRam, 0, msgRam.Length);
            IRQ0.Unset();
            IRQ1.Unset();
        }

        public long Size => 0x4000;

        public GPIO IRQ0 { get; }

        public GPIO IRQ1 { get; }

        private void UpdateInterrupts()
        {
            uint active = ir & ie;
            IRQ0.Set((ile & 0x01u) != 0 && (active & ~ils) != 0);
            IRQ1.Set((ile & 0x02u) != 0 && (active & ils) != 0);
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => crel, name: "MCAN_CREL");
            RegistersCollection.DefineRegister(0x04).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => endn, name: "MCAN_ENDN");
            RegistersCollection.DefineRegister(0x0C).WithValueField(0, 32, valueProviderCallback: _ => dbtp, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) dbtp = (uint)v & 0x009F1FFFu; }, name: "MCAN_DBTP");
            RegistersCollection.DefineRegister(0x10).WithValueField(0, 32, valueProviderCallback: _ => test, writeCallback: (_, v) => { if((cccr & (1u << 7)) != 0) test = (uint)v & 0x00000070u; }, name: "MCAN_TEST");
            RegistersCollection.DefineRegister(0x14).WithValueField(0, 32, valueProviderCallback: _ => rwd, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) rwd = (uint)v & 0x000000FFu; }, name: "MCAN_RWD");
            RegistersCollection.DefineRegister(0x18).WithValueField(0, 32, valueProviderCallback: _ => cccr, writeCallback: (_, v) =>
            {
                uint val = (uint)v & 0x0000F3FFu; // Mask reserved bits [31:16] and [11:10]
                if((val & 0x01u) == 0) val &= ~0x02u; // Clearing INIT clears CCE
                val = (val & ~0x08u) | (cccr & 0x08u); // CSA (bit 3) is read-only
                if((cccr & 0x03u) != 0x03u)
                {
                    // Locked: INIT(0), CCE(1), CSR(4) writable; ASM(2), MON(5), TEST(7) clear-only
                    const uint unprotMask = 0x13u;
                    const uint clearOnlyMask = 0xA4u;
                    uint cleared = val & cccr & clearOnlyMask;
                    uint keptProtected = cccr & ~(unprotMask | clearOnlyMask);
                    val = (val & unprotMask) | cleared | keptProtected;
                }
                cccr = val;
            }, name: "MCAN_CCCR");
            RegistersCollection.DefineRegister(0x1C).WithValueField(0, 32, valueProviderCallback: _ => nbtp, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) nbtp = (uint)v & 0xFFFFFF7Fu; }, name: "MCAN_NBTP");
            RegistersCollection.DefineRegister(0x20).WithValueField(0, 32, valueProviderCallback: _ => tscc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) tscc = (uint)v & 0x000F0003u; }, name: "MCAN_TSCC");
            RegistersCollection.DefineRegister(0x24).WithValueField(0, 32, valueProviderCallback: _ => tscv, writeCallback: (_, __) => tscv = 0, name: "MCAN_TSCV");
            RegistersCollection.DefineRegister(0x28).WithValueField(0, 32, valueProviderCallback: _ => tocc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) tocc = (uint)v & 0xFFFF0007u; }, name: "MCAN_TOCC");
            RegistersCollection.DefineRegister(0x2C).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => tocv, name: "MCAN_TOCV");
            RegistersCollection.DefineRegister(0x40).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => ecr, name: "MCAN_ECR");
            RegistersCollection.DefineRegister(0x44).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
            {
                uint v = psr;
                psr = (psr & ~0x7F07u) | 0x0707u; // Read clears PXE/RFDF/RBRS/RESI, resets DLEC/LEC to 7
                return v;
            }, name: "MCAN_PSR");
            RegistersCollection.DefineRegister(0x48).WithValueField(0, 32, valueProviderCallback: _ => tdcr, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) tdcr = (uint)v & 0x00007F7Fu; }, name: "MCAN_TDCR");
            RegistersCollection.DefineRegister(0x50).WithValueField(0, 32, valueProviderCallback: _ => ir, writeCallback: (_, v) => { ir &= ~(uint)v; UpdateInterrupts(); }, name: "MCAN_IR");
            RegistersCollection.DefineRegister(0x54).WithValueField(0, 32, valueProviderCallback: _ => ie, writeCallback: (_, v) => { ie = (uint)v & 0x3FFFFFFFu; UpdateInterrupts(); }, name: "MCAN_IE");
            RegistersCollection.DefineRegister(0x58).WithValueField(0, 32, valueProviderCallback: _ => ils, writeCallback: (_, v) => { ils = (uint)v & 0x3FFFFFFFu; UpdateInterrupts(); }, name: "MCAN_ILS");
            RegistersCollection.DefineRegister(0x5C).WithValueField(0, 32, valueProviderCallback: _ => ile, writeCallback: (_, v) => { ile = (uint)v & 0x00000003u; UpdateInterrupts(); }, name: "MCAN_ILE");
            RegistersCollection.DefineRegister(0xA0).WithValueField(0, 32, valueProviderCallback: _ => rxf0c, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) rxf0c = (uint)v & 0xFF7FFFFCu; }, name: "MCAN_RXF0C");
            RegistersCollection.DefineRegister(0xA4).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => rxf0s, name: "MCAN_RXF0S");
            RegistersCollection.DefineRegister(0xA8).WithValueField(0, 32, valueProviderCallback: _ => rxf0a, writeCallback: (_, v) =>
            {
                rxf0a = (uint)v & 0x0000003Fu;
                rxf0s = 0; // Acknowledge releases FIFO elements
            }, name: "MCAN_RXF0A");
            RegistersCollection.DefineRegister(0xAC).WithValueField(0, 32, valueProviderCallback: _ => rxbc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) rxbc = (uint)v & 0x0000FFFCu; }, name: "MCAN_RXBC");
            RegistersCollection.DefineRegister(0xB0).WithValueField(0, 32, valueProviderCallback: _ => rxf1c, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) rxf1c = (uint)v & 0xFF7FFFFCu; }, name: "MCAN_RXF1C");
            RegistersCollection.DefineRegister(0xB4).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => rxf1s, name: "MCAN_RXF1S");
            RegistersCollection.DefineRegister(0xB8).WithValueField(0, 32, valueProviderCallback: _ => rxf1a, writeCallback: (_, v) => { rxf1a = (uint)v & 0x0000003Fu; rxf1s = 0; }, name: "MCAN_RXF1A");
            RegistersCollection.DefineRegister(0xC0).WithValueField(0, 32, valueProviderCallback: _ => txbc, writeCallback: (_, v) =>
            {
                if((cccr & 0x03u) == 0x03u)
                {
                    txbc = (uint)v & 0x7F3FFFFCu;
                    txfqs = (txbc >> 24) & 0x3Fu;
                }
            }, name: "MCAN_TXBC");
            RegistersCollection.DefineRegister(0xC4).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => txfqs, name: "MCAN_TXFQS");
            RegistersCollection.DefineRegister(0xCC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0u, name: "MCAN_TXBRP");
            RegistersCollection.DefineRegister(0xD0).WithValueField(0, 32, valueProviderCallback: _ => txbar, writeCallback: (_, v) =>
            {
                if((cccr & 0x01u) != 0) return; // INIT=1 stops transfer
                uint val = (uint)v;
                txbar |= val;
                if(val != 0)
                {
                    txbto |= val;
                    txbcf &= ~val;
                    ir |= (1u << 9); // TC
                    if((val & 0x01u) != 0 && (test & 0x10u) != 0)
                    {
                        ir |= (1u << 0); // RF0N
                        rxf0s = (1u << 0) | (1u << 16); // F0FL=1, F0PI=1, F0GI=0
                        for(int i = 0; i < 4; i++)
                        {
                            msgRam[16 + i] = msgRam[i];
                        }
                    }
                    UpdateInterrupts();
                    txbar &= ~val;
                }
            }, name: "MCAN_TXBAR");
            RegistersCollection.DefineRegister(0xD4).WithValueField(0, 32, valueProviderCallback: _ => txbcr, writeCallback: (_, v) =>
            {
                uint val = (uint)v;
                txbcr = val;
                txbcf |= val;
                txbar &= ~val;
            }, name: "MCAN_TXBCR");
            RegistersCollection.DefineRegister(0xD8).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => txbto, name: "MCAN_TXBTO");
            RegistersCollection.DefineRegister(0xDC).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => txbcf, name: "MCAN_TXBCF");
            RegistersCollection.DefineRegister(0xE0).WithValueField(0, 32, valueProviderCallback: _ => txbtie, writeCallback: (_, v) => txbtie = (uint)v, name: "MCAN_TXBTIE");
            RegistersCollection.DefineRegister(0x80).WithValueField(0, 32, valueProviderCallback: _ => gfc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) gfc = (uint)v & 0x3Fu; }, name: "MCAN_GFC");
            RegistersCollection.DefineRegister(0x84).WithValueField(0, 32, valueProviderCallback: _ => sidfc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) sidfc = (uint)v & 0x00FFFFFCu; }, name: "MCAN_SIDFC");
            RegistersCollection.DefineRegister(0x88).WithValueField(0, 32, valueProviderCallback: _ => xidfc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) xidfc = (uint)v & 0x007FFFFCu; }, name: "MCAN_XIDFC");
            RegistersCollection.DefineRegister(0x90).WithValueField(0, 32, valueProviderCallback: _ => xidam, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) xidam = (uint)v & 0x1FFFFFFFu; }, name: "MCAN_XIDAM");
            RegistersCollection.DefineRegister(0x94).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => hpms, name: "MCAN_HPMS");
            RegistersCollection.DefineRegister(0x98).WithValueField(0, 32, valueProviderCallback: _ => ndat1, writeCallback: (_, v) => ndat1 &= ~(uint)v, name: "MCAN_NDAT1");
            RegistersCollection.DefineRegister(0x9C).WithValueField(0, 32, valueProviderCallback: _ => ndat2, writeCallback: (_, v) => ndat2 &= ~(uint)v, name: "MCAN_NDAT2");
            RegistersCollection.DefineRegister(0xBC).WithValueField(0, 32, valueProviderCallback: _ => rxesc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) rxesc = (uint)v & 0x777u; }, name: "MCAN_RXESC");
            RegistersCollection.DefineRegister(0xC8).WithValueField(0, 32, valueProviderCallback: _ => txesc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) txesc = (uint)v & 0x7u; }, name: "MCAN_TXESC");
            RegistersCollection.DefineRegister(0xE4).WithValueField(0, 32, valueProviderCallback: _ => txbcie, writeCallback: (_, v) => txbcie = (uint)v, name: "MCAN_TXBCIE");
            RegistersCollection.DefineRegister(0xF0).WithValueField(0, 32, valueProviderCallback: _ => txefc, writeCallback: (_, v) => { if((cccr & 0x03u) == 0x03u) txefc = (uint)v & 0x3F3FFFFCu; }, name: "MCAN_TXEFC");
            RegistersCollection.DefineRegister(0xF4).WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => txefs, name: "MCAN_TXEFS");
            RegistersCollection.DefineRegister(0xF8).WithValueField(0, 32, valueProviderCallback: _ => txefa, writeCallback: (_, v) => txefa = (uint)v & 0x0000001Fu, name: "MCAN_TXEFA");

            for(int i = 0; i < msgRam.Length; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(0x100 + idx * 4)
                    .WithValueField(0, 32, valueProviderCallback: _ => msgRam[idx], writeCallback: (_, v) => msgRam[idx] = (uint)v, name: $"MCAN_RAM_{idx}");
            }
        }

        private uint crel, endn, dbtp, test, rwd, cccr, nbtp, tscc, tscv, tocc, tocv, ecr, psr, tdcr;
        private uint ir, ie, ils, ile, rxf0c, rxf0s, rxf0a, rxbc, rxf1c, rxf1s, rxf1a;
        private uint txbc, txfqs, txbar, txbcr, txbto, txbcf, txbtie;
        private uint gfc, sidfc, xidfc, xidam, hpms, ndat1, ndat2, rxesc, txesc, txbcie, txefc, txefs, txefa;
        private readonly uint[] msgRam = new uint[0x7C0];
    }
}
