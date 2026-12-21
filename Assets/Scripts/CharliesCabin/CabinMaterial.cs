using UnityEngine;

namespace CharliesCabin
{
    internal enum Ingredient { Cake, Chocolate, Fondant, ChocolateShard }

    [System.Serializable]
    internal sealed class CabinShapeData
    {
        public Ingredient kind;
        public Vector3 size;
        public float compression;
        public Vector3 dentPosition;
        public float crackAmount;
        public float fondantThickness = 1f;
        public Vector3[] fondantPoints;

        internal bool IsValid()
        {
            const float tolerance = .00002f;
            if ((int)kind < (int)Ingredient.Cake || (int)kind > (int)Ingredient.ChocolateShard ||
                !Finite(size) || size.x < .005f || size.y < .005f || size.z < .005f ||
                size.x > 2f || size.y > 2f || size.z > 2f ||
                !Finite(compression) || compression < 0f || compression > 1f ||
                !Finite(crackAmount) || crackAmount < 0f || crackAmount > 1f ||
                !Finite(dentPosition) || !Finite(fondantThickness) ||
                fondantThickness < .64f - tolerance || fondantThickness > 1f) return false;
            if (kind != Ingredient.Cake && (compression != 0f || dentPosition != Vector3.zero)) return false;
            if (kind != Ingredient.Chocolate && crackAmount != 0f) return false;
            if (kind == Ingredient.Cake && (Mathf.Abs(dentPosition.x) > size.x * .5f + tolerance ||
                Mathf.Abs(dentPosition.y) > size.y * .5f + tolerance ||
                Mathf.Abs(dentPosition.z) > size.z * .5f + tolerance)) return false;
            if (kind != Ingredient.Fondant)
                return fondantThickness == 1f && (fondantPoints == null || fondantPoints.Length == 0);
            if (fondantPoints == null || fondantPoints.Length != 4) return false;
            foreach (Vector3 point in fondantPoints)
                if (!Finite(point) || Mathf.Abs(point.x) > 32f || Mathf.Abs(point.y) > 32f || Mathf.Abs(point.z) > 32f)
                    return false;
            Vector3 chord = fondantPoints[3] - fondantPoints[0];
            float length = chord.magnitude;
            if (length < CabinMaterial.FondantMinimum - tolerance || length > CabinMaterial.FondantLimit + tolerance)
                return false;
            Vector3 axis = chord / length;
            float previousAlong = 0f;
            for (int index = 1; index <= 2; index++)
            {
                Vector3 offset = fondantPoints[index] - fondantPoints[0];
                float along = Vector3.Dot(offset, axis);
                if (along < previousAlong - tolerance || along > length + tolerance ||
                    Vector3.ProjectOnPlane(offset, axis).magnitude > length * .5f + tolerance) return false;
                previousAlong = along;
            }
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    }

    internal sealed class CabinMaterial : MonoBehaviour
    {
        internal const float FondantLimit = 0.88f;
        internal const float FondantMinimum = 0.12f;
        internal const float SeatCompression = 0.36f;
        internal const float ArmLength = 0.46f;
        private const int FondantSegments = 6;
        private const float ContactSkin = .003f;
        private const float ContactTolerance = .0004f;
        private static readonly int GlowColor = Shader.PropertyToID("_EmissionColor");

        internal Ingredient Kind { get; private set; }
        internal Rigidbody Body { get; private set; }
        internal Renderer Surface { get; private set; }
        internal float Compression { get; private set; }
        internal float Thickness => fondantThickness;
        internal System.Action<Ingredient, Vector3, float> Impact;
        internal float CrackAmount { get; private set; }
        internal bool CanThrow => Kind == Ingredient.Cake;
        internal bool IsThrown { get; private set; }
        internal bool IsBroken { get; private set; }
        internal CabinSocket Socket { get; set; }
        internal float Length => Kind == Ingredient.Fondant ? Vector3.Distance(points[0], points[3]) : size.x;
        internal float CurveBend => Kind == Ingredient.Fondant
            ? Vector3.Distance(CabinMesh.PointOnCurve(points, 0.5f), (points[0] + points[3]) * 0.5f)
            : 0f;
        internal Bounds LocalBounds => mesh.bounds;
        internal Mesh ShapeMesh => mesh;
        internal bool HasObstruction => OverlapsEnvironment();
        internal bool HasFixedSupport => SweepDistance(Vector3.down, .006f, fixedSupportOnly: true) < .006f;
        // Keep the refill clearance and the initial mesh dimensions in one place.
        internal static Vector3 InitialSize(Ingredient kind)
        {
            switch (kind)
            {
                case Ingredient.Cake: return new Vector3(.27f, .18f, .27f);
                case Ingredient.Chocolate: return new Vector3(.31f, .045f, .25f);
                case Ingredient.Fondant: return new Vector3(.374f, .074f, .074f);
                default: return new Vector3(.08f, .025f, .075f);
            }
        }
        internal Vector3 OriginalSize => size;

        internal CabinShapeData CaptureShape()
        {
            var data = new CabinShapeData
            {
                kind = Kind,
                size = size,
                compression = Compression,
                dentPosition = dentPosition,
                crackAmount = CrackAmount,
                fondantThickness = fondantThickness
            };
            if (Kind == Ingredient.Fondant)
            {
                data.fondantPoints = new Vector3[points.Length];
                System.Array.Copy(points, data.fondantPoints, points.Length);
            }
            return data;
        }

