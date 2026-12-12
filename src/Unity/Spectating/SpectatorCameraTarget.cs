using System;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Spectating
{
    /// <summary>
    /// 旁观相机的纯数学目标位计算，复刻原版 <see cref="CameraControl"/> 的样条前瞻偏移与水面下限裁剪。
    /// 拆成不调用任何 Unity 方法体的纯函数，便于在裁剪版引用程序集的单元测试宿主中直接验证。
    /// </summary>
    internal static class SpectatorCameraTarget
    {
        internal const float CameraZ = -20f;
        internal const float LookaheadDistance = 2f;
        internal const float WaterLevelPadding = 2f;
        internal const float LookaheadSampleWeight = 0.3333f;
        internal const float ReferenceFixedDeltaTime = 0.02f;
        internal const float ReferenceLookaheadLerp = 0.3f;

        /// <summary>
        /// 复刻 <see cref="CameraControl"/> 对 <c>tf + 0.01 / 0.02 / 0.03</c> 三个样条采样点取均值。
        /// </summary>
        internal static Vector3 ComputeLookaheadAverage(Vector3 p1, Vector3 p2, Vector3 p3)
        {
            return new Vector3
            {
                x = LookaheadSampleWeight * (p1.x + p2.x + p3.x),
                y = LookaheadSampleWeight * (p1.y + p2.y + p3.y),
                z = LookaheadSampleWeight * (p1.z + p2.z + p3.z)
            };
        }

        /// <summary>
        /// 将原版 <see cref="CameraControl.FixedUpdate"/> 每步 0.3（50 Hz / 0.02s）的指数平滑系数
        /// 换算为帧率无关的 <see cref="LateUpdate"/> 插值系数。
        /// </summary>
        internal static float ComputeSmoothingFactor(float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime))
            {
                return 0f;
            }

            if (float.IsInfinity(deltaTime))
            {
                return 1f;
            }

            var factor = 1.0 - Math.Pow(1.0 - ReferenceLookaheadLerp, deltaTime / ReferenceFixedDeltaTime);
            if (factor <= 0.0)
            {
                return 0f;
            }

            return factor >= 1.0 ? 1f : (float)factor;
        }

        /// <summary>
        /// 计算与原版 <see cref="CameraControl"/> 一致的镜头目标坐标：
        /// 沿 XY 平面前瞻方向偏移 2 个世界单位，再按水面高度与正交视野下限裁剪，Z 固定为 -20。
        /// 当 Android MGC 开启 <c>CenterView</c> 时，跳过前瞻偏移与水面裁剪，与 MGC 原版行为一致。
        /// </summary>
        internal static Vector3 ComputeTargetPosition(
            Vector3 targetPosition,
            Vector3 lookaheadPosition,
            bool hasLookahead,
            bool hasWaterLevel,
            float waterLevel,
            float orthographicSize,
            bool centerView = false)
        {
            var x = targetPosition.x;
            var y = targetPosition.y;

            if (!centerView && hasLookahead)
            {
                var dx = lookaheadPosition.x - targetPosition.x;
                var dy = lookaheadPosition.y - targetPosition.y;
                var sqrMag = dx * dx + dy * dy;
                if (sqrMag > 1e-10f)
                {
                    var invMag = (float)(1.0 / Math.Sqrt(sqrMag));
                    x += dx * invMag * LookaheadDistance;
                    y += dy * invMag * LookaheadDistance;
                }
            }

            if (!centerView && hasWaterLevel)
            {
                var minY = waterLevel + orthographicSize - WaterLevelPadding;
                if (y < minY)
                {
                    y = minY;
                }
            }

            return new Vector3 { x = x, y = y, z = CameraZ };
        }
    }
}
