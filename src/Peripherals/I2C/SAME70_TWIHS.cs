//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using System.Collections.Generic;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Logging;
using Antmicro.Renode.Peripherals.Bus;
using Antmicro.Renode.Utilities;

namespace Antmicro.Renode.Peripherals.I2C
{
    public class SAME70_TWIHS : SimpleContainer<II2CPeripheral>, IDoubleWordPeripheral, IKnownSize, IProvidesRegisterCollection<DoubleWordRegisterCollection>
    {
        public SAME70_TWIHS(IMachine machine) : base(machine)
        {
            RegistersCollection = new DoubleWordRegisterCollection(this);
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            RegistersCollection.Reset();
            mmr = 0;
            smr = 0;
            iadr = 0;
            cwgr = 0;
            smbtr = 0;
            filtr = 0;
            swmr = 0;
            imr = 0;
            rhr = 0;
            thr = 0;
            wpmr = 0;
            wpsr = 0;
            masterEnabled = false;
            txcomp = true;
            rxrdy = false;
            txrdy = false;
            svread = true;
            ovre = false;
            unre = false;
            nack = false;
            txBuffer.Clear();
            rxQueue.Clear();
            IRQ.Unset();
        }

        public uint ReadDoubleWord(long offset)
        {
            return RegistersCollection.Read(offset);
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            RegistersCollection.Write(offset, value);
        }

        public long Size => 0x100;

        public GPIO IRQ { get; } = new GPIO();

        public DoubleWordRegisterCollection RegistersCollection { get; }

        private bool CheckWriteProtection(uint offset)
        {
            if((wpmr & 0x1u) != 0)
            {
                wpsr = 0x1u | ((offset & 0xFFFFu) << 8);
                this.Log(LogLevel.Warning, "ATSAME70 TWIHS: Write Protect violation at offset 0x{0:X4}", offset);
                return false;
            }
            return true;
        }

        private uint BuildStatusRegister()
        {
            uint sr = 0x03000000u; // SCL=1 (bit 24), SDA=1 (bit 25) idle high
            if(txcomp) sr |= (1u << 0);
            if(rxrdy)  sr |= (1u << 1);
            if(txrdy)  sr |= (1u << 2);
            if(svread) sr |= (1u << 3);
            if(ovre)   sr |= (1u << 6);
            if(unre)   sr |= (1u << 7);
            if(nack)   sr |= (1u << 8);
            return sr;
        }

        private void UpdateInterrupts()
        {
            IRQ.Set((BuildStatusRegister() & imr) != 0);
        }

        private byte[] GetInternalAddressBytes()
        {
            int iadrsz = (int)((mmr >> 8) & 0x3u);
            if(iadrsz == 0)
            {
                return Array.Empty<byte>();
            }
            var bytes = new byte[iadrsz];
            for(int i = 0; i < iadrsz; i++)
            {
                bytes[i] = (byte)((iadr >> (8 * (iadrsz - 1 - i))) & 0xFFu);
            }
            return bytes;
        }

        private void StartMasterRead(bool sendStop)
        {
            int dadr = (int)((mmr >> 16) & 0x7Fu);
            if(!TryGetByAddress(dadr, out var slave))
            {
                nack = true;
                rxrdy = false;
                txcomp = true;
                UpdateInterrupts();
                return;
            }

            nack = false;
            var addrBytes = GetInternalAddressBytes();
            if(addrBytes.Length > 0)
            {
                slave.Write(addrBytes);
            }
            byte[] readBytes = slave.Read(1);
            if(readBytes != null && readBytes.Length > 0)
            {
                rhr = readBytes[0];
                if(rxrdy)
                {
                    ovre = true;
                }
                rxrdy = true;
            }
            if(sendStop)
            {
                slave.FinishTransmission();
                txcomp = true;
            }
            else
            {
                txcomp = false;
            }
            UpdateInterrupts();
        }

        private void FlushMasterWrite(bool sendStop)
        {
            int dadr = (int)((mmr >> 16) & 0x7Fu);
            if(!TryGetByAddress(dadr, out var slave))
            {
                nack = true;
                txcomp = true;
                txBuffer.Clear();
                UpdateInterrupts();
                return;
            }

            nack = false;
            var payload = new List<byte>();
            payload.AddRange(GetInternalAddressBytes());
            payload.AddRange(txBuffer);
            txBuffer.Clear();
            if(payload.Count > 0)
            {
                slave.Write(payload.ToArray());
            }
            if(sendStop)
            {
                slave.FinishTransmission();
                txcomp = true;
            }
            else
            {
                txcomp = false;
            }
            txrdy = masterEnabled;
            UpdateInterrupts();
        }

        private void DefineRegisters()
        {
            // 0x00 TWIHS_CR (Write-Only per DS60001527D §43.7.1)
            RegistersCollection.DefineRegister(0x00)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => 0u,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & (1u << 7)) != 0) // SWRST
                        {
                            uint savedWpmr = wpmr;
                            Reset();
                            wpmr = savedWpmr;
                            return;
                        }
                        if((v & (1u << 24)) != 0) // THRCLR
                        {
                            txBuffer.Clear();
                            txrdy = masterEnabled;
                        }
                        if((v & (1u << 2)) != 0) // MSEN
                        {
                            masterEnabled = true;
                            txrdy = true;
                        }
                        if((v & (1u << 3)) != 0) // MSDIS
                        {
                            masterEnabled = false;
                            txrdy = false;
                        }
                        bool start = (v & (1u << 0)) != 0;
                        bool stop = (v & (1u << 1)) != 0;
                        bool mread = (mmr & (1u << 12)) != 0;

