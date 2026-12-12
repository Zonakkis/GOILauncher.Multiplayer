using FluentAssertions;
using GOILauncher.Multiplayer.Unity.Spectating;
using NUnit.Framework;
using UnityEngine;

namespace GOILauncher.Multiplayer.Tests.Unity
{
    [TestFixture]
    public class SpectatorCameraTargetTests
    {
        private static Vector3 Vec3(float x, float y, float z) => new Vector3 { x = x, y = y, z = z };

        [Test]
        public void ComputeTargetPosition_AppliesTwoUnitLookaheadInXYAndIgnoresLookaheadZ()
        {
            var player = Vec3(10f, 20f, 0f);
            // XY 方向向量为 (3, 4)，归一化后为 (0.6, 0.8)，乘以 2 得偏移 (+1.2, +1.6)；Z 分量必须被忽略。
            var lookahead = Vec3(13f, 24f, 999f);

            var result = SpectatorCameraTarget.ComputeTargetPosition(
                player,
                lookahead,
                hasLookahead: true,
                hasWaterLevel: true,
                waterLevel: 0f,
                orthographicSize: 6f);

            result.x.Should().BeApproximately(11.2f, 1e-4f);
            result.y.Should().BeApproximately(21.6f, 1e-4f);
            result.z.Should().Be(SpectatorCameraTarget.CameraZ);
        }

        [Test]
        public void ComputeTargetPosition_ClampsYToWaterLevelAfterLookahead()
        {
            var player = Vec3(5f, 1f, 0f);
            var lookahead = Vec3(5f, -10f, 0f);

            var result = SpectatorCameraTarget.ComputeTargetPosition(
                player,
                lookahead,
                hasLookahead: true,
                hasWaterLevel: true,
                waterLevel: 2f,
                orthographicSize: 7f);

            // minY = waterLevel(2) + ortho(7) - padding(2) = 7
            result.x.Should().BeApproximately(5f, 1e-4f);
            result.y.Should().BeApproximately(7f, 1e-4f);
            result.z.Should().Be(SpectatorCameraTarget.CameraZ);
        }

        [Test]
        public void ComputeTargetPosition_ZeroLookaheadVector_AddsNoOffsetAndNoNaN()
        {
            var player = Vec3(10f, 20f, 0f);

            var result = SpectatorCameraTarget.ComputeTargetPosition(
                player,
                lookaheadPosition: Vec3(10f, 20f, 50f),
                hasLookahead: true,
                hasWaterLevel: false,
                waterLevel: 0f,
                orthographicSize: 6f);

            result.x.Should().Be(10f);
            result.y.Should().Be(20f);
            result.z.Should().Be(SpectatorCameraTarget.CameraZ);
        }

        [Test]
        public void ComputeTargetPosition_CenterView_SkipsLookaheadAndWaterClamp()
        {
            var player = Vec3(5f, 1f, 0f);
            var lookahead = Vec3(15f, 20f, 0f);

            var result = SpectatorCameraTarget.ComputeTargetPosition(
                player,
                lookahead,
                hasLookahead: true,
                hasWaterLevel: true,
                waterLevel: 10f,
                orthographicSize: 7f,
                centerView: true);

            result.x.Should().Be(5f);
            result.y.Should().Be(1f);
            result.z.Should().Be(SpectatorCameraTarget.CameraZ);
        }

        [Test]
        public void ComputeLookaheadAverage_MatchesCameraControlWeight()
        {
            var avg = SpectatorCameraTarget.ComputeLookaheadAverage(
                Vec3(1f, 2f, 3f),
                Vec3(4f, 5f, 6f),
                Vec3(7f, 8f, 9f));

            avg.x.Should().BeApproximately(12f * 0.3333f, 1e-4f);
            avg.y.Should().BeApproximately(15f * 0.3333f, 1e-4f);
            avg.z.Should().BeApproximately(18f * 0.3333f, 1e-4f);
        }

        [Test]
        public void ComputeSmoothingFactor_MatchesFixedUpdateRateAt50Hz()
        {
            SpectatorCameraTarget.ComputeSmoothingFactor(0f).Should().Be(0f);
            SpectatorCameraTarget.ComputeSmoothingFactor(-0.1f).Should().Be(0f);
            SpectatorCameraTarget.ComputeSmoothingFactor(0.02f).Should().BeApproximately(0.3f, 1e-5f);
            SpectatorCameraTarget.ComputeSmoothingFactor(0.04f).Should().BeApproximately(1f - 0.7f * 0.7f, 1e-5f);
            SpectatorCameraTarget.ComputeSmoothingFactor(float.PositiveInfinity).Should().Be(1f);
        }
    }
}
