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
        private float _sliderAxisSign;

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
        /// 把本地玩家传送到 target 处并按本地关节几何约束精确复刻目标锤子姿态：
        /// 先从 target 的 3 个权威自由度按本地 hubJoint / hinge / slider 约束投影出零误差的 6 刚体坐标与旋转
        /// （保留 Box2D 非模 360° 关节绕数，避免 b2PrismaticJoint / b2WeldJoint 360° 回弹），
        /// 再在禁用 PlayerControl 与清零关节马达下用极小步长同步物理与 Transform，最后对齐伪光标刚体并清空残留输入。
        /// </summary>
        public void TeleportTo(Transform target)
        {
            if (_isFrozenForSpectating || target == null)
                return;

            var rbs = Rigidbodies;
            var targetRigidBodies = target.GetComponentsInChildren<Rigidbody2D>();
            if (rbs.Length != targetRigidBodies.Length || rbs.Length == 0)
                return;

            var saviour = Saviour;
            var goalPos = new Vector2[rbs.Length];
            var goalRot = new float[rbs.Length];
            ComputeConstrainedTeleportPose(saviour, rbs, targetRigidBodies, goalPos, goalRot);

            var savedPcEnabled = false;
            var hasPc = saviour != null && saviour.pc != null;
            if (hasPc)
            {
                savedPcEnabled = saviour.pc.enabled;
                saviour.pc.enabled = false;
            }

            Physics2DHelper.SetAutoSimulation(false);
            try
            {
                ZeroJointMotors(saviour);
                for (var i = 0; i < rbs.Length; i++)
                {
                    if (rbs[i] != null)
                        rbs[i].Sleep();
                }

                // 两步极小步长：首步写入精确约束姿态并同步 Transform，次步兜底清掉旧接触/残余微移。
                for (var pass = 0; pass < 2; pass++)
                {
                    ZeroJointMotors(saviour);
                    for (var i = 0; i < rbs.Length; i++)
                    {
                        var rb = rbs[i];
                        if (rb == null)
                            continue;

                        rb.velocity = Vector2.zero;
                        rb.angularVelocity = 0f;
                        rb.position = goalPos[i];
                        rb.rotation = goalRot[i];
                        rb.WakeUp();
                    }

                    Physics2D.Simulate(Time.fixedDeltaTime * 0.01f);
                }

                ZeroJointMotors(saviour);
                for (var i = 0; i < rbs.Length; i++)
                {
                    var rb = rbs[i];
                    if (rb == null)
                        continue;

                    rb.velocity = Vector2.zero;
                    rb.angularVelocity = 0f;
                    rb.WakeUp();
                }
            }
            finally
            {
                Physics2DHelper.SetAutoSimulation(true);

                var tipPos = ResolveHammerTipPosition(saviour);
                var cursorRb = ResolveCursorRigidbody(saviour);
                if (cursorRb != null)
                {
                    cursorRb.velocity = Vector2.zero;
                    cursorRb.angularVelocity = 0f;
                    cursorRb.position = tipPos;
                }

                if (hasPc)
                {
                    if (saviour.pc.fakeCursor != null)
                    {
                        var cursorZ = saviour.pc.tip != null
                            ? saviour.pc.tip.position.z - 1f
                            : saviour.pc.fakeCursor.position.z;
                        saviour.pc.fakeCursor.position = new Vector3(tipPos.x, tipPos.y, cursorZ);
                    }

                    ResetPlayerControlState(saviour.pc, tipPos);
                    saviour.pc.enabled = savedPcEnabled;
                }
            }
        }

        private void OnDestroy()
        {
            _isFrozenForSpectating = false;
            _savedConstraints = null;
            _savedCursorRb = null;
            _hiddenRenderers.Clear();
            _pausedProgressMeter = null;
            _sliderAxisSign = 0f;
        }

        private void ComputeConstrainedTeleportPose(
            Saviour saviour,
            Rigidbody2D[] localRbs,
            Rigidbody2D[] targetRbs,
            Vector2[] goalPos,
            float[] goalRot)
        {
            for (var i = 0; i < localRbs.Length; i++)
            {
                goalPos[i] = targetRbs[i].transform.position;
                goalRot[i] = localRbs[i] != null
                    ? ClosestAngle(localRbs[i].rotation, targetRbs[i].transform.eulerAngles.z)
                    : targetRbs[i].transform.eulerAngles.z;
            }

            // Player 刚体链固定为 6 节：0=Player, 1=Hub, 2=Slider, 3=Handle, 4=PoleMiddle, 5=Tip。
            if (saviour == null || localRbs.Length < 6)
                return;

            // 0: Player（罐子）直接取目标世界位置与最接近当前绕数的世界角度。
            goalPos[0] = targetRbs[0].transform.position;
            goalRot[0] = ClosestAngle(localRbs[0].rotation, targetRbs[0].transform.eulerAngles.z);

            // 1: Hub 保持本地锁定旋转（通常为 0°），位置按 hubJoint 锚点从 Player 精确解出，避开远端 Hub 随罐子倾斜的误差。
            goalRot[1] = (localRbs[1].constraints & RigidbodyConstraints2D.FreezeRotation) != 0
                ? localRbs[1].rotation
                : ClosestAngle(localRbs[1].rotation, 0f);
            Vector2 hubPos;
            if (TrySolveHingePosition(saviour.hubJoint, localRbs[0], goalPos[0], goalRot[0], localRbs[1], goalRot[1], out hubPos))
            {
                goalPos[1] = hubPos;
            }

            // 2..5: 直接用 Handle -> Tip 的 2D 世界方向向量计算锤子旋转增量，
            // 完全绕开 Slider/Handle 在 3D 四元数或 eulerAngles.z 上的偏差，
            // 且对 Slider/Handle/PoleMiddle/Tip 统一加同一增量，保持所有 Box2D 关节未取模相对角零误差。
            var localShaft = localRbs[5].position - localRbs[3].position;
            var targetShaft = (Vector2)targetRbs[5].transform.position - (Vector2)targetRbs[3].transform.position;
            float deltaHammerAngle;
            if (localShaft.sqrMagnitude > 1e-4f && targetShaft.sqrMagnitude > 1e-4f)
            {
                var localShaftAngle = Mathf.Atan2(localShaft.y, localShaft.x) * Mathf.Rad2Deg;
                var targetShaftAngle = Mathf.Atan2(targetShaft.y, targetShaft.x) * Mathf.Rad2Deg;
                deltaHammerAngle = Mathf.DeltaAngle(localShaftAngle, targetShaftAngle);
            }
            else
            {
                deltaHammerAngle = Mathf.DeltaAngle(localRbs[2].rotation, targetRbs[2].transform.eulerAngles.z);
            }

            // 2: Slider 按精确增量旋转，位置按 hinge 锚点与 Hub 严格对齐。
            goalRot[2] = localRbs[2].rotation + deltaHammerAngle;
            Vector2 sliderPos;
            if (TrySolveHingePosition(saviour.hinge, localRbs[1], goalPos[1], goalRot[1], localRbs[2], goalRot[2], out sliderPos))
            {
                goalPos[2] = sliderPos;
            }

            // 3: Handle 旋转同步加同一增量（防 b2PrismaticJoint 360° 回弹），位置沿新 Slider 导轨投影并按 limits 钳制。
            goalRot[3] = localRbs[3].rotation + deltaHammerAngle;
            Vector2 handlePos;
            if (TrySolveSliderPosition(
                saviour.slider,
                localRbs[2], goalPos[2], goalRot[2],
                localRbs[3], goalRot[3], targetRbs[3].transform.position,
                out handlePos))
            {
                goalPos[3] = handlePos;
            }

            // 4 & 5: PoleMiddle / Tip 随 Handle 做纯 2D 刚体旋转 + 平移，保持本地 Box2D 关节偏移与绕数完全不变。
            for (var i = 4; i < localRbs.Length; i++)
            {
                goalRot[i] = localRbs[i].rotation + deltaHammerAngle;
                goalPos[i] = goalPos[3] + Rotate2D(deltaHammerAngle, localRbs[i].position - localRbs[3].position);
            }
        }

        private static bool TrySolveHingePosition(
            AnchoredJoint2D joint,
            Rigidbody2D knownRb, Vector2 knownPos, float knownRot,
            Rigidbody2D targetRb, float targetRot,
            out Vector2 targetPos)
        {
            if (joint == null || knownRb == null || targetRb == null)
            {
                targetPos = Vector2.zero;
                return false;
            }

            var attachedRb = joint.GetComponent<Rigidbody2D>();
            Vector2 knownAnchor;
            Vector2 targetAnchor;
            if (attachedRb == knownRb && joint.connectedBody == targetRb)
            {
                knownAnchor = joint.anchor;
                targetAnchor = joint.connectedAnchor;
            }
            else if (attachedRb == targetRb && joint.connectedBody == knownRb)
            {
                knownAnchor = joint.connectedAnchor;
                targetAnchor = joint.anchor;
            }
            else
            {
                targetPos = Vector2.zero;
                return false;
            }

            var worldAnchor = knownPos + Rotate2D(knownRot, Scale2D(knownRb.transform.lossyScale, knownAnchor));
            targetPos = worldAnchor - Rotate2D(targetRot, Scale2D(targetRb.transform.lossyScale, targetAnchor));
            return true;
        }

        private bool TrySolveSliderPosition(
            SliderJoint2D sliderJoint,
            Rigidbody2D sliderRb, Vector2 sliderPos, float sliderRot,
            Rigidbody2D handleRb, float handleRot, Vector2 rawHandlePos,
            out Vector2 handlePos)
        {
            if (sliderJoint == null || sliderRb == null || handleRb == null)
            {
                handlePos = Vector2.zero;
                return false;
            }

            var attachedRb = sliderJoint.GetComponent<Rigidbody2D>();
            Vector2 sliderAnchor;
            Vector2 handleAnchor;
            bool attachedIsSlider;
            if (attachedRb == sliderRb && sliderJoint.connectedBody == handleRb)
            {
                sliderAnchor = sliderJoint.anchor;
                handleAnchor = sliderJoint.connectedAnchor;
                attachedIsSlider = true;
            }
            else if (attachedRb == handleRb && sliderJoint.connectedBody == sliderRb)
            {
                sliderAnchor = sliderJoint.connectedAnchor;
                handleAnchor = sliderJoint.anchor;
                attachedIsSlider = false;
            }
            else
            {
                handlePos = Vector2.zero;
                return false;
            }

            var curAxisDeg = (attachedIsSlider ? sliderRb.rotation : handleRb.rotation) + sliderJoint.angle;
            var curAxis = AngleToUnitVector(curAxisDeg);
            var curSliderAnchorWorld = sliderRb.position + Rotate2D(sliderRb.rotation, Scale2D(sliderRb.transform.lossyScale, sliderAnchor));
            var curHandleAnchorWorld = handleRb.position + Rotate2D(handleRb.rotation, Scale2D(handleRb.transform.lossyScale, handleAnchor));
            var curProj = Vector2.Dot(curHandleAnchorWorld - curSliderAnchorWorld, curAxis);
            if (Mathf.Abs(sliderJoint.jointTranslation) > 1e-3f && Mathf.Abs(curProj) > 1e-3f)
            {
                _sliderAxisSign = (curProj * sliderJoint.jointTranslation >= 0f) ? 1f : -1f;
            }

            var goalAxisDeg = (attachedIsSlider ? sliderRot : handleRot) + sliderJoint.angle;
            var goalAxis = AngleToUnitVector(goalAxisDeg);
            var goalSliderAnchorWorld = sliderPos + Rotate2D(sliderRot, Scale2D(sliderRb.transform.lossyScale, sliderAnchor));
            var rawHandleAnchorWorld = rawHandlePos + Rotate2D(handleRot, Scale2D(handleRb.transform.lossyScale, handleAnchor));
            var proj = Vector2.Dot(rawHandleAnchorWorld - goalSliderAnchorWorld, goalAxis);

            if (sliderJoint.useLimits && _sliderAxisSign != 0f)
            {
                var translation = Mathf.Clamp(proj * _sliderAxisSign, sliderJoint.limits.min, sliderJoint.limits.max);
                proj = translation * _sliderAxisSign;
            }

            var constrainedHandleAnchorWorld = goalSliderAnchorWorld + goalAxis * proj;
            handlePos = constrainedHandleAnchorWorld - Rotate2D(handleRot, Scale2D(handleRb.transform.lossyScale, handleAnchor));
            return true;
        }

        private static float ClosestAngle(float referenceAngle, float targetAngle)
        {
            return referenceAngle + Mathf.DeltaAngle(referenceAngle, targetAngle);
        }

        private static Vector2 AngleToUnitVector(float degrees)
        {
            var rad = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        }

        private static Vector2 Rotate2D(float degrees, Vector2 v)
        {
            var rad = degrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(rad);
            var sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        private static Vector2 Scale2D(Vector3 scale, Vector2 v)
        {
            return new Vector2(v.x * scale.x, v.y * scale.y);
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