        internal bool RestoreShape(CabinShapeData data)
        {
            // Validate the entire record before changing any live shape. Restore the
            // exact parameters, rather than replaying frame-dependent deformation.
            if (IsBroken || data == null || data.kind != Kind || !data.IsValid()) return false;
            if (!size.Equals(data.size) && Kind != Ingredient.Fondant)
            {
                Mesh previous = mesh;
                mesh = CabinMesh.RoundedBlock(data.size, data.size.y * .23f, Kind == Ingredient.Cake ? 9 : 2);
                GetComponent<MeshFilter>().sharedMesh = mesh;
                if (Kind == Ingredient.Cake)
                {
                    mesh.MarkDynamic();
                    originalVertices = mesh.vertices;
                    deformedVertices = new Vector3[originalVertices.Length];
                }
                Destroy(previous);
            }
            size = data.size;
            Compression = data.compression;
            dentPosition = data.dentPosition;
            CrackAmount = data.crackAmount;
            fondantThickness = data.fondantThickness;
            if (Kind == Ingredient.Fondant)
            {
                System.Array.Copy(data.fondantPoints, points, points.Length);
                RefreshFondant();
            }
            else if (Kind == Ingredient.Cake)
            {
                RefreshCake();
            }
            else
            {
                box.size = size;
                box.center = Vector3.zero;
                if (Kind == Ingredient.Chocolate)
                {
                    foreach (var crack in cracks) crack.transform.localPosition = Vector3.up * (size.y * .5f + .004f);
                    RefreshCracks();
                }
            }
            // A pre-load rollback pose/shape must not undo the newly restored record.
            deformationPending = false;
            hasClearPose = false;
            RefreshColor();
            return true;
        }

        private readonly Vector3[] points = new Vector3[4];
        private MaterialPropertyBlock appearance;
        private Collider[] surfaces;
        private LineRenderer[] cracks;
        private Mesh mesh;
        private CabinMesh.FondantBuffer fondantBuffer;
        private Vector3 size;
        private Vector3[] originalVertices;
        private Vector3[] deformedVertices;
        private Vector3 dentPosition;
        private BoxCollider box;
        private bool highlighted;
        private float fondantThickness = 1f;
        private readonly Collider[] nearby = new Collider[128];
        private readonly RaycastHit[] sweepHits = new RaycastHit[128];
        private readonly Vector3[] previousPoints = new Vector3[4];
        private bool deformationPending;
        private float previousCompression;
        private float previousThickness;
        private Vector3 previousDent;
        private Pose beforeDeformation;
        private Pose clearPose;
        private bool hasClearPose;

        internal static CabinMaterial Create(Transform parent, Ingredient kind, Vector3 position, Material material,
            Material crackMaterial, Vector3? shardSize = null)
        {
            var obj = new GameObject(kind == Ingredient.ChocolateShard ? "Chocolate shard" : kind.ToString());
            obj.transform.SetParent(parent, false);
            obj.transform.position = position;
            var ingredient = obj.AddComponent<CabinMaterial>();
            ingredient.Initialize(kind, material, crackMaterial, shardSize);
            return ingredient;
        }

        private void Initialize(Ingredient kind, Material surface, Material crackMaterial, Vector3? shardSize)
        {
            Kind = kind;
            appearance = new MaterialPropertyBlock();
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = kind == Ingredient.Chocolate ? 0.28f : 0.12f;
            Body.isKinematic = true;
            Body.useGravity = false;

            size = shardSize ?? InitialSize(kind);
            size = new Vector3(SafeDimension(size.x), SafeDimension(size.y), SafeDimension(size.z));
            if (kind == Ingredient.Fondant)
            {
                mesh = new Mesh { name = "Fondant curve" };
                mesh.MarkDynamic();
                fondantBuffer = new CabinMesh.FondantBuffer();
                points[0] = Vector3.left * 0.15f;
                points[1] = Vector3.left * 0.05f;
                points[2] = Vector3.right * 0.05f;
                points[3] = Vector3.right * 0.15f;
                surfaces = new Collider[FondantSegments];
                for (int i = 0; i < surfaces.Length; i++)
                {
                    var segment = new GameObject("Fondant collision");
                    segment.transform.SetParent(transform, false);
                    surfaces[i] = segment.AddComponent<CapsuleCollider>();
                }
                RefreshFondant();
            }
            else
            {
                mesh = CabinMesh.RoundedBlock(size, size.y * 0.23f, kind == Ingredient.Cake ? 9 : 2);
                box = gameObject.AddComponent<BoxCollider>();
                box.size = size;
                surfaces = new Collider[] { box };
                if (kind == Ingredient.Cake)
                {
                    mesh.MarkDynamic();
                    originalVertices = mesh.vertices;
                    deformedVertices = new Vector3[originalVertices.Length];
                }
                else if (kind == Ingredient.Chocolate)
                {
                    CreateCracks(crackMaterial);
                }
            }

            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Surface = gameObject.AddComponent<MeshRenderer>();
            Surface.sharedMaterial = surface;
        }

