using System;
using GOILauncher.Multiplayer.Core.Data.Constants;
using GOILauncher.Multiplayer.Core.Data.Models;

namespace GOILauncher.Multiplayer.Client.Synchronization
{
    /// <summary>
    /// 姿态发送节流器：运动时按 60 Hz 满速发送；变化落在死区内视为静止，
    /// 降频为固定间隔保活（默认 0.25s = 4 Hz）；卡顿后钳制累计时间，避免连续多帧突发补发。
    /// </summary>
    public sealed class PlayerStateSendThrottle
    {
        public const float PositionDeadband = 0.001f;
        public const float AngleDeadbandDegrees = 0.05f;
        public const float ExtensionDeadband = 0.001f;

        private readonly float _sendInterval;
        private readonly float _heartbeatInterval;

        private float _sampleElapsed;
        private float _sinceLastSend;
        private bool _hasLastSent;
        private PlayerState _lastSent;

        public PlayerStateSendThrottle(
            float sendInterval = ModConstants.SyncFrameTime,
            float heartbeatInterval = ModConstants.IdleStateHeartbeatInterval)
        {
            _sendInterval = sendInterval;
            _heartbeatInterval = heartbeatInterval;
        }

        public void Reset()
        {
            _sampleElapsed = 0f;
            _sinceLastSend = 0f;
            _hasLastSent = false;
            _lastSent = default(PlayerState);
        }

        /// <summary>
        /// 推进一帧时间，返回本帧是否到达采样点。
        /// 钳制单帧最大剩余累加量，防止掉帧/卡顿后连续多帧突发补发。
        /// </summary>
        public bool AdvanceSampleTick(float deltaTime)
        {
            if (deltaTime < 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
                deltaTime = 0f;

            _sinceLastSend += deltaTime;
            _sampleElapsed += deltaTime;
            if (_sampleElapsed < _sendInterval)
                return false;

            _sampleElapsed -= _sendInterval;
            if (_sampleElapsed >= _sendInterval)
                _sampleElapsed = 0f;

            return true;
        }

        /// <summary>
        /// 判定本次采样状态是否需要发往服务端；返回 true 时自动更新上次已发状态并重置保活计时。
        /// </summary>
        public bool ShouldSend(PlayerState current)
        {
            if (!_hasLastSent || HasMeaningfulChange(current, _lastSent) || _sinceLastSend >= _heartbeatInterval)
            {
                _lastSent = current;
                _hasLastSent = true;
                _sinceLastSend = 0f;
                return true;
            }

            return false;
        }

        internal static bool HasMeaningfulChange(PlayerState a, PlayerState b)
        {
            if (Math.Abs(a.PlayerX - b.PlayerX) > PositionDeadband)
                return true;
            if (Math.Abs(a.PlayerY - b.PlayerY) > PositionDeadband)
                return true;
            if (Math.Abs(a.HammerExtension - b.HammerExtension) > ExtensionDeadband)
                return true;
            if (AngleDelta(a.PlayerRotation, b.PlayerRotation) > AngleDeadbandDegrees)
                return true;
            if (AngleDelta(a.HammerAngle, b.HammerAngle) > AngleDeadbandDegrees)
                return true;
            return false;
        }

        private static float AngleDelta(float a, float b)
        {
            var diff = (a - b) % 360f;
            if (diff < -180f)
                diff += 360f;
            else if (diff > 180f)
                diff -= 360f;
            return Math.Abs(diff);
        }
    }
}
