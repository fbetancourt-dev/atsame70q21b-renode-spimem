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
    /// Standalone Winbond W25Q128JV 16 MB (128 Mbit) SPI NOR Flash model.
    /// Reusable across any MCU SPI controller via ISPIPeripheral.
    /// </summary>
    public class Winbond_W25Q128JV : ISPIPeripheral
    {
        public Winbond_W25Q128JV(uint size = 16u * 1024u * 1024u)
        {
            memSize = size;
            Reset();
        }

        public void Reset()
        {
            mem = null;
            status = 0x00;
            status2 = 0x00;
            status3 = 0x00;
            deepPd = false;
            FinishTransmission();
        }

        public void FinishTransmission()
        {
            if(cmd == 0x02 || cmd == 0x20 || cmd == 0x52 ||
               cmd == 0xD8 || cmd == 0xC7 || cmd == 0x60 ||
               cmd == 0x01 || cmd == 0x31 || cmd == 0x11)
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
                if(deepPd && tx != 0xAB)
                {
                    return 0xFF;
                }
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
                    case 0xB9: /* Deep Power-Down */
                        deepPd = true;
                        state = 6;
                        return 0xFF;
                    case 0xAB: /* Release Power-Down / Device ID */
                        deepPd = false;
                        state = 1;
                        return 0xFF;
                    case 0x05: /* RDSR1 */
                    case 0x35: /* RDSR2 */
                    case 0x15: /* RDSR3 */
                    case 0x01: /* WRSR1 */
                    case 0x31: /* WRSR2 */
                    case 0x11: /* WRSR3 */
                    case 0x9F: /* JEDEC ID */
                        state = 5;
                        return 0xFF;
                    case 0x90: /* Manufacturer/Device ID */
                        state = 1;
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
                    case 0x52: /* 32KB Block Erase */
                    case 0xD8: /* 64KB Block Erase */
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
                    else if(cmd == 0x52)
                    {
                        if((status & 0x02) != 0)
                        {
                            uint blk = addrBase & ~0x7FFFu;
                            uint len = Math.Min(0x8000u, memSize - blk);
                            Array.Fill(mem, (byte)0xFF, (int)blk, (int)len);
                            status = (byte)(status & ~0x02);
                        }
                        state = 6;
                    }
                    else if(cmd == 0xD8)
                    {
                        if((status & 0x02) != 0)
                        {
                            uint blk = addrBase & ~0xFFFFu;
                            uint len = Math.Min(0x10000u, memSize - blk);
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
                byte[] id = { 0xEF, 0x40, 0x18 };
                byte res = (pos < 3) ? id[pos] : (byte)0xFF;
                pos++;
                if(pos >= 3)
                {
                    state = 6;
                    pos = 0;
                }
                return res;
            }

            if(cmd == 0x90)
            {
                return (byte)((((pos++ + (addr & 1u)) & 1u) == 0) ? 0xEF : 0x17);
            }

            if(cmd == 0xAB)
            {
                return 0x17;
            }

            if(cmd == 0x05) return status;
            if(cmd == 0x35) return status2;
            if(cmd == 0x15) return status3;

            if(cmd == 0x01)
            {
                if((status & 0x02) != 0)
                {
                    status = (byte)((status & 0x03) | (tx & ~0x03));
                    status = (byte)(status & ~0x02);
                }
                state = 6;
                return 0xFF;
            }

            if(cmd == 0x31)
            {
                if((status & 0x02) != 0)
                {
                    status2 = tx;
                    status = (byte)(status & ~0x02);
                }
                state = 6;
                return 0xFF;
            }

            if(cmd == 0x11)
            {
                if((status & 0x02) != 0)
                {
                    status3 = tx;
                    status = (byte)(status & ~0x02);
                }
                state = 6;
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
        private byte status2;
        private byte status3;
        private bool deepPd;
        private byte state;
        private byte cmd;
        private uint addr;
        private uint pos;
    }
}
