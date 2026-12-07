//
// Copyright (c) 2026 Francisco Betancourt
//
// This file is licensed under the MIT License.
//

using System;
using System.Security.Cryptography;
using Antmicro.Renode.Core;
using Antmicro.Renode.Core.Structure.Registers;
using Antmicro.Renode.Peripherals.Bus;

namespace Antmicro.Renode.Peripherals.Miscellaneous
{
    public class SAME70_ICM : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_ICM(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            cfg = 0;
            sr = 0;
            cdbcr = 0;
            imr = 0;
            isr = 0;
            uasr = 0;
            dscr = 0;
            hash = 0;
            Array.Clear(uihval, 0, uihval.Length);
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        private void UpdateInterrupts()
        {
            IRQ.Set((isr & imr) != 0);
        }

        private static readonly uint[] Sha256K = {
            0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
            0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
            0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
            0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
            0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
            0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
            0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
            0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u
        };

        private static uint RotR(uint x, int n) => (x >> n) | (x << (32 - n));
        private static uint RotL(uint x, int n) => (x << n) | (x >> (32 - n));

        private static byte[] ComputeRawSha1(byte[] data)
        {
            uint[] h = { 0x67452301u, 0xEFCDAB89u, 0x98BADCFEu, 0x10325476u, 0xC3D2E1F0u };
            uint[] w = new uint[80];
            for(int off = 0; off + 64 <= data.Length; off += 64)
            {
                for(int i = 0; i < 16; i++)
                {
                    int b = off + i * 4;
                    w[i] = ((uint)data[b] << 24) | ((uint)data[b + 1] << 16) | ((uint)data[b + 2] << 8) | data[b + 3];
                }
                for(int i = 16; i < 80; i++)
                {
                    w[i] = RotL(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
                }
                uint a = h[0], b0 = h[1], c = h[2], d = h[3], e = h[4];
                for(int i = 0; i < 80; i++)
                {
                    uint f, k;
                    if(i < 20) { f = (b0 & c) | ((~b0) & d); k = 0x5A827999u; }
                    else if(i < 40) { f = b0 ^ c ^ d; k = 0x6ED9EBA1u; }
                    else if(i < 60) { f = (b0 & c) | (b0 & d) | (c & d); k = 0x8F1BBCDCu; }
                    else { f = b0 ^ c ^ d; k = 0xCA62C1D6u; }
                    uint temp = RotL(a, 5) + f + e + k + w[i];
                    e = d; d = c; c = RotL(b0, 30); b0 = a; a = temp;
                }
                h[0] += a; h[1] += b0; h[2] += c; h[3] += d; h[4] += e;
            }
            byte[] outBytes = new byte[20];
            for(int i = 0; i < 5; i++)
            {
                outBytes[i * 4 + 0] = (byte)(h[i] >> 24);
                outBytes[i * 4 + 1] = (byte)(h[i] >> 16);
                outBytes[i * 4 + 2] = (byte)(h[i] >> 8);
                outBytes[i * 4 + 3] = (byte)h[i];
            }
            return outBytes;
        }

        private static byte[] ComputeRawSha256(byte[] data, bool sha224)
        {
            uint[] h = sha224
                ? new uint[] { 0xc1059ed8u, 0x367cd507u, 0x3070dd17u, 0xf70e5939u, 0xffc00b31u, 0x68581511u, 0x64f98fa7u, 0xbefa4fa4u }
                : new uint[] { 0x6a09e667u, 0xbb67ae85u, 0x3c6ef372u, 0xa54ff53au, 0x510e527fu, 0x9b05688cu, 0x1f83d9abu, 0x5be0cd19u };
            uint[] w = new uint[64];
            for(int off = 0; off + 64 <= data.Length; off += 64)
            {
                for(int i = 0; i < 16; i++)
                {
                    int b = off + i * 4;
                    w[i] = ((uint)data[b] << 24) | ((uint)data[b + 1] << 16) | ((uint)data[b + 2] << 8) | data[b + 3];
                }
                for(int i = 16; i < 64; i++)
                {
                    uint s0 = RotR(w[i - 15], 7) ^ RotR(w[i - 15], 18) ^ (w[i - 15] >> 3);
                    uint s1 = RotR(w[i - 2], 17) ^ RotR(w[i - 2], 19) ^ (w[i - 2] >> 10);
                    w[i] = w[i - 16] + s0 + w[i - 7] + s1;
                }
                uint a = h[0], b0 = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
                for(int i = 0; i < 64; i++)
                {
                    uint S1 = RotR(e, 6) ^ RotR(e, 11) ^ RotR(e, 25);
                    uint ch = (e & f) ^ (~e & g);
                    uint temp1 = hh + S1 + ch + Sha256K[i] + w[i];
                    uint S0 = RotR(a, 2) ^ RotR(a, 13) ^ RotR(a, 22);
                    uint maj = (a & b0) ^ (a & c) ^ (b0 & c);
                    uint temp2 = S0 + maj;
                    hh = g; g = f; f = e; e = d + temp1;
                    d = c; c = b0; b0 = a; a = temp1 + temp2;
                }
                h[0] += a; h[1] += b0; h[2] += c; h[3] += d;
                h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
            }
            byte[] outBytes = new byte[32];
            for(int i = 0; i < 8; i++)
            {
                outBytes[i * 4 + 0] = (byte)(h[i] >> 24);
                outBytes[i * 4 + 1] = (byte)(h[i] >> 16);
                outBytes[i * 4 + 2] = (byte)(h[i] >> 8);
                outBytes[i * 4 + 3] = (byte)h[i];
            }
            return outBytes;
        }

        private void ProcessRegions()
        {
            if(dscr == 0) return;

            uint descAddr = dscr;
            int regionIdx = 0;

            while(regionIdx < 4)
            {
                uint raddr = machine.SystemBus.ReadDoubleWord(descAddr);
                uint rcfg = machine.SystemBus.ReadDoubleWord(descAddr + 4);
                uint rctrl = machine.SystemBus.ReadDoubleWord(descAddr + 8);
                uint rnext = machine.SystemBus.ReadDoubleWord(descAddr + 12);

                uint trsize = rctrl & 0xFFFFu;
                uint byteLen = (trsize + 1) * 64u;
                byte[] buffer = new byte[byteLen];
                machine.SystemBus.ReadBytes(raddr, (int)byteLen, buffer, 0);

                uint algo = (rcfg >> 12) & 0x07u;
                byte[] digest;
                if(algo == 0)
                {
                    digest = ComputeRawSha1(buffer);
                }
                else
                {
                    digest = ComputeRawSha256(buffer, algo == 4);
                }

                uint digestWords = algo == 0 ? 5u : (algo == 4 ? 7u : 8u);
                uint regionHashAddr = hash + (uint)(regionIdx * 32);
                bool cdwbn = (rcfg & (1u << 0)) != 0; // Compare mode

                if(cdwbn)
                {
                    bool mismatch = false;
                    for(int w = 0; w < digestWords; w++)
                    {
                        uint expected = machine.SystemBus.ReadDoubleWord(regionHashAddr + (uint)(w * 4));
                        uint computed = BitConverter.ToUInt32(digest, w * 4);
                        if(expected != computed)
                        {
                            mismatch = true;
                            break;
                        }
                    }
                    if(mismatch)
                    {
                        isr |= (1u << (4 + regionIdx)); // RDM[region]
                    }
                    else
                    {
                        isr |= (1u << regionIdx); // RHC[region]
                    }
                }
                else
                {
                    for(int w = 0; w < digestWords; w++)
                    {
                        uint computed = BitConverter.ToUInt32(digest, w * 4);
                        machine.SystemBus.WriteDoubleWord(regionHashAddr + (uint)(w * 4), computed);
                    }
                    isr |= (1u << regionIdx); // RHC[region]
                }
                if((rcfg & (1u << 2)) != 0) // EOM
                {
                    isr |= (1u << (16 + regionIdx)); // REC[region]
                    if((rcfg & (1u << 1)) == 0) // WRAP == 0
                    {
                        sr &= ~0x01u;
                    }
                    break;
                }
                descAddr = (rcfg & (1u << 1)) != 0 ? dscr : (rnext != 0 ? rnext : descAddr + 16);
                regionIdx++;
            }

            UpdateInterrupts();
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // ICM_CFG
                .WithValueField(0, 32,
                    valueProviderCallback: _ => cfg,
                    writeCallback: (_, val) =>
                    {
                        if((sr & 0x01u) != 0) // ENABLE=1: modification blocked -> URAD
                        {
                            isr |= (1u << 24); // URAD
                            uasr = 1u;         // URAT=1
                            UpdateInterrupts();
                            return;
                        }
                        cfg = (uint)val & 0xFF3FF3F7u;
                    }, name: "ICM_CFG");

            RegistersCollection.DefineRegister(0x04) // ICM_CTRL (Write-Only: reading triggers URAD)
                .WithValueField(0, 32,
                    valueProviderCallback: _ =>
                    {
                        isr |= (1u << 24); // URAD
                        uasr = 4u;         // URAT = unspecified register access
                        UpdateInterrupts();
                        return 0u;
                    },
                    writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & (1u << 2)) != 0) // SWRST (preserves DSCR & HASH per DS60001527D)
                    {
                        uint savedDscr = dscr;
                        uint savedHash = hash;
                        Reset();
                        dscr = savedDscr;
                        hash = savedHash;
                        return;
                    }
                    if((v & (1u << 0)) != 0) // ENABLE
                    {
                        sr |= 0x01u;
                        ProcessRegions();
                    }
                    if((v & (1u << 1)) != 0) // DISABLE
                    {
                        sr &= ~0x01u;
                    }
                    if(((v >> 4) & 0xFu) != 0 && (sr & 0x01u) != 0) // REHASH
                    {
                        ProcessRegions();
                    }
                    uint rmen = (v >> 8) & 0xFu;
                    if(rmen != 0) sr &= ~(rmen << 8);
                    uint rmdis = (v >> 12) & 0xFu;
                    if(rmdis != 0) sr |= (rmdis << 8);
                }, name: "ICM_CTRL");