                        if(start)
                        {
                            if(mread)
                            {
                                StartMasterRead(stop);
                            }
                            else
                            {
                                txcomp = false;
                                if(stop || txBuffer.Count > 0)
                                {
                                    FlushMasterWrite(stop);
                                }
                            }
                        }
                        else if(stop && !mread)
                        {
                            FlushMasterWrite(true);
                        }
                        UpdateInterrupts();
                    }, name: "TWIHS_CR");

            // 0x04 TWIHS_MMR
            RegistersCollection.DefineRegister(0x04)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => mmr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x04)) mmr = (uint)val & 0x017F1F00u; },
                    name: "TWIHS_MMR");

            // 0x08 TWIHS_SMR
            RegistersCollection.DefineRegister(0x08)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => smr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x08)) smr = (uint)val; },
                    name: "TWIHS_SMR");

            // 0x0C TWIHS_IADR
            RegistersCollection.DefineRegister(0x0C)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => iadr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x0C)) iadr = (uint)val & 0x00FFFFFFu; },
                    name: "TWIHS_IADR");

            // 0x10 TWIHS_CWGR
            RegistersCollection.DefineRegister(0x10)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cwgr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x10)) cwgr = (uint)val & 0x3F07FFFFu; },
                    name: "TWIHS_CWGR");

            // 0x20 TWIHS_SR (Read-Only; error flags NACK/OVRE/UNRE are Read-to-Clear)
            RegistersCollection.DefineRegister(0x20)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = BuildStatusRegister();
                    nack = false;
                    ovre = false;
                    unre = false;
                    UpdateInterrupts();
                    return v;
                }, name: "TWIHS_SR");

            // 0x24 TWIHS_IER
            RegistersCollection.DefineRegister(0x24)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { imr = (imr | (uint)val) & 0x001F0FF7u; UpdateInterrupts(); }, name: "TWIHS_IER");

            // 0x28 TWIHS_IDR
            RegistersCollection.DefineRegister(0x28)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) => { imr = (imr & ~(uint)val) & 0x001F0FF7u; UpdateInterrupts(); }, name: "TWIHS_IDR");

            // 0x2C TWIHS_IMR
            RegistersCollection.DefineRegister(0x2C)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "TWIHS_IMR");

            // 0x30 TWIHS_RHR
            RegistersCollection.DefineRegister(0x30)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    byte val = rhr;
                    rxrdy = false;
                    UpdateInterrupts();
                    return val;
                }, name: "TWIHS_RHR");

            // 0x34 TWIHS_THR (Write-Only)
            RegistersCollection.DefineRegister(0x34)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    thr = (byte)((uint)val & 0xFFu);
                    txBuffer.Add(thr);
                    txcomp = false;
                    txrdy = masterEnabled;
                    UpdateInterrupts();
                }, name: "TWIHS_THR");

            // 0x38 TWIHS_SMBTR
            RegistersCollection.DefineRegister(0x38)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => smbtr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x38)) smbtr = (uint)val; },
                    name: "TWIHS_SMBTR");

            // 0x44 TWIHS_FILTR
            RegistersCollection.DefineRegister(0x44)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => filtr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x44)) filtr = (uint)val & 0x00000707u; },
                    name: "TWIHS_FILTR");

            // 0x4C TWIHS_SWMR
            RegistersCollection.DefineRegister(0x4C)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => swmr,
                    writeCallback: (_, val) => { if(CheckWriteProtection(0x4C)) swmr = (uint)val; },
                    name: "TWIHS_SWMR");

            // 0xE4 TWIHS_WPMR (WPKEY = 0x545749 "TWI")
            RegistersCollection.DefineRegister(0xE4)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & 0x1u,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == 0x54574900u)
                        {
                            wpmr = v & 0x1u;
                        }
                        else if((wpmr & 0x1u) != 0)
                        {
                            wpsr = 0x1u | (0xE4u << 8);
                        }
                    }, name: "TWIHS_WPMR");

            // 0xE8 TWIHS_WPSR (Read-to-Clear)
            RegistersCollection.DefineRegister(0xE8)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "TWIHS_WPSR");

            // 0xFC TWIHS_VERSION
            RegistersCollection.DefineRegister(0xFC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000602u, name: "TWIHS_VERSION");
        }

        private uint mmr, smr, iadr, cwgr, smbtr, filtr, swmr, imr, wpmr, wpsr;
        private byte rhr, thr;
        private bool masterEnabled, txcomp, rxrdy, txrdy, svread, ovre, unre, nack;
        private readonly List<byte> txBuffer = new List<byte>();
        private readonly Queue<byte> rxQueue = new Queue<byte>();
    }
}
