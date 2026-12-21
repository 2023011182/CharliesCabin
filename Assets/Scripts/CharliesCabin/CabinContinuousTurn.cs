using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace CharliesCabin
{
    // Read the analog stick directly so Starter Assets' snap action configuration
    // cannot quantize turning. XRI still rotates around the tracked head position.
    internal sealed class CabinContinuousTurn : ContinuousTurnProviderBase
    {
        internal static float Axis(float value)
        {
            return Mathf.Sign(value) * Mathf.InverseLerp(.18f, 1f, Mathf.Abs(value));
        }

        protected override Vector2 ReadInput()
        {
            if (!CabinPlayer.HeadTracked()) return Vector2.zero;
            var controller = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!controller.isValid || !controller.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || !tracked ||
                !controller.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick)) return Vector2.zero;
            return new Vector2(Axis(stick.x), 0);
        }

        protected override float GetTurnAmount(Vector2 input)
        {
            return input.x * turnSpeed * CabinPlayArea.MotionTime(Time.deltaTime);
        }
    }
}
