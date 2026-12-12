using System;
#if ANDROID
using System.Reflection;
#endif
using FluffyUnderware.Curvy;
using GOILauncher.Multiplayer.Core.Event;
using GOILauncher.Multiplayer.Core.Log;
using GOILauncher.Multiplayer.Unity.Events;
using GOILauncher.Multiplayer.Unity.Models;
using GOILauncher.Multiplayer.Unity.Player;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Spectating
{
    /// <summary>
    /// 旁观模式的 Unity 适配层：响应 <see cref="SpectateStateChangedEvent"/>，
    /// 负责冻结/恢复本地玩家与接管/平滑跟随/恢复主相机。
    /// </summary>
    public class SpectatorController : MonoBehaviour
    {
        private const float FollowSharpness = 14f;

        public IClientEventBus EventBus { get; set; }
        public IGameManager GameManager { get; set; }
        public IPlayerManager PlayerManager { get; set; }
        public ISpectatorService SpectatorService { get; set; }
        public ILogger<SpectatorController> Logger { get; set; }

        private IDisposable _subscription;
        private bool _cameraCaptured;
        private Camera _camera;
        private CameraControl _cameraControl;
        private CurvySpline _spline;
        private bool _hasWaterLevel;
        private float _waterLevel;
        private bool _hasLookahead;
        private float _lastTf;
        private Vector3 _lookaheadPos;
        private bool _snapNextUpdate;
        private int? _activeTargetId;

#if WINDOWS
        private bool _savedCameraLoadFinished = true;
#elif ANDROID
        private bool _savedCameraControlEnabled = true;
        private SpectatorFogGuard _fogGuard;
        // CameraControl.Velocity / CenterView 仅存在于 Android MGC 版，原版 1.9.2 无此字段，必须保留反射。
        private static readonly FieldInfo MgcVelocityField =
            typeof(CameraControl).GetField("Velocity", BindingFlags.Static | BindingFlags.Public);
        private static readonly FieldInfo MgcCenterViewField =
            typeof(CameraControl).GetField("CenterView", BindingFlags.Static | BindingFlags.Public);
#endif

        public void Init()
        {
            if (_subscription != null)
            {
                return;
            }

            _subscription = EventBus.Subscribe<SpectateStateChangedEvent>(OnSpectateStateChanged);
        }

        private void OnSpectateStateChanged(SpectateStateChangedEvent e)
        {
            if (e.IsSpectating && e.TargetPlayerId.HasValue)
            {
                _activeTargetId = e.TargetPlayerId.Value;
                if (!e.WasSpectating)
                {
                    EnterSpectateMode();
                }

                _snapNextUpdate = true;
                UpdateCameraFollow(snap: true);
                return;
            }

            _activeTargetId = null;
            _snapNextUpdate = false;
            ExitSpectateMode();
        }

        private void LateUpdate()
        {
            if (!_activeTargetId.HasValue || !_cameraCaptured)
            {
                return;
            }

            var snap = _snapNextUpdate;
            _snapNextUpdate = false;
            UpdateCameraFollow(snap);
        }

        private void OnDestroy()
        {
            if (_subscription != null)
            {
                _subscription.Dispose();
                _subscription = null;
            }

            _activeTargetId = null;
            ExitSpectateMode();
#if ANDROID
            if (_fogGuard != null)
            {
                Destroy(_fogGuard);
                _fogGuard = null;
            }
#endif
        }

        private void EnterSpectateMode()
        {
            var localPlayer = PlayerManager != null ? PlayerManager.LocalPlayer : null;
            if (localPlayer != null)
            {
                localPlayer.FreezeForSpectating();
            }

            CaptureCamera();
        }

        private void ExitSpectateMode()
        {
            ReleaseCamera();

            var localPlayer = PlayerManager != null ? PlayerManager.LocalPlayer : null;
            if (localPlayer != null)
            {
                localPlayer.RestoreFromSpectating();
            }
        }

        private void CaptureCamera()
        {
            if (_cameraCaptured)
            {
                return;
            }

            _camera = Camera.main;
            if (_camera == null)
            {
                Logger?.Warn("Main camera not found, spectator camera cannot take over.");
                return;
            }

            _cameraControl = _camera.GetComponent<CameraControl>();
            _spline = _cameraControl != null ? _cameraControl.spline : null;
            _hasLookahead = false;
            _lastTf = 0f;
            _lookaheadPos = Vector3.zero;
            CacheWaterLevel(_cameraControl);

            if (_cameraControl != null)
            {
#if WINDOWS
                // Windows 版 CameraControl.loadFinished 置 false 即可暂停 FixedUpdate 跟随，
                // 同时保留 OnGUI 的场景淡入淡出逻辑。
                _savedCameraLoadFinished = _cameraControl.loadFinished;
                _cameraControl.loadFinished = false;
#elif ANDROID
                // Android 版无 loadFinished，且 CameraControl 承载 OnPreRender/OnPostRender 的雾开关。
                // 禁用 CameraControl 后由 SpectatorFogGuard 承接雾状态，防止画面起雾。
                _savedCameraControlEnabled = _cameraControl.enabled;
                _cameraControl.enabled = false;
                _fogGuard = _camera.gameObject.GetComponent<SpectatorFogGuard>();
                if (_fogGuard == null)
                {
                    _fogGuard = _camera.gameObject.AddComponent<SpectatorFogGuard>();
                }
                _fogGuard.enabled = true;
#endif
            }

            _cameraCaptured = true;
        }

        private void ReleaseCamera()
        {
            if (!_cameraCaptured)
            {
                return;
            }

            _cameraCaptured = false;

            var localPlayerObj = GameManager != null ? GameManager.Player : null;
            var hasLocalPos = localPlayerObj != null;
            var localPos = hasLocalPos ? localPlayerObj.transform.position : Vector3.zero;

            if (_cameraControl != null)
            {
#if WINDOWS
                _cameraControl.loadFinished = _savedCameraLoadFinished;
                if (hasLocalPos)
                {
                    _cameraControl.Teleport(localPos);
                    if (_camera != null)
                    {
                        _camera.transform.position = ComputeCameraTarget(localPos, snap: true);
                    }
                }
#elif ANDROID
                if (_fogGuard != null)
                {
                    _fogGuard.enabled = false;
                }

                // 不调用 Android 原版 CameraControl.Teleport：它会把 Time.timeScale 改成 0.01f。
                if (_camera != null && hasLocalPos)
                {
                    _camera.transform.position = ComputeCameraTarget(localPos, snap: true);
                    if (_hasLookahead)
                    {
                        _cameraControl.lastTF = _lastTf;
                        _cameraControl.lookaheadPos = _lookaheadPos;
                    }
                }

                ResetAndroidCameraVelocity(_cameraControl);
                _cameraControl.enabled = _savedCameraControlEnabled;
#endif
            }
#if ANDROID
            else if (_fogGuard != null)
            {
                _fogGuard.enabled = false;
            }
#endif

            _camera = null;
            _cameraControl = null;
            _spline = null;
            _hasWaterLevel = false;
            _hasLookahead = false;
            _lastTf = 0f;
            _lookaheadPos = Vector3.zero;
        }

        private void UpdateCameraFollow(bool snap)
        {
            if (!_cameraCaptured || _camera == null || !_activeTargetId.HasValue || PlayerManager == null)
            {
                return;
            }

            var target = PlayerManager.GetPlayer(_activeTargetId.Value) as RemotePlayer;
            if (target == null)
            {
                return;
            }

            var desired = ComputeCameraTarget(target.transform.position, snap);
            if (snap)
            {
                _camera.transform.position = desired;
                return;
            }

            var t = 1f - Mathf.Exp(-FollowSharpness * Time.unscaledDeltaTime);
            _camera.transform.position = Vector3.Lerp(_camera.transform.position, desired, t);
        }

        private Vector3 ComputeCameraTarget(Vector3 targetPosition, bool snap)
        {
            var centerView = IsMgcCenterViewEnabled();
            if (!centerView && _spline != null)
            {
                if (_spline.Count == 0)
                {
                    _spline.Refresh();
                }

                var nearestTf = _spline.GetNearestPointTF(targetPosition, 0, -1);
                if (nearestTf >= 0f)
                {
                    if (snap || !_hasLookahead)
                    {
                        _lastTf = nearestTf;
                        _lookaheadPos = SampleSplineLookahead(_spline, _lastTf, targetPosition);
                        _hasLookahead = true;
                    }
                    else
                    {
                        var alpha = SpectatorCameraTarget.ComputeSmoothingFactor(Time.unscaledDeltaTime);
                        _lastTf = Mathf.Lerp(_lastTf, nearestTf, alpha);
                        var sampled = SampleSplineLookahead(_spline, _lastTf, targetPosition);
                        _lookaheadPos = Vector3.Lerp(_lookaheadPos, sampled, alpha);
                    }
                }
            }

            var orthographicSize = _camera != null ? _camera.orthographicSize : 0f;
            return SpectatorCameraTarget.ComputeTargetPosition(
                targetPosition,
                _lookaheadPos,
                _hasLookahead,
                _hasWaterLevel,
                _waterLevel,
                orthographicSize,
                centerView);
        }

        private static Vector3 SampleSplineLookahead(CurvySpline spline, float tf, Vector3 fallbackPosition)
        {
            if (tf > 1f)
            {
                return fallbackPosition;
            }

            var p1 = spline.Interpolate(tf + 0.01f);
            var p2 = spline.Interpolate(tf + 0.02f);
            var p3 = spline.Interpolate(tf + 0.03f);
            return SpectatorCameraTarget.ComputeLookaheadAverage(p1, p2, p3);
        }

        private static bool IsMgcCenterViewEnabled()
        {
#if ANDROID
            if (MgcCenterViewField != null)
            {
                var value = MgcCenterViewField.GetValue(null);
                if (value is bool)
                {
                    return (bool)value;
                }
            }
#endif
            return false;
        }

        private void CacheWaterLevel(CameraControl cameraControl)
        {
            _hasWaterLevel = false;
            if (cameraControl == null || cameraControl.water == null)
            {
                return;
            }

            var renderer = cameraControl.water.GetComponent<MeshRenderer>();
            if (renderer == null)
            {
                return;
            }

            _waterLevel = renderer.bounds.max.y;
            _hasWaterLevel = true;
        }

#if ANDROID
        private static void ResetAndroidCameraVelocity(CameraControl cameraControl)
        {
            if (cameraControl == null)
            {
                return;
            }

            cameraControl.vel = Vector3.zero;

            if (MgcVelocityField != null)
            {
                MgcVelocityField.SetValue(null, Vector3.zero);
            }
        }
#endif
    }

#if ANDROID
    /// <summary>
    /// 旁观期间 Android 禁用 <see cref="CameraControl"/> 时，代为承接其 OnPreRender / OnPostRender
    /// 关闭与恢复全局雾气的逻辑，避免主相机渲染异常。
    /// </summary>
    internal sealed class SpectatorFogGuard : MonoBehaviour
    {
        private float _lastFogDensity;

        private void OnPreRender()
        {
            RenderSettings.fog = false;
            _lastFogDensity = RenderSettings.fogDensity;
            RenderSettings.fogDensity = 0f;
        }

        private void OnPostRender()
        {
            RenderSettings.fogDensity = _lastFogDensity;
            RenderSettings.fog = true;
        }
    }
#endif
}
