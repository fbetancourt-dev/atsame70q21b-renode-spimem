//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.UART
{
    public class SAME70_USART : UARTBase, IDoubleWordPeripheral, IKnownSize
    {
        public SAME70_USART(IMachine machine, bool isUart = false) : base(machine)
        {
            this.isUart = isUart;
            registers = new DoubleWordRegisterCollection(this);
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            registers.Reset();
            cr = 0;
            mr = 0;
            imr = 0;
            // DS60001527D §44.7.10: US_CSR resets to 0x00000000 (TXRDY/TXEMPTY set on TXEN)
            csr = 0;
            rhr = 0;
            brgr = 0;
            rtor = 0;
            ttgr = 0;
            fidi = 0x174u;
            ifReg = 0;
            man = 0xB0011004u;
            linmr = 0;
            linir = 0;
            linbrr = 0;
            wpmr = 0;
            wpsr = 0;
            IRQ.Unset();
        }

        public uint ReadDoubleWord(long offset)
        {
            return registers.Read(offset);
        }

        public void WriteDoubleWord(long offset, uint value)
        {
            registers.Write(offset, value);
        }

        public long Size => 0x100;

        public GPIO IRQ { get; } = new GPIO();

        public override Bits StopBits => Bits.One;

        public override Parity ParityBit => Parity.None;

        public override uint BaudRate => 115200;

        protected override void CharWritten()
        {
            if(TryGetCharacter(out byte ch))
            {
                if((cr & CrRxen) == 0)
                {
                    return;
                }
                if((csr & CsRxrdy) != 0)
                {
                    csr |= CsOvre;
                }
                else
                {
                    rhr = ch;
                    csr |= CsRxrdy;
                }
                UpdateInterrupts();
            }
        }

        protected override void QueueEmptied()
        {
        }

        private void UpdateInterrupts()
        {
            IRQ.Set((csr & imr) != 0);
        }

        private void DefineRegisters()
        {
            registers.DefineRegister(0x00) // US_CR (Write-Only per DS60001527D §44.7.1)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => 0,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & CrRstrx) != 0)
                        {
                            cr &= ~CrRxen;
                            csr &= ~CsRxrdy;
                        }
                        if((v & CrRsttx) != 0)
                        {
                            cr &= ~CrTxen;
                            csr &= ~CsRtsImage;
                        }
                        if((v & CrRxen) != 0) cr |= CrRxen;
                        if((v & CrRxdis) != 0) cr &= ~CrRxen;
                        if((v & CrTxen) != 0)
                        {
                            cr |= CrTxen;
                            csr |= (CsTxrdy | CsTxempty);
                        }
                        if((v & CrTxdis) != 0)
                        {
                            cr &= ~CrTxen;
                            csr &= ~CsRtsImage;
                        }
                        if((v & CrRststa) != 0)
                        {
                            csr &= ~(CsOvre | CsFrame | CsPare | CsLinbk | CsLinid | CsLintc);
                        }
                        if((v & CrRtsen) != 0) csr |= CsRtsImage;
                        if((v & CrRtsdis) != 0) csr &= ~CsRtsImage;
                        UpdateInterrupts();
                    }, name: "US_CR");

            registers.DefineRegister(0x04) // US_MR
                .WithValueField(0, 32, valueProviderCallback: _ => mr, writeCallback: (_, v) =>
                {
                    if((wpmr & 1u) != 0)
                    {
                        wpsr = 1u | (0x04u << 8);
                        return;
                    }
                    mr = isUart ? ((uint)v & 0x0000DE10u) : ((uint)v & 0xF7FFFFFFu);
                }, name: "US_MR");

            registers.DefineRegister(0x08) // US_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & (isUart ? 0x000082E3u : 0xFF0FE7E7u); UpdateInterrupts(); }, name: "US_IER");

            registers.DefineRegister(0x0C) // US_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & (isUart ? 0x000082E3u : 0xFF0FE7E7u); UpdateInterrupts(); }, name: "US_IDR");

            registers.DefineRegister(0x10) // US_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "US_IMR");

            registers.DefineRegister(0x14) // US_CSR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => csr, name: "US_CSR");

            registers.DefineRegister(0x18) // US_RHR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = rhr;
                    csr &= ~CsRxrdy;
                    UpdateInterrupts();
                    return v;
                }, name: "US_RHR");

            registers.DefineRegister(0x1C) // US_THR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    if((cr & CrTxen) == 0)
                    {
                        csr &= ~CsRtsImage;
                        return;
                    }

                    byte ch = (byte)((uint)val & 0xFFu);
                    uint mode = mr & 0x0Fu;
                    bool isRs485 = mode == 0x01u;
                    bool isLinMstr = mode == 0x0Au;

                    if(isRs485)
                    {
                        csr |= CsRtsImage;
                    }

                    if(isLinMstr)
                    {
                        csr |= (CsLinbk | CsLintc);
                        if(ch == 0x55 || ch == 0x20 || (ch & 0xC0) != 0)
                        {
                            csr |= CsLinid;
                        }
                    }

                    // Local Loopback (CHMODE == 2)
                    if(((mr >> 14) & 0x03u) == 0x02u)
                    {
                        if((cr & CrRxen) != 0)
                        {
                            if((csr & CsRxrdy) != 0)
                            {
                                csr |= CsOvre;
                            }
                            else
                            {
                                rhr = ch;
                                csr |= CsRxrdy;
                            }
                        }
                    }
                    else
                    {
                        TransmitCharacter(ch);
                    }

                    if(isRs485)
                    {
                        csr &= ~CsRtsImage;
                    }

                    csr |= (CsTxrdy | CsTxempty);
                    UpdateInterrupts();
                }, name: "US_THR");

            registers.DefineRegister(0x20) // US_BRGR
                .WithValueField(0, 32, valueProviderCallback: _ => brgr, writeCallback: (_, v) =>
                {
                    if((wpmr & 1u) != 0)
                    {
                        wpsr = 1u | (0x20u << 8);
                        return;
                    }
                    brgr = isUart ? ((uint)v & 0x0000FFFFu) : ((uint)v & 0x0007FFFFu);
                }, name: "US_BRGR");

            registers.DefineRegister(0x24) // US_RTOR / UART_CMPR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => rtor,
                    writeCallback: (_, v) =>
                    {
                        if((wpmr & 1u) != 0) { wpsr = 1u | (0x24u << 8); return; }
                        rtor = isUart ? ((uint)v & 0x00FF50FFu) : ((uint)v & 0xFFFFu);
                    },
                    name: "US_RTOR");

            registers.DefineRegister(0x28) // US_TTGR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : ttgr,
                    writeCallback: (_, v) =>
                    {
                        if(isUart) return;
                        if((wpmr & 1u) != 0) { wpsr = 1u | (0x28u << 8); return; }
                        ttgr = (uint)v & 0xFFu;
                    },
                    name: "US_TTGR");

            registers.DefineRegister(0x40) // US_FIDI
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : fidi,
                    writeCallback: (_, v) =>
                    {
                        if(isUart) return;
                        if((wpmr & 1u) != 0) { wpsr = 1u | (0x40u << 8); return; }
                        fidi = (uint)v & 0x7FFu;
                    },
                    name: "US_FIDI");

            registers.DefineRegister(0x4C) // US_IF
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : ifReg,
                    writeCallback: (_, v) =>
                    {
                        if(isUart) return;
                        if((wpmr & 1u) != 0) { wpsr = 1u | (0x4Cu << 8); return; }
                        ifReg = (uint)v & 0xFFu;
                    },
                    name: "US_IF");

            registers.DefineRegister(0x50) // US_MAN
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : man,
                    writeCallback: (_, v) =>
                    {
                        if(isUart) return;
                        if((wpmr & 1u) != 0) { wpsr = 1u | (0x50u << 8); return; }
                        man = (uint)v & 0xF30F130Fu;
                    },
                    name: "US_MAN");

            registers.DefineRegister(0x54) // US_LINMR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : linmr,
                    writeCallback: (_, v) => { if(!isUart) linmr = (uint)v & 0x0003FFFFu; },
                    name: "US_LINMR");

            registers.DefineRegister(0x58) // US_LINIR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => isUart ? 0u : linir,
                    writeCallback: (_, v) => { if(!isUart) linir = (uint)v & 0xFFu; },
                    name: "US_LINIR");

            registers.DefineRegister(0x5C) // US_LINBRR
                .WithValueField(0, 32, FieldMode.Read,
                    valueProviderCallback: _ => isUart ? 0u : linbrr,
                    name: "US_LINBRR");

            registers.DefineRegister(0xFC) // US_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000830u, name: "US_VERSION");

            registers.DefineRegister(0xE4) // US_WPMR / UART_WPMR
                .WithValueField(0, 32, valueProviderCallback: _ => wpmr, writeCallback: (_, v) =>
                {
                    uint val = (uint)v;
                    uint expectedKey = isUart ? 0x554152u : 0x555341u; // "UAR" vs "USA"
                    if(((val >> 8) & 0xFFFFFFu) == expectedKey)
                    {
                        wpmr = val & 0x01u;
                    }
                    else if(!isUart && (wpmr & 0x01u) != 0)
                    {
                        wpsr = (0xE4u << 8) | 0x01u;
                    }
                }, name: "US_WPMR");

            registers.DefineRegister(0xE8) // US_WPSR (RC, USART only)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    if(isUart) return 0u;
                    uint v = wpsr;
                    wpsr = 0;
                    return v;
                }, name: "US_WPSR");
        }

        private readonly bool isUart;

        private readonly DoubleWordRegisterCollection registers;
        private uint cr, mr, imr, csr, rhr, brgr, rtor, ttgr, fidi = 0x174u, ifReg, man = 0xB0011004u, linmr, linir, linbrr, wpmr, wpsr;

        private const uint CrRstrx = 1u << 2;
        private const uint CrRsttx = 1u << 3;
        private const uint CrRxen = 1u << 4;
        private const uint CrRxdis = 1u << 5;
        private const uint CrTxen = 1u << 6;
        private const uint CrTxdis = 1u << 7;
        private const uint CrRststa = 1u << 8;
        private const uint CrRtsen = 1u << 18;
        private const uint CrRtsdis = 1u << 19;

        private const uint CsRxrdy = 1u << 0;
        private const uint CsTxrdy = 1u << 1;
        private const uint CsOvre = 1u << 5;
        private const uint CsFrame = 1u << 6;
        private const uint CsPare = 1u << 7;
        private const uint CsTxempty = 1u << 9;
        private const uint CsLinbk = 1u << 13;
        private const uint CsLinid = 1u << 14;
        private const uint CsLintc = 1u << 15;
        private const uint CsRtsImage = 1u << 22;
    }
}
