using System.Collections.Generic;
using System.Reflection;
using GOILauncher.Multiplayer.Core.Data.Models;
using GOILauncher.Multiplayer.Unity.Helpers;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Models
{
    public class LocalPlayer : PlayerBase
    {
        private const BindingFlags PcFieldFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly FieldInfo PcMwField = typeof(PlayerControl).GetField("mw", PcFieldFlags);
        private static readonly FieldInfo PcMouseVelocityAverageField = typeof(PlayerControl).GetField("mouseVelocityAverage", PcFieldFlags);
        private static readonly FieldInfo PcOldAngleField = typeof(PlayerControl).GetField("oldAngle", PcFieldFlags);
        private static readonly FieldInfo PcPauseInputTimerField = typeof(PlayerControl).GetField("pauseInputTimer", PcFieldFlags);
        private static readonly FieldInfo PcMouseSnapField = typeof(PlayerControl).GetField("mouseSnap", PcFieldFlags);
        private static readonly FieldInfo PcMenuPauseField = typeof(PlayerControl).GetField("menuPause", PcFieldFlags);
        private static readonly FieldInfo PcSliderMotorField = typeof(PlayerControl).GetField("slider", PcFieldFlags);
#if WINDOWS
        private static readonly FieldInfo PcHingeMotorField = typeof(PlayerControl).GetField("motor", PcFieldFlags);
        private static readonly FieldInfo PcMouseInputField = typeof(PlayerControl).GetField("mouseInput", PcFieldFlags);
        private static readonly FieldInfo PcOldMouseField = typeof(PlayerControl).GetField("oldMouse", PcFieldFlags);
        private static readonly FieldInfo PcInputsToSkipField = typeof(PlayerControl).GetField("inputsToSkip", PcFieldFlags);
#elif ANDROID
        private static readonly FieldInfo PcHingeMotorField = typeof(PlayerControl).GetField("hingeJointMotorValues", PcFieldFlags);
        private static readonly FieldInfo PcCursorInputVelocityField = typeof(PlayerControl).GetField("cursorInputVelocity", PcFieldFlags);
        private static readonly FieldInfo PcPrevCursorInputVelocityField = typeof(PlayerControl).GetField("prevCursorInputVelocity", PcFieldFlags);
        private static readonly FieldInfo PcPrevMouseInputField = typeof(PlayerControl).GetField("prevMouseInput", PcFieldFlags);
        private static readonly FieldInfo PcSkipFirstMoveInputField = typeof(PlayerControl).GetField("skipfirstMoveInput", PcFieldFlags);
#endif

        private Rigidbody2D[] _rigidbodies;
        private Rigidbody2D[] Rigidbodies
        {
            get
            {
                if (_rigidbodies == null)
                    _rigidbodies = GetComponentsInChildren<Rigidbody2D>();
                return _rigidbodies;
            }
        }
        private Saviour _saviour;
        private Saviour Saviour
        {
            get
            {
                if (_saviour == null)
                    _saviour = GetComponent<Saviour>();
                return _saviour;
            }
        }

        private bool _isFrozenForSpectating;
        private RigidbodyConstraints2D[] _savedConstraints;
        private Rigidbody2D _savedCursorRb;
        private RigidbodyConstraints2D _savedCursorConstraints;
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private bool _savedSaviourEnabled;
        private bool _savedPcEnabled;
        private ProgressMeter _pausedProgressMeter;

        public bool IsFrozenForSpectating
        {
            get { return _isFrozenForSpectating; }
        }

        public bool TryCaptureState(out PlayerState state)
        {
            Transform slider;
            Transform nestedHandle;
            if (!TryGetStateTransforms(out slider, out nestedHandle))
            {
                state = default(PlayerState);
                return false;
            }

            state = new PlayerState
            {
                PlayerPosition = FromVector3(transform.position),
                PlayerRotation = transform.rotation.eulerAngles.z,
                SliderPosition = FromVector3(slider.position),
                SliderRotation = slider.rotation.eulerAngles.z,
                HandlePosition = FromVector3(nestedHandle.position),
                HandleRotation = FromQuaternion(nestedHandle.rotation)
            };
            return true;
        }

        /// <summary>
        /// 旁观期间冻结本地玩家：禁用 PlayerControl 与自动存档，用 FreezeAll 锁死 6 个缸人刚体与 Cursor 刚体
        /// （保持 simulated = true，避免 Box2D 销毁重建刚体与关节导致恢复时甩锤），并隐藏本地渲染器。
        /// </summary>
        public void FreezeForSpectating()
        {
            if (_isFrozenForSpectating)
                return;

            var saviour = Saviour;
            if (saviour != null)
            {
                _savedSaviourEnabled = saviour.enabled;
                saviour.enabled = false;

                if (saviour.pc != null)
                {
                    _savedPcEnabled = saviour.pc.enabled;
                    saviour.pc.enabled = false;
                }
            }

            ZeroJointMotors(saviour);

            var rbs = Rigidbodies;
            var count = rbs.Length;
            _savedConstraints = new RigidbodyConstraints2D[count];
            for (var i = 0; i < count; i++)
            {
                var rb = rbs[i];
                if (rb == null)
                    continue;

                _savedConstraints[i] = rb.constraints;
                rb.velocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.constraints = RigidbodyConstraints2D.FreezeAll;
            }

            var cursorRb = ResolveCursorRigidbody(saviour);
            if (cursorRb != null)
            {
                _savedCursorRb = cursorRb;
                _savedCursorConstraints = cursorRb.constraints;
                cursorRb.velocity = Vector2.zero;
                cursorRb.angularVelocity = 0f;
                cursorRb.constraints = RigidbodyConstraints2D.FreezeAll;
            }

            _pausedProgressMeter = FindProgressMeter(saviour);
            if (_pausedProgressMeter != null)
            {
                _pausedProgressMeter.Pause(true);
            }

            HideRenderers(saviour);
            _isFrozenForSpectating = true;
        }

        /// <summary>
        /// 退出旁观后原地恢复本地玩家：先清零关节马达、刚体速度、伪光标刚体与 PlayerControl 内部残留输入，
        /// 再解除 FreezeAll 约束与恢复操控，避免退出瞬间甩锤。
        /// </summary>
        public void RestoreFromSpectating()
        {
            if (!_isFrozenForSpectating)
                return;

            _isFrozenForSpectating = false;
            RestoreRenderers();

            var saviour = Saviour;
            ZeroJointMotors(saviour);

            var rbs = Rigidbodies;
            for (var i = 0; i < rbs.Length; i++)
            {
                var rb = rbs[i];
                if (rb == null)
                    continue;

                rb.velocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.constraints = (_savedConstraints != null && _savedConstraints.Length == rbs.Length)
                    ? _savedConstraints[i]
                    : RigidbodyConstraints2D.None;
            }
            _savedConstraints = null;

            var tipPos = ResolveHammerTipPosition(saviour);
            var cursorRb = _savedCursorRb != null ? _savedCursorRb : ResolveCursorRigidbody(saviour);
            if (cursorRb != null)
            {
                cursorRb.velocity = Vector2.zero;
                cursorRb.angularVelocity = 0f;
                cursorRb.position = tipPos;
                cursorRb.constraints = _savedCursorConstraints;
            }
            _savedCursorRb = null;

            if (saviour != null && saviour.pc != null)
            {
                if (saviour.pc.fakeCursor != null)
                {
                    var cursorZ = saviour.pc.tip != null
                        ? saviour.pc.tip.position.z - 1f
                        : saviour.pc.fakeCursor.position.z;
                    saviour.pc.fakeCursor.position = new Vector3(tipPos.x, tipPos.y, cursorZ);
                }

                ResetPlayerControlState(saviour.pc, tipPos);
            }

            if (_pausedProgressMeter != null)
            {
                _pausedProgressMeter.Pause(false);
                _pausedProgressMeter = null;
            }

            if (saviour != null)
            {
                if (saviour.pc != null)
                {
                    saviour.pc.enabled = _savedPcEnabled;
                }

                saviour.enabled = _savedSaviourEnabled;
            }
        }

        /// <summary>
        /// 把本地玩家传送到 target 处。两个 Transform 在这里都拿得到：
        /// this.transform 就是本地玩家（PlayerManager 把本组件挂在 IGameManager.Player 上），
        /// target 是目标玩家的远端实例，和本地玩家出自同一个 PlayerPrefab，层级结构一致。
        /// </summary>
        public void TeleportTo(Transform target)
        {
            if (_isFrozenForSpectating)
                return;

            var targetRigidBodies = target.GetComponentsInChildren<Rigidbody2D>();
            if (Rigidbodies.Length != targetRigidBodies.Length)
                return;

            Physics2DHelper.SetAutoSimulation(false);
            try
            {
                for (int count = 0; count < 20; count++)
                {
                    bool synced = true;
                    for (var i = 0; i < Rigidbodies.Length; i++)
                    {
                        if (Vector2.Distance(Rigidbodies[i].position, targetRigidBodies[i].position) >= 0.01f)
                            synced = false;
                        Rigidbodies[i].position = targetRigidBodies[i].position;
                        // Rigidbodies[i].transform.rotation = targetRigidBodies[i].transform.rotation;
                        Rigidbodies[i].velocity = Vector2.zero;
                        Rigidbodies[i].angularVelocity = 0;
                    }
                    Saviour.pc.fakeCursor.position = Saviour.hammer.position;
                    Physics2D.Simulate(Time.fixedDeltaTime);

                    if (synced)
                        break;
                }
            }
            finally
            {
                Physics2DHelper.SetAutoSimulation(true);
            }
        }

        private void OnDestroy()
        {
            _isFrozenForSpectating = false;
            _savedConstraints = null;
            _savedCursorRb = null;
            _hiddenRenderers.Clear();
            _pausedProgressMeter = null;
        }

        private void HideRenderers(Saviour saviour)
        {
            _hiddenRenderers.Clear();
            var renderers = GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    _hiddenRenderers.Add(r);
                }
            }

            if (saviour != null && saviour.pc != null && saviour.pc.fakeCursor != null)
            {
                var cursorRenderer = saviour.pc.fakeCursor.GetComponent<Renderer>();
                if (cursorRenderer != null && cursorRenderer.enabled)
                {
                    cursorRenderer.enabled = false;
                    _hiddenRenderers.Add(cursorRenderer);
                }
            }
        }

        private void RestoreRenderers()
        {
            for (var i = 0; i < _hiddenRenderers.Count; i++)
            {
                var r = _hiddenRenderers[i];
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            _hiddenRenderers.Clear();
        }

        private static void ZeroJointMotors(Saviour saviour)
        {
            if (saviour == null)
                return;

            if (saviour.slider != null)
            {
                var motor = saviour.slider.motor;
                motor.motorSpeed = 0f;
                saviour.slider.motor = motor;
            }

            if (saviour.hinge != null)
            {
                var motor = saviour.hinge.motor;
                motor.motorSpeed = 0f;
                saviour.hinge.motor = motor;
            }

            if (saviour.hubJoint != null)
            {
                var motor = saviour.hubJoint.motor;
                motor.motorSpeed = 0f;
                saviour.hubJoint.motor = motor;
            }
        }

        private static Rigidbody2D ResolveCursorRigidbody(Saviour saviour)
        {
            if (saviour == null)
                return null;

            if (saviour.cursor != null)
                return saviour.cursor;

            if (saviour.pc != null && saviour.pc.fakeCursor != null)
                return saviour.pc.fakeCursor.GetComponent<Rigidbody2D>();

            return null;
        }

        private Vector2 ResolveHammerTipPosition(Saviour saviour)
        {
            if (saviour != null)
            {
                if (saviour.pc != null && saviour.pc.tip != null)
                    return saviour.pc.tip.position;

                if (saviour.hammer != null)
                    return saviour.hammer.position;
            }

            return transform.position;
        }

        private static void ResetPlayerControlState(PlayerControl pc, Vector2 tipPos)
        {
            if (pc == null)
                return;

            SetField(PcMwField, pc, tipPos);
            SetField(PcMouseVelocityAverageField, pc, 0f);
            SetField(PcOldAngleField, pc, 0f);
            SetField(PcPauseInputTimerField, pc, 0f);
            SetField(PcMouseSnapField, pc, true);
            SetField(PcMenuPauseField, pc, false);
            ZeroCachedMotorField(PcSliderMotorField, pc);
            ZeroCachedMotorField(PcHingeMotorField, pc);

#if WINDOWS
            SetField(PcMouseInputField, pc, Vector2.zero);
            SetField(PcOldMouseField, pc, Vector2.zero);
            SetField(PcInputsToSkipField, pc, 2);
#elif ANDROID
            SetField(PcCursorInputVelocityField, pc, Vector2.zero);
            SetField(PcPrevCursorInputVelocityField, pc, Vector2.zero);
            SetField(PcPrevMouseInputField, pc, (Vector2)Input.mousePosition);
            SetField(PcSkipFirstMoveInputField, pc, true);
#endif
        }

        private static void ZeroCachedMotorField(FieldInfo field, PlayerControl pc)
        {
            if (field == null)
                return;

            var value = field.GetValue(pc);
            if (value is JointMotor2D)
            {
                var motor = (JointMotor2D)value;
                motor.motorSpeed = 0f;
                field.SetValue(pc, motor);
            }
        }

        private static void SetField(FieldInfo field, object target, object value)
        {
            if (field != null)
                field.SetValue(target, value);
        }

        private static ProgressMeter FindProgressMeter(Saviour saviour)
        {
#if WINDOWS
            if (saviour != null && saviour.cc != null && saviour.cc.progressMeter != null)
                return saviour.cc.progressMeter;
#endif
            return Object.FindObjectOfType<ProgressMeter>();
        }
    }
}