            RegistersCollection.DefineRegister(0x08) // ICM_SR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => sr, name: "ICM_SR");

            RegistersCollection.DefineRegister(0x0C) // ICM_CDBCR
                .WithValueField(0, 32, valueProviderCallback: _ => cdbcr, writeCallback: (_, v) => cdbcr = (uint)v, name: "ICM_CDBCR");

            RegistersCollection.DefineRegister(0x10) // ICM_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr | (uint)v) & 0x01FFFFFFu; UpdateInterrupts(); }, name: "ICM_IER");

            RegistersCollection.DefineRegister(0x14) // ICM_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr = (imr & ~(uint)v) & 0x01FFFFFFu; UpdateInterrupts(); }, name: "ICM_IDR");

            RegistersCollection.DefineRegister(0x18) // ICM_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "ICM_IMR");

            RegistersCollection.DefineRegister(0x1C) // ICM_ISR (RC except URAD which clears only via SWRST)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = isr;
                    isr &= (1u << 24); // Preserve URAD across ISR reads
                    UpdateInterrupts();
                    return v;
                }, name: "ICM_ISR");

            RegistersCollection.DefineRegister(0x20) // ICM_UASR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => uasr, name: "ICM_UASR");

            RegistersCollection.DefineRegister(0x30) // ICM_DSCR
                .WithValueField(0, 32, valueProviderCallback: _ => dscr, writeCallback: (_, v) =>
                {
                    if((sr & 0x01u) != 0)
                    {
                        isr |= (1u << 24);
                        uasr = 2u;
                        UpdateInterrupts();
                        return;
                    }
                    dscr = (uint)v & 0xFFFFFFC0u;
                }, name: "ICM_DSCR");

            RegistersCollection.DefineRegister(0x34) // ICM_HASH
                .WithValueField(0, 32, valueProviderCallback: _ => hash, writeCallback: (_, v) =>
                {
                    if((sr & 0x01u) != 0)
                    {
                        isr |= (1u << 24);
                        uasr = 3u;
                        UpdateInterrupts();
                        return;
                    }
                    hash = (uint)v & 0xFFFFFF80u;
                }, name: "ICM_HASH");

            for(int i = 0; i < 8; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(0x38 + (i * 4)) // ICM_UIHVAL0..7
                    .WithValueField(0, 32, valueProviderCallback: _ => uihval[idx], writeCallback: (_, v) => uihval[idx] = (uint)v, name: $"ICM_UIHVAL{i}");
            }

            RegistersCollection.DefineRegister(0xFC) // ICM_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000105u, name: "ICM_VERSION");
        }

        private uint cfg;
        private uint sr;
        private uint cdbcr;
        private uint imr;
        private uint isr;
        private uint uasr;
        private uint dscr;
        private uint hash;
        private readonly uint[] uihval = new uint[8];
    }
}