        internal float DistanceFrom(Vector3 worldPosition)
        {
            return Vector3.Distance(worldPosition, ClosestPoint(worldPosition));
        }

        internal Vector3 ClosestPoint(Vector3 worldPosition)
        {
            float distance = float.PositiveInfinity;
            Vector3 nearest = transform.position;
            foreach (var collider in surfaces)
            {
                Vector3 point = collider.ClosestPoint(worldPosition);
                float squared = (point - worldPosition).sqrMagnitude;
                if (squared < distance) { distance = squared; nearest = point; }
            }
            return nearest;
        }

        internal void Hold()
        {
            if (Socket != null)
                Socket.Clear(this);
            Settle();
        }

        internal void Settle()
        {
            IsThrown = false;
            if (!Body.isKinematic)
            {
                Body.velocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
                Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            }
            Body.useGravity = false;
            Body.interpolation = RigidbodyInterpolation.None;
            Body.isKinematic = true;
        }

        internal void Launch(Vector3 velocity, Vector3 spin)
        {
            if (IsBroken || !Finite(velocity) || !Finite(spin)) return;
            hasClearPose = false;
            deformationPending = false;
            Body.isKinematic = false;
            Body.useGravity = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.velocity = velocity;
            Body.angularVelocity = spin;
            IsThrown = CanThrow;
        }

        internal void Move(Pose pose, bool collisions = true)
        {
            if (IsBroken || !Finite(pose.position) || !Finite(pose.rotation)) return;
            if (!collisions)
            {
                transform.SetPositionAndRotation(pose.position, pose.rotation);
                // Socket placement is an intentional relocation; an old hand pose
                // must never become a later recovery teleport back across the room.
                hasClearPose = false;
                deformationPending = false;
                return;
            }
            // Other ingredients may have moved since FixedUpdate. Queries below use
            // our explicit shape poses and need no per-rotation-step synchronization.
            ResolveOverlap();
            if (OverlapsEnvironment()) return;
            Vector3 startPosition = transform.position;
            Quaternion startRotation = transform.rotation;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Quaternion.Angle(startRotation, pose.rotation) / 7.5f));
            for (int step = 1; step <= steps; step++)
            {
                float fraction = (float)step / steps;
                var intermediate = new Pose(Vector3.Lerp(startPosition, pose.position, fraction),
                    Quaternion.Slerp(startRotation, pose.rotation, fraction));
                if (!MoveStep(intermediate)) break;
            }
            RememberClearPose();
        }

        internal bool CanPlaceAt(Pose pose)
        {
            if (IsBroken || !Finite(pose.position) || !Finite(pose.rotation)) return false;
            Physics.SyncTransforms();
            Quaternion delta = pose.rotation * Quaternion.Inverse(transform.rotation);
            Vector3 pivot = transform.position;
            foreach (Collider own in surfaces)
            {
                Vector3 targetPosition = pose.position + delta * (own.transform.position - pivot);
                Quaternion targetRotation = delta * own.transform.rotation;
                int count;
                if (own is BoxCollider block)
                {
                    Vector3 center = pose.position + delta * (block.transform.TransformPoint(block.center) - pivot);
                    Vector3 half = Vector3.Scale(block.size, Abs(block.transform.lossyScale)) * .5f;
                    count = Physics.OverlapBoxNonAlloc(center, half + Vector3.one * ContactSkin, nearby,
                        targetRotation, ~0, QueryTriggerInteraction.Ignore);
                }
                else
                {
                    CapsuleGeometry((CapsuleCollider)own, out Vector3 first, out Vector3 second, out float radius);
                    first = pose.position + delta * (first - pivot);
                    second = pose.position + delta * (second - pivot);
                    count = Physics.OverlapCapsuleNonAlloc(first, second, radius + ContactSkin, nearby,
                        ~0, QueryTriggerInteraction.Ignore);
                }
                if (count == nearby.Length) return false;
                for (int index = 0; index < count; index++)
                {
                    Collider other = nearby[index];
                    if (Ignore(other)) continue;
                    if (Physics.ComputePenetration(own, targetPosition, targetRotation, other,
                        other.transform.position, other.transform.rotation, out _, out float depth) && depth > ContactTolerance)
                        return false;
                }
            }
            return true;
        }

