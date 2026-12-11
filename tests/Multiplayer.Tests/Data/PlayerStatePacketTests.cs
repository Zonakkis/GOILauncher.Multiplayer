using System;
using FluentAssertions;
using GOILauncher.Multiplayer.Core.Data;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Core.Data.Packets;
using GOILauncher.Multiplayer.Core.Utils;
using GOILauncher.Multiplayer.Network;
using LiteNetLib.Utils;
using NUnit.Framework;

namespace GOILauncher.Multiplayer.Tests.Data
{
    [TestFixture]
    public class PlayerStatePacketTests
    {
        private const float AngleTolerance = 360f / 65536f;
        private const float ExtensionTolerance = PlayerState.MaxHammerExtension / short.MaxValue;

        [Test]
        public void ClientPacket_RoundTripsSequenceAndState()
        {
            var expected = new C2SPlayerStatePacket
            {
                MembershipId = 42,
                Sequence = 17,
                State = CreateState(-44.28f, -2.42f, 12.5f, 323.425f, -0.711f)
            };

            var actual = RoundTrip(expected);

            actual.Sequence.Should().Be(expected.Sequence);
            actual.MembershipId.Should().Be(42);
            AssertState(actual.State, expected.State);
        }

        [Test]
        public void ServerPacket_RoundTripsPlayerIdSequenceAndState()
        {
            var expected = new S2CPlayerStatePacket
            {
                Scope = new RoomPacketScope(12, 34),
                PlayerId = 9,
                Sequence = 23,
                State = CreateState(18.75f, 64.125f, 270.0f, 143.425f, 0.706f)
            };

            var actual = RoundTrip(expected);

            actual.Scope.Should().Be(expected.Scope);
            actual.PlayerId.Should().Be(expected.PlayerId);
            actual.Sequence.Should().Be(expected.Sequence);
            AssertState(actual.State, expected.State);
        }

        [Test]
        public void SequenceNumber_AcceptsForwardProgressAcross16BitWrapAround()
        {
            SequenceNumber.IsNewer(0, ushort.MaxValue).Should().BeTrue();
            SequenceNumber.IsNewer(ushort.MaxValue, 0).Should().BeFalse();
            SequenceNumber.IsNewer(0x8000, 0).Should().BeFalse();
            SequenceNumber.IsNewer(0x7FFF, 0).Should().BeTrue();
        }

        [Test]
        public void State_SerializesTo14Bytes_AndFullPacketsUseCompactWireFraming()
        {
            var writer = new NetDataWriter();
            CreateState(1f, 2f, 30f, 120f, -0.5f).Serialize(writer);
            writer.Length.Should().Be(PlayerState.SerializedByteLength);
            writer.Length.Should().Be(14);

            // C2S: 1B PacketType + 1B VarULong(42) + 2B ushort Sequence + 14B State = 18 B
            var c2sBytes = NetSerializablePacketWriter.Write(new C2SPlayerStatePacket
            {
                MembershipId = 42,
                Sequence = 17,
                State = CreateState(1f, 2f, 30f, 120f, -0.5f)
            });
            c2sBytes.Length.Should().Be(18);
            c2sBytes[0].Should().Be((byte)PacketType.C2SPlayerState);

            // S2C: 1B PacketType + 2B RoomPacketScope(12, 34) + 1B PlayerId(9) + 2B Sequence + 14B State = 20 B
            var s2cBytes = NetSerializablePacketWriter.Write(new S2CPlayerStatePacket
            {
                Scope = new RoomPacketScope(12, 34),
                PlayerId = 9,
                Sequence = 23,
                State = CreateState(1f, 2f, 30f, 120f, -0.5f)
            });
            s2cBytes.Length.Should().Be(20);
            s2cBytes[0].Should().Be((byte)PacketType.S2CPlayerState);
        }

