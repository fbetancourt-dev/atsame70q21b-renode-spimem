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
    /// Standalone Microchip SST26VF064B 8 MB (64 Mbit) SPI NOR Flash model.
    /// Reusable across any MCU SPI controller via ISPIPeripheral.
    /// </summary>
    public class Microchip_SST26VF064B : ISPIPeripheral
    {
        public Microchip_SST26VF064B(uint size = 8u * 1024u * 1024u)
        {
            memSize = size;
            Reset();
        }

        public void Reset()
        {
            mem = null;
            status = 0x00;
            configReg = 0x08; /* IOC=1 default per DS20005119J */
            FinishTransmission();
        }

        public void FinishTransmission()
        {
            if(cmd == 0x02 || cmd == 0x20 || cmd == 0xD8 ||
               cmd == 0xC7 || cmd == 0x60 || cmd == 0x01 || cmd == 0x98)
            {
                status = (byte)(status & ~0x02); /* Clear WEL */
            }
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
                    case 0x06: /* WREN */
                        status |= 0x02;
                        state = 6;
                        return 0xFF;
                    case 0x04: /* WRDI */
                        status = (byte)(status & ~0x02);
                        state = 6;
                        return 0xFF;
                    case 0x98: /* ULBPR (requires WREN) */
                        if((status & 0x02) != 0)
                        {
                            status = (byte)(status & ~0x02);
                        }
                        state = 6;
                        return 0xFF;
                    case 0x05: /* RDSR */
                    case 0x35: /* RDCR */
                    case 0x01: /* WRSR */
                    case 0x9F: /* JEDEC ID */
                        state = 5;
                        return 0xFF;
                    case 0xC7:
                    case 0x60: /* Chip Erase */
                        if((status & 0x02) != 0)
                        {
                            Array.Fill(mem, (byte)0xFF);
                            status = (byte)(status & ~0x02);
                        }
                        state = 6;
                        return 0xFF;
                    case 0x03: /* Read */
                    case 0x0B: /* Fast Read */
                    case 0x02: /* Page Program */
                    case 0x20: /* 4KB Sector Erase */
                    case 0xD8: /* Asymmetric Block Erase */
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
                    uint addrBase = addr % memSize;
                    if(cmd == 0x20)
                    {
                        if((status & 0x02) != 0)
                        {
                            uint sec = addrBase & ~0xFFFu;
                            uint len = Math.Min(0x1000u, memSize - sec);
                            Array.Fill(mem, (byte)0xFF, (int)sec, (int)len);
                            status = (byte)(status & ~0x02);
                        }
                        state = 6;
                    }
                    else if(cmd == 0xD8)
                    {
                        if((status & 0x02) != 0)
                        {
                            uint bsz = BlockSize(addrBase);
                            uint blk = addrBase & ~(bsz - 1u);
                            uint len = Math.Min(bsz, memSize - blk);
                            Array.Fill(mem, (byte)0xFF, (int)blk, (int)len);
                            status = (byte)(status & ~0x02);
                        }
                        state = 6;
                    }
                    else if(cmd == 0x0B)
                    {
                        state = 4; /* 1 dummy byte */
                    }
                    else
                    {
                        state = 5;
                    }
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
                byte[] id = { 0xBF, 0x26, 0x43 };
                byte res = (pos < 3) ? id[pos] : (byte)0xFF;
                pos++;
                if(pos >= 3)
                {
                    state = 6;
                    pos = 0;
                }
                return res;
            }

            if(cmd == 0x05) return status;
            if(cmd == 0x35) return configReg;

            if(cmd == 0x01)
            {
                if((status & 0x02) != 0)
                {
                    if(pos == 0)
                    {
                        status = (byte)((status & 0x03) | (tx & ~0x03));
                    }
                    else if(pos == 1)
                    {
                        configReg = tx;
                        status = (byte)(status & ~0x02);
                        state = 6;
                    }
                    pos++;
                }
                else
                {
                    state = 6;
                }
                return 0xFF;
            }

            if(cmd == 0x03 || cmd == 0x0B)
            {
                uint idx = (addr + pos++) % memSize;
                return mem[idx];
            }

            if(cmd == 0x02)
            {
                if((status & 0x02) != 0)
                {
                    uint pageBase = (addr % memSize) & ~0xFFu;
                    uint idx = pageBase | ((addr + pos) & 0xFFu);
                    mem[idx] &= tx;
                }
                pos++;
                return 0xFF;
            }

            return 0xFF;
        }

        private static uint BlockSize(uint addr)
        {
            if(addr < 0x008000u || addr >= 0x7F8000u) return 0x2000u;  /* 8 KB */
            if(addr < 0x010000u || addr >= 0x7F0000u) return 0x8000u;  /* 32 KB */
            return 0x10000u;                                           /* 64 KB */
        }

        private void EnsureMem()
        {
            if(mem == null)
            {
                mem = new byte[memSize];
                Array.Fill(mem, (byte)0xFF);
            }
        }

        private readonly uint memSize;
        private byte[] mem;
        private byte status;
        private byte configReg;
        private byte state;
        private byte cmd;
        private uint addr;
        private uint pos;
    }
}
