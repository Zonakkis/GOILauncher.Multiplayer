using GOILauncher.Multiplayer.Core.Data.Models;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Models
{
    public abstract class PlayerBase : MonoBehaviour
    {
        protected struct RigGeometry
        {
            public Transform Hub;
            public Transform Slider;
            public Transform Handle;
            public Rigidbody2D HandleRb;
            public Quaternion InitialHandleLocalRotation;
            public Vector2 HubAnchorOnPlayer;
            public Vector2 HubAnchorOnHub;
            public Vector2 HingeAnchorOnHub;
            public Vector2 HingeAnchorOnSlider;
            public Vector2 SliderAnchorOnSlider;
            public Vector2 SliderAnchorOnHandle;
            public bool SliderAttachedIsSlider;
            public float SliderJointAngle;
            public float SliderReferenceAngle;
        }

        private bool _hasRig;
        private RigGeometry _rig;

        public int Id { get; set; }
        public string Name { get; set; }
        public Platform Platform { get; set; }

        protected bool TryGetRigGeometry(out RigGeometry rig)
        {
            if (_hasRig && _rig.Hub != null && _rig.Slider != null && _rig.Handle != null)
            {
                rig = _rig;
                return true;
            }

            var hub = transform.Find("Hub");
            var slider = hub != null ? hub.Find("Slider") : null;
            var nestedHandle = slider != null ? slider.Find("Handle") : null;
            if (hub == null || slider == null || nestedHandle == null)
            {
                rig = default(RigGeometry);
                return false;
            }

            var playerRb = GetComponent<Rigidbody2D>();
            var hubRb = hub.GetComponent<Rigidbody2D>();
            var sliderRb = slider.GetComponent<Rigidbody2D>();
            var handleRb = nestedHandle.GetComponent<Rigidbody2D>();

            var hinges = GetComponentsInChildren<HingeJoint2D>(true);
            var sliders = GetComponentsInChildren<SliderJoint2D>(true);

            Vector2 hubAnchorOnPlayer, hubAnchorOnHub;
            bool dummyAttached;
            HingeJoint2D hubJoint;
            if (!TryExtractJoint(hinges, playerRb, hubRb, out hubAnchorOnPlayer, out hubAnchorOnHub, out dummyAttached, out hubJoint))
            {
                hubAnchorOnPlayer = hub.localPosition;
                hubAnchorOnHub = Vector2.zero;
            }

            Vector2 hingeAnchorOnHub, hingeAnchorOnSlider;
            HingeJoint2D hingeJoint;
            if (!TryExtractJoint(hinges, hubRb, sliderRb, out hingeAnchorOnHub, out hingeAnchorOnSlider, out dummyAttached, out hingeJoint))
            {
                hingeAnchorOnHub = slider.localPosition;
                hingeAnchorOnSlider = Vector2.zero;
            }

            Vector2 sliderAnchorOnSlider, sliderAnchorOnHandle;
            bool sliderAttachedIsSlider;
            SliderJoint2D sliderJoint;
            float sliderJointAngle = 0f;
            float sliderReferenceAngle = 180f;
            if (TryExtractJoint(sliders, sliderRb, handleRb, out sliderAnchorOnSlider, out sliderAnchorOnHandle, out sliderAttachedIsSlider, out sliderJoint))
            {
                sliderJointAngle = sliderJoint.angle;
                sliderReferenceAngle = sliderJoint.referenceAngle;
            }
            else
            {
                sliderAnchorOnSlider = Vector2.zero;
                sliderAnchorOnHandle = Vector2.zero;
                sliderAttachedIsSlider = true;
            }

            _rig = new RigGeometry
            {
                Hub = hub,
                Slider = slider,
                Handle = nestedHandle,
                HandleRb = handleRb,
                InitialHandleLocalRotation = nestedHandle.localRotation,
                HubAnchorOnPlayer = hubAnchorOnPlayer,
                HubAnchorOnHub = hubAnchorOnHub,
                HingeAnchorOnHub = hingeAnchorOnHub,
                HingeAnchorOnSlider = hingeAnchorOnSlider,
                SliderAnchorOnSlider = sliderAnchorOnSlider,
                SliderAnchorOnHandle = sliderAnchorOnHandle,
                SliderAttachedIsSlider = sliderAttachedIsSlider,
                SliderJointAngle = sliderJointAngle,
                SliderReferenceAngle = sliderReferenceAngle
            };
            _hasRig = true;
            rig = _rig;
            return true;
        }

        protected static Vector2 AngleToUnitVector(float degrees)
        {
            var rad = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        }

        protected static Vector2 Rotate2D(float degrees, Vector2 v)
        {
            var rad = degrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(rad);
            var sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        protected static Vector2 Scale2D(Vector3 scale, Vector2 v)
        {
            return new Vector2(v.x * scale.x, v.y * scale.y);
        }

        private static bool TryExtractJoint<TJoint>(
            TJoint[] joints,
            Rigidbody2D bodyA,
            Rigidbody2D bodyB,
            out Vector2 anchorA,
            out Vector2 anchorB,
            out bool attachedIsA,
            out TJoint matched)
            where TJoint : AnchoredJoint2D
        {
            if (joints != null && bodyA != null && bodyB != null)
            {
                for (var i = 0; i < joints.Length; i++)
                {
                    var joint = joints[i];
                    if (joint == null)
                        continue;

                    var attached = joint.GetComponent<Rigidbody2D>();
                    if (attached == bodyA && joint.connectedBody == bodyB)
                    {
                        anchorA = joint.anchor;
                        anchorB = joint.connectedAnchor;
                        attachedIsA = true;
                        matched = joint;
                        return true;
                    }

                    if (attached == bodyB && joint.connectedBody == bodyA)
                    {
                        anchorA = joint.connectedAnchor;
                        anchorB = joint.anchor;
                        attachedIsA = false;
                        matched = joint;
                        return true;
                    }
                }
            }

            anchorA = Vector2.zero;
            anchorB = Vector2.zero;
            attachedIsA = true;
            matched = null;
            return false;
        }

        public virtual void Init(PlayerInfo info)
        {
            if (info == null)
            {
                return;
            }
            Id = info.Id;
            Name = info.Name;
            Platform = info.Platform;
        }

        public virtual void Reset()
        {
            Id = 0;
            Name = null;
            Platform = Platform.Unknown;
        }
    }
}
