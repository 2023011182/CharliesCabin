using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharliesCabin
{
    // Controller-driven Unity XR Hands sample mesh. Contact proxies are triggers:
    // they constrain the display, never add impulses to held or falling materials.
    internal sealed class CabinHand
    {
        private const float Skin = .002f;
        private const float ContactTolerance = .0004f;
        private readonly Transform root;
        private readonly Transform[,] joints = new Transform[5, 3];
        private readonly Quaternion[,] resting = new Quaternion[5, 3];
        private readonly Vector3[,] bendAxes = new Vector3[5, 3];
        private readonly float[] curls = new float[5];
        private readonly List<BoxCollider> parts = new List<BoxCollider>(17);
        private readonly Collider[] obstacles = new Collider[128];
        private readonly Bounds[] obstacleBounds = new Bounds[128];
        private readonly Vector3[] obstaclePositions = new Vector3[128];
        private readonly Quaternion[] obstacleRotations = new Quaternion[128];
        private readonly RaycastHit[] hits = new RaycastHit[128];
        private readonly SkinnedMeshRenderer skin;
        private readonly Pose[] safeHistory = new Pose[24];
        private readonly float[,] safeCurls = new float[24, 5];
        private readonly float[] recoveryCurls = new float[5];
        private int historyCount;
        private int historyHead;
        private bool initialized;
        private bool trackingInterrupted;
        private Vector3? withdrawalCorner;
        private Vector3? withdrawalEnd;
        private float blockedTime;
        private float queryRadius = .24f;
        private int curlRevision;
        private int cachedCurlRevision;
        private bool contactCached;
        private Vector3 cachedPosition;
        private Quaternion cachedRotation;
        private Vector3 cachedScale;
        private Vector3 cachedDirection;
        private float cachedDepth;

        internal Vector3 Position => root.position;
        internal bool Visible => root.gameObject.activeSelf;
        internal bool HasSkinnedModel => skin != null;
        internal float ContactRadius => queryRadius;
        internal Bounds VisualBounds => skin != null ? skin.bounds : new Bounds(root.position, Vector3.zero);
        internal IReadOnlyList<BoxCollider> ContactParts => parts;

        internal CabinHand(Transform parent, int side, Material material)
        {
            root = new GameObject(side == 0 ? "左手" : "右手").transform;
            root.SetParent(parent, false);
            GameObject asset = Resources.Load<GameObject>(side == 0 ? "CabinHands/LeftHand" : "CabinHands/RightHand");
            if (asset == null) throw new MissingReferenceException("Missing official hand model in Resources/CabinHands.");
            var model = UnityEngine.Object.Instantiate(asset, root, false);
            model.name = "连续蒙皮手模型";
            foreach (var animator in model.GetComponentsInChildren<Animator>()) animator.enabled = false;
            foreach (var collider in model.GetComponentsInChildren<Collider>()) collider.enabled = false;
            skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin == null) throw new MissingReferenceException("The hand resource has no skinned mesh.");
            skin.sharedMaterial = material;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            skin.receiveShadows = false;
            skin.updateWhenOffscreen = true;

            Transform[] skeleton = model.GetComponentsInChildren<Transform>(true);
            Transform wrist = Find(skeleton, "Wrist");
            Transform middle = Find(skeleton, "MiddleProximal");
            Transform index = Find(skeleton, "IndexProximal");
            Transform little = Find(skeleton, "LittleProximal");
            Vector3 wristLocal = model.transform.InverseTransformPoint(wrist.position);
            Vector3 forward = model.transform.InverseTransformPoint(middle.position) - wristLocal;
            Vector3 across = model.transform.InverseTransformPoint(index.position) - model.transform.InverseTransformPoint(little.position);
            Vector3 right = side == 0 ? across : -across;
            Vector3 up = Vector3.Cross(forward, right).normalized;
            float scale = .085f / forward.magnitude;
            model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward.normalized, up));
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = Vector3.back * .065f - model.transform.localRotation * (wristLocal * scale);

            Proxy(root, new Vector3(0, -.004f, -.022f), Quaternion.identity, new Vector3(.088f, .040f, .090f));
            Proxy(root, new Vector3(0, 0, -.075f), Quaternion.identity, new Vector3(.061f, .043f, .037f));
            string[] names = { "Index", "Middle", "Ring", "Little", "Thumb" };
            for (int finger = 0; finger < 5; finger++)
            {
                string[] suffix = finger == 4
                    ? new[] { "Metacarpal", "Proximal", "Distal", "Tip" }
                    : new[] { "Proximal", "Intermediate", "Distal", "Tip" };
                for (int bone = 0; bone < 3; bone++)
                {
                    Transform joint = Find(skeleton, names[finger] + suffix[bone]);
                    Transform next = Find(skeleton, names[finger] + suffix[bone + 1]);
                    joints[finger, bone] = joint;
                    resting[finger, bone] = joint.localRotation;
                    Vector3 axis = root.right;
                    if (finger == 4)
                    {
                        Vector3 towardPalm = root.TransformPoint(new Vector3(0, -.025f, -.005f)) - joint.position;
                        axis = Vector3.Cross(next.position - joint.position, towardPalm).normalized;
                    }
                    bendAxes[finger, bone] = joint.InverseTransformDirection(axis).normalized;
                    Vector3 localEnd = joint.InverseTransformPoint(next.position);
                    Vector3 inverseScale = joint.lossyScale;
                    float radius = finger == 4 ? .0125f : .0105f;
                    Vector3 size = new Vector3(2 * radius / Mathf.Abs(inverseScale.x),
                        2 * radius / Mathf.Abs(inverseScale.y), localEnd.magnitude + .005f / Mathf.Abs(inverseScale.z));
                    Proxy(joint, localEnd * .5f, Quaternion.LookRotation(localEnd.normalized, Vector3.up), size);
                }
            }
            FitSkinEnvelope();
            root.gameObject.SetActive(false);
        }

        internal void ResetPose()
        {
            initialized = false;
            trackingInterrupted = false;
            withdrawalEnd = null;
            historyCount = 0;
            historyHead = 0;
            blockedTime = 0;
            contactCached = false;
            for (int finger = 0; finger < 5; finger++) SetCurl(finger, 0);
            root.gameObject.SetActive(false);
        }

        internal CabinGrip Constrained(CabinGrip sample)
        {
            if (!Visible || !sample.Valid) return default;
            return new CabinGrip(root.position + root.rotation * new Vector3(0, 0, .025f), root.rotation,
                sample.Direction.sqrMagnitude > .1f ? root.rotation * Vector3.forward : Vector3.zero,
                sample.Strength, sample.Bend, sample.IsController, sample.Pressure);
        }

        // Call once after moving materials. Physical obstacles, including the item
        // in this hand, remain in the sweep even while recovering tracking.
        internal void Update(CabinGrip sample, bool visible, Vector3? safeOrigin = null, CabinMaterial held = null,
            bool physicsSynchronized = false, float frameTime = -1f)
        {
            root.gameObject.SetActive(visible && sample.Valid);
            if (!visible || !sample.Valid)
            {
                trackingInterrupted = true;
                withdrawalEnd = null;
                blockedTime = 0f;
                return;
            }
            float dt = Mathf.Clamp(frameTime < 0f ? Time.unscaledDeltaTime : frameTime, .001f, .05f);
            Vector3 target = sample.Position - sample.Rotation * new Vector3(0, 0, .025f);
            if (trackingInterrupted && initialized && safeOrigin.HasValue &&
                (target - root.position).sqrMagnitude > .25f * .25f)
            {
                // Old history can belong to the opposite side of a counter. Start
                // at the player and sweep outwards, never seed at the endpoint.
                initialized = false;
                historyCount = historyHead = 0;
                for (int finger = 0; finger < 5; finger++) SetCurl(finger, 0f);
            }
            trackingInterrupted = false;
            if (!initialized)
            {
                root.SetPositionAndRotation(safeOrigin ?? target, sample.Rotation);
                initialized = true;
            }
            // A caller solving both hands consecutively may synchronize once before
            // the pair. Standalone callers and tests retain the safe default.
            if (!physicsSynchronized) Physics.SyncTransforms();
            contactCached = false; // Never reuse contact results across world updates.
            if (!ResolveOverlap())
            {
                if (!RecoverSafePose(target, sample.Rotation, safeOrigin))
                {
                    root.gameObject.SetActive(false);
                    return;
                }
            }

            Vector3 before = root.position;
            // Move clear of contact before opening fingers or rotating. This allows
            // a closed hand at a table edge to withdraw instead of being latched there.
            FollowTarget(target, dt, held == null);
            Quaternion desired = Quaternion.RotateTowards(root.rotation, sample.Rotation, 45f);
            Quaternion start = root.rotation;
            int rotations = Mathf.CeilToInt(Quaternion.Angle(start, desired) / 5f);
            for (int step = 1; step <= rotations; step++)
            {
                Quaternion previous = root.rotation;
                root.rotation = Quaternion.Slerp(start, desired, (float)step / rotations);
                if (Contact(out _, out _)) { root.rotation = previous; break; }
            }

            for (int finger = 0; finger < 5; finger++)
            {
                float requested = Mathf.Clamp01(finger == 0 ? Mathf.Max(sample.Strength * .45f, sample.Pressure) : sample.Strength);
                // Deliberate temporal smoothing avoids repeated large geometry changes
                // and limits work even when a button changes from 0 to 1 in one frame.
                float goal = Mathf.MoveTowards(curls[finger], requested, 8f * dt);
                for (int step = 0; step < 4 && Mathf.Abs(curls[finger] - goal) > .0001f; step++)
                {
                    float previous = curls[finger];
                    SetCurl(finger, Mathf.MoveTowards(previous, goal, .08f));
                    if (Contact(out _, out _, 2 + finger * 3, 3))
                    {
                        SetCurl(finger, previous);
                        break;
                    }
                }
            }

            bool clear = !Contact(out _, out _);
            float remaining = Vector3.Distance(root.position, target);
            bool noProgress = !withdrawalEnd.HasValue && remaining > .075f &&
                Vector3.Distance(before, target) - remaining < .002f;
            blockedTime = noProgress ? blockedTime + dt : 0;
            // Retry even if the real hand has already stopped moving. Only detach
            // hooked fingers for a free endpoint, never to press into a solid.
            if (clear && blockedTime >= .12f)
            {
                blockedTime = 0;
                TryRelaxForWithdrawal(target, safeOrigin, held == null);
                clear = !Contact(out _, out _);
            }
            if (clear)
            {
                RememberSafePose();
            }
            else
            {
                root.gameObject.SetActive(false);
            }
        }

        private void FollowTarget(Vector3 target, float dt, bool free)
        {
            // Only a verified detour is speed-limited. Normal free motion and a
            // deliberate change of direction keep their immediate response.
            if (!free || !withdrawalEnd.HasValue || (target - withdrawalEnd.Value).sqrMagnitude > .06f * .06f)
            {
                withdrawalEnd = null;
                Slide(target - root.position);
                return;
            }
            Vector3 next = withdrawalCorner ?? target;
            Vector3 before = root.position;
            Slide(Vector3.ClampMagnitude(next - before, Mathf.Min(.045f, 2.2f * dt)));
            if ((next - root.position).sqrMagnitude <= .000025f)
            {
                if (withdrawalCorner.HasValue) withdrawalCorner = null;
                else withdrawalEnd = null;
            }
            else if ((root.position - before).sqrMagnitude < .000001f) withdrawalEnd = null;
        }

        private void Slide(Vector3 motion)
        {
            for (int pass = 0; pass < 3 && motion.sqrMagnitude > .00000004f; pass++)
            {
                float distance = motion.magnitude;
                Vector3 direction = motion / distance;
                float allowed = distance;
                Vector3 normal = Vector3.zero;
                foreach (var part in parts)
                {
                    Vector3 half = HalfSize(part);
                    int count = Physics.BoxCastNonAlloc(part.transform.position, half, direction, hits,
                        part.transform.rotation, distance + Skin, ~0, QueryTriggerInteraction.Ignore);
                    if (count == hits.Length) return;
                    for (int i = 0; i < count; i++)
                    {
                        RaycastHit hit = hits[i];
                        if (Ignore(hit.collider) || Vector3.Dot(direction, hit.normal) >= -.0001f) continue;
                        float travel = Mathf.Max(0, hit.distance - Skin);
                        if (travel < allowed) { allowed = travel; normal = hit.normal; }
                    }
                }
                Vector3 previous = root.position;
                root.position += direction * allowed;
                if (Contact(out _, out _)) { root.position = previous; return; }
                if (allowed >= distance) return;
                motion = Vector3.ProjectOnPlane(direction * (distance - allowed), normal);
            }
        }

        private bool Ignore(Collider obstacle)
        {
            return obstacle == null || obstacle is CharacterController || obstacle.transform.IsChildOf(root);
        }

        private bool Contact(out Vector3 direction, out float depth, int first = 0, int length = 17)
        {
            bool fullHand = first == 0 && length == parts.Count;
            Vector3 handPosition = root.position;
            Quaternion handRotation = root.rotation;
            Vector3 handScale = root.lossyScale;
            if (fullHand && contactCached && cachedCurlRevision == curlRevision &&
                cachedPosition.Equals(handPosition) && cachedRotation.Equals(handRotation) && cachedScale.Equals(handScale))
            {
                direction = cachedDirection;
                depth = cachedDepth;
                return depth > ContactTolerance;
            }
            direction = Vector3.zero;
            depth = 0;
            // One broadphase query for the whole hand; cheap AABB tests reject all
            // unrelated pairs before asking PhysX for an exact penetration vector.
            int count = Physics.OverlapSphereNonAlloc(handPosition, queryRadius, obstacles, ~0, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length)
            {
                depth = float.PositiveInfinity;
                return true;
            }
            int candidates = 0;
            for (int index = 0; index < count; index++)
            {
                Collider obstacle = obstacles[index];
                if (Ignore(obstacle)) continue;
                Transform obstaclePose = obstacle.transform;
                obstacles[candidates] = obstacle;
                obstacleBounds[candidates] = obstacle.bounds;
                obstaclePositions[candidates] = obstaclePose.position;
                obstacleRotations[candidates] = obstaclePose.rotation;
                candidates++;
            }
            for (int index = first; candidates > 0 && index < first + length; index++)
            {
                BoxCollider part = parts[index];
                Vector3 half = HalfSize(part);
                Transform pose = part.transform;
                Vector3 partPosition = pose.position;
                Quaternion partRotation = pose.rotation;
                Vector3 extents = Abs(partRotation * Vector3.right) * half.x + Abs(partRotation * Vector3.up) * half.y +
                    Abs(partRotation * Vector3.forward) * half.z;
                Bounds bounds = new Bounds(partPosition, extents * 2 + Vector3.one * .001f);
                for (int i = 0; i < candidates; i++)
                {
                    Collider obstacle = obstacles[i];
                    if (!bounds.Intersects(obstacleBounds[i])) continue;
                    if (Physics.ComputePenetration(part, partPosition, partRotation, obstacle,
                        obstaclePositions[i], obstacleRotations[i], out Vector3 push, out float amount) && amount > depth)
                    { depth = amount; direction = push; }
                }
            }
            if (fullHand)
            {
                cachedPosition = handPosition;
                cachedRotation = handRotation;
                cachedScale = handScale;
                cachedCurlRevision = curlRevision;
                cachedDirection = direction;
                cachedDepth = depth;
                contactCached = true;
            }
            return depth > ContactTolerance;
        }

        private bool ResolveOverlap()
        {
            Vector3 before = root.position;
            float previousDepth = float.PositiveInfinity;
            for (int pass = 0; pass < 8; pass++)
            {
                if (!Contact(out Vector3 direction, out float depth)) return true;
                if (float.IsInfinity(depth)) break;
                // Deep incoming objects may overlap several bones. Move in small
                // increments so a solve cannot eject a hand through a nearby wall.
                Vector3 delta = direction * Mathf.Min(depth + Skin, .025f);
                if (!CanDepenetrate(delta))
                {
                    root.position = before;
                    return false;
                }
                root.position += delta;
                if ((root.position - before).sqrMagnitude > .04f || (pass >= 4 && depth > previousDepth + .01f)) break;
                previousDepth = depth;
            }
            if (!Contact(out _, out _)) return true;
            root.position = before;
            return false;
        }

        private bool CanDepenetrate(Vector3 motion)
        {
            float distance = motion.magnitude;
            if (distance < .000001f) return true;
            Vector3 direction = motion / distance;
            foreach (BoxCollider part in parts)
            {
                Transform pose = part.transform;
                Vector3 position = pose.position;
                Quaternion rotation = pose.rotation;
                int count = Physics.BoxCastNonAlloc(position, HalfSize(part), direction, hits, rotation,
                    distance + Skin, ~0, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) return false;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = hits[i];
                    if (Ignore(hit.collider) || Vector3.Dot(direction, hit.normal) >= -.0001f || hit.distance - Skin >= distance)
                        continue;
                    Transform obstacle = hit.collider.transform;
                    // Exit objects already intersecting this bone. Any new obstacle
                    // must block the correction, even when another object pushes hard.
                    if (!Physics.ComputePenetration(part, position, rotation, hit.collider,
                        obstacle.position, obstacle.rotation, out _, out float amount) || amount <= ContactTolerance)
                        return false;
                }
            }
            return true;
        }

        private bool RecoverSafePose(Vector3 target, Quaternion rotation, Vector3? origin)
        {
            Vector3 previousPosition = root.position;
            Quaternion previousRotation = root.rotation;
            for (int finger = 0; finger < 5; finger++) recoveryCurls[finger] = curls[finger];
            for (int step = 0; step < historyCount; step++)
            {
                int index = (historyHead - 1 - step + safeHistory.Length) % safeHistory.Length;
                Pose safe = safeHistory[index];
                if ((safe.position - previousPosition).sqrMagnitude > .04f) continue;
                root.SetPositionAndRotation(safe.position, safe.rotation);
                for (int finger = 0; finger < 5; finger++) SetCurl(finger, safeCurls[index, finger]);
                if (!Contact(out _, out _)) return true;
            }
            // A tracking restart, recenter, or an enclosing moving object can invalidate
            // every previous pose. Re-seed from the player's side and sweep outward.
            if (origin.HasValue)
            {
                root.SetPositionAndRotation(origin.Value, rotation);
                for (int finger = 0; finger < 5; finger++) SetCurl(finger, 0);
                if (ResolveOverlap())
                {
                    Slide(target - root.position);
                    return !Contact(out _, out _);
                }
            }
            root.SetPositionAndRotation(previousPosition, previousRotation);
            for (int finger = 0; finger < 5; finger++) SetCurl(finger, recoveryCurls[finger]);
            return false;
        }

        private void TryRelaxForWithdrawal(Vector3 target, Vector3? origin, bool free)
        {
            Vector3 start = root.position;
            root.position = target;
            bool reachable = !Contact(out _, out _);
            root.position = start;
            if (!reachable) return;
            // When the fingers have hooked an edge, progressively uncurl only when
            // the new finger poses remain clear, then retry the continuous sweep.
            for (int finger = 0; finger < 5; finger++)
            {
                float previous = curls[finger];
                recoveryCurls[finger] = previous;
                SetCurl(finger, Mathf.MoveTowards(previous, 0, .12f));
                if (Contact(out _, out _, 2 + finger * 3, 3)) SetCurl(finger, previous);
            }
            Slide(target - root.position);
            if ((root.position - start).sqrMagnitude < .000025f)
            {
                root.position = start;
                // A retry against a solid wall must not cause visible finger pulses.
                for (int finger = 0; finger < 5; finger++) SetCurl(finger, recoveryCurls[finger]);
            }
            if (!free || !origin.HasValue || (target - root.position).sqrMagnitude < .0064f) return;

            // A straight withdrawal can snag under a lip. Check both legs of a
            // short retreat; keep it only if it actually clears a path to the hand.
            Vector3 retreat = Vector3.ProjectOnPlane(origin.Value - root.position, Vector3.up);
            if (!TryClearEdge(target, Vector3.ClampMagnitude(retreat, .16f)))
                TryClearEdge(target, Vector3.up * .14f);
        }

        private bool TryClearEdge(Vector3 target, Vector3 retreat)
        {
            Vector3 start = root.position;
            Slide(retreat);
            Vector3 corner = root.position;
            if ((corner - start).sqrMagnitude > .0001f)
            {
                Slide(target - corner);
                if ((target - root.position).sqrMagnitude < .0004f)
                {
                    // Test only. Traverse the route smoothly with fresh casts.
                    root.position = start;
                    withdrawalCorner = corner;
                    withdrawalEnd = target;
                    return true;
                }
            }
            root.position = start;
            return false;
        }

        private void RememberSafePose()
        {
            if (historyCount > 0)
            {
                int previousIndex = (historyHead - 1 + safeHistory.Length) % safeHistory.Length;
                Pose previous = safeHistory[previousIndex];
                bool changedFingers = false;
                for (int finger = 0; finger < 5; finger++)
                    changedFingers |= Mathf.Abs(safeCurls[previousIndex, finger] - curls[finger]) > .04f;
                if (!changedFingers && (previous.position - root.position).sqrMagnitude < .000025f &&
                    Quaternion.Angle(previous.rotation, root.rotation) < 3f) return;
            }
            safeHistory[historyHead] = new Pose(root.position, root.rotation);
            for (int finger = 0; finger < 5; finger++) safeCurls[historyHead, finger] = curls[finger];
            historyHead = (historyHead + 1) % safeHistory.Length;
            historyCount = Mathf.Min(historyCount + 1, safeHistory.Length);
        }

        private void SetCurl(int finger, float value)
        {
            if (curls[finger].Equals(value)) return;
            curls[finger] = value;
            curlRevision++;
            for (int bone = 0; bone < 3; bone++)
            {
                float angle = finger == 4 ? (bone == 0 ? 18f : 32f) : (bone == 0 ? 55f : bone == 1 ? 50f : 25f);
                joints[finger, bone].localRotation = resting[finger, bone] * Quaternion.AngleAxis(angle * value, bendAxes[finger, bone]);
            }
        }

        private void Proxy(Transform parent, Vector3 position, Quaternion rotation, Vector3 size)
        {
            var obj = new GameObject("手部接触边界");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localRotation = rotation;
            BoxCollider proxy = obj.AddComponent<BoxCollider>();
            proxy.size = size;
            proxy.isTrigger = true;
            parts.Add(proxy);
        }

        private void FitSkinEnvelope()
        {
            // Establish collision ownership once in the neutral pose, then enclose
            // each skin vertex over its finger's animation range. This includes the
            // wrist cuff and skin between knuckles, rather than assuming bone radius.
            var baked = new Mesh { name = "Hand contact envelope setup" };
            skin.BakeMesh(baked);
            var vertices = new List<Vector3>(skin.sharedMesh.vertexCount);
            baked.GetVertices(vertices);
            var owners = new int[vertices.Count];
            var envelopes = new Bounds[parts.Count];
            Bounds visualEnvelope = new Bounds(vertices[0], Vector3.zero);
            for (int part = 0; part < parts.Count; part++) envelopes[part] = new Bounds(Vector3.zero, parts[part].size);
            for (int vertex = 0; vertex < vertices.Count; vertex++)
            {
                Vector3 world = skin.transform.TransformPoint(vertices[vertex]);
                float best = float.PositiveInfinity;
                for (int part = 0; part < parts.Count; part++)
                {
                    Vector3 local = parts[part].transform.InverseTransformPoint(world);
                    Vector3 closest = envelopes[part].ClosestPoint(local);
                    float distance = Vector3.Scale(local - closest, Abs(parts[part].transform.lossyScale)).sqrMagnitude;
                    if (distance < best) { best = distance; owners[vertex] = part; }
                }
            }
            for (int pose = 0; pose < 15; pose++)
            {
                for (int finger = 0; finger < 5; finger++)
                    SetCurl(finger, pose < 5 ? pose * .25f : pose < 10 ? (finger == pose - 5 ? 1f : 0f) : (finger == pose - 10 ? 0f : 1f));
                skin.BakeMesh(baked);
                baked.GetVertices(vertices);
                for (int vertex = 0; vertex < vertices.Count; vertex++)
                {
                    int owner = owners[vertex];
                    visualEnvelope.Encapsulate(vertices[vertex]);
                    Vector3 world = skin.transform.TransformPoint(vertices[vertex]);
                    envelopes[owner].Encapsulate(parts[owner].transform.InverseTransformPoint(world));
                }
            }
            for (int finger = 0; finger < 5; finger++) SetCurl(finger, 0);
            for (int part = 0; part < parts.Count; part++)
            {
                Transform proxy = parts[part].transform;
                Bounds envelope = envelopes[part];
                Vector3 scale = Abs(proxy.lossyScale);
                Vector3 margin = new Vector3(Skin * 2 / scale.x, Skin * 2 / scale.y, Skin * 2 / scale.z);
                proxy.localPosition += proxy.localRotation * envelope.center;
                parts[part].size = envelope.size + margin;
            }
            for (int pose = 0; pose < 5; pose++)
            {
                for (int finger = 0; finger < 5; finger++) SetCurl(finger, pose * .25f);
                foreach (BoxCollider part in parts)
                    queryRadius = Mathf.Max(queryRadius, Vector3.Distance(root.position, part.transform.position) + HalfSize(part).magnitude + .01f);
            }
            for (int finger = 0; finger < 5; finger++) SetCurl(finger, 0);
            Vector3 visualScale = Abs(skin.transform.lossyScale);
            visualEnvelope.Expand(new Vector3(Skin * 2 / visualScale.x, Skin * 2 / visualScale.y, Skin * 2 / visualScale.z));
            skin.localBounds = visualEnvelope;
            // The sampled envelope already covers all grip/trigger poses. Do not
            // force skinning of hands outside the view merely to rebuild their bounds.
            skin.updateWhenOffscreen = false;
            UnityEngine.Object.Destroy(baked);
        }

        private static Transform Find(Transform[] skeleton, string suffix)
        {
            foreach (Transform joint in skeleton)
                if (joint.name.EndsWith(suffix, StringComparison.Ordinal)) return joint;
            throw new MissingReferenceException("Hand joint missing: " + suffix);
        }

        private static Vector3 HalfSize(BoxCollider part) => Vector3.Scale(part.size, Abs(part.transform.lossyScale)) * .5f;
        private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }
}
