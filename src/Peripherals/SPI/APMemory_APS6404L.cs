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
    /// Standalone AP Memory APS6404L-3SQR 8 MB (64 Mbit) SPI PSRAM model.
    /// Reusable across any MCU SPI controller via ISPIPeripheral.
    /// </summary>
    public class APMemory_APS6404L : ISPIPeripheral
    {
        public APMemory_APS6404L(uint size = 8u * 1024u * 1024u)
        {
            memSize = size;
            Reset();
        }

        public void Reset()
        {
            mem = null;
            resetEn = false;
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
                if(tx != 0x99)
                {
                    resetEn = (tx == 0x66);
                }
                cmd = tx;
                pos = 0;
                addr = 0;
                switch(tx)
                {
                    case 0x66: /* RSTEN */
                        state = 6;
                        return 0xFF;
                    case 0x99: /* RST */
                        if(resetEn)
                        {
                            resetEn = false;
                        }
                        state = 6;
                        return 0xFF;
                    case 0x9F: /* Read ID (takes 3 addr bytes) */
                    case 0x03: /* Read */
                    case 0x0B: /* Fast Read */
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
                    state = (byte)((cmd == 0x0B) ? 4 : 5);
                }
                return 0xFF;
            }

            if(state == 4)
            {
                state = 5;
                return 0xFF;
            }

            if(state == 6)
            {
                return 0xFF;
            }

            if(cmd == 0x9F)
            {
                byte[] id = { 0x0D, 0x5D, 0x40, 0x00 };
                byte res = (pos < 4) ? id[pos] : (byte)0xFF;
                pos++;
                return res;
            }

            if(cmd == 0x03 || cmd == 0x0B)
            {
                return mem[(addr + pos++) % memSize];
            }

            if(cmd == 0x02)
            {
                mem[(addr + pos++) % memSize] = tx;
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
        private bool resetEn;
        private byte state;
        private byte cmd;
        private uint addr;
        private uint pos;
    }
}