        [Test]
        public void VarInt_RoundTripsBoundaryValuesAndRejectsMalformedInput()
        {
            var ulongValues = new[] { 0UL, 1UL, 127UL, 128UL, 16383UL, 16384UL, uint.MaxValue, ulong.MaxValue };
            foreach (var v in ulongValues)
            {
                var w = new NetDataWriter();
                w.PutVarULong(v);
                new NetDataReader(w.CopyData()).GetVarULong().Should().Be(v);
            }

            var uintValues = new[] { 0u, 1u, 127u, 128u, 16383u, 16384u, (uint)int.MaxValue, uint.MaxValue };
            foreach (var v in uintValues)
            {
                var w = new NetDataWriter();
                w.PutVarUInt(v);
                new NetDataReader(w.CopyData()).GetVarUInt().Should().Be(v);
            }

            Action truncated = () => new NetDataReader(new byte[] { 0x80 }).GetVarULong();
            Action overflow64 = () => new NetDataReader(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x02 }).GetVarULong();
            Action overflow32 = () => new NetDataReader(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x10 }).GetVarUInt();

            truncated.Should().Throw<ParseException>();
            overflow64.Should().Throw<ParseException>();
            overflow32.Should().Throw<ParseException>();
        }

        [Test]
        public void State_WrapsNegativeAndOverflowAnglesIntoCanonicalRange()
        {
            var input = CreateState(0f, 0f, -90f, 720.25f, 0f);
            var actual = RoundTrip(input);

            actual.PlayerRotation.Should().BeApproximately(270f, AngleTolerance);
            actual.HammerAngle.Should().BeApproximately(0.25f, AngleTolerance);
        }

        [Test]
        public void State_ClampsOutOfRangeExtensionAndHandlesNonFiniteInputs()
        {
            var clamped = RoundTrip(CreateState(0f, 0f, float.NaN, float.PositiveInfinity, 10f));
            clamped.PlayerRotation.Should().Be(0f);
            clamped.HammerAngle.Should().Be(0f);
            clamped.HammerExtension.Should().BeApproximately(PlayerState.MaxHammerExtension, ExtensionTolerance);

            var clampedNeg = RoundTrip(CreateState(0f, 0f, 0f, 0f, -10f));
            clampedNeg.HammerExtension.Should().BeApproximately(-PlayerState.MaxHammerExtension, ExtensionTolerance);

            var nanExt = RoundTrip(CreateState(0f, 0f, 0f, 0f, float.NaN));
            nanExt.HammerExtension.Should().Be(0f);
        }

        private static PlayerState RoundTrip(PlayerState state)
        {
            var writer = new NetDataWriter();
            state.Serialize(writer);
            var result = new PlayerState();
            result.Deserialize(new NetDataReader(writer.CopyData()));
            return result;
        }

        private static C2SPlayerStatePacket RoundTrip(C2SPlayerStatePacket packet)
        {
            var writer = new NetDataWriter();
            packet.Serialize(writer);
            var result = new C2SPlayerStatePacket();
            result.Deserialize(new NetDataReader(writer.CopyData()));
            return result;
        }

        private static S2CPlayerStatePacket RoundTrip(S2CPlayerStatePacket packet)
        {
            var writer = new NetDataWriter();
            packet.Serialize(writer);
            var result = new S2CPlayerStatePacket();
            result.Deserialize(new NetDataReader(writer.CopyData()));
            return result;
        }

        private static PlayerState CreateState(float x, float y, float playerRot, float hammerAngle, float extension)
        {
            return new PlayerState
            {
                PlayerX = x,
                PlayerY = y,
                PlayerRotation = playerRot,
                HammerAngle = hammerAngle,
                HammerExtension = extension
            };
        }

        private static void AssertState(PlayerState actual, PlayerState expected)
        {
            actual.PlayerX.Should().Be(expected.PlayerX);
            actual.PlayerY.Should().Be(expected.PlayerY);
            actual.PlayerRotation.Should().BeApproximately(expected.PlayerRotation, AngleTolerance);
            actual.HammerAngle.Should().BeApproximately(expected.HammerAngle, AngleTolerance);
            actual.HammerExtension.Should().BeApproximately(expected.HammerExtension, ExtensionTolerance);
        }
    }
}