        internal Pose ArmrestPose(Vector3 position, Quaternion rotation)
        {
            if (Kind != Ingredient.Fondant) return new Pose(position, rotation);
            Quaternion unrotate = Quaternion.Inverse(transform.rotation);
            Vector3 midpoint = (points[0] + points[3]) * .5f;
            Vector3 midpointWorld = transform.TransformPoint(midpoint);
            Vector3 chord = unrotate * (EndWorldPosition(3) - EndWorldPosition(0));
            Vector3 bow = unrotate * (transform.TransformPoint(CabinMesh.PointOnCurve(points, .5f)) - midpointWorld);
            Vector3 x = chord.normalized;
            Vector3 y = Vector3.ProjectOnPlane(bow, x).normalized;
            if (y.sqrMagnitude < .5f) y = Vector3.ProjectOnPlane(Vector3.up, x).normalized;
            if (y.sqrMagnitude < .5f) y = Vector3.ProjectOnPlane(Vector3.forward, x).normalized;
            // Map the actual endpoint chord to X and its bow to +Y before applying
            // the socket rotation (X becomes -Z). The original curve stays intact.
            Quaternion facing = rotation * Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(x, y), y));
            Quaternion delta = facing * unrotate;
            Vector3 midpointOffset = delta * (midpointWorld - transform.position);
            float bottomAtSupports = float.PositiveInfinity;
            float insideEdge = float.PositiveInfinity;
            foreach (Collider own in surfaces)
            {
                CapsuleGeometry((CapsuleCollider)own, out Vector3 first, out Vector3 second, out float radius);
                first = delta * (first - midpointWorld);
                second = delta * (second - midpointWorld);
                insideEdge = Mathf.Min(insideEdge, Mathf.Min(first.x, second.x) - radius);
                for (int support = 0; support < 2; support++)
                {
                    float z = support == 0 ? -.172f : .171f;
                    float lower = z - .0275f - radius;
                    float upper = z + .0275f + radius;
                    float dz = second.z - first.z;
                    float from = 0f;
                    float to = 1f;
                    if (Mathf.Abs(dz) < .000001f)
                    {
                        if (first.z < lower || first.z > upper) continue;
                    }
                    else
                    {
                        float a = (lower - first.z) / dz;
                        float b = (upper - first.z) / dz;
                        from = Mathf.Max(0f, Mathf.Min(a, b));
                        to = Mathf.Min(1f, Mathf.Max(a, b));
                        if (from > to) continue;
                    }
                    // Include the spherical caps: taking the full radius below the
                    // clipped centerline conservatively clears the whole post top.
                    bottomAtSupports = Mathf.Min(bottomAtSupports,
                        Mathf.Min(Mathf.Lerp(first.y, second.y, from), Mathf.Lerp(first.y, second.y, to)) - radius);
                }
            }
            Vector3 anchor = position;
            if (!float.IsInfinity(bottomAtSupports)) anchor.y = .777f + .002f - bottomAtSupports;
            // The back cushion ends 23 mm inside the socket's X center. Keep the
            // whole tube on its outer side, including a thick or asymmetric curve.
            if (!float.IsInfinity(insideEdge)) anchor.x += Mathf.Max(0f, -.023f + .002f - insideEdge);
            return new Pose(anchor - midpointOffset, facing);
        }

        private bool MoveStep(Pose pose)
        {
            var previous = new Pose(transform.position, transform.rotation);
            Vector3 motion = pose.position - transform.position;
            float distance = motion.magnitude;
            if (distance > .0001f)
            {
                float allowed = SweepDistance(motion / distance, distance);
                pose.position = transform.position + motion / distance * allowed;
            }
            transform.position = pose.position;
            float rotationAngle = Quaternion.Angle(previous.rotation, pose.rotation);
            bool blockedRotation = rotationAngle > .01f &&
                !RotationPathClear(previous.rotation, pose.rotation, rotationAngle, 0);
            transform.rotation = blockedRotation ? previous.rotation : pose.rotation;
            if (!TryResolveOverlap())
            {
                transform.SetPositionAndRotation(previous.position, previous.rotation);
                return false;
            }
            return !blockedRotation;
        }

        private bool RotationPathClear(Quaternion from, Quaternion to, float angle, int depth)
        {
            // Endpoint overlaps alone miss a long, thin shape crossing a narrow rod.
            // First prove the whole angular interval clear using conservative casts.
            // Only intervals near obstacles are subdivided; free-space turns remain
            // one check per existing movement step, without allocations.
            if (RotationEnvelopeClear(from, to, angle)) return true;
            if (depth >= 8) return false;
            Quaternion middle = Quaternion.Slerp(from, to, .5f);
            return RotationPathClear(from, middle, angle * .5f, depth + 1) &&
                RotationPathClear(middle, to, angle * .5f, depth + 1);
        }

        private bool RotationEnvelopeClear(Quaternion from, Quaternion to, float angle)
        {
            Quaternion middle = Quaternion.Slerp(from, to, .5f);
            transform.rotation = middle;
            Vector3 pivot = transform.position;
            Quaternion midpointInverse = Quaternion.Inverse(middle);
            Quaternion toStart = from * midpointInverse;
            Quaternion toEnd = to * midpointInverse;
            float halfRadians = angle * Mathf.Deg2Rad * .5f;
            float orientationFactor = 2f * Mathf.Sin(halfRadians * .5f);
            float arcFactor = 1f - Mathf.Cos(halfRadians);
            foreach (var own in surfaces)
            {
                Vector3 center;
                Vector3 half = Vector3.zero;
                Vector3 capsuleHalfAxis = Vector3.zero;
                float radius = 0f;
                float shapeRadius;
                Quaternion orientation = own.transform.rotation;
                var block = own as BoxCollider;
                if (block != null)
                {
                    center = block.transform.TransformPoint(block.center);
                    half = Vector3.Scale(block.size, Abs(block.transform.lossyScale)) * .5f;
                    shapeRadius = half.magnitude;
                }
                else
                {
                    CapsuleGeometry((CapsuleCollider)own, out Vector3 first, out Vector3 second, out radius);
                    center = (first + second) * .5f;
                    capsuleHalfAxis = (second - first) * .5f;
                    // The endpoint spheres are rotationally invariant; only their
                    // centers need the orientation error allowance.
                    shapeRadius = capsuleHalfAxis.magnitude;
                }

                Vector3 offset = center - pivot;
                Vector3 start = pivot + toStart * offset;
                Vector3 end = pivot + toEnd * offset;
                Vector3 motion = end - start;
                float distance = motion.magnitude;
                // Each surface follows an arc. Its center's deviation from the chord
                // is bounded by the sagitta; its orientation's displacement from the
                // midpoint shape is bounded by the chord of its own bounding radius.
                float padding = offset.magnitude * arcFactor + shapeRadius * orientationFactor + .00001f;
                int count;
                if (block != null)
                {
                    half += Vector3.one * padding;
                    count = Physics.OverlapBoxNonAlloc(start, half, nearby, orientation, ~0, QueryTriggerInteraction.Ignore);
                }
                else
                {
                    radius += padding;
                    count = Physics.OverlapCapsuleNonAlloc(start - capsuleHalfAxis, start + capsuleHalfAxis, radius,
                        nearby, ~0, QueryTriggerInteraction.Ignore);
                }
                // Cast APIs do not reliably include shapes overlapping their origin.
                // Explicitly check the envelope at its start before sweeping it.
                if (count == nearby.Length) return false;
                for (int index = 0; index < count; index++)
                    if (!Ignore(nearby[index])) return false;
                if (distance < .000001f) continue;
                if (block != null)
                    count = Physics.BoxCastNonAlloc(start, half, motion / distance, sweepHits, orientation,
                        distance, ~0, QueryTriggerInteraction.Ignore);
                else
                    count = Physics.CapsuleCastNonAlloc(start - capsuleHalfAxis, start + capsuleHalfAxis, radius,
                        motion / distance, sweepHits, distance, ~0, QueryTriggerInteraction.Ignore);
                if (count == sweepHits.Length) return false;
                for (int index = 0; index < count; index++)
                    if (!Ignore(sweepHits[index].collider)) return false;
            }
            return true;
        }

        private float SweepDistance(Vector3 direction, float distance, bool escapingOverlap = false, bool fixedSupportOnly = false)
        {
            float allowed = distance;
            foreach (var own in surfaces)
            {
                int count;
                if (own is BoxCollider block)
                {
                    Vector3 half = Vector3.Scale(block.size, Abs(block.transform.lossyScale)) * .5f;
                    count = Physics.BoxCastNonAlloc(block.transform.TransformPoint(block.center), half, direction,
                        sweepHits, block.transform.rotation, distance + ContactSkin, ~0, QueryTriggerInteraction.Ignore);
                }
                else
                {
                    CapsuleGeometry((CapsuleCollider)own, out Vector3 first, out Vector3 second, out float radius);
                    count = Physics.CapsuleCastNonAlloc(first, second, radius, direction, sweepHits,
                        distance + ContactSkin, ~0, QueryTriggerInteraction.Ignore);
                }
                // A full result buffer is ambiguous; do not move through unreported hits.
                if (count == sweepHits.Length) return 0f;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = sweepHits[i];
                    if (Ignore(hit.collider)) continue;
                    if (fixedSupportOnly && (hit.rigidbody != null || hit.normal.y < .65f)) continue;
                    // A resting block can touch its support within the solver's
                    // tolerance. A sweep starting there can report a zero-distance
                    // hit with the opposite of the cast direction as its normal.
                    // Only discard it when the shapes are already separating.
                    if (!fixedSupportOnly && hit.distance <= .00001f &&
                        LeavesContact(own, hit.collider, direction)) continue;
                    if (escapingOverlap && Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                        hit.collider, hit.collider.transform.position, hit.collider.transform.rotation,
                        out Vector3 escape, out float overlap) && overlap > ContactTolerance && Vector3.Dot(direction, escape) >= -.0001f)
                        continue;
                    if (Vector3.Dot(direction, hit.normal) >= -.0001f) continue;
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - ContactSkin));
                }
            }
            return allowed;
        }

        private static bool LeavesContact(Collider own, Collider other, Vector3 direction)
        {
            if (!(other is BoxCollider || other is SphereCollider || other is CapsuleCollider)) return false;
            Transform source = own.transform;
            Transform obstacle = other.transform;
            // Probe a fraction of a millimetre back along the path so that exact
            // face contact has a measurable separation normal. Require outward
            // motion; a new edge, downward push or thin wall still blocks.
            return Physics.ComputePenetration(own, source.position - direction * ContactTolerance, source.rotation,
                other, obstacle.position, obstacle.rotation, out Vector3 normal, out float depth) &&
                depth <= ContactTolerance * 2.01f && Vector3.Dot(direction, normal) > .0001f;
        }

        internal void ResolveOverlap()
        {
            if (IsBroken) return;
            Physics.SyncTransforms();
            var before = new Pose(transform.position, transform.rotation);
            if (TryResolveOverlap())
            {
                deformationPending = false;
                RememberClearPose();
                return;
            }
            // A material cannot grow through a narrow gap or be successively pushed
            // through the opposite wall. Restore its last shape/pose if no local solve exists.
            transform.SetPositionAndRotation(before.position, before.rotation);
            if (deformationPending)
            {
                RestoreDeformation();
                if (TryResolveOverlap()) { RememberClearPose(); return; }
            }
            if (hasClearPose)
            {
                var failed = new Pose(transform.position, transform.rotation);
                transform.SetPositionAndRotation(clearPose.position, clearPose.rotation);
                if (OverlapsEnvironment()) transform.SetPositionAndRotation(failed.position, failed.rotation);
            }
        }

        private bool TryResolveOverlap()
        {
            Vector3 before = transform.position;
            for (int pass = 0; pass < 8; pass++)
            {
                if (!FindPenetration(out Vector3 direction, out float depth)) return true;
                if (!Finite(depth)) break;
                // Ignore an initial overlap only while moving out of (or along) it.
                // Newly encountered obstacles still stop the recovery sweep, so even
                // a thin nearby wall cannot be skipped by a depenetration correction.
                float travel = SweepDistance(direction, Mathf.Min(depth + ContactSkin, .03f), true);
                if (travel < .00001f) break;
                transform.position += direction * travel;
                if ((transform.position - before).sqrMagnitude > .0144f) break;
            }
            if (!OverlapsEnvironment()) return true;
            transform.position = before;
            return false;
        }

        private bool OverlapsEnvironment() => FindPenetration(out _, out _);

        private bool FindPenetration(out Vector3 direction, out float depth)
        {
            direction = Vector3.zero;
            depth = 0f;
            Bounds total = ShapeBounds(surfaces[0]);
            for (int i = 1; i < surfaces.Length; i++) total.Encapsulate(ShapeBounds(surfaces[i]));
            int count = Physics.OverlapBoxNonAlloc(total.center, total.extents + Vector3.one * ContactSkin,
                nearby, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            if (count == nearby.Length) { depth = float.PositiveInfinity; return true; }
            foreach (var own in surfaces)
            {
                Bounds bounds = ShapeBounds(own);
                bounds.Expand(ContactSkin * 2f);
                for (int i = 0; i < count; i++)
                {
                    Collider other = nearby[i];
                    if (Ignore(other) || !bounds.Intersects(other.bounds)) continue;
                    if (Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                        other, other.transform.position, other.transform.rotation, out Vector3 push, out float amount) && amount > depth)
                    { direction = push; depth = amount; }
                }
            }
            return depth > ContactTolerance;
        }

        private bool Ignore(Collider other) => other == null || other.attachedRigidbody == Body || other is CharacterController;

        private static Bounds ShapeBounds(Collider collider)
        {
            if (collider is BoxCollider block)
            {
                Transform pose = block.transform;
                Vector3 half = Vector3.Scale(block.size, Abs(pose.lossyScale)) * .5f;
                Vector3 extents = Abs(pose.right) * half.x + Abs(pose.up) * half.y + Abs(pose.forward) * half.z;
                return new Bounds(pose.TransformPoint(block.center), extents * 2f);
            }
            CapsuleGeometry((CapsuleCollider)collider, out Vector3 first, out Vector3 second, out float radius);
            return new Bounds((first + second) * .5f, Abs(second - first) + Vector3.one * (2f * radius));
        }

        private static void CapsuleGeometry(CapsuleCollider capsule, out Vector3 first, out Vector3 second, out float radius)
        {
            Transform pose = capsule.transform;
            Vector3 scale = Abs(pose.lossyScale);
            Vector3 axis = capsule.direction == 0 ? pose.right : capsule.direction == 1 ? pose.up : pose.forward;
            float axisScale = capsule.direction == 0 ? scale.x : capsule.direction == 1 ? scale.y : scale.z;
            float crossScale = capsule.direction == 0 ? Mathf.Max(scale.y, scale.z) :
                capsule.direction == 1 ? Mathf.Max(scale.x, scale.z) : Mathf.Max(scale.x, scale.y);
            radius = capsule.radius * crossScale;
            Vector3 half = axis * Mathf.Max(0f, capsule.height * axisScale * .5f - radius);
            Vector3 center = pose.TransformPoint(capsule.center);
            first = center - half;
            second = center + half;
        }

        private void RememberClearPose()
        {
            clearPose = new Pose(transform.position, transform.rotation);
            hasClearPose = true;
        }

        internal void Drop()
        {
            ResolveOverlap();
            Launch(Vector3.zero, Vector3.zero);
            IsThrown = false;
        }


        internal void SetHighlight(bool on)
        {
            if (highlighted == on)
                return;
            highlighted = on;
            RefreshColor();
        }

        internal void Compress(float pressure, Vector3 localPoint, float deltaTime)
        {
            if (Kind != Ingredient.Cake || IsBroken || !Finite(pressure) || !Finite(localPoint) || !Finite(deltaTime) || deltaTime <= 0f) return;
            pressure = Mathf.Clamp01(pressure);
            if (pressure <= Compression) return;
            BeginDeformation();
            Compression = Mathf.MoveTowards(Compression, pressure, 3.1f * deltaTime);
            Vector3 half = size * .5f;
            localPoint = new Vector3(Mathf.Clamp(localPoint.x, -half.x, half.x),
                Mathf.Clamp(localPoint.y, -half.y, half.y), Mathf.Clamp(localPoint.z, -half.z, half.z));
            dentPosition = Vector3.Lerp(dentPosition, localPoint, Mathf.Clamp01(14f * deltaTime));
            RefreshCake();
        }

        private void RefreshCake()
        {
            float thickness = Mathf.Lerp(1f, 0.47f, Compression);
            float width = Mathf.Lerp(1f, 1.25f, Compression);
            var half = size * 0.5f;
            for (int i = 0; i < originalVertices.Length; i++)
            {
                Vector3 point = originalVertices[i];
                float dx = (point.x - dentPosition.x) / half.x;
                float dz = (point.z - dentPosition.z) / half.z;
                float top = Mathf.Max(0f, point.y / half.y);
                float dent = Mathf.Exp(-(dx * dx + dz * dz) * 2.9f) * top * Compression * 0.015f;
                deformedVertices[i] = new Vector3(point.x * width, point.y * thickness - dent, point.z * width);
            }
            mesh.vertices = deformedVertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            box.size = mesh.bounds.size;
            box.center = mesh.bounds.center;
        }

        internal bool SqueezeChocolate(float pressure, float deltaTime)
        {
            if (Kind != Ingredient.Chocolate || IsBroken || !Finite(pressure) || !Finite(deltaTime) || deltaTime <= 0f) return false;
            pressure = Mathf.Clamp01(pressure);
            if (pressure <= CrackAmount) return false;
            CrackAmount = Mathf.MoveTowards(CrackAmount, pressure, 2.25f * deltaTime);
            RefreshCracks();
            return CrackAmount >= 0.91f;
        }

        private void RefreshCracks()
        {
            for (int i = 0; i < cracks.Length; i++)
            {
                float reveal = Mathf.InverseLerp(0.15f + 0.11f * i, 0.52f + 0.09f * i, CrackAmount);
                cracks[i].enabled = reveal > 0f;
                cracks[i].widthMultiplier = .0035f + .0025f * reveal;
            }
        }

        internal void Break()
        {
            if (IsBroken) return;
            if (Socket != null) Socket.Clear(this);
            Settle();
            IsBroken = true;
            Impact = null;
            gameObject.SetActive(false);
        }

        internal int NearestEnd(Vector3 worldPoint)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            return (local - points[0]).sqrMagnitude < (local - points[3]).sqrMagnitude ? 0 : 3;
        }

        internal Vector3 EndWorldPosition(int end) => transform.TransformPoint(points[end]);

        internal void Stretch(float length)
        {
            if (Kind != Ingredient.Fondant || IsBroken || !Finite(length)) return;
            float current = Length;
            float next = Mathf.Clamp(length, FondantMinimum, FondantLimit);
            if (Mathf.Abs(next - current) < 0.002f)
                return;

            BeginDeformation();
            Vector3 center = (points[0] + points[3]) * 0.5f;
            Vector3 axis = (points[3] - points[0]).normalized;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 along = Vector3.Project(points[i] - center, axis);
                points[i] += along * ((next / Mathf.Max(current, 0.001f)) - 1f);
            }
            LimitCurveControls();
            RefreshFondant();
            RefreshColor();
        }

        internal void Thin(float pressure, float deltaTime)
        {
            if (Kind != Ingredient.Fondant || IsBroken || !Finite(pressure) || !Finite(deltaTime) || deltaTime <= 0f) return;
            pressure = Mathf.Clamp01(pressure);
            float target = Mathf.Lerp(1f, .64f, pressure);
            if (target >= fondantThickness) return;
            BeginDeformation();
            fondantThickness = Mathf.MoveTowards(fondantThickness, target, deltaTime * .4f);
            RefreshFondant();
        }

        internal void Bend(int movingEnd, Vector3 localPoint)
        {
            if (Kind != Ingredient.Fondant || IsBroken || (movingEnd != 0 && movingEnd != 3) || !Finite(localPoint)) return;
            int anchoredEnd = 3 - movingEnd;
            int nearControl = movingEnd == 0 ? 1 : 2;
            int farControl = 3 - nearControl;
            Vector3 oldEnd = points[movingEnd];
            Vector3 anchor = points[anchoredEnd];
            float maxLength = Mathf.Clamp(Length * 1.12f, 0.28f, FondantLimit);
            Vector3 desired = anchor + Vector3.ClampMagnitude(localPoint - anchor, maxLength);
            if ((desired - anchor).sqrMagnitude < FondantMinimum * FondantMinimum || (desired - oldEnd).sqrMagnitude < 0.000004f)
                return;

            BeginDeformation();
            points[movingEnd] = desired;
            points[nearControl] = Vector3.Lerp(points[nearControl], oldEnd, 0.18f);
            points[farControl] = Vector3.Lerp(points[farControl], Vector3.Lerp(anchor, oldEnd, 0.36f), 0.04f);
            LimitCurveControls();
            RefreshFondant();
            RefreshColor();
        }

        private void RefreshFondant()
        {
            // Pushing the ends together thickens the material; pulling thins it.
            float radius = fondantThickness * Mathf.Clamp(.037f * Mathf.Sqrt(.30f / Mathf.Max(FondantMinimum, Length)), .021f, .060f);
            CabinMesh.UpdateFondant(mesh, points, radius, fondantBuffer);
            for (int i = 0; i < surfaces.Length; i++)
            {
                var capsule = (CapsuleCollider)surfaces[i];
                float from = (float)i / surfaces.Length;
                float to = (float)(i + 1) / surfaces.Length;
                Vector3 start = CabinMesh.PointOnCurve(points, from);
                Vector3 end = CabinMesh.PointOnCurve(points, to);
                Vector3 segment = end - start;
                // A Bezier interval lies inside its four control points' convex hull.
                // Inflate the chord capsule by that hull's maximum distance to the
                // chord, enclosing the entire curved visual tube, including between rings.
                Vector3 firstControl = start + CabinMesh.TangentOnCurve(points, from) * ((to - from) / 3f);
                Vector3 secondControl = end - CabinMesh.TangentOnCurve(points, to) * ((to - from) / 3f);
                float padding = Mathf.Max(DistanceToSegment(firstControl, start, end), DistanceToSegment(secondControl, start, end));
                float collisionRadius = radius + padding;
                capsule.transform.localPosition = (start + end) * 0.5f;
                capsule.transform.localRotation = segment.sqrMagnitude > .00000001f
                    ? Quaternion.FromToRotation(Vector3.up, segment) : Quaternion.identity;
                capsule.radius = collisionRadius;
                capsule.height = segment.magnitude + 2f * collisionRadius;
            }
        }

        private void LimitCurveControls()
        {
            Vector3 segment = points[3] - points[0];
            float length = segment.magnitude;
            Vector3 axis = segment / Mathf.Max(length, .001f);
            float first = Mathf.Clamp(Vector3.Dot(points[1] - points[0], axis), 0f, length);
            float second = Mathf.Clamp(Vector3.Dot(points[2] - points[0], axis), first, length);
            for (int i = 1; i <= 2; i++)
            {
                Vector3 normal = Vector3.ProjectOnPlane(points[i] - points[0], axis);
                points[i] = points[0] + axis * (i == 1 ? first : second) + Vector3.ClampMagnitude(normal, length * .5f);
            }
        }

        private void BeginDeformation()
        {
            if (deformationPending) return;
            deformationPending = true;
            previousCompression = Compression;
            previousThickness = fondantThickness;
            previousDent = dentPosition;
            beforeDeformation = new Pose(transform.position, transform.rotation);
            for (int i = 0; i < points.Length; i++) previousPoints[i] = points[i];
        }

        private void RestoreDeformation()
        {
            deformationPending = false;
            Compression = previousCompression;
            fondantThickness = previousThickness;
            dentPosition = previousDent;
            for (int i = 0; i < points.Length; i++) points[i] = previousPoints[i];
            transform.SetPositionAndRotation(beforeDeformation.position, beforeDeformation.rotation);
            if (Kind == Ingredient.Fondant) RefreshFondant();
            else if (Kind == Ingredient.Cake) RefreshCake();
            RefreshColor();
        }

        private static float DistanceToSegment(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector3 segment = end - start;
            float t = segment.sqrMagnitude > .00000001f ? Mathf.Clamp01(Vector3.Dot(point - start, segment) / segment.sqrMagnitude) : 0f;
            return Vector3.Distance(point, start + segment * t);
        }

        private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        private static float SafeDimension(float value) => Finite(value) ? Mathf.Max(.005f, value) : .005f;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static bool Finite(Quaternion value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w) &&
            value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w > .0001f;

        private void RefreshColor()
        {
            Color glow = highlighted ? new Color(0.23f, 0.13f, 0.045f) : Color.black;
            if (Kind == Ingredient.Fondant)
                glow += new Color(0.24f, 0.09f, 0.045f) * Mathf.InverseLerp(0.68f, FondantLimit, Length);
            appearance.SetColor(GlowColor, glow);
            Surface.SetPropertyBlock(appearance);
        }

        private void CreateCracks(Material material)
        {
            var paths = new[]
            {
                new[] { new Vector2(-.12f, -.09f), new Vector2(-.06f, -.035f), new Vector2(.012f, -.047f), new Vector2(.065f,.008f), new Vector2(.137f,.039f) },
                new[] { new Vector2(.012f,-.047f), new Vector2(.018f,.012f), new Vector2(-.035f,.049f), new Vector2(-.025f,.108f) },
                new[] { new Vector2(.065f,.008f), new Vector2(.10f,-.026f), new Vector2(.087f,-.091f) },
                new[] { new Vector2(-.06f,-.035f), new Vector2(-.089f,.022f), new Vector2(-.132f,.057f) }
            };
            cracks = new LineRenderer[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                var line = new GameObject("Crack").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.useWorldSpace = false;
                line.alignment = LineAlignment.TransformZ;
                line.transform.localPosition = Vector3.up * (size.y * .5f + .004f);
                line.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = material;
                line.positionCount = paths[i].Length;
                for (int j = 0; j < paths[i].Length; j++)
                    line.SetPosition(j, new Vector3(paths[i][j].x, -paths[i][j].y, 0));
                line.enabled = false;
                cracks[i] = line;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (IsBroken || speed < .35f || collision.contactCount == 0) return;
            Impact?.Invoke(Kind, collision.GetContact(0).point, speed);
        }

        private void OnDestroy()
        {
            if (mesh != null)
                Destroy(mesh);
        }
    }
}
