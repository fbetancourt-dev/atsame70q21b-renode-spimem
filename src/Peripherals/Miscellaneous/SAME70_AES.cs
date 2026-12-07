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
    public class SAME70_AES : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_AES(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            mr = 0;
            emr = 0;
            imr = 0;
            isr = 0;
            smod2Idx = 0;
            outputValid = false;
            aadlenr = 0;
            clenr = 0;
            ctrr = 0;
            Array.Clear(key, 0, key.Length);
            Array.Clear(idatar, 0, idatar.Length);
            Array.Clear(odatar, 0, odatar.Length);
            Array.Clear(ivr, 0, ivr.Length);
            Array.Clear(ghashr, 0, ghashr.Length);
            Array.Clear(tagr, 0, tagr.Length);
            Array.Clear(gcmhr, 0, gcmhr.Length);
            IRQ.Unset();
        }

        public long Size => 0x100;

        public GPIO IRQ { get; }

        private void PerformAes()
        {
            uint keySizeCode = (mr >> 10) & 0x03u;
            int keyLenBytes = keySizeCode == 1 ? 24 : (keySizeCode == 2 ? 32 : 16);
            byte[] keyBytes = new byte[keyLenBytes];
            byte[] inBytes = new byte[16];
            byte[] ivBytes = new byte[16];
            for(int i = 0; i < keyLenBytes / 4; i++)
            {
                Buffer.BlockCopy(BitConverter.GetBytes(key[i]), 0, keyBytes, i * 4, 4);
            }
            for(int i = 0; i < 4; i++)
            {
                Buffer.BlockCopy(BitConverter.GetBytes(idatar[i]), 0, inBytes, i * 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(ivr[i]), 0, ivBytes, i * 4, 4);
            }

            bool encrypt = (mr & 0x01u) != 0;
            uint opMod = (mr >> 12) & 0x07u;
            using(var aes = Aes.Create())
            {
                aes.Padding = PaddingMode.None;
                aes.Key = keyBytes;

                if(opMod == 2 || opMod == 3 || opMod == 4) // OFB (2), CFB (3), CTR (4)
                {
                    aes.Mode = CipherMode.ECB;
                    using(var enc = aes.CreateEncryptor())
                    {
                        byte[] keystream = enc.TransformFinalBlock(ivBytes, 0, 16);
                        for(int i = 0; i < 4; i++)
                        {
                            uint ksWord = BitConverter.ToUInt32(keystream, i * 4);
                            odatar[i] = idatar[i] ^ ksWord;
                        }
                        if(opMod == 2) // OFB chains keystream
                        {
                            for(int i = 0; i < 4; i++) ivr[i] = BitConverter.ToUInt32(keystream, i * 4);
                        }
                        else if(opMod == 3) // CFB-128 chains ciphertext
                        {
                            for(int i = 0; i < 4; i++) ivr[i] = encrypt ? odatar[i] : idatar[i];
                        }
                        else // CTR increments 128-bit big-endian IV
                        {
                            for(int b = 15; b >= 0; b--)
                            {
                                if(++ivBytes[b] != 0) break;
                            }
                            for(int i = 0; i < 4; i++) ivr[i] = BitConverter.ToUInt32(ivBytes, i * 4);
                        }
                    }
                }
                else
                {
                    aes.Mode = opMod == 1 ? CipherMode.CBC : CipherMode.ECB;
                    if(opMod == 1)
                    {
                        aes.IV = ivBytes;
                    }
                    using(var xform = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor())
                    {
                        byte[] outBytes = xform.TransformFinalBlock(inBytes, 0, 16);
                        for(int i = 0; i < 4; i++)
                        {
                            odatar[i] = BitConverter.ToUInt32(outBytes, i * 4);
                        }
                        if(opMod == 1)
                        {
                            for(int i = 0; i < 4; i++) ivr[i] = encrypt ? odatar[i] : idatar[i];
                        }
                    }
                }
            }

            outputValid = true;
            isr |= 0x01u; // DATRDY
            IRQ.Set((isr & imr) != 0);
        }

        private void DefineRegisters()
        {
            RegistersCollection.DefineRegister(0x00) // AES_CR
                .WithValueField(0, 32,
                    valueProviderCallback: _ => { isr |= (1u << 8); IRQ.Set((isr & imr) != 0); return 0u; },
                    writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    if((v & (1u << 8)) != 0) // SWRST
                    {
                        Reset();
                        return;
                    }
                    if((v & 0x01u) != 0) // START
                    {
                        PerformAes();
                    }
                }, name: "AES_CR");

            RegistersCollection.DefineRegister(0x04) // AES_MR
                .WithValueField(0, 32, valueProviderCallback: _ => mr, writeCallback: (_, v) => mr = (uint)v & 0x0007FFFBu, name: "AES_MR");

            RegistersCollection.DefineRegister(0x10) // AES_IER
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr |= ((uint)v & 0x00010101u); IRQ.Set((isr & imr) != 0); }, name: "AES_IER");

            RegistersCollection.DefineRegister(0x14) // AES_IDR
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, v) => { imr &= ~((uint)v & 0x00010101u); IRQ.Set((isr & imr) != 0); }, name: "AES_IDR");

            RegistersCollection.DefineRegister(0x18) // AES_IMR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => imr, name: "AES_IMR");

            RegistersCollection.DefineRegister(0x1C) // AES_ISR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => isr, name: "AES_ISR");

            for(int i = 0; i < 8; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(0x20 + idx * 4) // AES_KEYWRx
                    .WithValueField(0, 32, valueProviderCallback: _ => { isr |= (1u << 8); IRQ.Set((isr & imr) != 0); return 0u; }, writeCallback: (_, v) => key[idx] = (uint)v, name: $"AES_KEYWR{idx}");
            }

            for(int i = 0; i < 4; i++)
            {
                int idx = i;
                RegistersCollection.DefineRegister(0x40 + idx * 4) // AES_IDATARx
                    .WithValueField(0, 32, valueProviderCallback: _ => { isr |= (1u << 8); IRQ.Set((isr & imr) != 0); return 0u; }, writeCallback: (_, v) =>
                    {
                        uint smod = (mr >> 8) & 0x03u;
                        if(smod == 2u && idx == 0)
                        {
                            idatar[smod2Idx++] = (uint)v;
                            if(smod2Idx >= 4)
                            {
                                smod2Idx = 0;
            outputValid = false;
                                PerformAes();
                            }
                            return;
                        }
                        idatar[idx] = (uint)v;
                        if(smod == 1u && idx == 3)
                        {
                            PerformAes();
                        }
                    }, name: $"AES_IDATAR{idx}");

                RegistersCollection.DefineRegister(0x50 + idx * 4) // AES_ODATARx
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                    {
                        if(!outputValid)
                        {
                            isr |= (1u << 8) | (1u << 12); // URAD=1, URAT=1
                            IRQ.Set((isr & imr) != 0);
                            return 0;
                        }
                        uint v = odatar[idx];
                        if((mr & (1u << 15)) == 0) // LOD == 0
                        {
                            isr &= ~0x01u;
                            IRQ.Set((isr & imr) != 0);
                        }
                        return v;
                    }, name: $"AES_ODATAR{idx}");

                RegistersCollection.DefineRegister(0x60 + idx * 4) // AES_IVRx
                    .WithValueField(0, 32, valueProviderCallback: _ => { isr |= (1u << 8); IRQ.Set((isr & imr) != 0); return 0u; }, writeCallback: (_, v) => ivr[idx] = (uint)v, name: $"AES_IVR{idx}");

                RegistersCollection.DefineRegister(0x78 + idx * 4) // AES_GHASHRx
                    .WithValueField(0, 32, valueProviderCallback: _ => ghashr[idx], writeCallback: (_, v) => ghashr[idx] = (uint)v, name: $"AES_GHASHR{idx}");

                RegistersCollection.DefineRegister(0x88 + idx * 4) // AES_TAGRx
                    .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => tagr[idx], name: $"AES_TAGR{idx}");

                RegistersCollection.DefineRegister(0x9C + idx * 4) // AES_GCMHRx
                    .WithValueField(0, 32, valueProviderCallback: _ => gcmhr[idx], writeCallback: (_, v) => gcmhr[idx] = (uint)v, name: $"AES_GCMHR{idx}");
            }

            RegistersCollection.DefineRegister(0x70) // AES_AADLENR
                .WithValueField(0, 32, valueProviderCallback: _ => aadlenr, writeCallback: (_, v) => aadlenr = (uint)v, name: "AES_AADLENR");

            RegistersCollection.DefineRegister(0x74) // AES_CLENR
                .WithValueField(0, 32, valueProviderCallback: _ => clenr, writeCallback: (_, v) => clenr = (uint)v, name: "AES_CLENR");

            RegistersCollection.DefineRegister(0x98) // AES_CTRR
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => ctrr, name: "AES_CTRR");

            RegistersCollection.DefineRegister(0xB0) // AES_EMR
                .WithValueField(0, 32, valueProviderCallback: _ => emr, writeCallback: (_, v) => emr = (uint)v & 0x00FFFFB3u, name: "AES_EMR");

            RegistersCollection.DefineRegister(0xFC) // AES_VERSION
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000210u, name: "AES_VERSION");
        }

        private uint mr;
        private uint emr;
        private uint imr;
        private uint isr;
        private uint aadlenr;
        private uint clenr;
        private uint ctrr;
        private int smod2Idx;
        private bool outputValid;
        private readonly uint[] key = new uint[8];
        private readonly uint[] idatar = new uint[4];
        private readonly uint[] odatar = new uint[4];
        private readonly uint[] ivr = new uint[4];
        private readonly uint[] ghashr = new uint[4];
        private readonly uint[] tagr = new uint[4];
        private readonly uint[] gcmhr = new uint[4];
    }
}
