using UnityEngine;
using Unity.XR.CoreUtils;

namespace CharliesCabin
{
    // This workshop has one level floor. Only objects fall; the player remains
    // grounded even after tracking offsets, room-scale motion or a missed collision.
    internal sealed class CabinPlayArea : MonoBehaviour
    {
        internal static readonly Vector3 Bench = new Vector3(0, 0, -1.05f);
        internal const float XLimit = 5.8f;
        internal const float Front = -5.15f;
        internal const float Back = 4.65f;
        // Do not replay the entire stalled frame as a single locomotion step.
        internal static float MotionTime(float seconds) => seconds > 0f ? Mathf.Min(seconds, 1f / 30f) : 0f;
        private XROrigin origin;
        private CharacterController body;
        private readonly RaycastHit[] bodyHits = new RaycastHit[32];
        private Vector3 standing;
        private Vector3 lastHead;
        private bool hasStandingPosition;
        internal bool WasRecovered { get; private set; }

        internal void Configure(XROrigin value)
        {
            origin = value;
            body = origin.Origin.GetComponent<CharacterController>();
            if (body == null) body = origin.GetComponent<CharacterController>();
            if (body != null)
            {
                body.radius = .22f;
                body.skinWidth = .03f;
                // A tracked lean can put the head directly over the bench. Automatic
                // depenetration would move the entire tracking space on the next step.
                body.enableOverlapRecovery = false;
                body.stepOffset = 0f;
                body.minMoveDistance = .0001f;
            }
            ReturnToBench();
            WasRecovered = false;
        }

        internal void PrepareBody()
        {
            if (origin == null || body == null) return;
            Transform root = body.transform;
            Vector3 head = origin.Camera.transform.position;
            float height = Mathf.Clamp(root.InverseTransformPoint(head).y, .7f, 2.2f);
            Vector3 target = new Vector3(head.x, root.position.y, head.z);
            // A room-scale lean is allowed to move the eyes over the table. Keep
            // the walking capsule on the side from which the player approached.
            if (!hasStandingPosition)
            {
                standing = target;
                hasStandingPosition = true;
            }
            else if ((target - lastHead).sqrMagnitude > .00000001f)
            {
                standing.y = target.y;
                standing = SweepBody(standing, target, height);
            }
            lastHead = target;
            Vector3 center = root.InverseTransformPoint(standing);
            center.y = height * .5f + .025f;
            if (Mathf.Abs(body.height - height) > .001f) body.height = height;
            if ((body.center - center).sqrMagnitude > .00000001f) body.center = center;
        }

        // Sweep tracked offsets and stick input against the same static surfaces.
        // A second pass allows a sideways slide without pushing through a corner.
        private Vector3 SweepBody(Vector3 position, Vector3 target, float height)
        {
            Vector3 motion = target - position;
            for (int pass = 0; pass < 2 && motion.sqrMagnitude > .00000001f; pass++)
            {
                float distance = motion.magnitude;
                Vector3 direction = motion / distance;
                float radius = body.radius + body.skinWidth - .002f;
                Vector3 bottom = position + Vector3.up * (radius + .025f);
                Vector3 top = position + Vector3.up * (Mathf.Max(1f, height) - radius + .025f);
                int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, bodyHits,
                    distance + .003f, ~0, QueryTriggerInteraction.Ignore);
                if (count == bodyHits.Length) break;
                Vector3 normal = Vector3.zero;
                for (int i = 0; i < count; i++)
                {
                    var hit = bodyHits[i];
                    if (hit.collider == body || hit.rigidbody != null ||
                        Vector3.Dot(direction, hit.normal) >= -.0001f) continue;
                    float allowed = Mathf.Max(0f, hit.distance - .003f);
                    if (allowed >= distance) continue;
                    normal = hit.normal;
                    distance = allowed;
                }
                position += direction * distance;
                normal.y = 0f;
                if (normal.sqrMagnitude < .0001f) break;
                motion = Vector3.ProjectOnPlane(target - position, normal);
            }
            return position;
        }

        internal Vector3 ConstrainStep(Vector3 requested)
        {
            if (body == null || !hasStandingPosition) return requested;
            return SweepBody(standing, standing + requested, body.height) - standing;
        }

        internal Vector3 DesktopStep(Vector3 eyes, Vector3 requested)
        {
            if (body == null || requested == Vector3.zero) return requested;
            var start = new Vector3(eyes.x, 0f, eyes.z);
            return SweepBody(start, start + requested, eyes.y) - start;
        }

        internal void LimitStep(Vector3 start, Vector3 requested)
        {
            Vector3 actual = origin.Origin.transform.position - start;
            Vector3 planar = new Vector3(actual.x, 0f, actual.z);
            Vector3 bounded = Vector3.Dot(planar, requested) < 0f ? Vector3.zero :
                Vector3.ClampMagnitude(planar, requested.magnitude);
            if ((bounded - actual).sqrMagnitude > .00000001f) Shift(bounded - actual);
        }

        internal void Enforce()
        {
            if (origin == null) return;
            Transform root = origin.Origin.transform;
            Vector3 head = origin.Camera.transform.position;
            if (!Finite(head.x) || !Finite(head.y) || !Finite(head.z) || !Finite(root.position.y) ||
                root.position.y < -.2f || root.position.y > .4f ||
                Mathf.Abs(head.x) > 6.5f || head.z < -5.8f || head.z > 5.3f)
            {
                ReturnToBench();
                WasRecovered = true;
                return;
            }
            Vector3 correction = new Vector3(Mathf.Clamp(head.x, -XLimit, XLimit) - head.x,
                -root.position.y, Mathf.Clamp(head.z, Front, Back) - head.z);
            if (correction.sqrMagnitude > .0000001f) Shift(correction);
            PrepareBody();
        }

        internal bool ConsumeRecovery()
        {
            bool result = WasRecovered;
            WasRecovered = false;
            return result;
        }

        internal void ReturnToBench()
        {
            if (origin == null) return;
            float yaw = origin.Camera.transform.eulerAngles.y;
            if (Finite(yaw)) origin.RotateAroundCameraUsingOriginUp(-yaw);
            Vector3 head = origin.Camera.transform.position;
            Vector3 root = origin.Origin.transform.position;
            if (!Finite(head.x) || !Finite(head.z) || !Finite(root.y))
                origin.Origin.transform.position = Bench;
            else Shift(new Vector3(Bench.x - head.x, -root.y, Bench.z - head.z));
            hasStandingPosition = false;
            PrepareBody();
        }

        private void Shift(Vector3 delta)
        {
            bool enabled = body != null && body.enabled;
            if (enabled) body.enabled = false;
            origin.Origin.transform.position += delta;
            if (enabled) body.enabled = true;
            Physics.SyncTransforms();
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
