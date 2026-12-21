#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;

namespace CharliesCabin
{
    internal static class CabinHandAuditChecks
    {
        private const string ControlSample = "Cabin.IdleHandCalibration";
        private const string IdleSample = "Cabin.IdleHand128";

        // Editor Mono can expose a thread allocation counter that always returns
        // zero. Only enable frame capture for a scheduled batch verification.
        internal static IEnumerator RunProfiled()
        {
            bool enabled = ProfilerDriver.enabled;
            bool editor = ProfilerDriver.profileEditor;
            try
            {
                ProfilerDriver.profileEditor = false;
                ProfilerDriver.enabled = true;
                yield return null;
                yield return null;
                int firstFrame = Mathf.Max(0, ProfilerDriver.lastFrameIndex);
                Run(true);
                // The profiler publishes frames asynchronously. Read only completed
                // frames and require a known allocation before accepting zero.
                for (int attempt = 0; attempt < 120; attempt++)
                {
                    yield return null;
                    int last = ProfilerDriver.lastFrameIndex;
                    for (; firstFrame <= last; firstFrame++)
                    {
                        using (var frame = ProfilerDriver.GetRawFrameDataView(firstFrame, 0))
                        {
                            if (!frame.valid) continue;
                            int control = frame.GetMarkerId(ControlSample);
                            int idle = frame.GetMarkerId(IdleSample);
                            int allocation = frame.GetMarkerId("GC.Alloc");
                            // Custom sample IDs can be negative. Only -1 means missing.
                            if (control == -1 || idle == -1 || allocation == -1) continue;
                            long calibration = -1, allocated = -1;
                            for (int i = 0; i < frame.sampleCount; i++)
                            {
                                int id = frame.GetSampleMarkerId(i);
                                if (id != control && id != idle) continue;
                                long bytes = 0;
                                int end = i + frame.GetSampleChildrenCountRecursive(i);
                                for (int child = i + 1; child <= end; child++)
                                {
                                    if (frame.GetSampleMarkerId(child) != allocation) continue;
                                    if (frame.GetSampleMetadataCount(child) < 1) { bytes = -1; break; }
                                    bytes += frame.GetSampleMetadataAsLong(child, 0);
                                }
                                if (id == control) calibration = bytes;
                                else allocated = bytes;
                            }
                            if (calibration < 8192 || allocated < 0) continue;
                            Require(allocated <= 1024, "Idle hand solver allocated " + allocated + " bytes in 128 warmed updates.");
                            Debug.Log($"[Cabin Verify] PASS calibrated GC.Alloc, control {calibration} bytes, 128 idle hand updates {allocated} bytes.");
                            yield break;
                        }
                    }
                }
                Debug.Log("[Cabin Verify] SKIP hand allocation metric: no calibrated main thread samples.");
            }
            finally
            {
                ProfilerDriver.enabled = enabled;
                ProfilerDriver.profileEditor = editor;
            }
        }

        internal static void Run(bool profile = false)
        {
            var fixture = new GameObject("Hand solver audit fixture");
            var material = new Material(Shader.Find("Standard"));
            var center = new Vector3(60, 5, 0);
            var hand = new CabinHand(fixture.transform, 0, material);
            Vector3 safeOrigin = center + Vector3.left * 1.2f;
            var sample = new CabinGrip(center + Vector3.right * .6f, Quaternion.identity, Vector3.forward, 0);
            var wall = Box(fixture.transform, center, new Vector3(.01f, 3f, 3f));
            hand.Update(new CabinGrip(center + Vector3.left * .4f, Quaternion.identity, Vector3.forward, 0), true, safeOrigin);
            hand.Update(sample, true, safeOrigin);
            Require(hand.Visible && hand.Position.x < wall.bounds.min.x, "Hand did not begin on the player's wall side.");

            // A prop closes the space between itself and a thin wall. It does not
            // overlap the wall, but it now overlaps the hand on the player's side.
            // Resolving only the deepest penetration used to eject the hand through
            // the wall. Correction sweeps must instead choose a safe recovery pose.
            var prop = Box(fixture.transform,
                new Vector3(wall.bounds.min.x - .005f - .18f, center.y, center.z), new Vector3(.36f, .9f, .9f));
            Physics.SyncTransforms();
            for (int frame = 0; frame < 12; frame++) hand.Update(sample, true, safeOrigin);
            Require(hand.Visible && hand.Position.x < wall.bounds.min.x,
                "Depenetration pushed a hand through the thin wall to escape an incoming prop.");
            RequireClear(hand, wall);
            RequireClear(hand, prop);
            prop.enabled = false;
            hand.Update(new CabinGrip(center + Vector3.left * .7f, Quaternion.identity, Vector3.forward, 0), true, safeOrigin);
            Require(hand.Visible && hand.Position.x < center.x - .6f, "Hand could not withdraw after the squeezing prop was removed.");

            // Full-pose caching is restricted to a single Update. A new collider at
            // exactly the same tracker target must still be noticed on the next call.
            wall.enabled = false;
            var stationary = new CabinGrip(center + Vector3.left * .7f, Quaternion.identity, Vector3.forward, .3f);
            for (int frame = 0; frame < 12; frame++) hand.Update(stationary, true, safeOrigin);
            prop.transform.position = hand.Position;
            prop.transform.localScale = Vector3.one * .16f;
            prop.enabled = true;
            hand.Update(stationary, true, safeOrigin);
            Require(hand.Visible, "Stationary-tracker recovery unexpectedly hid the hand.");
            RequireClear(hand, prop);
            prop.enabled = false;
            VerifyVisualBounds(hand);
            VerifyIdleAllocation(hand, stationary, safeOrigin, profile);
            fixture.SetActive(false);
            UnityEngine.Object.Destroy(fixture);
            UnityEngine.Object.Destroy(material);
            Debug.Log("[Cabin Verify] PASS hand correction cannot cross a thin wall, contact cache refreshes for incoming props, and skin bounds cover poses. Allocation result is reported separately when the runtime counter is valid.");
        }

