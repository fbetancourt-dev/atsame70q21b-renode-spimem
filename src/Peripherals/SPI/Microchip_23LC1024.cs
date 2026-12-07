//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using Antmicro.Renode.Core;

namespace Antmicro.Renode.Peripherals.SPI
{
    /// <summary>
    /// Standalone Microchip 23LC1024 128 KB (1 Mbit) Serial SRAM model.
    /// Reusable across any MCU SPI controller via ISPIPeripheral.
    /// </summary>
    public class Microchip_23LC1024 : ISPIPeripheral
    {
        public Microchip_23LC1024(uint size = 128u * 1024u)
        {
            memSize = size;
            Reset();
        }

        public void Reset()
        {
            mem = null;
            modeReg = 0x40; /* Sequential mode default per DS20005142C */
            FinishTransmission();
        }

        public void FinishTransmission()
        {
            state = 0;
            pos = 0;
            cmd = 0;
        }

        public byte Transmit(byte tx)
        {
            EnsureMem();

            if(state == 0)
            {
                cmd = tx;
                pos = 0;
                addr = 0;
                switch(tx)
                {
                    case 0x05: /* RDMR */
                    case 0x01: /* WRMR */
                        state = 5;
                        return 0xFF;
                    case 0x03: /* Read */
                    case 0x02: /* Write */
                        state = 1;
                        return 0xFF;
                    default:
                        state = 6;
                        return 0xFF;
                }
            }

            if(state >= 1 && state <= 3)
            {
                addr = (addr << 8) | tx;
                state++;
                if(state == 4)
                {
                    state = 5;
                }
                return 0xFF;
            }

            if(state == 6)
            {
                return 0xFF;
            }

            if(cmd == 0x05)
            {
                return (byte)(modeReg & 0xC0u);
            }

            if(cmd == 0x01)
            {
                byte m = (byte)(tx & 0xC0u);
                if(m != 0xC0) /* 0xC0 is reserved */
                {
                    modeReg = m;
                }
                state = 6;
                return 0xFF;
            }

            if(cmd == 0x03)
            {
                byte m = (byte)(modeReg & 0xC0u);
                if(m == 0x00) /* Byte mode */
                {
                    byte v = (pos == 0) ? mem[addr % memSize] : (byte)0xFF;
                    pos++;
                    return v;
                }
                if(m == 0x80) /* 32-byte Page wrap */
                {
                    uint pbase = (addr % memSize) & ~0x1Fu;
                    uint idx = pbase | ((addr + pos++) & 0x1Fu);
                    return mem[idx];
                }
                return mem[(addr + pos++) % memSize]; /* Sequential mode */
            }

            if(cmd == 0x02)
            {
                byte m = (byte)(modeReg & 0xC0u);
                if(m == 0x00) /* Byte mode */
                {
                    if(pos == 0)
                    {
                        mem[addr % memSize] = tx;
                    }
                }
                else if(m == 0x80) /* 32-byte Page wrap */
                {
                    uint pbase = (addr % memSize) & ~0x1Fu;
                    uint idx = pbase | ((addr + pos) & 0x1Fu);
                    mem[idx] = tx;
                }
                else /* Sequential mode */
                {
                    mem[(addr + pos) % memSize] = tx;
                }
                pos++;
                return 0xFF;
            }

            return 0xFF;
        }

        private void EnsureMem()
        {
            if(mem == null)
            {
                mem = new byte[memSize];
            }
        }

        private readonly uint memSize;
        private byte[] mem;
        private byte modeReg;
        private byte state;
        private byte cmd;
        private uint addr;
        private uint pos;
    }
}
