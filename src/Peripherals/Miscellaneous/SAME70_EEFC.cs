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
    public class SAME70_EEFC : BasicDoubleWordPeripheral, IKnownSize
    {
        public SAME70_EEFC(IMachine machine) : base(machine)
        {
            IRQ = new GPIO();
            DefineRegisters();
            Reset();
        }

        public override void Reset()
        {
            base.Reset();
            fmr = 0x04000000u; // SVD reset value (CLOE=1)
            fsr = FrdyMask;    // FRDY = 1, error flags = 0
            gpnvm = 0x02u;     // GPNVM1 = 1 (Boot from Flash)
            wpmr = 0;
            wpsr = 0;
            System.Array.Clear(lockBits, 0, lockBits.Length);
            frrIndex = 0;
            frrLength = 1;
            frrBuffer[0] = gpnvm;
            IRQ.Unset();
        }

        public long Size => 0x200;

        public GPIO IRQ { get; }

        private void ExecuteCommand(byte fcmd, ushort farg)
        {
            switch(fcmd)
            {
                case 0x00: // GETD (Get Flash Descriptor - DS60001527D §22.4.3.1: single 2MB plane)
                    frrBuffer[0] = 0x00000000; // FL_ID
                    frrBuffer[1] = 0x00200000; // 2MB Flash Size
                    frrBuffer[2] = 0x00000200; // 512B Page Size
                    frrBuffer[3] = 0x00000001; // 1 Plane (Single-Plane 2MB)
                    frrBuffer[4] = 0x00200000; // 2MB Plane 0
                    frrBuffer[5] = 0x00000080; // FL_NB_LOCK = 128
                    frrBuffer[6] = 0x00004000; // FL_LOCK[0] = 16KB region
                    frrIndex = 0;
                    frrLength = 7;
                    break;
                case 0x01: // WP (Write Page)
                case 0x03: // EWP (Erase and Write Page)
                {
                    int region = (farg >> 5) & 0x7F;
                    if((lockBits[region >> 5] & (1u << (region & 0x1F))) != 0)
                    {
                        fsr |= FlockeMask;
                    }
                    break;
                }
                case 0x02: // WPL (Write Page and Lock)
                case 0x04: // EWPL (Erase and Write Page and Lock)
                {
                    int region = (farg >> 5) & 0x7F;
                    if((lockBits[region >> 5] & (1u << (region & 0x1F))) != 0)
                    {
                        fsr |= FlockeMask;
                    }
                    else
                    {
                        lockBits[region >> 5] |= (1u << (region & 0x1F));
                    }
                    break;
                }
                case 0x05: // EA (Erase All)
                    if((lockBits[0] | lockBits[1] | lockBits[2] | lockBits[3]) != 0)
                    {
                        fsr |= FlockeMask;
                    }
                    break;
                case 0x07: // EPA (Erase Pages)
                {
                    int region = (farg >> 5) & 0x7F;
                    if((lockBits[region >> 5] & (1u << (region & 0x1F))) != 0)
                    {
                        fsr |= FlockeMask;
                    }
                    break;
                }
                case 0x08: // SLB (Set Lock Bit)
                {
                    int region = (farg >> 5) & 0x7F;
                    lockBits[region >> 5] |= (1u << (region & 0x1F));
                    break;
                }
                case 0x09: // CLB (Clear Lock Bit)
                {
                    int region = (farg >> 5) & 0x7F;
                    lockBits[region >> 5] &= ~(1u << (region & 0x1F));
                    break;
                }
                case 0x0A: // GLB (Get Lock Bit)
                    for(int i = 0; i < 4; i++) frrBuffer[i] = lockBits[i];
                    frrIndex = 0;
                    frrLength = 4;
                    break;
                case 0x0B: // SGPB (Set GPNVM Bit - DS60001527D §22.4.3.5: FARG 0..8 only)
                    if(farg <= 8)
                    {
                        gpnvm |= (1u << farg);
                    }
                    else
                    {
                        fsr |= FcmdeMask;
                    }
                    frrBuffer[0] = gpnvm;
                    frrIndex = 0;
                    frrLength = 1;
                    break;
                case 0x0C: // CGPB (Clear GPNVM Bit - DS60001527D §22.4.3.5: FARG 0..8 only)
                    if(farg <= 8)
                    {
                        gpnvm &= ~(1u << farg);
                    }
                    else
                    {
                        fsr |= FcmdeMask;
                    }
                    frrBuffer[0] = gpnvm;
                    frrIndex = 0;
                    frrLength = 1;
                    break;
                case 0x0D: // GGPB (Get GPNVM Bits)
                    frrBuffer[0] = gpnvm;
                    frrIndex = 0;
                    frrLength = 1;
                    break;
                case 0x0E: // STUI (Start Read Unique Identifier)
                    frrBuffer[0] = 0x53414D45u;
                    frrBuffer[1] = 0x37305132u;
                    frrBuffer[2] = 0x31420001u;
                    frrBuffer[3] = 0xCAFEBABEu;
                    frrIndex = 0;
                    frrLength = 4;
                    fsr &= ~FrdyMask;
                    IRQ.Set(false);
                    return;
                case 0x0F: // SPUI (Stop Read Unique Identifier)
                    break;
                case 0x10: // GCALB (Get Calibration Bit)
                    frrBuffer[0] = 0x00000080u;
                    frrIndex = 0;
                    frrLength = 1;
                    break;
                case 0x11: // ES (Erase Sector)
                case 0x12: // WUS (Write User Signature)
                case 0x13: // EUS (Erase User Signature)
                case 0x15: // SPUS (Stop Read User Signature)
                    break;
                case 0x14: // STUS (Start Read User Signature)
                    fsr &= ~FrdyMask;
                    IRQ.Set(false);
                    return;
                default:
                    fsr |= FcmdeMask;
                    this.Log(LogLevel.Warning, "ATSAME70 EEFC: Unknown FCMD 0x{0:X2}, setting FCMDE", fcmd);
                    break;
            }
            fsr |= FrdyMask;
            if((fmr & 0x1u) != 0) // FRDY interrupt enable
            {
                IRQ.Set();
            }
        }

        private void DefineRegisters()
        {
            Registers.FlashMode.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => fmr,
                    writeCallback: (_, val) =>
                    {
                        if((wpmr & 1u) != 0)
                        {
                            wpsr = 1u | ((uint)Registers.FlashMode << 8);
                            return;
                        }
                        // DS60001527D §22.5.1: FRDY(0), FWS(11:8), SCOD(16), FAM(24), CLOE(26)
                        fmr = (uint)val & 0x05010F01u;
                        IRQ.Set((fmr & 0x1u) != 0 && (fsr & FrdyMask) != 0);
                    },
                    name: "EEFC_FMR");

            Registers.FlashCommand.Define(this)
                .WithValueField(0, 32, FieldMode.Write, writeCallback: (_, val) =>
                {
                    uint v = (uint)val;
                    byte fcmd = (byte)(v & 0xFFu);
                    ushort farg = (ushort)((v >> 8) & 0xFFFFu);
                    byte fkey = (byte)((v >> 24) & 0xFFu);

                    // Silicon Truth: FKEY MUST be 0x5A
                    if(fkey != 0x5Au)
                    {
                        fsr |= FcmdeMask;
                        this.Log(LogLevel.Warning, "ATSAME70 EEFC: Invalid FKEY 0x{0:X2} (expected 0x5A), FCMDE set", fkey);
                        return;
                    }
                    ExecuteCommand(fcmd, farg);
                }, name: "EEFC_FCR");

            Registers.FlashStatus.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = fsr;
                    // Silicon Truth: FCMDE (bit 1), FLOCKE (bit 2), FLERR (bit 3) are Read-to-Clear (RC)
                    fsr &= ~(FcmdeMask | FlockeMask | FlerrMask);
                    IRQ.Set((fmr & 0x1u) != 0 && (fsr & FrdyMask) != 0);
                    return v;
                }, name: "EEFC_FSR");

            Registers.FlashResult.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = 0;
                    if(frrIndex < frrLength)
                    {
                        v = frrBuffer[frrIndex++];
                    }
                    return v;
                }, name: "EEFC_FRR");

            Registers.WriteProtectionMode.Define(this)
                .WithValueField(0, 32,
                    valueProviderCallback: _ => wpmr & 1u,
                    writeCallback: (_, val) =>
                    {
                        uint v = (uint)val;
                        if((v & 0xFFFFFF00u) == 0x45464300u) // "EFC"
                        {
                            wpmr = v & 1u;
                        }
                        else if((wpmr & 1u) != 0)
                        {
                            wpsr = 1u | ((uint)Registers.WriteProtectionMode << 8);
                        }
                    }, name: "EEFC_WPMR");

            Registers.WriteProtectionStatus.Define(this)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ =>
                {
                    uint v = wpsr;
                    wpsr = 0; // Read-to-Clear
                    return v;
                }, name: "EEFC_WPSR");

            RegistersCollection.DefineRegister(0xFC)
                .WithValueField(0, 32, FieldMode.Read, valueProviderCallback: _ => 0x00000201u, name: "EEFC_VERSION");
        }

        private uint fmr;
        private uint fsr;
        private uint gpnvm;
        private uint wpmr;
        private uint wpsr;
        private readonly uint[] lockBits = new uint[4]; // 128 lock regions for 2MB Flash
        private readonly uint[] frrBuffer = new uint[8];
        private int frrIndex;
        private int frrLength;

        private const uint FrdyMask = 1u << 0;
        private const uint FcmdeMask = 1u << 1;
        private const uint FlockeMask = 1u << 2;
        private const uint FlerrMask = 1u << 3;

        private enum Registers : long
        {
            FlashMode = 0x00,
            FlashCommand = 0x04,
            FlashStatus = 0x08,
            FlashResult = 0x0C,
            WriteProtectionMode = 0xE4,
            WriteProtectionStatus = 0xE8,
        }
    }
}