        private static BoxCollider Box(Transform parent, Vector3 position, Vector3 scale)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.transform.SetParent(parent, false);
            obj.transform.position = position;
            obj.transform.localScale = scale;
            Physics.SyncTransforms();
            return obj.GetComponent<BoxCollider>();
        }

        private static void RequireClear(CabinHand hand, Collider obstacle)
        {
            foreach (BoxCollider part in hand.ContactParts)
                Require(!Physics.ComputePenetration(part, part.transform.position, part.transform.rotation, obstacle,
                    obstacle.transform.position, obstacle.transform.rotation, out _, out float depth) || depth <= .0005f,
                    "Hand audit penetration: " + depth + " m against " + obstacle.name);
        }

        private static void VerifyVisualBounds(CabinHand hand)
        {
            var skin = hand.ContactParts[0].transform.parent.GetComponentInChildren<SkinnedMeshRenderer>();
            Require(!skin.updateWhenOffscreen, "Hand still forces offscreen skinning despite its precomputed visual envelope.");
            var setCurl = typeof(CabinHand).GetMethod("SetCurl", BindingFlags.NonPublic | BindingFlags.Instance);
            var mesh = new Mesh();
            for (int pose = 0; pose < 14; pose++)
            {
                float curl = pose < 9 ? pose * .125f : 0;
                for (int finger = 0; finger < 5; finger++)
                    setCurl.Invoke(hand, new object[] { finger, pose < 9 ? curl : finger == pose - 9 ? 1f : 0f });
                skin.BakeMesh(mesh);
                foreach (Vector3 point in mesh.vertices)
                    Require(skin.localBounds.Contains(point), "An animated skin vertex left the precomputed render bounds.");
            }
            for (int finger = 0; finger < 5; finger++) setCurl.Invoke(hand, new object[] { finger, 0f });
            UnityEngine.Object.Destroy(mesh);
        }

        private static void VerifyIdleAllocation(CabinHand hand, CabinGrip sample, Vector3 origin, bool profile)
        {
            for (int frame = 0; frame < 40; frame++) hand.Update(sample, true, origin);
            if (profile)
            {
                Profiler.BeginSample(ControlSample);
                try { GC.KeepAlive(new byte[8192]); }
                finally { Profiler.EndSample(); }
                Profiler.BeginSample(IdleSample);
                try
                {
                    for (int frame = 0; frame < 128; frame++) hand.Update(sample, true, origin);
                }
                finally { Profiler.EndSample(); }
                return;
            }
            MethodInfo method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static);
            if (method == null)
            {
                Debug.Log("[Cabin Verify] SKIP hand allocation metric: the scripting runtime does not provide a thread allocation counter.");
                return;
            }
            var bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
            long probeBefore = bytes();
            var allocationProbe = new byte[8192];
            GC.KeepAlive(allocationProbe);
            if (bytes() - probeBefore < allocationProbe.Length)
            {
                Debug.Log("[Cabin Verify] SKIP hand allocation metric: the runtime counter did not detect a known 8192-byte allocation. Use the Unity Profiler to measure GC.Alloc.");
                return;
            }
            long before = bytes();
            for (int frame = 0; frame < 128; frame++) hand.Update(sample, true, origin);
            long allocated = bytes() - before;
            Require(allocated <= 1024, "Idle hand solver allocated " + allocated + " bytes in 128 warmed updates.");
            Debug.Log("[Cabin Verify] hand idle managed allocation over 128 warmed updates: " + allocated + " bytes.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
#endif
