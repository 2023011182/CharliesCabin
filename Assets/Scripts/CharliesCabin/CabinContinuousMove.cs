using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace CharliesCabin
{
    internal sealed class CabinContinuousMove : ContinuousMoveProviderBase
    {
        internal CabinPlayArea Area;

        protected override Vector3 ComputeDesiredMove(Vector2 input)
        {
            float dt = Time.deltaTime;
            return dt > 0f ? base.ComputeDesiredMove(input) * (CabinPlayArea.MotionTime(dt) / dt) : Vector3.zero;
        }

        protected override void MoveRig(Vector3 translationInWorldSpace)
        {
            var root = system.xrOrigin?.Origin;
            if (root == null) return;
            if (Area != null) translationInWorldSpace = Area.ConstrainStep(translationInWorldSpace);
            if (translationInWorldSpace.sqrMagnitude < .00000001f) return;
            Vector3 start = root.transform.position;
            base.MoveRig(translationInWorldSpace);
            Area?.LimitStep(start, translationInWorldSpace);
        }

        protected override Vector2 ReadInput()
        {
            if (!CabinPlayer.HeadTracked()) return Vector2.zero;
            Area?.Enforce();
            var controller = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!controller.isValid || !controller.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || !tracked ||
                !controller.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return Vector2.zero;
            float length = stick.magnitude;
            return length > .18f ? stick.normalized * Mathf.InverseLerp(.18f, 1, length) : Vector2.zero;
        }
    }
}
