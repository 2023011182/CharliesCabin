#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine;

namespace CharliesCabin
{
    public sealed class CabinOfflineVerification : MonoBehaviour
    {
        private const float Frame = 0.025f;
        internal const string Scheduled = "CharliesCabin.OfflineChecks.Scheduled";
        private CabinGame game;
        private CabinMaterial gravityProbe;
        private CabinMaterial naturalDrop;
        private CabinMaterial fastWallShot;
        private Collider rightWall;

        public static void Schedule()
        {
            SessionState.SetBool(Scheduled, true);
        }

        public static void MeasurePerformance()
        {
            var current = FindObjectOfType<CabinGame>();
            current.OfflineTestMode = true;
            var item = current.Spawn(Ingredient.Fondant, new Vector3(0, 7, 0));
            for (int i = 0; i < 20; i++) item.Stretch(.20f + (i % 10) * .05f);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 300; i++) item.Stretch(.20f + (i % 10) * .05f);
            timer.Stop();
            Debug.Log($"[Cabin Audit] 300 changing-length updates: elapsed={timer.Elapsed.TotalMilliseconds:F2} ms (CPU workload, not headset frame time)");
            var renderers = current.GetComponentsInChildren<MeshRenderer>();
            int batched = renderers.Count(renderer => renderer.isPartOfStaticBatch);
            Debug.Log($"[Cabin Audit] Mesh renderers={renderers.Length}, statically batched={batched}");
            item.Break();
        }

        public static Vector3 PreviewSeat()
        {
            var current = FindObjectOfType<CabinGame>();
            var socket = current.Sockets[0];
            var cake = current.Spawn(Ingredient.Cake, socket.Position + Vector3.up * .212f + Vector3.left * .14f);
            cake.Compress(1f, Vector3.zero, 1f);
            socket.ShowShape(cake);
            return socket.Position;
        }

        public static void PreviewHands(Camera camera)
        {
            FindObjectOfType<CabinGame>().SetGuideMode(true);
            var glove = new Material(Shader.Find("Standard")) { color = new Color(1f, .88f, .73f) };
            for (int side = 0; side < 2; side++)
            {
                var hand = new CabinHand(camera.transform, side, glove);
                Vector3 position = camera.transform.TransformPoint(new Vector3(side == 0 ? -.18f : .18f, -.14f, .48f));
                hand.Update(new CabinGrip(position, camera.transform.rotation * Quaternion.Euler(-45, 0, 0),
                    Vector3.forward, side == 0 ? 0 : .8f), true);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Attach()
        {
            if (!SessionState.GetBool(Scheduled, false))
                return;
            SessionState.EraseBool(Scheduled);
            var target = FindObjectOfType<CabinGame>();
            if (target != null)
                target.gameObject.AddComponent<CabinOfflineVerification>().game = target;
        }

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(2f);
            yield return null;
            game.OfflineTestMode = true;
            game.FixedPlacement = true;
            if (Application.isBatchMode) yield return CabinHandAuditChecks.RunProfiled();
            try
            {
                Physics.SyncTransforms();
                var throwLine = GameObject.Find("Throw line").transform.position;
                Vector3 origin = new Vector3(throwLine.x, 1.4f, throwLine.z);
                foreach (var target in game.Targets)
                {
                    Vector3 path = target.AimPoint - origin;
                    Require(Physics.BoxCast(origin, CabinMaterial.InitialSize(Ingredient.Cake) * .5f,
                        path.normalized, out RaycastHit hit, Quaternion.identity, path.magnitude, ~0, QueryTriggerInteraction.Ignore)
                        && hit.collider.gameObject == target.gameObject, "A fixture obstructed the throwing lane.");
                }
                Debug.Log("[Cabin Verify] PASS cake-sized clear routes from throw line to all three targets.");
                game.VerifyBenchAndMotion();
                game.VerifyControllerContinuity();
                game.VerifyFloorLift();
                VerifyCakeAndSeat();
                VerifyFondantAndChair();
                VerifyChocolate();
                VerifyThinRodRotation();
                VerifyOffsetGrip();
                VerifyRestoreClearance();
                VerifyTrackingLossAndRelease();
                VerifyCollisionAndGravity();
                VerifyAudio();
                VerifyRoomPhysics();
                VerifyHandBoundaries();
                VerifyContinuousTurning();
                VerifyPlayAreaAndComfort();
                VerifyBidirectionalFondant();
                VerifyContextButtons();
                VerifyBlockedPlacement();
                VerifyStationGuides();
                VerifyDeformationIntegrity();
                VerifyTrackingTimeoutDrop();
                VerifyRestoreOriginalSizeAndTwoHandLock();
                VerifyPlacementRefusalKeepsHolding();
                if (!Application.isBatchMode) CabinHandAuditChecks.Run();
                BeginTargetTest();
            }
            catch (System.Exception failure)
            {
                Fail(failure.ToString());
                yield break;
            }

            float until = Time.unscaledTime + 1.8f;
            while (game.Hits == 0 && Time.unscaledTime < until)
                yield return null;

            if (game.Hits != 1)
            {
                Fail("Physics collision did not score exactly one hit.");
                yield break;
            }
            Debug.Log("[Cabin Verify] PASS target collision and score.");
            yield return new WaitForSecondsRealtime(1f);
            if (gravityProbe.Surface.bounds.min.y < -.02f || gravityProbe.Surface.bounds.min.y > .04f)
            {
                Fail("Dropped material did not come to rest on the floor.");
                yield break;
            }
            Debug.Log("[Cabin Verify] PASS dropped material lands on the floor.");
            if (naturalDrop.Surface.bounds.min.y < -.02f || naturalDrop.Surface.bounds.min.y > .04f ||
                fastWallShot.Surface.bounds.max.x > rightWall.bounds.min.x + .03f)
            {
                Fail("Natural grip release or fast wall collision failed.");
                yield break;
            }
            Debug.Log("[Cabin Verify] PASS natural grip release and fast wall impact.");
            try
            {
                VerifyFourSupplies();
                VerifyWorkshopCompletion();
                VerifyStorage();
                VerifyMaterialState();
                VerifyMaterialBudget();
                if (!game.Player.UsingVr) VerifyDesktopKeyboard();
                game.VerifyWorkshopHistory();
            }
            catch (System.Exception failure)
            {
                Fail(failure.ToString());
                yield break;
            }
            Debug.Log("[Cabin Verify] ALL OFFLINE CHECKS PASSED.");
            EditorApplication.isPlaying = false;
        }

        private void VerifyMaterialState()
        {
            var created = new List<CabinMaterial>();
            System.Action<CabinMaterial, CabinMaterial> sameShape = (first, second) =>
            {
                var firstMesh = first.ShapeMesh;
                var secondMesh = second.ShapeMesh;
                Vector3[] a = firstMesh.vertices;
                Vector3[] b = secondMesh.vertices;
                Require(a.Length == b.Length, "Restored shape changed vertex count.");
                for (int vertex = 0; vertex < a.Length; vertex++)
                    Require(Vector3.Distance(a[vertex], b[vertex]) < .000002f, "Restored mesh vertex differs: " + first.Kind);
                Vector3[] an = firstMesh.normals;
                Vector3[] bn = secondMesh.normals;
                Require(an.Length == bn.Length, "Restored normals have the wrong count.");
                for (int vertex = 0; vertex < an.Length; vertex++)
                    Require(Vector3.Distance(an[vertex], bn[vertex]) < .0001f, "Restored mesh normal differs: " + first.Kind);
                Require(firstMesh.triangles.SequenceEqual(secondMesh.triangles) && firstMesh.uv.SequenceEqual(secondMesh.uv),
                    "Restored topology or UVs differ.");
                Require(Vector3.Distance(first.LocalBounds.center, second.LocalBounds.center) < .000002f &&
                    Vector3.Distance(first.LocalBounds.size, second.LocalBounds.size) < .000002f,
                    "Restored mesh bounds differ.");
                Require(Vector3.Distance(first.OriginalSize, second.OriginalSize) < .000001f &&
                    Mathf.Abs(first.Compression - second.Compression) < .000001f &&
                    Mathf.Abs(first.CrackAmount - second.CrackAmount) < .000001f &&
                    Mathf.Abs(first.Thickness - second.Thickness) < .000001f,
                    "Restored material parameters differ.");
                var aParts = first.GetComponentsInChildren<Collider>();
                var bParts = second.GetComponentsInChildren<Collider>();
                Require(aParts.Length == bParts.Length, "Restored collision part count differs.");
                for (int part = 0; part < aParts.Length; part++)
                {
                    if (aParts[part] is BoxCollider boxA && bParts[part] is BoxCollider boxB)
                        Require(Vector3.Distance(boxA.center, boxB.center) < .000002f &&
                            Vector3.Distance(boxA.size, boxB.size) < .000002f, "Restored block collider differs.");
                    else if (aParts[part] is CapsuleCollider capA && bParts[part] is CapsuleCollider capB)
                        Require(Vector3.Distance(capA.transform.localPosition, capB.transform.localPosition) < .000002f &&
                            Quaternion.Angle(capA.transform.localRotation, capB.transform.localRotation) < .05f &&
                            Mathf.Abs(capA.radius - capB.radius) < .000002f && Mathf.Abs(capA.height - capB.height) < .000002f,
                            "Restored fondant capsule differs.");
                    else Require(false, "Restored collider type differs.");
                }
                var cracksA = first.GetComponentsInChildren<LineRenderer>();
                var cracksB = second.GetComponentsInChildren<LineRenderer>();
                Require(cracksA.Length == cracksB.Length, "Restored crack count differs.");
                for (int crack = 0; crack < cracksA.Length; crack++)
                    Require(cracksA[crack].enabled == cracksB[crack].enabled &&
                        (!cracksA[crack].enabled || Mathf.Abs(cracksA[crack].widthMultiplier - cracksB[crack].widthMultiplier) < .000001f),
                        "Restored visible crack state differs.");
            };

            try
            {
                foreach (Ingredient kind in new[] { Ingredient.Cake, Ingredient.Chocolate, Ingredient.Fondant, Ingredient.ChocolateShard })
                {
                    Vector3 center = new Vector3(45f + (int)kind * 3f, 7f, 0f);
                    Vector3? shardSize = kind == Ingredient.ChocolateShard ? new Vector3(.047f, .013f, .029f) : (Vector3?)null;
                    var source = game.Spawn(kind, center, shardSize);
                    created.Add(source);
                    if (kind == Ingredient.Cake) source.Compress(.62f, new Vector3(.06f, .04f, -.05f), 1f);
                    if (kind == Ingredient.Chocolate) source.SqueezeChocolate(.62f, 1f);
                    if (kind == Ingredient.Fondant)
                    {
                        source.Stretch(.62f);
                        source.Bend(3, new Vector3(.27f, .18f, .06f));
                        source.Thin(.8f, .7f);
                    }
                    CabinShapeData data = JsonUtility.FromJson<CabinShapeData>(JsonUtility.ToJson(source.CaptureShape()));
                    Require(data != null && data.IsValid(), "A valid captured shape failed validation: " + kind);
                    var restored = game.Spawn(data.kind, center + Vector3.forward * 2f,
                        data.kind == Ingredient.ChocolateShard ? data.size : (Vector3?)null);
                    created.Add(restored);
                    restored.transform.rotation = Quaternion.Euler(17f, 24f, -15f);
                    var beforePose = new Pose(restored.transform.position, restored.transform.rotation);
                    Require(restored.RestoreShape(data), "Valid shape could not be restored: " + kind);
                    Require(Vector3.Distance(restored.transform.position, beforePose.position) < .000001f &&
                        Quaternion.Angle(restored.transform.rotation, beforePose.rotation) < .05f,
                        "Restoring shape changed its world pose.");
                    sameShape(source, restored);
                    for (int round = 0; round < 6; round++)
                    {
                        var copy = JsonUtility.FromJson<CabinShapeData>(JsonUtility.ToJson(restored.CaptureShape()));
                        Require(restored.RestoreShape(copy), "Repeated shape round-trip was rejected.");
                        sameShape(source, restored);
                    }

                    if (kind == Ingredient.Fondant)
                    {
                        // Neither returned data nor input data may alias the material's controls.
                        Vector3 unchanged = source.CaptureShape().fondantPoints[1];
                        var exposed = source.CaptureShape();
                        exposed.fondantPoints[1] += Vector3.up;
                        data.fondantPoints[1] += Vector3.up;
                        Require(source.CaptureShape().fondantPoints[1].Equals(unchanged), "Capture exposed live curve controls.");
                        sameShape(source, restored);
                    }

                    // Both materials must respond identically to the next deformation, not
                    // just match a snapshot. Cake base vertices and rollback baselines matter.
                    if (kind == Ingredient.Cake)
                    {
                        source.Compress(.9f, new Vector3(-.03f, .06f, .04f), .08f);
                        restored.Compress(.9f, new Vector3(-.03f, .06f, .04f), .08f);
                    }
                    if (kind == Ingredient.Chocolate)
                    {
                        Require(source.SqueezeChocolate(.8f, .08f) == restored.SqueezeChocolate(.8f, .08f),
                            "Loaded chocolate changed its fracture threshold.");
                    }
                    if (kind == Ingredient.Fondant)
                    {
                        source.Stretch(.43f); restored.Stretch(.43f);
                        source.Thin(.95f, .18f); restored.Thin(.95f, .18f);
                        Vector3 next = source.CaptureShape().fondantPoints[0] + new Vector3(.03f, .04f, 0f);
                        source.Bend(0, next); restored.Bend(0, next);
                    }
                    sameShape(source, restored);

                    if (kind == Ingredient.Fondant)
                    {
                        foreach (float limit in new[] { CabinMaterial.FondantMinimum, CabinMaterial.FondantLimit })
                        {
                            source.Stretch(limit);
                            source.Thin(1f, 2f);
                            var boundary = JsonUtility.FromJson<CabinShapeData>(JsonUtility.ToJson(source.CaptureShape()));
                            Require(boundary.IsValid() && restored.RestoreShape(boundary),
                                "A legitimate minimum/maximum-length or minimum-thickness curve was rejected.");
                            sameShape(source, restored);
                        }
                    }

                    string unchangedJson = JsonUtility.ToJson(restored.CaptureShape());
                    Require(!restored.RestoreShape(null), "Null shape was accepted.");
                    var invalidMutations = new System.Action<CabinShapeData>[]
                    {
                        value => value.kind = (Ingredient)99,
                        value => value.size.x = float.NaN,
                        value => value.size.y = float.PositiveInfinity,
                        value => value.size.z = 0f,
                        value => value.size.x = 100f,
                        value => value.compression = float.NaN,
                        value => value.compression = 1.1f,
                        value => value.dentPosition.y = float.NegativeInfinity,
                        value => value.crackAmount = -1f,
                        value => value.fondantThickness = .1f
                    };
                    foreach (var invalidate in invalidMutations)
                    {
                        var invalid = JsonUtility.FromJson<CabinShapeData>(unchangedJson);
                        invalidate(invalid);
                        Require(!invalid.IsValid() && !restored.RestoreShape(invalid), "Malformed shape was accepted: " + kind);
                        Require(JsonUtility.ToJson(restored.CaptureShape()) == unchangedJson,
                            "Rejected restore partially changed the existing material.");
                    }
                    if (kind == Ingredient.Fondant)
                    {
                        var malformedCurves = new System.Action<CabinShapeData>[]
                        {
                            value => value.fondantPoints = null,
                            value => value.fondantPoints = new Vector3[3],
                            value => value.fondantPoints[1].x = float.NaN,
                            value => value.fondantPoints[3] = value.fondantPoints[0],
                            value => value.fondantPoints[3] = value.fondantPoints[0] + Vector3.right * 2f,
                            value => value.fondantPoints[1] = value.fondantPoints[0] + Vector3.up * 5f,
                            value => value.fondantPoints[2] = value.fondantPoints[0] - Vector3.right * 3f
                        };
                        foreach (var invalidate in malformedCurves)
                        {
                            var invalid = JsonUtility.FromJson<CabinShapeData>(unchangedJson);
                            invalidate(invalid);
                            Require(!invalid.IsValid() && !restored.RestoreShape(invalid), "Malformed curve was accepted.");
                            Require(JsonUtility.ToJson(restored.CaptureShape()) == unchangedJson, "Invalid curve changed existing shape.");
                        }
                    }
                    sameShape(source, restored);
                }
            }
            finally
            {
                foreach (var material in created)
                {
                    material.Break();
                    Destroy(material.gameObject);
                }
            }
            Debug.Log("[Cabin Verify] PASS material JSON shape round-trip for all ingredients, meshes/colliders/cracks, continued deformation, deep copies and malformed-data rejection.");
        }

        private void VerifyStorage()
        {
            string testRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "CharliesCabin-Storage-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(testRoot);
            System.Func<string, string> fixture = name =>
            {
                string path = System.IO.Path.Combine(testRoot, name);
                System.IO.Directory.CreateDirectory(path);
                return path;
            };
            System.Func<string, int, string> slot = (path, number) =>
                System.IO.Path.Combine(path, "workshop-" + number + ".json");
            var attempts = new System.Collections.Generic.List<string>();
            const string oldPayload = "{\"name\":\"旧作品\",\"value\":1}";
            const string newPayload = "{\"name\":\"新作品\",\"value\":2}";
            const string thirdPayload = "{\"name\":\"第三版\",\"value\":3}";
            try
            {
                string path = fixture("normal");
                var storage = new CabinStorage(path);
                Require(storage.Load(payload => { attempts.Add(payload); return true; }) == null &&
                    !storage.HadError && attempts.Count == 0, "A new save directory is not an error.");
                Require(storage.Save(oldPayload) && !storage.HadError, "First workshop save failed.");
                string firstRecord = System.IO.File.ReadAllText(slot(path, 0));
                Require(!System.IO.File.Exists(slot(path, 1)), "First save wrote more than one slot.");
                Require(storage.Save(newPayload) && !storage.HadError &&
                    System.IO.File.ReadAllText(slot(path, 0)) == firstRecord,
                    "Second save modified the previous valid generation.");
                var reader = new CabinStorage(path);
                attempts.Clear();
                Require(reader.Load(payload => { attempts.Add(payload); return true; }) == newPayload &&
                    !reader.HadError && attempts.Count == 1 && attempts[0] == newPayload,
                    "Loading did not select the newest generation first.");
                string secondRecord = System.IO.File.ReadAllText(slot(path, 1));
                Require(reader.Save(thirdPayload) && System.IO.File.ReadAllText(slot(path, 1)) == secondRecord,
                    "Third save did not rotate slots while preserving the second generation.");
                reader = new CabinStorage(path);
                attempts.Clear();
                Require(reader.Load(payload => { attempts.Add(payload); return false; }) == null &&
                    reader.HadError && attempts.Count == 2 && attempts[0] == thirdPayload && attempts[1] == newPayload,
                    "Rejected records were not tried newest to oldest.");

                // Truncated newest record must not reach application code; the older slot survives.
                System.IO.File.WriteAllText(slot(path, 0), "{\"version\":1,");
                attempts.Clear();
                reader = new CabinStorage(path);
                Require(reader.Load(payload => { attempts.Add(payload); return true; }) == newPayload &&
                    reader.HadError && attempts.Count == 1 && attempts[0] == newPayload,
                    "Truncated save failed to fall back to the intact generation.");
                Require(reader.Save(thirdPayload) && !reader.HadError &&
                    System.IO.File.ReadAllText(slot(path, 1)) == secondRecord,
                    "Repair save damaged the recovered generation or retained a stale error.");
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == thirdPayload && !reader.HadError,
                    "Repaired save did not load cleanly.");

                // Modifying payload or generation without updating its checksum is detected.
                string intact = System.IO.File.ReadAllText(slot(path, 0));
                string changed = intact.Replace("第三版", "tampered");
                Require(changed != intact, "Payload corruption fixture was not modified.");
                System.IO.File.WriteAllText(slot(path, 0), changed);
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == newPayload && reader.HadError,
                    "Payload checksum mismatch was accepted.");
                changed = System.Text.RegularExpressions.Regex.Replace(intact,
                    "\"generation\":\\d+", "\"generation\":999999");
                Require(changed != intact, "Generation corruption fixture was not modified.");
                System.IO.File.WriteAllText(slot(path, 0), changed);
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == newPayload && reader.HadError,
                    "Generation checksum mismatch was accepted.");

                // A checksum-valid but semantically invalid newest record must not displace
                // the older version accepted by the application when the next save occurs.
                path = fixture("semantic");
                storage = new CabinStorage(path);
                Require(storage.Save(oldPayload) && storage.Save(newPayload), "Semantic fixture save failed.");
                firstRecord = System.IO.File.ReadAllText(slot(path, 0));
                reader = new CabinStorage(path);
                attempts.Clear();
                Require(reader.Load(payload => { attempts.Add(payload); return payload == oldPayload; }) == oldPayload &&
                    reader.HadError && attempts.Count == 2 && attempts[0] == newPayload && attempts[1] == oldPayload,
                    "Semantic rejection did not recover the previous accepted payload.");
                Require(reader.Save(thirdPayload) && !reader.HadError &&
                    System.IO.File.ReadAllText(slot(path, 0)) == firstRecord,
                    "Save after semantic fallback overwrote the accepted old generation.");
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == thirdPayload && !reader.HadError,
                    "Save after fallback did not advance beyond the rejected generation.");
                reader = new CabinStorage(path);
                Require(reader.Load(payload =>
                {
                    if (payload == thirdPayload) throw new System.FormatException("Fixture parser failure.");
                    return true;
                }) == oldPayload && reader.HadError, "Parser exception prevented fallback.");

                // A deterministic I/O failure: the next slot path is an actual directory.
                path = fixture("write-failure");
                storage = new CabinStorage(path);
                Require(storage.Save(oldPayload), "Write failure fixture save failed.");
                firstRecord = System.IO.File.ReadAllText(slot(path, 0));
                System.IO.Directory.CreateDirectory(slot(path, 1));
                Require(!storage.Save(newPayload) && storage.HadError &&
                    System.IO.File.ReadAllText(slot(path, 0)) == firstRecord,
                    "Failed save changed the previous valid record or did not signal failure.");
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == oldPayload && reader.HadError,
                    "An inaccessible slot prevented loading the readable valid slot.");
                System.IO.Directory.Delete(slot(path, 1));
                Require(storage.Save(newPayload) && !storage.HadError,
                    "A successful retry did not clear the save error.");

                // Bounds apply to encoded UTF-8 bytes, not just the number of characters.
                firstRecord = System.IO.File.ReadAllText(slot(path, 0));
                secondRecord = System.IO.File.ReadAllText(slot(path, 1));
                Require(!storage.Save(null) && storage.HadError, "Null payload was accepted.");
                Require(!storage.Save(new string('x', CabinStorage.MaximumPayloadBytes + 1)) && storage.HadError,
                    "Oversized ASCII payload was accepted.");
                Require(!storage.Save(new string('中', CabinStorage.MaximumPayloadBytes / 3 + 1)) && storage.HadError,
                    "Oversized multibyte payload was accepted.");
                Require(!storage.Save("\ud800") && storage.HadError, "Invalid UTF-16 payload was silently replaced.");
                Require(System.IO.File.ReadAllText(slot(path, 0)) == firstRecord &&
                    System.IO.File.ReadAllText(slot(path, 1)) == secondRecord,
                    "Rejected payload modified a saved record.");
                string limitPayload = new string('x', CabinStorage.MaximumPayloadBytes);
                Require(storage.Save(limitPayload) && !storage.HadError &&
                    new CabinStorage(path).Load(payload => true) == limitPayload,
                    "Payload at the supported capacity did not round-trip.");

                path = fixture("read-size-limit");
                storage = new CabinStorage(path);
                Require(storage.Save(oldPayload), "Read size fixture save failed.");
                using (var oversized = new System.IO.FileStream(slot(path, 1), System.IO.FileMode.Create))
                    oversized.SetLength(2 * 1024 * 1024 + 1);
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == oldPayload && reader.HadError,
                    "Oversized envelope did not fall back before parsing.");
                System.IO.File.WriteAllText(slot(path, 0), "broken");
                reader = new CabinStorage(path);
                Require(reader.Load(payload => true) == null && reader.HadError,
                    "All corrupted records were not reported as failure.");

                string occupiedDirectory = System.IO.Path.Combine(testRoot, "ordinary-file");
                System.IO.File.WriteAllText(occupiedDirectory, "Keep this file unchanged.");
                storage = new CabinStorage(occupiedDirectory);
                Require(storage.Load(payload => true) == null && storage.HadError &&
                    !storage.Save(newPayload) && storage.HadError &&
                    System.IO.File.ReadAllText(occupiedDirectory) == "Keep this file unchanged.",
                    "A non-directory save path was not handled safely.");
                storage = new CabinStorage(null);
                Require(storage.Load(payload => true) == null && storage.HadError &&
                    !storage.Save(oldPayload) && storage.HadError, "Invalid storage path did not fail safely.");
                Debug.Log("[Cabin Verify] PASS save generations, checksum, corrupt and invalid candidates, size limits and write failures.");
            }
            finally
            {
                // This unique directory was created by this test; never touch the user's save path.
                if (System.IO.Directory.Exists(testRoot)) System.IO.Directory.Delete(testRoot, true);
            }
        }

        private void VerifyDesktopKeyboard()
        {
            var player = game.Player;
            Require(!player.UsingVr, "Desktop input regression requires -cabin-desktop.");
            var originalFocusCheck = player.DesktopFocusCheck;
            player.DesktopFocusCheck = () => true;
            // Batch mode has no focused Game view. Give simulated devices a temporary,
            // explicitly stepped input loop without changing the project's settings asset.
            var originalSettings = InputSystem.settings;
            var settings = Instantiate(originalSettings);
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings = settings;
            var keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>("CabinAuditKeyboard");
            var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>("CabinAuditMouse");
            var output = new CabinGrip[2];
            var previousCursor = UnityEngine.Cursor.lockState;
            bool previousCursorVisible = UnityEngine.Cursor.visible;
            bool previousPlacement = game.FixedPlacement;
            CabinMaterial probe = null;
            try
            {
                game.ReleaseForTrackingChange();
                player.ReturnToBench();
                QueueDesktopKeys(keyboard);
                QueueDesktopMouse(mouse, false);
                InputSystem.Update();
                player.ReadDesktop(output, .025f, null, keyboard, mouse);

                var commands = new[]
                {
                    UnityEngine.InputSystem.Key.Enter,
                    UnityEngine.InputSystem.Key.NumpadEnter,
                    UnityEngine.InputSystem.Key.Z,
                    UnityEngine.InputSystem.Key.Home,
                    UnityEngine.InputSystem.Key.H
                };
                foreach (var key in commands)
                {
                    QueueDesktopKeys(keyboard);
                    InputSystem.Update();
                    player.ReadDesktop(output, .025f, null, keyboard, mouse);
                    QueueDesktopKeys(keyboard, key);
                    InputSystem.Update();
                    player.ReadDesktop(output, .025f, null, keyboard, mouse);
                    Require(player.PlaceRequested == (key == UnityEngine.InputSystem.Key.Enter || key == UnityEngine.InputSystem.Key.NumpadEnter)
                        && player.RestoreRequested == (key == UnityEngine.InputSystem.Key.Z)
                        && player.ReturnRequested == (key == UnityEngine.InputSystem.Key.Home)
                        && player.HelpToggle == (key == UnityEngine.InputSystem.Key.H)
                        && !player.ResetRequested && !player.UndoRequested && !player.RedoRequested,
                        $"Wrong desktop action mapping for {key}, enabled={keyboard.enabled}, down={keyboard[key].isPressed}, edge={keyboard[key].wasPressedThisFrame}.");
                    InputSystem.Update();
                    player.ReadDesktop(output, .025f, null, keyboard, mouse);
                    Require(!player.PlaceRequested && !player.RestoreRequested && !player.ReturnRequested
                        && !player.HelpToggle && !player.ResetRequested,
                        "A held desktop command repeated: " + key);
                }

                VerifyDesktopHistoryAndReset(keyboard, mouse);
                probe = game.Spawn(Ingredient.Cake, new UnityEngine.Vector3(0f, 7f, 0f));
                probe.Hold();
                QueueDesktopKeys(keyboard);
                QueueDesktopMouse(mouse, true);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(output[0].Strength > .34f, "Desktop left button failed to produce a grip.");
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Space);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(player.DesktopThrow && output[0].Strength == 0f, "Space no longer throws a held cake.");
                QueueDesktopKeys(keyboard);
                QueueDesktopMouse(mouse, false);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                QueueDesktopMouse(mouse, true);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Enter, UnityEngine.InputSystem.Key.Z,
                    UnityEngine.InputSystem.Key.Home, UnityEngine.InputSystem.Key.H,
                    UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.Space);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(player.ReturnRequested && !player.PlaceRequested && !player.RestoreRequested
                    && !player.HelpToggle && !player.ResetRequested && !player.DesktopThrow,
                    "Home did not exclusively override simultaneous desktop actions.");

                // A real return while the mouse remains down must not instantly pick up another supply.
                player.View.transform.position = new UnityEngine.Vector3(4f, 1.58f, 3f);
                player.ReturnToBench();
                QueueDesktopKeys(keyboard);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(UnityEngine.Vector3.Distance(player.View.transform.position,
                    CabinPlayArea.Bench + UnityEngine.Vector3.up * 1.58f) < .001f,
                    "Desktop Home did not return the camera to the workbench.");
                Require(output[0].Strength == 0f && output[1].Strength == 0f
                    && UnityEngine.Mathf.Abs(UnityEngine.Vector3.Distance(output[0].Position,
                        player.View.transform.position) - 1.15f) < .001f,
                    "Returning kept a stale grip, stretch, or reach.");
                QueueDesktopMouse(mouse, false);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                QueueDesktopMouse(mouse, true);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(output[0].Strength > .34f, "Mouse-up did not rearm desktop grabbing after Home.");

                // Z must not immediately resume Q squeeze, F bend or E stretch while those keys stay down.
                probe.Break();
                probe = game.Spawn(Ingredient.Fondant, new UnityEngine.Vector3(0f, 7f, 0f));
                probe.Hold();
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.F,
                    UnityEngine.InputSystem.Key.E, UnityEngine.InputSystem.Key.Z);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(player.RestoreRequested && output[0].Strength < .55f && !output[0].Bend
                    && output[1].Strength == 0f, "Z did not suspend held deformation modifiers.");
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.F,
                    UnityEngine.InputSystem.Key.E);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(output[0].Strength < .55f && !output[0].Bend && output[1].Strength == 0f,
                    "Holding Q/F/E after restore silently resumed deformation.");
                QueueDesktopKeys(keyboard);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Q, UnityEngine.InputSystem.Key.F,
                    UnityEngine.InputSystem.Key.E);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(output[0].Strength > .9f && output[0].Bend && output[1].Strength > .34f,
                    "Releasing and pressing Q/F/E did not rearm deformation after Z.");

                // Switching modes calls ResetHands; a command already held must be released first.
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Enter);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(player.PlaceRequested, "Enter fixture did not trigger before ResetHands.");
                player.ResetHands();
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(!player.PlaceRequested && output[0].Strength == 0f,
                    "ResetHands allowed a stale keyboard command or mouse grip.");
                QueueDesktopKeys(keyboard);
                QueueDesktopMouse(mouse, false);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Enter);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(player.PlaceRequested, "Enter was not rearmed after key-up.");

                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Escape);
                QueueDesktopMouse(mouse, true);
                InputSystem.Update();
                player.ReadDesktop(output, .25f, probe, keyboard, mouse);
                Require(UnityEngine.Cursor.lockState == UnityEngine.CursorLockMode.None
                    && output[0].Strength == 0f && !player.DesktopThrow,
                    "Escape plus a mouse-down relocked the cursor or retained a grip.");

                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.H);
                InputSystem.Update();
                player.ReadDesktop(output, .025f, null, keyboard, null);
                Require(player.HelpToggle, "Desktop help wrongly requires a connected mouse.");
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.Home);
                InputSystem.Update();
                player.ReadDesktop(output, .025f, null, keyboard, null);
                Require(player.ReturnRequested, "Desktop safety return wrongly requires a connected mouse.");

                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.D, UnityEngine.InputSystem.Key.W);
                QueueDesktopMouse(mouse, false);
                InputSystem.Update();
                var beforeHitch = player.View.transform.position;
                player.ReadDesktop(output, 20f, null, keyboard, mouse);
                float moved = Vector3.Distance(beforeHitch, player.View.transform.position);
                Require(moved > .05f && moved <= 1.85f / 30f + .0001f, "Desktop hitch produced an unbounded or missing step.");
                Require(player.View.transform.position.x <= CabinPlayArea.XLimit + .001f
                    && player.View.transform.position.z <= CabinPlayArea.Back + .001f,
                    "Desktop movement escaped the same safe bounds used in VR.");
                player.ReturnToBench();
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.W);
                InputSystem.Update();
                for (int i = 0; i < 75; i++) player.ReadDesktop(output, .02f, null, keyboard, mouse);
                float atEdge = player.View.transform.position.z;
                Require(atEdge > -1f && atEdge < -.89f, "WASD stopped too early or walked through the workbench.");
                QueueDesktopKeys(keyboard, UnityEngine.InputSystem.Key.S);
                InputSystem.Update();
                for (int i = 0; i < 10; i++) player.ReadDesktop(output, .02f, null, keyboard, mouse);
                Require(player.View.transform.position.z < atEdge - .35f, "Could not walk back from the desktop workbench.");
                Debug.Log("[Cabin Verify] PASS keyboard hitch, continuous walk into table and retreat.");
                UnityEngine.Debug.Log("[Cabin Verify] PASS desktop command edges, priorities, restore rearm, return, and input reset.");
                probe.Break();
                player.ReturnToBench();
                var view = player.View.transform;
                view.position = new Vector3(0, 2.1f, -4.6f);
                probe = game.Spawn(Ingredient.Fondant, view.position + view.forward * 1.15f);
                QueueDesktopKeys(keyboard);
                void TickMouse(bool pressed, float scroll)
                {
                    var state = new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(
                        UnityEngine.InputSystem.LowLevel.MouseButton.Left, pressed);
                    state.scroll = new Vector2(0, scroll);
                    InputSystem.QueueStateEvent(mouse, state);
                    InputSystem.Update();
                    player.ReadDesktop(output, .25f, pressed && scroll != 0 ? probe : null, keyboard, mouse);
                    game.ProcessFrame(output[0], output[1], .25f, true);
                }
                TickMouse(false, 0);
                TickMouse(true, 0);
                QueueDesktopKeys(keyboard, Key.E);
                TickMouse(true, 120);
                Require(probe.Length > .43f, "The initial E+wheel movement was ignored on desktop.");
                TickMouse(true, -240);
                Require(probe.Length < .18f, "Desktop reverse wheel could not shorten a held fondant.");
                QueueDesktopKeys(keyboard);
                TickMouse(false, 0);
                game.ReleaseForTrackingChange();
                Debug.Log("[Cabin Verify] PASS desktop ray pickup, first E+wheel event and reverse deformation.");
                probe.Break();
                player.ReturnToBench();
                game.FixedPlacement = false;
                // Keep the crosshair clear of the earlier gravity-test cake.
                view.position = new Vector3(-2.55f, 1.58f, -3.2f);
                probe = game.Spawn(Ingredient.Cake, new Vector3(-2.55f, .09f, -3.15f));
                probe.Drop();
                Physics.SyncTransforms();
                void DesktopPickup(bool holding, float wheel = 0f, bool aimDown = false)
                {
                    var state = new UnityEngine.InputSystem.LowLevel.MouseState()
                        .WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, holding)
                        .WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right, aimDown);
                    state.delta = new Vector2(0, aimDown ? -420f : 0f);
                    state.scroll = new Vector2(0f, wheel);
                    InputSystem.QueueStateEvent(mouse, state);
                    InputSystem.Update();
                    // A headless editor can decline cursor capture. Set the matching
                    // camera angle in that case; buttons, wheel and reach still go
                    // through the real desktop input path.
                    view.rotation = Quaternion.Euler(75f, 0f, 0f);
                    player.ReadDesktop(output, .015f, null, keyboard, mouse);
                    game.ProcessFrame(output[0], output[1], .015f, true);
                }
                DesktopPickup(false, aimDown: true);
                for (int step = 0; step < 75; step++) DesktopPickup(true);
                float carried = Vector3.Distance(view.position, probe.transform.position);
                Require(probe.Body.isKinematic && Mathf.Abs(carried - .72f) < .025f,
                    $"Holding the real desktop mouse button did not lift the underfoot cake ({carried:F3} m).");
                DesktopPickup(true, 120f);
                Require(Vector3.Distance(view.position, probe.transform.position) > carried + .12f,
                    "Wheel distance was lost after assisted pickup.");
                DesktopPickup(false);
                Require(probe.Body.useGravity && !probe.Body.isKinematic && !probe.IsThrown, "Mouse release left a retrieved cake hanging.");
                game.ReleaseForTrackingChange();
                Debug.Log("[Cabin Verify] PASS Input System mouse hold, underfoot lift, scroll adjustment and release.");
            }
            finally
            {
                if (probe != null) probe.Break();
                game.FixedPlacement = previousPlacement;
                player.ReturnToBench();
                UnityEngine.InputSystem.InputSystem.RemoveDevice(keyboard);
                UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse);
                InputSystem.settings = originalSettings;
                Destroy(settings);
                UnityEngine.Cursor.lockState = previousCursor;
                UnityEngine.Cursor.visible = previousCursorVisible;
                player.DesktopFocusCheck = originalFocusCheck;
            }
        }

        private void VerifyDesktopHistoryAndReset(UnityEngine.InputSystem.Keyboard keyboard,
            UnityEngine.InputSystem.Mouse mouse)
        {
            var player = game.Player;
            var output = new CabinGrip[2];
            var oldFocusCheck = player.DesktopFocusCheck;
            bool focused = true;
            player.DesktopFocusCheck = () => focused;
            var cake = game.Spawn(Ingredient.Cake, new Vector3(0, 7, 0));
            cake.Hold();
            void Tick(float dt, bool left, params UnityEngine.InputSystem.Key[] keys)
            {
                QueueDesktopKeys(keyboard, keys);
                QueueDesktopMouse(mouse, left);
                UnityEngine.InputSystem.InputSystem.Update();
                player.ReadDesktop(output, dt, cake, keyboard, mouse);
            }
            try
            {
                player.ResetHands();
                Tick(.025f, false);
                Tick(.25f, true);
                Require(output[0].Strength > .34f, "History shortcut fixture is not carrying a throwable cake.");
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Z,
                    UnityEngine.InputSystem.Key.Space);
                Require(player.UndoRequested && !player.RedoRequested && !player.RestoreRequested
                    && !player.DesktopThrow, "Ctrl+Z restored the material or threw instead of requesting Undo.");
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Z,
                    UnityEngine.InputSystem.Key.Space);
                Require(!player.UndoRequested && !player.RedoRequested && !player.RestoreRequested && !player.DesktopThrow,
                    "Holding a history shortcut repeated it or allowed a throw.");
                Tick(.025f, true, UnityEngine.InputSystem.Key.Z);
                Require(!player.RestoreRequested, "Releasing Ctrl while Z stays down triggered bare-Z restore.");

                Tick(.025f, true);
                Tick(.025f, true, UnityEngine.InputSystem.Key.RightCtrl, UnityEngine.InputSystem.Key.Y,
                    UnityEngine.InputSystem.Key.Space);
                Require(player.RedoRequested && !player.UndoRequested && !player.RestoreRequested && !player.DesktopThrow,
                    "Right Ctrl+Y did not exclusively request Redo.");
                Tick(.025f, true);
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.RightShift,
                    UnityEngine.InputSystem.Key.Z, UnityEngine.InputSystem.Key.Space);
                Require(player.RedoRequested && !player.UndoRequested && !player.RestoreRequested && !player.DesktopThrow,
                    "Ctrl+Shift+Z did not exclusively request Redo.");
                Tick(.025f, true);
                Tick(.025f, true, UnityEngine.InputSystem.Key.Z);
                Require(player.RestoreRequested && !player.UndoRequested && !player.RedoRequested,
                    "Bare Z no longer requests restore.");

                Tick(.025f, true);
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Z,
                    UnityEngine.InputSystem.Key.Home, UnityEngine.InputSystem.Key.Space);
                Require(player.ReturnRequested && !player.UndoRequested && !player.RedoRequested
                    && !player.RestoreRequested && !player.DesktopThrow && player.ResetProgress == 0f,
                    "Home did not override a history shortcut and throw.");
                Tick(.025f, true);
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Y,
                    UnityEngine.InputSystem.Key.Escape, UnityEngine.InputSystem.Key.R);
                Require(!player.UndoRequested && !player.RedoRequested && !player.RestoreRequested
                    && !player.ResetRequested && player.ResetProgress == 0f && !player.DesktopThrow,
                    "Escape did not cancel editing, restart, and throw intents.");

                // ResetHands is also the production input-mode handover path.
                Tick(.025f, false);
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Y);
                Require(player.RedoRequested, "Stale-key fixture failed to request Redo before ResetHands.");
                player.ResetHands();
                Tick(.025f, true, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Y);
                Require(!player.RedoRequested && output[0].Strength == 0f,
                    "ResetHands accepted an already-held history key or mouse grip.");
                Tick(.025f, false);
                Tick(.025f, false, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.Y);
                Require(player.RedoRequested, "A fresh shortcut did not rearm after ResetHands.");

                Tick(.025f, false);
                Tick(.05f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && Mathf.Abs(player.ResetProgress - .025f) < .001f,
                    "A short R press restarted the scene instead of only beginning progress.");
                Tick(.025f, false);
                Require(player.ResetProgress == 0f && !player.ResetRequested, "R release did not clear restart progress.");
                for (int i = 1; i <= 3; i++)
                {
                    Tick(.5f, false, UnityEngine.InputSystem.Key.R);
                    Require(!player.ResetRequested && Mathf.Abs(player.ResetProgress - i * .25f) < .001f,
                        "R reset fired before two seconds or did not use the supplied deltaTime.");
                }
                Tick(.5f, false, UnityEngine.InputSystem.Key.R);
                Require(player.ResetRequested && player.ResetProgress == 1f, "A continuous two-second R hold did not restart.");
                Tick(1f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 1f,
                    "A completed R hold fired repeatedly or exposed progress outside [0,1].");

                Tick(.025f, false);
                Tick(.5f, false, UnityEngine.InputSystem.Key.R);
                Tick(.1f, false, UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.Escape);
                Tick(3f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 0f,
                    "An R hold continued after Escape without releasing R.");
                Tick(.025f, false);
                Tick(.5f, false, UnityEngine.InputSystem.Key.R);
                Tick(.1f, false, UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.Home);
                Require(player.ReturnRequested && player.ResetProgress == 0f, "Home failed to cancel restart progress.");
                Tick(3f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 0f,
                    "An R hold continued after Home without releasing R.");

                Tick(.025f, false);
                Tick(1f, false, UnityEngine.InputSystem.Key.R);
                Require(Mathf.Abs(player.ResetProgress - .5f) < .001f, "Focus-loss fixture has no partial restart progress.");
                focused = false;
                player.HandleDesktopFocusChanged(false);
                Require(player.ResetProgress == 0f && !player.ResetRequested,
                    "Focus callback did not cancel restart before the next ReadDesktop (paused player case).");
                Tick(3f, false, UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.LeftCtrl,
                    UnityEngine.InputSystem.Key.Z);
                Require(!player.ResetRequested && !player.UndoRequested && !player.RestoreRequested && !output[0].Valid,
                    "Unfocused desktop input continued processing actions.");
                focused = true;
                player.HandleDesktopFocusChanged(true);
                Tick(3f, false, UnityEngine.InputSystem.Key.R, UnityEngine.InputSystem.Key.LeftCtrl,
                    UnityEngine.InputSystem.Key.Z);
                Require(!player.ResetRequested && !player.UndoRequested && player.ResetProgress == 0f,
                    "Regaining focus accepted stale R or history keys.");
                Tick(.025f, false);
                for (int i = 0; i < 4; i++) Tick(.5f, false, UnityEngine.InputSystem.Key.R);
                Require(player.ResetRequested, "A fresh R hold could not rearm after focus recovery.");

                Tick(.025f, false);
                Tick(3f, false, UnityEngine.InputSystem.Key.LeftCtrl, UnityEngine.InputSystem.Key.R);
                Tick(3f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 0f,
                    "Ctrl+R or releasing Ctrl while R stayed down restarted the scene.");
                Tick(.025f, false);
                Tick(.75f, false, UnityEngine.InputSystem.Key.R);
                player.ResetHands();
                Tick(3f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 0f,
                    "A partial R hold survived ResetHands / input-mode handover.");
                Tick(.025f, false);
                Tick(.75f, false, UnityEngine.InputSystem.Key.R);
                player.ReadDesktop(output, 1f, cake, null, mouse);
                Tick(3f, false, UnityEngine.InputSystem.Key.R);
                Require(!player.ResetRequested && player.ResetProgress == 0f,
                    "Restart progress survived a keyboard disconnect and stale-key reconnect.");
                Debug.Log("[Cabin Verify] PASS history shortcut separation, priorities, focus/stale-key rearm, and two-second one-shot R hold.");
            }
            finally
            {
                cake.Break();
                player.ResetHands();
                player.DesktopFocusCheck = oldFocusCheck;
                QueueDesktopKeys(keyboard);
                QueueDesktopMouse(mouse, false);
                UnityEngine.InputSystem.InputSystem.Update();
                player.ReadDesktop(output, .025f, null, keyboard, mouse);
            }
        }

        private static void QueueDesktopKeys(UnityEngine.InputSystem.Keyboard keyboard,
            params UnityEngine.InputSystem.Key[] keys)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
        }

        private static void QueueDesktopMouse(UnityEngine.InputSystem.Mouse mouse, bool left)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,
                new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, left));
        }

        private void VerifyBlockedPlacement()
        {
            var socket = game.Sockets[3];
            Require(socket.Occupant == null, "Blocked-placement fixture requires the empty wall socket.");
            for (int i = 0; i < 3; i++)
                Require(game.Sockets[i].Occupant != null, "Blocked-placement fixture requires the first three projects installed.");

            bool previousPlacement = game.FixedPlacement;
            int previousHits = game.Hits;
            int previousProgress = game.CompletedSteps;
            game.FixedPlacement = false;
            // This pose lies within the 0.26 m socket range while remaining in front of
            // both the wall and the thin blocker added at the FINAL installation pose.
            Vector3 point = socket.Position + Vector3.back * .23f;
            var cake = game.Spawn(Ingredient.Cake, point);
            GameObject blocker = null;
            bool installed = false;
            try
            {
                Step(point, 0f, 1);
                Step(point, .45f, 3);
                Physics.SyncTransforms();
                Require(!cake.HasObstruction && socket.CanPlace(cake),
                    "Wall placement was obstructed before the test blocker existed.");
                Require(socket.PreviewShape.gameObject.activeSelf && socket.PreviewShape.sharedMesh == cake.ShapeMesh,
                    "An unobstructed wall socket did not show the held cake preview.");
                Vector3 expectedPosition = socket.PreviewShape.transform.position;
                Quaternion expectedRotation = socket.PreviewShape.transform.rotation;

                blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                blocker.name = "Verification visible wall placement blocker";
                blocker.transform.position = expectedPosition;
                blocker.transform.localScale = new Vector3(.18f, .18f, .04f);
                Physics.SyncTransforms();
                Require(blocker.GetComponent<Renderer>().enabled && !blocker.GetComponent<Collider>().isTrigger,
                    "Placement blocker is not a visible solid obstacle.");
                Require(!cake.HasObstruction,
                    "Placement fixture accidentally overlaps the CURRENT held cake instead of only its destination.");
                Require(!socket.CanPlace(cake), "The socket accepts a destination occupied by a solid object.");
                Step(point, .45f, 2);
                Require(!socket.PreviewShape.gameObject.activeSelf && socket.PreviewShape.sharedMesh == null,
                    "A blocked socket still advertises a valid installation preview.");

                Vector3 heldBefore = cake.transform.position;
                game.ApplyButtons(true, false, false, false);
                Require(socket.Occupant == null && cake.Socket == null && Status().Contains("挡"),
                    "A installed a blocked item, fixed it in midair, or omitted the Chinese obstruction reason.");
                Step(heldBefore + Vector3.up * .15f, .45f, 6);
                Require(cake.transform.position.y > heldBefore.y + .12f,
                    "A rejected the socket but lost the grip or fixed the cake in midair.");
                Step(point, .45f, 6);
                Require(!cake.HasObstruction, "The held cake collided with the destination blocker during recovery.");

                blocker.SetActive(false);
                Physics.SyncTransforms();
                Require(socket.CanPlace(cake), "Removing the blocker did not reopen the placement destination.");
                Step(point, .45f, 2);
                Require(socket.PreviewShape.gameObject.activeSelf && socket.PreviewShape.sharedMesh == cake.ShapeMesh
                    && Vector3.Distance(socket.PreviewShape.transform.position, expectedPosition) < .001f,
                    "The valid preview did not return after removing the blocker.");
                game.ApplyButtons(true, false, false, false);
                Physics.SyncTransforms();
                Require(socket.Occupant == cake && cake.Socket == socket && cake.Body.isKinematic
                    && !cake.IsThrown && !cake.HasObstruction,
                    "Unblocked A placement did not create a stable, non-overlapping wall tile.");
                Require(Vector3.Distance(cake.transform.position, expectedPosition) < .001f
                    && Quaternion.Angle(cake.transform.rotation, expectedRotation) < .01f
                    && !socket.PreviewShape.gameObject.activeSelf,
                    "Installed wall geometry differs from its preview or leaves the ghost visible.");
                installed = true;
                Require(game.CompletedSteps == previousProgress + 1 && game.CompletedSteps == 5
                    && game.CurrentGoal == "蛋糕打靶" && game.Hits == previousHits,
                    "Installing the wall did not advance to 5/6 and the shooting task without altering hits.");
            }
            finally
            {
                if (blocker != null)
                {
                    blocker.SetActive(false);
                    Destroy(blocker);
                }
                game.ReleaseForTrackingChange();
                if (!installed && cake != null && !cake.IsBroken) cake.Break();
                game.FixedPlacement = previousPlacement;
                Physics.SyncTransforms();
            }
            Debug.Log("[Cabin Verify] PASS blocked socket hides preview, A retains grip with reason, clearing obstacle enables exact non-overlapping placement and 5/6 progress.");
        }

        private void VerifyThinRodRotation()
        {
            Vector3 center = new Vector3(35f, 6f, 0f);
            var fondant = game.Spawn(Ingredient.Fondant, center);
            fondant.Stretch(CabinMaterial.FondantLimit);
            fondant.ResolveOverlap();
            const float yaw = 7.4f;
            Quaternion target = Quaternion.Euler(0f, yaw, 0f);
            Quaternion middle = Quaternion.Euler(0f, yaw * .5f, 0f);
            var rodObject = new GameObject("Thin rod angular sweep regression");
            var rod = rodObject.AddComponent<SphereCollider>();
            rod.radius = .003f;
            rodObject.transform.position = center + middle * (Vector3.right * (CabinMaterial.FondantLimit * .5f));
            Physics.SyncTransforms();

            System.Func<bool> penetrates = () => fondant.GetComponentsInChildren<Collider>().Any(own =>
                Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                    rod, rod.transform.position, rod.transform.rotation, out _, out float depth) && depth > .0004f);
            try
            {
                Require(!penetrates(), "Thin rod fixture's initial pose is not clear.");
                fondant.transform.rotation = target;
                Require(!penetrates(), "Thin rod fixture's final pose is not clear.");
                fondant.transform.rotation = middle;
                Require(penetrates(), "Thin rod fixture does not intersect the intermediate angular path.");
                fondant.transform.rotation = Quaternion.identity;
                Physics.SyncTransforms();

                // The old 7.5-degree endpoint sampling jumps directly across this 6 mm rod.
                // Repetition also ensures a blocked angular interval cannot be bypassed on
                // the next frame using a smaller remaining angle.
                for (int frame = 0; frame < 12; frame++)
                {
                    fondant.Move(new Pose(center, target));
                    Require(!penetrates(), "Fondant ended inside the narrow angular obstacle.");
                    Require(Quaternion.Angle(fondant.transform.rotation, Quaternion.identity) < .05f,
                        "Fondant rotated through a narrow rod between two clear endpoint poses.");
                }

                rod.enabled = false;
                Physics.SyncTransforms();
                fondant.Move(new Pose(center, target));
                Require(Quaternion.Angle(fondant.transform.rotation, target) < .05f,
                    "Free-space rotation remained blocked after the rod was removed.");

                // A nearby, nonintersecting obstacle may touch a coarse envelope. Adaptive
                // refinement must still allow the turn, rather than locking the material.
                fondant.Move(new Pose(center, Quaternion.identity));
                rodObject.transform.position = center + Vector3.up * .026f +
                    middle * (Vector3.right * (CabinMaterial.FondantLimit * .5f));
                rod.enabled = true;
                Physics.SyncTransforms();
                Require(!penetrates(), "Near-miss fixture initially penetrates the material.");
                fondant.Move(new Pose(center, target));
                Require(!penetrates() && Quaternion.Angle(fondant.transform.rotation, target) < .05f,
                    "A clear near-miss rotation was rejected by a coarse envelope.");

                // Keep a box-shaped cake responsive near a support surface, too.
                rod.enabled = false;
                var cake = game.Spawn(Ingredient.Cake, center + Vector3.left * 2f);
                var shelfObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shelfObject.name = "Rotation support clearance regression";
                shelfObject.transform.position = cake.transform.position + Vector3.down * (.09f + .05f + .003f);
                shelfObject.transform.localScale = new Vector3(1f, .1f, 1f);
                Physics.SyncTransforms();
                try
                {
                    cake.Move(new Pose(cake.transform.position, Quaternion.Euler(0f, 30f, 0f)));
                    Require(Quaternion.Angle(cake.transform.rotation, Quaternion.Euler(0f, 30f, 0f)) < .05f,
                        "Conservative angular sweeps locked a clear cake turn above its support.");
                }
                finally
                {
                    cake.Break();
                    Destroy(cake.gameObject);
                    shelfObject.SetActive(false);
                    Destroy(shelfObject);
                }
            }
            finally
            {
                fondant.Break();
                Destroy(fondant.gameObject);
                rodObject.SetActive(false);
                Destroy(rodObject);
            }
            Debug.Log("[Cabin Verify] PASS thin-rod angular sweep, repeated blocked turns, obstacle removal, near miss and supported cake rotation.");
        }

        private void VerifyTrackingTimeoutDrop()
        {
            Vector3 point = new Vector3(-1.9f, 1.5f, -3.4f);
            var item = game.Spawn(Ingredient.Cake, point);
            Step(point, 0, 1);
            Step(point, .45f, 3);
            game.ProcessFrame(default, default, .5f);
            Require(!item.IsThrown && !item.Body.isKinematic && item.Body.useGravity && item.Body.velocity.sqrMagnitude < .001f,
                "A single lost controller left its material suspended or threw it.");
            item.Break();
            Debug.Log("[Cabin Verify] PASS single-controller tracking timeout drops naturally without throw velocity.");
        }

        private void VerifyWorkshopCompletion()
        {
            Require(game.Hits == 1 && game.CompletedSteps == 5, "Unexpected challenge progress before hit streak.");
            for (int count = 2; count <= 5; count++)
            {
                Vector3 point = new Vector3(-4, 2, -3);
                var cake = game.Spawn(Ingredient.Cake, point);
                cake.Launch(Vector3.forward * 3, Vector3.zero);
                game.ScoreHit(cake, point);
                game.ScoreHit(cake, point);
                Require(game.Hits == count && game.CompletedSteps == (count == 5 ? 6 : 5),
                    "Scoring a thrown cake twice counted duplicate hits or advanced too early.");
            }
            Require(game.CurrentGoal == "自由搭建" && game.Room.Instructions.text.Contains("6 / 6"),
                "All six challenges did not lead to free build mode.");
            Debug.Log("[Cabin Verify] PASS six challenges, five unique hits, completion display and free building.");
        }

        private void VerifyFourSupplies()
        {
            var supplies = (CabinMaterial[])typeof(CabinGame).GetField("supplyItems",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game);
            var timers = (float[])typeof(CabinGame).GetField("nextSupply",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game);
            var old = (CabinMaterial[])supplies.Clone();
            for (int i = 0; i < 4; i++)
            {
                Require(!old[i].HasObstruction, "Initial ingredient intersects tray " + i);
                old[i].Move(new Pose(new Vector3(-5f + i, 1.25f, -4.5f), Quaternion.identity), false);
                timers[i] = Time.time - .01f;
            }
            // Even the edge of a nearby construction must block spawning into it.
            var blocker = game.Spawn(Ingredient.ChocolateShard, game.Room.Supplies[1] + Vector3.right * .15f);
            Physics.SyncTransforms();
            game.MaintainSupplies();
            Require(supplies[1] == old[1], "Chocolate refilled through an obstacle at the tray edge.");
            blocker.Break();
            timers[1] = Time.time - .01f;
            Physics.SyncTransforms();
            game.MaintainSupplies();
            Physics.SyncTransforms();
            for (int i = 0; i < 4; i++)
            {
                Require(supplies[i] != old[i] && supplies[i].Kind == old[i].Kind &&
                    (supplies[i].transform.position - game.Room.Supplies[i]).sqrMagnitude < .00001f &&
                    !supplies[i].HasObstruction, "Failed clear-space refill at tray " + i);
                old[i].Break();
            }
            game.MaintainSupplies();
            Debug.Log("[Cabin Verify] PASS all four trays replenish without overlap and wait for an obstructed edge.");
        }

        private void VerifyOffsetGrip()
        {
            Vector3 center = new Vector3(1.8f, 1.6f, -3.7f);
            var stick = game.Spawn(Ingredient.Fondant, center);
            Vector3 left = center + new Vector3(-.1f, .02f, .05f);
            Vector3 right = center + new Vector3(.2f, -.025f, .06f);
            Step(left, 0f, 1, right, 0f);
            Step(left, .45f, 3, right, 0f);
            Step(left, .45f, 3, right, .45f);
            Require(Vector3.Distance(stick.transform.position, center) < .001f &&
                Quaternion.Angle(stick.transform.rotation, Quaternion.identity) < .1f,
                "An off-center second grip snapped the object to the hands' midpoint or axis.");
            Vector3 delta = Vector3.up * .15f;
            Step(left + delta, .45f, 5, right + delta, .45f);
            Require(Vector3.Distance(stick.transform.position, center + delta) < .002f &&
                Mathf.Abs(stick.Length - .3f) < .001f, "Two-hand translation changed the grip offset or length.");
            Step(left + delta, 0, 1, right + delta, 0);
            stick.Break();
            Debug.Log("[Cabin Verify] PASS asymmetric second grip preserves position, orientation and translation.");
        }

        private void VerifyRestoreClearance()
        {
            Vector3 center = new Vector3(1.9f, 1.62f, -3.6f);
            var cake = game.Spawn(Ingredient.Cake, center);
            cake.Compress(1, Vector3.zero, 1);
            var fixture = new GameObject("Restore gap");
            foreach (float side in new[] { -1f, 1f })
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(fixture.transform);
                wall.transform.position = center + Vector3.up * (side * .075f);
                wall.transform.localScale = new Vector3(1, .02f, 1);
            }
            Step(center, 0, 1);
            Step(center, .45f, 3);
            game.ApplyButtons(false, true, false, false);
            Require(!cake.IsBroken && cake.gameObject.activeSelf && !cake.HasObstruction && cake.Compression > .95f &&
                Status().Contains("空间不足"), "Restoring in a narrow gap destroyed or intersected the held cake.");
            fixture.SetActive(false);
            Destroy(fixture);
            Step(center + Vector3.up * .15f, .45f, 5);
            Require(cake.transform.position.y > center.y + .12f, "Blocked restore lost the grip.");
            game.ApplyButtons(false, true, false, false);
            var restored = game.Items.Last(x => x.Kind == Ingredient.Cake && !x.IsBroken);
            Require(cake.IsBroken && restored.Compression < .001f && !restored.HasObstruction,
                "Restore failed in open space after an initial rejection.");
            Step(restored.transform.position, 0, 2);
            restored.Break();
            Debug.Log("[Cabin Verify] PASS blocked restore preserves the old object and grip, then succeeds in open space.");
        }

        private void VerifyRestoreOriginalSizeAndTwoHandLock()
        {
            Vector3 point = new Vector3(-1.6f, 1.55f, -3.4f);
            Vector3 dimensions = new Vector3(.092f, .028f, .068f);
            var fragment = game.Spawn(Ingredient.ChocolateShard, point, dimensions);
            Step(point, 0, 1);
            Step(point, .45f, 3);
            game.ApplyButtons(false, true, false, false);
            var restoredFragment = game.Items.Last(item => !item.IsBroken && item.Kind == Ingredient.ChocolateShard);
            Require(restoredFragment != fragment && Vector3.Distance(restoredFragment.OriginalSize, dimensions) < .00001f,
                "B changed the original size of a chocolate fragment.");
            game.ReleaseForTrackingChange();
            restoredFragment.Break();

            point = new Vector3(0, 1.6f, -3.4f);
            var cake = game.Spawn(Ingredient.Cake, point);
            var released = new CabinGrip(point, Quaternion.identity, Vector3.zero, 0, isController: true, pressure: 0);
            var right = new CabinGrip(point, Quaternion.identity, Vector3.zero, .45f, isController: true, pressure: 1);
            game.ProcessFrame(released, released, Frame);
            for (int i = 0; i < 20; i++) game.ProcessFrame(default, right, Frame);
            Require(cake.Compression > .7f, "Right-hand restoration fixture was not deformed.");
            game.ApplyButtons(false, true, false, false);
            var restored = game.Items.Last(item => !item.IsBroken && item.Kind == Ingredient.Cake);
            var left = new CabinGrip(point + Vector3.left * .04f, Quaternion.identity, Vector3.zero, .45f,
                isController: true, pressure: 0);
            for (int i = 0; i < 20; i++) game.ProcessFrame(left, right, Frame);
            Require(restored.Compression < .001f,
                "Joining with the other hand bypassed B's held-trigger lock or re-applied close-hand compression.");
            Vector3 before = restored.transform.position;
            // Only the new primary hand moves; carrying still uses both hand anchors
            // even while the original right hand's trigger is locked.
            left = new CabinGrip(left.Position + Vector3.up * .20f, Quaternion.identity, Vector3.zero, .45f,
                isController: true, pressure: 0);
            game.ProcessFrame(left, right, Frame);
            Require(Mathf.Abs(restored.transform.position.y - before.y - .10f) < .015f,
                "The deformation lock stopped averaging the two hand carry positions.");
            left = new CabinGrip(point + Vector3.left * .15f, Quaternion.identity, Vector3.zero, .45f,
                isController: true, pressure: 0);
            right = new CabinGrip(point + Vector3.right * .15f, Quaternion.identity, Vector3.zero, .45f,
                isController: true, pressure: 0);
            game.ProcessFrame(left, right, Frame);
            right = new CabinGrip(right.Position, Quaternion.identity, Vector3.zero, .45f, isController: true, pressure: 1);
            for (int i = 0; i < 20; i++) game.ProcessFrame(left, right, Frame);
            Require(restored.Compression > .7f, "Releasing then pressing the restored hand's trigger did not unlock deformation.");
            game.ReleaseForTrackingChange();
            restored.Break();
            Debug.Log("[Cabin Verify] PASS shard original dimensions and B pressure lock across a second-hand join, two-hand carry and rearm.");
        }

        private void VerifyPlacementRefusalKeepsHolding()
        {
            var socket = game.Sockets[0];
            var oldOccupant = socket.Occupant;
            if (oldOccupant != null) oldOccupant.Hold();
            Vector3 point = socket.Position + Vector3.up * .5f;
            var cake = game.Spawn(Ingredient.Cake, point);
            try
            {
                Step(point, 0, 1);
                Step(point, .45f, 3);
                Step(socket.Position, .45f, 8);
                Require(cake.Compression < .001f, "Placement refusal fixture was unexpectedly compressed.");
                Vector3 before = cake.transform.position;
                game.ApplyButtons(true, false, false, false);
                Require(socket.Occupant == null && (Status().Contains("压") || Status().Contains("捏")),
                    "A gave no specific Chinese reason for an uncompressed cake at the seat socket.");
                Step(before + Vector3.up * .25f, .45f, 6);
                Require(cake.transform.position.y > before.y + .18f,
                    "An unsuitable item was fixed in midair instead of staying held after A.");
            }
            finally
            {
                game.ReleaseForTrackingChange();
                cake.Break();
                if (oldOccupant != null && !oldOccupant.IsBroken) socket.Place(oldOccupant);
            }
            Debug.Log("[Cabin Verify] PASS A rejects unmet project conditions with a Chinese reason and retains the grip.");
        }

        private void VerifyMaterialBudget()
        {
            game.ReleaseForTrackingChange();
            game.MaintainSupplies();
            var room = (CabinRoom)typeof(CabinGame).GetField("room", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).GetValue(game);
            var supplies = (CabinMaterial[])typeof(CabinGame).GetField("supplyItems", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).GetValue(game);
            var due = (float[])typeof(CabinGame).GetField("nextSupply", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).GetValue(game);
            var installed = game.Sockets.Select(socket => socket.Occupant).ToArray();
            var created = new List<CabinMaterial>();
            Vector3 point = new Vector3(-3.9f, 1.5f, -3.5f);
            var fixedItem = game.Spawn(Ingredient.Cake, point);
            created.Add(fixedItem);
            Step(point, 0, 1);
            Step(point, .45f, 3);
            game.ApplyButtons(true, false, false, false);
            var held = game.Spawn(Ingredient.Cake, point + Vector3.right * .5f);
            created.Add(held);
            Step(held.transform.position, 0, 1);
            Step(held.transform.position, .45f, 3);
            var oldSupply = supplies[0];
            Require(oldSupply != null, "Supply-budget fixture has no source tray item.");
            oldSupply.Move(new Pose(new Vector3(-4.5f, .8f, -3.9f), Quaternion.identity), false);
            while (game.Items.Count < 64)
            {
                int index = created.Count;
                created.Add(game.Spawn(Ingredient.ChocolateShard,
                    new Vector3(3.5f + (index % 5) * .12f, .5f + (index / 25) * .15f, -3.7f + ((index / 5) % 5) * .12f)));
            }
            Require(game.Items.Count == 64, "Supply-budget fixture did not reach the exact cap.");
            Physics.SyncTransforms();
            due[0] = Mathf.Max(.0001f, Time.time - .001f);
            game.MaintainSupplies();
            Require(supplies[0] != null && supplies[0] != oldSupply &&
                Vector3.Distance(supplies[0].transform.position, room.Supplies[0]) < .005f && game.Items.Count <= 64,
                "A world at exactly 64 props did not recycle a loose prop and replenish its empty tray.");
            Require(!fixedItem.IsBroken && fixedItem.Body.isKinematic && !held.IsBroken,
                "Replenishment recycled an A-fixed construction or a held item.");
            for (int i = 0; i < installed.Length; i++)
                Require(game.Sockets[i].Occupant == installed[i], "Replenishment removed an installed project part.");
            Vector3 heldBefore = held.transform.position;
            Step(heldBefore + Vector3.up * .18f, .45f, 5);
            Require(held.transform.position.y > heldBefore.y + .12f, "A protected held prop lost its grip during recycling.");
            game.ReleaseForTrackingChange();
            foreach (var item in created) if (item != null && !item.IsBroken) item.Break();
            game.MaintainSupplies();
            Debug.Log("[Cabin Verify] PASS exact-cap replenishment protects active grips, installed parts and A-fixed constructions.");
        }

        private void VerifyDeformationIntegrity()
        {
            var fondant = game.Spawn(Ingredient.Fondant, new Vector3(22, 8, 0));
            var mesh = fondant.GetComponent<MeshFilter>().sharedMesh;
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            for (int i = 0; i < 300; i++) fondant.Stretch(.2f + (i % 10) * .05f);
            Require(fondant.GetComponent<MeshFilter>().sharedMesh == mesh &&
                Resources.FindObjectsOfTypeAll<Mesh>().Length == meshes && mesh.vertexCount == 232,
                "Repeated deformation allocated extra meshes or changed the fondant topology.");
            fondant.Stretch(.8f);
            fondant.Bend(3, new Vector3(.28f, .22f, .05f));
            fondant.Thin(1f, 1f);
            for (int frame = 0; frame < 30; frame++)
            {
                Vector3 anchor = fondant.transform.InverseTransformPoint(fondant.EndWorldPosition(0));
                fondant.Bend(3, anchor + new Vector3(.02f, .65f + .03f * Mathf.Sin(frame), .04f));
                if (frame == 15) fondant.transform.rotation = Quaternion.Euler(90, 20, 0);
                Physics.SyncTransforms();
                foreach (var vertex in mesh.vertices)
                    Require(FiniteVector(vertex) && fondant.DistanceFrom(fondant.transform.TransformPoint(vertex)) < .001f,
                        "Curved or vertical fondant visual surface escaped its collision envelope.");
                foreach (var normal in mesh.normals)
                    Require(FiniteVector(normal) && normal.sqrMagnitude > .5f, "Fondant bend collapsed a surface ring.");
            }
            float length = fondant.Length;
            fondant.Stretch(float.NaN);
            fondant.Thin(float.PositiveInfinity, 1);
            fondant.Bend(3, new Vector3(float.NaN, 0, 0));
            Require(Mathf.Abs(length - fondant.Length) < .0001f && mesh.vertices.All(FiniteVector),
                "Invalid deformation input corrupted the material.");
            fondant.Stretch(-100);
            Require(Mathf.Abs(fondant.Length - CabinMaterial.FondantMinimum) < .0001f, "Fondant minimum length was not enforced.");
            fondant.Stretch(100);
            Require(Mathf.Abs(fondant.Length - CabinMaterial.FondantLimit) < .0001f, "Fondant maximum length was not enforced.");
            fondant.Break();

            Vector3 center = new Vector3(22, 8, 3);
            var fixture = new GameObject("Narrow deformation regression");
            var walls = new List<Collider>();
            foreach (float side in new[] { -1f, 1f })
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(fixture.transform);
                wall.transform.position = center + Vector3.right * (side * .155f);
                wall.transform.localScale = new Vector3(.02f, 1, 1);
                walls.Add(wall.GetComponent<Collider>());
            }
            var cake = game.Spawn(Ingredient.Cake, center);
            cake.ResolveOverlap();
            cake.Compress(1f, Vector3.zero, 1);
            cake.ResolveOverlap();
            Physics.SyncTransforms();
            Require(Mathf.Abs(cake.transform.position.x - center.x) < .01f && cake.LocalBounds.size.x < .29f,
                "Cake expanded through the walls of a narrow gap instead of retaining a fitting shape.");
            var own = cake.GetComponent<Collider>();
            foreach (var wall in walls)
                Require(!Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                    wall, wall.transform.position, wall.transform.rotation, out _, out float depth) || depth < .001f,
                    "Rejected deformation left the cake penetrating a wall.");
            cake.Break();
            fixture.SetActive(false);
            Destroy(fixture);
            fixture = new GameObject("Material depenetration sweep regression");
            center = new Vector3(25, 8, 3);
            var barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.SetParent(fixture.transform);
            barrier.transform.position = center;
            barrier.transform.localScale = new Vector3(.01f, 2, 2);
            cake = game.Spawn(Ingredient.Cake, center + Vector3.left * .15f);
            cake.ResolveOverlap();
            var pusher = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pusher.transform.SetParent(fixture.transform);
            pusher.transform.position = center + Vector3.left * .38f;
            pusher.transform.localScale = new Vector3(.46f, 1, 1);
            for (int frame = 0; frame < 12; frame++) cake.ResolveOverlap();
            Require(cake.Surface.bounds.max.x <= center.x - .005f + .001f,
                "A moving prop ejected a material through a 1 cm wall during depenetration.");
            pusher.GetComponent<Collider>().enabled = false;
            cake.Move(new Pose(center + Vector3.left * .6f, Quaternion.identity));
            Require(cake.transform.position.x < center.x - .55f,
                "A material failed to withdraw after the squeezing prop was removed.");
            cake.Break();
            fixture.SetActive(false);
            Destroy(fixture);
            Debug.Log("[Cabin Verify] PASS reusable fondant mesh, vertical curve collision envelope, finite inputs and narrow-gap deformation rollback.");
        }

        private static bool FiniteVector(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);

        private void VerifyCakeAndSeat()
        {
            Vector3 start = new Vector3(-0.4f, 1.25f, -1.35f);
            var cake = game.Spawn(Ingredient.Cake, start);
            float originalHeight = cake.LocalBounds.size.y;
            Step(start, .42f, 5);
            Require(cake.Compression < .001f, "Light grip accidentally compressed the cake.");
            Vector3 moved = start + Vector3.up * .16f;
            Step(moved, .92f, 20);
            Require(Vector3.Distance(cake.transform.position, moved) < .005f, "Cake did not follow the hand.");
            float compressedHeight = cake.LocalBounds.size.y;
            Require(compressedHeight < originalHeight * .76f, "Cake geometry did not compress.");
            Step(moved, 0f, 2);
            Require(Mathf.Abs(cake.LocalBounds.size.y - compressedHeight) < .0001f, "Cake did not keep its shape.");
            Require(cake.Body.isKinematic, "Slow release did not place the cake.");
            Step(moved, .43f, 5);
            var socket = game.Sockets[0];
            Step(moved + Vector3.up * .65f, .44f, 8);
            Step(socket.Position + Vector3.up * 1.4f, .44f, 8);
            Step(socket.Position, .44f, 22);
            var ghost = socket.PreviewShape;
            Require(ghost.gameObject.activeInHierarchy && ghost.sharedMesh == cake.ShapeMesh &&
                ghost.GetComponent<Collider>() == null &&
                ghost.GetComponent<Renderer>().sharedMaterial.shader.name == "CharliesCabin/PlacementPreview",
                "Matching seat lacked a non-physical preview of the current cake mesh.");
            Pose preview = new Pose(ghost.transform.position, ghost.transform.rotation);
            Step(socket.Position, 0f, 3);
            Require(socket.Occupant == cake && cake.Socket == socket, "Compressed cake did not snap into chair seat.");
            Require(!ghost.gameObject.activeSelf && ghost.sharedMesh == null &&
                Vector3.Distance(cake.transform.position, preview.position) < .001f &&
                Quaternion.Angle(cake.transform.rotation, preview.rotation) < .1f &&
                Mathf.Abs(cake.Surface.bounds.min.y - .578f) < .001f &&
                game.CompletedSteps == 1 && game.CurrentGoal == "翻糖扶手",
                "Seat snap disagreed with its preview, left a gap, or failed to advance the task.");
            Debug.Log("[Cabin Verify] PASS live non-colliding seat preview predicts final placement and clears on release.");
            Debug.Log($"[Cabin Verify] PASS cake grip, deformation, retained height {compressedHeight:F3} m and seat snap.");
        }

        private void VerifyFondantAndChair()
        {
            Vector3 start = new Vector3(.71f, 1.16f, -1.25f);
            var fondant = game.Spawn(Ingredient.Fondant, start);
            Vector3 left = start + Vector3.left * .12f;
            Vector3 right = start + Vector3.right * .12f;
            Step(left, .45f, 4, right, .45f);
            left = start + Vector3.left * .33f;
            right = start + Vector3.right * .33f;
            Step(left, .46f, 8, right, .46f);
            Require(fondant.Length > .60f, "Two hands did not extend the fondant.");
            Step(left, .46f, 1, right, 0f);
            Step(left, .80f, 2);
            Vector3 arcEnd = left + new Vector3(.07f, .22f, .06f);
            for (int j = 1; j <= 9; j++)
                Step(Vector3.Lerp(left, arcEnd, j / 9f), .80f, 1);
            Require(fondant.CurveBend > .017f && fondant.Length >= CabinMaterial.ArmLength, "Fondant shape was not bent and long enough.");

            float expectedCurve = fondant.CurveBend;
            Vector3 newGrip = arcEnd + game.Sockets[1].Position - fondant.Surface.bounds.center;
            Step(arcEnd, .45f, 2);
            Step(arcEnd + Vector3.up * 1.1f, .43f, 8);
            Step(newGrip + Vector3.up * 1.1f, .43f, 8);
            Step(newGrip, .43f, 22);
            var arm = game.Sockets[1];
            Require(arm.PreviewShape.gameObject.activeSelf && arm.PreviewShape.sharedMesh == fondant.ShapeMesh,
                "The curved armrest did not use its actual bent mesh for the preview.");
            var armPreview = new Pose(arm.PreviewShape.transform.position, arm.PreviewShape.transform.rotation);
            Step(newGrip, 0f, 3);
            Require(game.Sockets[1].Occupant == fondant && game.ChairFinished && !fondant.HasObstruction, "Armrest did not snap cleanly or complete chair.");
            Require(Mathf.Abs(fondant.EndWorldPosition(0).y - fondant.EndWorldPosition(3).y) < .001f,
                "The two installed armrest endpoints are not level.");
            Require(Mathf.Abs(fondant.CurveBend - expectedCurve) < .001f, "Fondant curve changed on release.");
            Require(Vector3.Distance(armPreview.position, fondant.transform.position) < .001f &&
                Quaternion.Angle(armPreview.rotation, fondant.transform.rotation) < .1f &&
                !arm.PreviewShape.gameObject.activeSelf && game.CompletedSteps == 2 && game.CurrentGoal == "巧克力碎裂",
                "Armrest pose differed from the preview or the next challenge is stale.");
            Vector3 grip = fondant.EndWorldPosition(0);
            Step(grip, .45f, 3);
            Require(arm.Occupant == null && game.CompletedSteps == 1 && !game.ChairFinished && game.CurrentGoal == "翻糖扶手",
                "Removing an installed arm did not reopen its challenge.");
            Step(grip, 0f, 3);
            Require(arm.Occupant == fondant && game.CompletedSteps == 2 && game.ChairFinished,
                "Reattaching an arm failed to restore chair completion.");
            Debug.Log($"[Cabin Verify] PASS fondant stretch and bend ({fondant.Length:F3} m), chair completion, removal and reinstallation.");
        }

        private void VerifyChocolate()
        {
            Vector3 position = new Vector3(0f, 1.2f, -1.37f);
            var bar = game.Spawn(Ingredient.Chocolate, position);
            Step(position, .77f, 18);
            Require(bar.CrackAmount > .29f && !bar.IsBroken, "Chocolate did not reveal cracks before fragmentation.");
            Step(position, 1f, 25);
            Require(bar.IsBroken, "Chocolate did not break under a full squeeze.");
            Require(game.CompletedSteps == 3 && game.CurrentGoal == "巧克力桌面",
                "Breaking chocolate did not advance to the table task.");
            Require(game.Items.Count(item => item.Kind == Ingredient.ChocolateShard) == 9, "Unexpected chocolate fragment count.");
            Step(position, 0f, 3);
            Debug.Log("[Cabin Verify] PASS chocolate crack progression and nine physical fragments.");
        }

        private void VerifyTrackingLossAndRelease()
        {
            Vector3 position = new Vector3(-1.22f, 1.42f, -1.4f);
            var cake = game.Spawn(Ingredient.Cake, position);
            Step(position, .45f, 5);
            game.ProcessFrame(default, default, .15f);
            Require(!cake.IsThrown && Vector3.Distance(cake.transform.position, position) < .01f,
                "Short tracking loss moved the cake or released it.");
            Step(position + Vector3.right * .15f, .45f, 1);
            Require(Vector3.Distance(cake.transform.position, position) > .11f, "Grip was lost after a brief tracking drop.");
            game.ProcessFrame(default, default, .5f);
            Require(!cake.IsThrown, "Tracking loss incorrectly threw the cake.");
            Step(cake.transform.position, 0f, 2);
            Debug.Log("[Cabin Verify] PASS tracking interruption does not cause a throw.");
        }

        private void BeginTargetTest()
        {
            var target = game.Targets[0].AimPoint;
            Vector3 start = target + new Vector3(0, .08f, -.96f);
            var shot = game.Spawn(Ingredient.Cake, start);
            // Previous safety checks intentionally require releasing a stale held
            // grip. Begin this independent throw with a real release-then-grab edge.
            Step(start, 0f, 1);
            Step(start, .45f, 4);
            for (int i = 1; i <= 5; i++)
                Step(start + Vector3.forward * (i * .118f), .45f, 1);
            Step(start + Vector3.forward * .70f, 0f, 1);
            Require(shot.IsThrown && !shot.Body.isKinematic, "Fast grip release did not create a physical throw.");
            Debug.Log("[Cabin Verify] PASS fast release creates a physical throw.");
        }

        private void VerifyCollisionAndGravity()
        {
            var cake = game.Spawn(Ingredient.Cake, new Vector3(0, 1.35f, -3f));
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0, 1.35f, -2.5f);
            wall.transform.localScale = new Vector3(1f, 1f, .1f);
            Physics.SyncTransforms();
            cake.Move(new Pose(new Vector3(0, 1.35f, -2f), Quaternion.identity));
            Require(cake.Surface.bounds.max.z < -2.54f, "Held material passed through an obstacle.");
            wall.SetActive(false);
            Destroy(wall);
            cake.Drop();
            Require(!cake.Body.isKinematic && cake.Body.useGravity && !cake.IsThrown,
                "Natural placement must enable gravity without counting as a throw.");
            gravityProbe = cake;
            var controlled = game.Spawn(Ingredient.Cake, new Vector3(1f, 1.4f, -2.7f));
            var gentle = new CabinGrip(controlled.transform.position, Quaternion.identity, Vector3.zero, 1f,
                isController: true, pressure: 0f);
            game.ProcessFrame(gentle, default, .1f);
            Require(controlled.Compression < .001f, "Controller grip should carry without squeezing.");
            var squeeze = new CabinGrip(controlled.transform.position, Quaternion.identity, Vector3.zero, 1f,
                isController: true, pressure: 1f);
            for (int i = 0; i < 10; i++) game.ProcessFrame(squeeze, default, .1f);
            Require(controlled.Compression > .7f, "Trigger did not deform the held material.");
            game.ProcessFrame(new CabinGrip(controlled.transform.position, Quaternion.identity, Vector3.zero, 0f), default, .1f);
            Debug.Log("[Cabin Verify] PASS obstacle sweep, gravity placement and independent grip/trigger.");
        }

        private void Step(Vector3 position, float strength, int frames, Vector3? other = null, float otherStrength = 0f)
        {
            var left = new CabinGrip(position, Quaternion.identity, Vector3.zero, strength);
            var right = other.HasValue ? new CabinGrip(other.Value, Quaternion.identity, Vector3.zero, otherStrength) : default;
            for (int count = 0; count < frames; count++)
                game.ProcessFrame(left, right, Frame);
        }

        private void VerifyAudio()
        {
            foreach (CabinSound sound in System.Enum.GetValues(typeof(CabinSound)))
            {
                var clip = Resources.Load<AudioClip>("CabinAudio/" + sound);
                Require(clip != null && clip.samples > 0 && clip.channels == 1, "Missing mono effect " + sound);
                var samples = new float[clip.samples];
                Require(clip.GetData(samples, 0), "Cannot decode audio " + sound);
                Require(samples.All(value => !float.IsNaN(value) && Mathf.Abs(value) < .99f), "Clipped audio " + sound);
                Require(samples.Any(value => Mathf.Abs(value) > .05f), "Silent audio " + sound);
            }
            var root = new GameObject("Audio verification");
            var effects = new CabinAudio(root.transform);
            Vector3 position = new Vector3(-2, 1, 1);
            Require(effects.Play(CabinSound.Pickup, position), "First sound was suppressed.");
            Require(!effects.Play(CabinSound.Pickup, position), "Sound cooldown failed.");
            Require(root.GetComponentsInChildren<AudioSource>().Any(source => source.clip != null &&
                source.transform.position == position && source.spatialBlend == 1f), "Sound position was not set.");
            root.SetActive(false);
            Destroy(root);
            Debug.Log("[Cabin Verify] PASS twelve audio assets, spatial source and cooldown.");
        }

        private void VerifyRoomPhysics()
        {
            Require(Vector3.Distance(Physics.gravity, new Vector3(0, -9.81f, 0)) < .01f, "Unexpected gravity.");
            var bench = GameObject.Find("Workbench").GetComponent<Collider>();
            var block = game.Spawn(Ingredient.Cake, new Vector3(.85f, 1.6f, -.25f));
            block.Compress(1f, Vector3.zero, 1f);
            var box = block.GetComponent<BoxCollider>();
            Require(Vector3.Distance(box.size, block.LocalBounds.size) < .001f, "Cake collider did not deform.");
            block.Move(new Pose(new Vector3(.85f, .4f, -.25f), Quaternion.Euler(15, 30, 20)));
            Require(!Physics.ComputePenetration(box, box.transform.position, box.transform.rotation, bench,
                bench.transform.position, bench.transform.rotation, out _, out float depth) || depth < .003f,
                "Compressed rotated cake overlaps the workbench.");
            block.Break();
            rightWall = GameObject.Find("Right wall").GetComponent<Collider>();
            var wallBlock = game.Spawn(Ingredient.Cake, new Vector3(5.7f, 1.5f, -1f));
            wallBlock.Move(new Pose(new Vector3(7f, 1.5f, -1f), Quaternion.identity));
            Require(wallBlock.Surface.bounds.max.x <= rightWall.bounds.min.x + .01f, "Held cake crossed the room wall.");
            wallBlock.Break();
            var rotating = game.Spawn(Ingredient.Chocolate, new Vector3(rightWall.bounds.min.x - .145f, 1.5f, -1.7f));
            rotating.transform.rotation = Quaternion.Euler(0, 90, 0);
            Physics.SyncTransforms();
            Quaternion requested = Quaternion.Euler(0, 270, 0);
            rotating.Move(new Pose(rotating.transform.position, requested));
            Require(Quaternion.Angle(rotating.transform.rotation, requested) > 10f,
                "Rapid rotation crossed the wall between two clear end poses.");
            rotating.Break();
            Debug.Log("[Cabin Verify] PASS rapid rotation is blocked by intermediate wall contact.");
            var fondant = game.Spawn(Ingredient.Fondant, new Vector3(0, 1.5f, -4f));
            fondant.Stretch(.8f);
            fondant.Bend(3, new Vector3(.28f, .22f, .05f));
            fondant.Thin(1f, 1f);
            Physics.SyncTransforms();
            foreach (Vector3 vertex in fondant.GetComponent<MeshFilter>().sharedMesh.vertices)
                Require(fondant.DistanceFrom(fondant.transform.TransformPoint(vertex)) < .018f,
                    "Bent fondant mesh extended too far beyond its collision shape.");
            fondant.Break();
            Vector3 dropPoint = new Vector3(-4.8f, 1.3f, -2.5f);
            naturalDrop = game.Spawn(Ingredient.Cake, dropPoint);
            game.FixedPlacement = false;
            Step(dropPoint, .45f, 5);
            Step(dropPoint, 0f, 1);
            Require(!naturalDrop.Body.isKinematic && naturalDrop.Body.useGravity && !naturalDrop.IsThrown,
                "Normal grip release did not create a gravity drop.");
            game.FixedPlacement = true;
            fastWallShot = game.Spawn(Ingredient.Cake, new Vector3(5.6f, 1.5f, -2f));
            fastWallShot.Launch(Vector3.right * 8f, Vector3.zero);
            Debug.Log("[Cabin Verify] PASS gravity value, deformed collider, rotated table contact, room wall and bent fondant colliders.");
        }

        private void VerifyHandBoundaries()
        {
            var fixture = new GameObject("Hand boundary regression fixtures");
            var material = new Material(Shader.Find("Standard"));
            Vector3 center = new Vector3(30, 5, 0);
            var walls = new List<Collider>();
            System.Func<Vector3, Vector3, Collider> box = (offset, size) =>
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.transform.SetParent(fixture.transform);
                obj.transform.position = center + offset;
                obj.transform.localScale = size;
                var collider = obj.GetComponent<Collider>();
                walls.Add(collider);
                return collider;
            };
            box(Vector3.zero, new Vector3(.01f, 3, 3));
            box(new Vector3(-.6f, 0, .4f), new Vector3(1.2f, 3, .01f));
            var hand = new CabinHand(fixture.transform, 0, material);
            Require(hand.HasSkinnedModel, "Official left skinned hand asset was not loaded.");
            System.Action<Vector3, Quaternion, float> move = (offset, rotation, grip) =>
            {
                hand.Update(new CabinGrip(center + offset, rotation, Vector3.forward, grip,
                    isController: true, pressure: grip), true);
                RequireHandClear(hand, walls);
            };
            move(new Vector3(-.4f, 0, 0), Quaternion.identity, 0);
            VerifySkinEnvelope(hand);
            move(new Vector3(1f, 0, 0), Quaternion.identity, 0);
            Require(hand.Position.x < center.x - .03f, "Hand tunneled through a 1 cm wall in a single frame.");
            float height = hand.Position.y;
            move(new Vector3(.8f, .3f, .8f), Quaternion.identity, 0);
            Require(hand.Position.y > height + .2f && hand.Position.z < center.z + .4f,
                "Hand failed to slide along a wall or escaped the corner.");
            hand.Update(default, true);
            Require(!hand.Visible, "Untracked hand remained visible.");
            move(new Vector3(.8f, .3f, .8f), Quaternion.identity, 1);
            Require(hand.Position.x < center.x && hand.Position.z < center.z + .4f,
                "Tracking recovery teleported the hand through the corner.");
            move(new Vector3(-.4f, 0, 0), Quaternion.identity, 0);
            Require(hand.Position.x < center.x - .35f, "Hand could not withdraw from contact.");

            // Both endpoint orientations are clear; the extended fingers cross the wall mid-rotation.
            var rotatingHand = new CabinHand(fixture.transform, 1, material);
            Require(rotatingHand.HasSkinnedModel, "Official right skinned hand asset was not loaded.");
            rotatingHand.Update(new CabinGrip(center + Vector3.left * .4f, Quaternion.identity, Vector3.forward, 0), true);
            Transform handRoot = rotatingHand.ContactParts[0].transform.parent;
            System.Func<float, float> rightExtent = angle =>
            {
                handRoot.rotation = Quaternion.Euler(0, angle, 0);
                return rotatingHand.ContactParts.Max(part =>
                {
                    Vector3 half = Vector3.Scale(part.size, part.transform.lossyScale) * .5f;
                    return part.transform.position.x - handRoot.position.x + Mathf.Abs(part.transform.right.x) * half.x +
                        Mathf.Abs(part.transform.up.x) * half.y + Mathf.Abs(part.transform.forward.x) * half.z;
                });
            };
            // Derive a clear-endpoint sweep from the actual skinned hand proxies,
            // rather than assuming the old primitive fingers point along one axis.
            float peakAngle = 0;
            float middle = float.NegativeInfinity;
            for (int angle = 0; angle < 360; angle += 5)
            {
                float extent = rightExtent(angle);
                if (extent > middle) { middle = extent; peakAngle = angle; }
            }
            float startAngle = peakAngle - 80f;
            float endAngle = peakAngle + 80f;
            Quaternion startRotation = Quaternion.Euler(0, startAngle, 0);
            Quaternion endRotation = Quaternion.Euler(0, endAngle, 0);
            float ends = Mathf.Max(rightExtent(startAngle), rightExtent(endAngle));
            Require(middle > ends + .004f, "Rotation fixture does not isolate intermediate finger contact.");
            handRoot.position = center + Vector3.left * (.005f + (ends + middle) * .5f);
            handRoot.rotation = endRotation;
            RequireHandClear(rotatingHand, walls);
            handRoot.rotation = startRotation;
            RequireHandClear(rotatingHand, walls);
            handRoot.rotation = Quaternion.Euler(0, peakAngle, 0);
            Physics.SyncTransforms();
            Require(rotatingHand.ContactParts.Any(part => Physics.ComputePenetration(part,
                part.transform.position, part.transform.rotation, walls[0], walls[0].transform.position,
                walls[0].transform.rotation, out _, out float depth) && depth > .001f),
                "Rotation fixture lacks an actual intermediate physics contact.");
            handRoot.rotation = startRotation;
            Vector3 rootBefore = handRoot.position;
            // A bounded-per-frame rotation must still stop at the intermediate
            // collision after enough updates to reach a clear endpoint otherwise.
            for (int frame = 0; frame < 12; frame++)
            {
                rotatingHand.Update(new CabinGrip(rootBefore + endRotation * new Vector3(0, 0, .025f),
                    endRotation, Vector3.forward, 0), true);
                RequireHandClear(rotatingHand, walls);
            }
            Debug.Log($"[Cabin Verify] finger rotation boundary: start {rootBefore}, end {handRoot.position}, yaw {handRoot.eulerAngles.y:F2}.");
            Require(Quaternion.Angle(handRoot.rotation, endRotation) > 10,
                "Finger rotation skipped across an intermediate wall contact.");
            var occludedCake = game.Spawn(Ingredient.Cake, center + Vector3.right * .25f);
            Vector3 occludedPosition = occludedCake.transform.position;
            game.ProcessFrame(new CabinGrip(center + Vector3.left * .035f, Quaternion.identity, Vector3.zero, .5f), default, Frame);
            game.ProcessFrame(new CabinGrip(center + Vector3.left * .3f, Quaternion.identity, Vector3.zero, .5f), default, Frame);
            Require(Vector3.Distance(occludedPosition, occludedCake.transform.position) < .001f,
                "Near-grab selected a material through a solid wall.");
            occludedCake.Break();
            game.ProcessFrame(new CabinGrip(center, Quaternion.identity, Vector3.zero, 0), default, Frame);
            foreach (var wall in walls) wall.enabled = false;
            walls.Clear();

            var table = box(new Vector3(0, -.5f, 0), new Vector3(1, .03f, 1));
            move(new Vector3(-.2f, .2f, 0), Quaternion.identity, 0);
            move(new Vector3(-.2f, -1.2f, 0), Quaternion.identity, 0);
            Physics.SyncTransforms();
            Require(hand.ContactParts.All(part => part.bounds.min.y >= table.bounds.max.y - .001f),
                "A finger or wrist went below the table surface.");
            Vector3 restingContact = hand.Position;
            for (int frame = 0; frame < 20; frame++)
            {
                move(new Vector3(-.2f, -1.2f, 0), Quaternion.identity, 0);
                Require(Vector3.Distance(hand.Position, restingContact) < .002f,
                    "Stationary table contact drifted or jittered more than 2 mm.");
            }
            for (int frame = 0; frame < 20; frame++)
                move(new Vector3(-.2f + frame * .014f, -.8f, 0), Quaternion.Euler(0, frame * 4, 0), frame % 2);
            table.enabled = false;
            walls.Clear();

            var cake = game.Spawn(Ingredient.Cake, center);
            walls.Add(cake.GetComponent<Collider>());
            var graspHand = new CabinHand(fixture.transform, 1, material);
            graspHand.Update(new CabinGrip(center + Vector3.back * .5f, Quaternion.identity, Vector3.forward, 0), true);
            graspHand.Update(new CabinGrip(center + Vector3.forward * .5f, Quaternion.identity, Vector3.forward, .5f), true);
            RequireHandClear(graspHand, walls);
            Require(graspHand.Position.z < cake.Surface.bounds.min.z, "Glove passed through a grabbable cake.");
            var contactGrip = graspHand.Constrained(new CabinGrip(center, Quaternion.identity, Vector3.forward, .5f,
                isController: true, pressure: .15f));
            Require(contactGrip.Valid && cake.DistanceFrom(contactGrip.Position) < .15f,
                "Contact boundary made a reachable cake impossible to grab.");
            game.ProcessFrame(contactGrip, default, Frame);
            Vector3 lifted = contactGrip.Position + Vector3.up * .25f;
            game.ProcessFrame(new CabinGrip(lifted, Quaternion.identity, Vector3.forward, .5f,
                isController: true, pressure: .15f), default, Frame);
            graspHand.Update(new CabinGrip(lifted, Quaternion.identity, Vector3.forward, .5f), true);
            Require(cake.transform.position.y > center.y + .15f, "Contact-constrained pickup did not lift the cake.");
            RequireHandClear(graspHand, walls);
            // Deformation and incoming materials must also be resolved when tracking is stationary.
            cake.transform.position = graspHand.Position;
            Physics.SyncTransforms();
            graspHand.Update(new CabinGrip(lifted, Quaternion.identity, Vector3.forward, 1), true);
            RequireHandClear(graspHand, walls);
            cake.Break();
            game.ProcessFrame(default, default, Frame);
            walls.Clear();
            // A moving prop can invalidate all stored poses. Re-seeding from the
            // player's clear side must recover, without showing a hand inside it.
            var enclosing = box(graspHand.Position - center, Vector3.one * 1.8f);
            Vector3 safe = center + new Vector3(0, .6f, -1.8f);
            Physics.SyncTransforms();
            graspHand.Update(new CabinGrip(enclosing.bounds.center, Quaternion.identity, Vector3.forward, 0),
                true, safe);
            RequireHandClear(graspHand, walls);
            for (int frame = 0; frame < 12; frame++)
                graspHand.Update(new CabinGrip(safe, Quaternion.identity, Vector3.forward, 0), true, safe);
            RequireHandClear(graspHand, walls);
            Require(Vector3.Distance(graspHand.Position, safe - Vector3.forward * .025f) < .01f,
                "Recovered hand could not withdraw to the player's side.");
            graspHand.ResetPose();
            Require(!graspHand.Visible, "Hand reset left an old pose visible.");
            graspHand.Update(new CabinGrip(safe, Quaternion.identity, Vector3.forward, 0), true, safe);
            RequireHandClear(graspHand, walls);
            fixture.SetActive(false);
            Destroy(fixture);
            Destroy(material);
            Debug.Log("[Cabin Verify] PASS official skinned glove: thin-wall sweep, sliding corner, tracking recovery, finger rotation, stable table contact, curl, reachable pickup, enclosed-prop recovery and reset.");
        }

        private static void RequireHandClear(CabinHand hand, IEnumerable<Collider> obstacles)
        {
            Require(hand.Visible, "Hand contact solver hid a hand in a solvable contact case.");
            foreach (var part in hand.ContactParts)
                foreach (var obstacle in obstacles)
                    Require(!Physics.ComputePenetration(part, part.transform.position, part.transform.rotation,
                        obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out float depth) || depth < .0005f,
                        "Glove part penetrated " + obstacle.name + " by " + depth + " m.");
        }

        private static void VerifySkinEnvelope(CabinHand hand)
        {
            var skin = hand.ContactParts[0].transform.parent.GetComponentInChildren<SkinnedMeshRenderer>();
            Require(skin != null && skin.sharedMesh != null && skin.sharedMesh.vertexCount > 200,
                "The visible hand is not a complete skinned mesh.");
            var mesh = new Mesh();
            var curl = typeof(CabinHand).GetMethod("SetCurl", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance);
            try
            {
                foreach (int pose in new[] { 0, 1, 2 })
                {
                    for (int finger = 0; finger < 5; finger++)
                        curl.Invoke(hand, new object[] { finger, pose == 1 || (pose == 2 && finger == 0) ? 1f : 0f });
                    Physics.SyncTransforms();
                    skin.BakeMesh(mesh);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Vector3 world = skin.transform.TransformPoint(vertex);
                        float gap = hand.ContactParts.Min(part => Vector3.Distance(world, part.ClosestPoint(world)));
                        Require(gap < .003f, "Visible hand skin extends outside every collision proxy by " + gap + " m.");
                    }
                }
            }
            finally
            {
                for (int finger = 0; finger < 5; finger++) curl.Invoke(hand, new object[] { finger, 0f });
                Destroy(mesh);
                Physics.SyncTransforms();
            }
        }

        private static void VerifyContinuousTurning()
        {
            var turn = Resources.FindObjectsOfTypeAll<CabinContinuousTurn>().First(t => t.gameObject.scene.IsValid());
            Require(turn.enabled && turn.system != null && turn.turnSpeed == 30f, "Continuous turn provider is not configured.");
            Require(!turn.system.transform.root.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.SnapTurnProviderBase>(true)
                .Any(provider => provider.enabled), "Snap turn is still active.");
            Require(CabinContinuousTurn.Axis(.1f) == 0 && CabinContinuousTurn.Axis(0) == 0 &&
                CabinContinuousTurn.Axis(.5f) > 0 && CabinContinuousTurn.Axis(.5f) < CabinContinuousTurn.Axis(1) &&
                CabinContinuousTurn.Axis(-.5f) < 0, "Analog turning did not preserve deadzone, direction and speed control.");
            var origin = turn.system.xrOrigin;
            Transform rig = origin.transform;
            Vector3 originalPosition = rig.position;
            Quaternion originalRotation = rig.rotation;
            Vector3 headPosition = origin.Camera.transform.position;
            var apply = typeof(UnityEngine.XR.Interaction.Toolkit.ContinuousTurnProviderBase).GetMethod("TurnRig",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            apply.Invoke(turn, new object[] { .5f });
            Require(Mathf.Abs(Quaternion.Angle(originalRotation, rig.rotation) - .5f) < .02f,
                "Small turn command was quantized instead of continuous.");
            for (int i = 0; i < 29; i++) apply.Invoke(turn, new object[] { .5f });
            Require(Mathf.Abs(Quaternion.Angle(originalRotation, rig.rotation) - 15f) < .02f &&
                Vector3.Distance(headPosition, origin.Camera.transform.position) < .002f,
                "Continuous turning failed to accumulate around the headset pivot.");
            rig.SetPositionAndRotation(originalPosition, originalRotation);
            Debug.Log("[Cabin Verify] PASS continuous analog turning, deadzone, small-angle increments and stable headset pivot.");
        }

        private void VerifyPlayAreaAndComfort()
        {
            var move = Resources.FindObjectsOfTypeAll<CabinContinuousMove>().First(t => t.gameObject.scene.IsValid());
            var turn = Resources.FindObjectsOfTypeAll<CabinContinuousTurn>().First(t => t.gameObject.scene.IsValid());
            Require(move.enabled && Mathf.Abs(move.moveSpeed - .65f) < .001f && !move.useGravity,
                "Workshop movement is not slow and grounded.");
            VerifyIdleLocomotion(move);
            Require(!move.transform.root.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.ContinuousMoveProviderBase>(true)
                .Any(other => other != move && other.enabled), "An old movement provider is still active.");
            var vignette = move.transform.root.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.TunnelingVignetteController>(true);
            Require(vignette != null && vignette.enabled &&
                vignette.locomotionVignetteProviders.Any(provider => provider.enabled && provider.locomotionProvider == move) &&
                vignette.locomotionVignetteProviders.Any(provider => provider.enabled && provider.locomotionProvider == turn),
                "The active move and continuous turn providers are not linked to the comfort vignette.");

            var front = GameObject.Find("Front boundary").GetComponent<Collider>().bounds;
            var back = GameObject.Find("Back wall").GetComponent<Collider>().bounds;
            var floor = GameObject.Find("Floor").GetComponent<Collider>().bounds;
            foreach (string name in new[] { "Left wall", "Right wall" })
            {
                var side = GameObject.Find(name).GetComponent<Collider>().bounds;
                Require(side.min.z <= front.max.z && side.max.z >= back.min.z,
                    name + " leaves an open front or back corner seam.");
            }
            Require(floor.min.x < -CabinPlayArea.XLimit - .2f && floor.max.x > CabinPlayArea.XLimit + .2f &&
                floor.min.z < CabinPlayArea.Front - .2f && floor.max.z > CabinPlayArea.Back + .2f,
                "Walkable limits extend beyond the supporting floor.");

            var area = game.Player.Area;
            var origin = move.system.xrOrigin;
            var root = origin.Origin.transform;
            var camera = origin.Camera.transform;
            var offset = origin.CameraFloorOffsetObject.transform;
            Vector3 originalPosition = root.position;
            Quaternion originalRotation = root.rotation;
            Vector3 cameraPosition = camera.localPosition;
            Quaternion cameraRotation = camera.localRotation;
            Vector3 offsetPosition = offset.localPosition;
            try
            {
                offset.localPosition = Vector3.zero;
                camera.localPosition = new Vector3(.64f, 1.62f, -.35f);
                camera.localRotation = Quaternion.Euler(0, 37, 0);
                root.SetPositionAndRotation(new Vector3(1, 0, 1), Quaternion.Euler(0, 23, 0));
                area.ReturnToBench();
                RequireNearBench(origin);
                Require(Mathf.Abs(camera.position.y - 1.62f) < .005f &&
                    Vector3.Dot(Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized, Vector3.forward) > .999f,
                    "Recenter ignored the HMD offset, changed eye height, or faced away from the workbench.");
                var bench = GameObject.Find("Workbench").GetComponent<Collider>().bounds;
                Require(bench.min.z - camera.position.z > .25f && bench.min.z - camera.position.z < .65f,
                    "The safe starting position is too far from, or inside, the workbench.");

                // Exercise actual scene coordinates, including diagonal corners and physical HMD offsets.
                foreach (Vector2 target in new[] { new Vector2(6.1f, 0), new Vector2(-6.1f, 0),
                    new Vector2(0, -5.45f), new Vector2(0, 4.95f), new Vector2(6.1f, -5.45f),
                    new Vector2(-6.1f, -5.45f), new Vector2(6.1f, 4.95f), new Vector2(-6.1f, 4.95f) })
                {
                    root.position += new Vector3(target.x - camera.position.x, 0, target.y - camera.position.z);
                    area.Enforce();
                    Require(Mathf.Abs(camera.position.x) <= CabinPlayArea.XLimit + .001f &&
                        camera.position.z >= CabinPlayArea.Front - .001f && camera.position.z <= CabinPlayArea.Back + .001f &&
                        Mathf.Abs(root.position.y) < .001f, "Tracked head escaped the safe room bounds.");
                }
                root.position += Vector3.down * 1.2f;
                area.Enforce();
                RequireNearBench(origin);
                Require(area.ConsumeRecovery() && !area.ConsumeRecovery(), "Fall recovery was not reported once.");
                root.position += Vector3.right * 12f;
                area.Enforce();
                RequireNearBench(origin);
                Require(area.ConsumeRecovery(), "Far outside the room did not trigger recovery.");
            }
            finally
            {
                root.SetPositionAndRotation(originalPosition, originalRotation);
                offset.localPosition = offsetPosition;
                camera.localPosition = cameraPosition;
                camera.localRotation = cameraRotation;
                area.PrepareBody();
                Physics.SyncTransforms();
            }
            Debug.Log("[Cabin Verify] PASS actual room wall seams, HMD-offset safe start, all boundary directions, fall recovery and locomotion comfort configuration.");
        }

        private static void RequireNearBench(Unity.XR.CoreUtils.XROrigin origin)
        {
            Vector3 head = origin.Camera.transform.position;
            Require(Vector2.Distance(new Vector2(head.x, head.z), new Vector2(CabinPlayArea.Bench.x, CabinPlayArea.Bench.z)) < .005f &&
                Mathf.Abs(origin.Origin.transform.position.y) < .001f, "Recovery did not put the tracked head above the safe workbench position.");
        }

        private static void VerifyIdleLocomotion(CabinContinuousMove configuredMove)
        {
            // Feed deterministic stick samples into the same XRI base implementation
            // with the real provider's configuration. This avoids depending on a
            // connected person's controller while exercising its actual state machine.
            var fixture = new GameObject("Idle locomotion regression");
            var probe = fixture.AddComponent<CabinMoveInputProbe>();
            probe.enabled = false;
            probe.system = configuredMove.system;
            probe.moveSpeed = configuredMove.moveSpeed;
            probe.useGravity = configuredMove.useGravity;
            probe.gravityApplicationMode = configuredMove.gravityApplicationMode;
            probe.forwardSource = configuredMove.forwardSource;
            Transform root = configuredMove.system.xrOrigin.Origin.transform;
            Vector3 originalPosition = root.position;
            var body = root.GetComponent<CharacterController>() ?? configuredMove.system.xrOrigin.GetComponent<CharacterController>();
            bool bodyEnabled = body != null && body.enabled;
            try
            {
                // Offline desktop verification can have an inactive XR rig. The
                // locomotion state test does not require capsule collisions.
                if (bodyEnabled) body.enabled = false;
                for (int frame = 0; frame < 4; frame++) probe.Tick(Vector2.zero);
                Require(probe.locomotionPhase == UnityEngine.XR.Interaction.Toolkit.LocomotionPhase.Idle,
                    "Zero stick input keeps locomotion Moving and makes the comfort vignette persist at rest.");
                probe.Tick(Vector2.right * .5f);
                Require(probe.locomotionPhase == UnityEngine.XR.Interaction.Toolkit.LocomotionPhase.Moving,
                    "Nonzero stick input did not activate the comfort locomotion phase.");
                probe.Tick(Vector2.zero);
                Require(probe.locomotionPhase == UnityEngine.XR.Interaction.Toolkit.LocomotionPhase.Done,
                    "Stopping the stick never emits Done, which releases the locomotion vignette.");
                for (int frame = 0; frame < 4; frame++) probe.Tick(Vector2.zero);
                Require(probe.locomotionPhase == UnityEngine.XR.Interaction.Toolkit.LocomotionPhase.Idle,
                    "Locomotion did not remain idle after stopping.");
            }
            finally
            {
                root.position = originalPosition;
                if (bodyEnabled) body.enabled = true;
                Physics.SyncTransforms();
                Destroy(fixture);
            }
            Debug.Log("[Cabin Verify] PASS deterministic zero-stick idle, motion start, vignette release phase and stable stop.");
        }

        private void VerifyBidirectionalFondant()
        {
            Vector3 center = new Vector3(-1, 1.55f, -3.3f);
            var material = game.Spawn(Ingredient.Fondant, center);
            float initialLength = material.Length;
            float initialWidth = material.LocalBounds.size.y;
            System.Action<float, int> span = (distance, frames) =>
            {
                var left = new CabinGrip(center + Vector3.left * distance * .5f, Quaternion.identity,
                    Vector3.zero, .6f, isController: true, pressure: 0);
                var right = new CabinGrip(center + Vector3.right * distance * .5f, Quaternion.identity,
                    Vector3.zero, .6f, isController: true, pressure: 0);
                for (int frame = 0; frame < frames; frame++) game.ProcessFrame(left, right, Frame);
            };
            span(.20f, 3);
            Require(Mathf.Abs(material.Length - initialLength) < .015f,
                "Joining the second hand immediately changed fondant length instead of preserving the grab spacing.");
            span(.64f, 12);
            float elongated = material.Length;
            float thinWidth = material.LocalBounds.size.y;
            Require(elongated > initialLength + .25f && thinWidth < initialWidth,
                "Actual two-handed pulling did not visibly lengthen and thin fondant.");
            span(.07f, 12);
            Require(material.Length < .23f && material.Length < elongated * .5f &&
                material.LocalBounds.size.y > initialWidth * 1.05f && material.LocalBounds.size.y > thinWidth * 1.2f,
                "Moving both hands together did not shorten and thicken fondant.");
            span(.005f, 12);
            Require(material.Length >= .119f && material.Length <= .14f, "Fondant compression limit is not approximately 12 cm.");
            span(1.4f, 12);
            Require(material.Length <= CabinMaterial.FondantLimit + .002f, "Fondant exceeded its extension limit.");
            game.ProcessFrame(new CabinGrip(center, Quaternion.identity, Vector3.zero, 0), default, Frame);
            material.Break();
            Debug.Log("[Cabin Verify] PASS two-handed fondant grab spacing, pull-to-thin, push-to-thicken and both deformation limits.");
        }

        private void VerifyContextButtons()
        {
            bool oldPlacement = game.FixedPlacement;
            game.FixedPlacement = false;
            Vector3 start = new Vector3(0, 1.45f, -3.3f);
            var cake = game.Spawn(Ingredient.Cake, start);
            var squeeze = new CabinGrip(start, Quaternion.identity, Vector3.zero, .7f, isController: true, pressure: 1);
            for (int frame = 0; frame < 20; frame++) game.ProcessFrame(squeeze, default, Frame);
            Require(cake.Compression > .7f, "Button test did not hold a deformed cake.");
            game.ApplyButtons(false, true, false, false);
            var restored = game.Items.Last(item => !item.IsBroken && item.Kind == Ingredient.Cake);
            Require(cake.IsBroken && restored != cake && restored.Compression < .001f, "B did not restore the held material.");
            Require(!string.IsNullOrWhiteSpace(Status()), "Restore action gave no visible status feedback.");
            for (int frame = 0; frame < 20; frame++) game.ProcessFrame(squeeze, default, Frame);
            Require(restored.Compression < .001f, "B restoration immediately deformed again while the trigger remained pressed.");
            game.ProcessFrame(new CabinGrip(start, Quaternion.identity, Vector3.zero, .7f, isController: true, pressure: 0), default, Frame);
            for (int frame = 0; frame < 20; frame++) game.ProcessFrame(squeeze, default, Frame);
            Require(restored.Compression > .7f, "Releasing and pressing the trigger did not unlock deformation after B.");
            Vector3 lifted = start + Vector3.up * .22f;
            var carrying = new CabinGrip(lifted, Quaternion.identity, Vector3.zero, .7f, isController: true, pressure: 0);
            for (int frame = 0; frame < 6; frame++) game.ProcessFrame(carrying, default, Frame);
            Require(restored.transform.position.y > start.y + .18f, "Restored material was no longer held.");
            game.ApplyButtons(true, false, false, false);
            Vector3 fixedPosition = restored.transform.position;
            Require(restored.Body.isKinematic && !restored.IsThrown && !game.FixedPlacement,
                "A did not explicitly fix the item, or silently enabled a global fixed-placement mode.");
            Require(!string.IsNullOrWhiteSpace(Status()), "Place action gave no visible status feedback.");
            game.ProcessFrame(new CabinGrip(lifted + Vector3.up * .3f, Quaternion.identity, Vector3.zero, .7f), default, Frame);
            Require(Vector3.Distance(fixedPosition, restored.transform.position) < .002f,
                "An explicitly placed item immediately reattached while the grip remained pressed.");

            // Release and grab again, then return to the bench with recent controller velocity.
            game.ProcessFrame(new CabinGrip(fixedPosition, Quaternion.identity, Vector3.zero, 0), default, Frame);
            game.ProcessFrame(new CabinGrip(fixedPosition, Quaternion.identity, Vector3.zero, .7f), default, Frame);
            game.ProcessFrame(new CabinGrip(fixedPosition + Vector3.right * .18f, Quaternion.identity, Vector3.zero, .7f), default, Frame);
            game.ApplyButtons(false, false, true, false);
            Require(!restored.IsThrown && !restored.Body.isKinematic && restored.Body.useGravity && restored.Body.velocity.sqrMagnitude < .001f,
                "X must put down the held material with gravity and zero throw velocity, rather than fixing it in midair.");
            var move = Resources.FindObjectsOfTypeAll<CabinContinuousMove>().First(t => t.gameObject.scene.IsValid());
            RequireNearBench(move.system.xrOrigin);
            Require(!string.IsNullOrWhiteSpace(Status()), "Return-to-bench action gave no status feedback.");

            var help = Resources.FindObjectsOfTypeAll<Transform>().First(t => t.gameObject.scene.IsValid() && t.name == "中文操作说明").gameObject;
            bool wasVisible = help.activeSelf;
            game.ApplyButtons(false, false, false, true);
            Require(help.activeSelf != wasVisible, "Y did not toggle the help panel.");
            game.ApplyButtons(false, false, false, true);
            Require(help.activeSelf == wasVisible, "Y did not close the help panel again.");
            restored.Break();

            var socket = game.Sockets[2];
            Vector3 aboveSocket = socket.Position + Vector3.up * .55f;
            var bar = game.Spawn(Ingredient.Chocolate, aboveSocket);
            game.ProcessFrame(new CabinGrip(aboveSocket, Quaternion.identity, Vector3.zero, 0), default, Frame);
            Step(aboveSocket, .45f, 3);
            Step(socket.Position, .45f, 10);
            game.ApplyButtons(true, false, false, false);
            Require(socket.Occupant == bar && bar.Body.isKinematic, "A did not install matching material at a project socket.");
            game.ProcessFrame(new CabinGrip(socket.Position, Quaternion.identity, Vector3.zero, 0), default, Frame);
            game.FixedPlacement = oldPlacement;
            VerifyModeChangeRelease();
            Debug.Log("[Cabin Verify] PASS A explicit placement/socket install, B restore-and-keep-holding, X safe return without throw and Y help toggle.");
        }

        private void VerifyModeChangeRelease()
        {
            var move = Resources.FindObjectsOfTypeAll<CabinContinuousMove>().First(t => t.gameObject.scene.IsValid());
            Transform rig = move.system.xrOrigin.Origin.transform;
            Vector3 originalPosition = rig.position;
            Quaternion originalRotation = rig.rotation;
            Vector3 start = new Vector3(-1.8f, 1.4f, -3.4f);
            var item = game.Spawn(Ingredient.Cake, start);
            try
            {
                rig.position += new Vector3(.5f, 0, -.5f);
                rig.rotation = Quaternion.Euler(0, 20, 0) * rig.rotation;
                Vector3 beforePosition = rig.position;
                Quaternion beforeRotation = rig.rotation;
                game.ProcessFrame(new CabinGrip(start, Quaternion.identity, Vector3.zero, 0), default, Frame);
                game.ProcessFrame(new CabinGrip(start, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                game.ProcessFrame(new CabinGrip(start + Vector3.right * .18f, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                Require(item.transform.position.x > start.x + .12f, "Mode-switch fixture did not hold a moving material.");
                game.ReleaseForTrackingChange();
                Require(!item.IsThrown && !item.Body.isKinematic && item.Body.useGravity && item.Body.velocity.sqrMagnitude < .001f,
                    "Changing VR/desktop mode threw or suspended the held item.");
                Require(Vector3.Distance(rig.position, beforePosition) < .001f && Quaternion.Angle(rig.rotation, beforeRotation) < .01f,
                    "Changing VR/desktop mode unexpectedly recentered the player.");
                Vector3 dropped = item.transform.position;
                game.ProcessFrame(new CabinGrip(dropped, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                game.ProcessFrame(new CabinGrip(dropped + Vector3.up * .15f, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                Require(Vector3.Distance(item.transform.position, dropped) < .001f,
                    "The new input mode immediately grabbed a prop with a stale held button.");
                game.ProcessFrame(new CabinGrip(dropped, Quaternion.identity, Vector3.zero, 0), default, Frame);
                game.ProcessFrame(new CabinGrip(dropped, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                game.ProcessFrame(new CabinGrip(dropped + Vector3.up * .15f, Quaternion.identity, Vector3.zero, .45f), default, Frame);
                Require(item.transform.position.y > dropped.y + .12f,
                    "A fresh release-and-grip could not grab after changing input mode.");
                game.ReleaseForTrackingChange();
            }
            finally
            {
                item.Break();
                rig.SetPositionAndRotation(originalPosition, originalRotation);
                Physics.SyncTransforms();
            }
            Debug.Log("[Cabin Verify] PASS VR/desktop change safely releases with gravity, preserves station position and requires a fresh grip.");
        }

        private string Status()
        {
            string message = (string)typeof(CabinGame).GetField("status", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).GetValue(game);
            var room = (CabinRoom)typeof(CabinGame).GetField("room", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).GetValue(game);
            Require(room.Feedback != null && room.Feedback.text == message,
                "The button's feedback was not displayed in the workshop.");
            return message;
        }

        private void VerifyStationGuides()
        {
            var guides = Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() && t.name.EndsWith(" · 玩法")).ToArray();
            Require(guides.Length >= 6, "Project stations do not each have a nearby gameplay guide.");
            var view = new GameObject("Station guide test").transform;
            try
            {
                foreach (bool vr in new[] { true, false })
                {
                    game.Room.SetControlMode(vr);
                    foreach (var guide in guides)
                    {
                        string text = string.Join("\n", guide.GetComponentsInChildren<TextMesh>(true).Select(label => label.text));
                        bool actionable = vr ? text.Contains("侧握") || text.Contains("扳机") || text.Contains("A") :
                            text.Contains("左键") || text.Contains("回车") || text.Contains("Enter") || text.Contains("空格") || text.Contains("滚轮");
                        Require(text.Length > 25 && actionable && (vr || !text.Contains("扳机")),
                            "A station guide lacks controls for the active device: " + guide.name + " / " + text);
                    }
                    view.position = game.Sockets[0].Position + Vector3.up;
                    foreach (int slot in new[] { 0, 1 })
                    {
                        var part = game.Sockets[slot].Occupant;
                        Require(part != null, "Missing chair fixture for contextual help.");
                        game.Room.SetHelpContext(part);
                        game.Room.ShowHelp(view, true);
                        var help = game.Room.HelpContents;
                        Require(help.Contains(slot == 0 ? "椅垫" : "扶手") &&
                            help.Contains(vr ? "侧握" : "Home") && !help.Contains(vr ? "Home" : "扳机"),
                            "Help did not follow the material and input mode: " + help);
                    }
                }
            }
            finally
            {
                game.Room.SetHelpContext(null);
                game.Room.ShowHelp(view, false);
                game.Room.SetControlMode(game.Player.UsingVr);
                Destroy(view.gameObject);
            }
            Require(!Resources.FindObjectsOfTypeAll<Light>().Any(light => light.gameObject.scene.IsValid() && light.shadows != LightShadows.None),
                "A realtime shadow light remains in the workshop comfort setup.");
            Debug.Log("[Cabin Verify] PASS six Chinese guides in both control modes, contextual chair help and stable lighting.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new System.InvalidOperationException(message);
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Cabin Verify] FAIL " + message);
            EditorApplication.isPlaying = false;
        }
    }

    public sealed partial class CabinGame
    {
        private static void CheckBench(bool condition, string error)
        {
            if (!condition) throw new System.InvalidOperationException(error);
        }

        private void VerifyReachAcrossLabels()
        {
            var signs = Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene.IsValid() &&
                (t.name.EndsWith("标牌") || t.name.EndsWith(" · 玩法") ||
                t.name == "Current project strip" || t.name == "进度牌支架")).ToArray();
            CheckBench(signs.Length >= 12 && !signs.SelectMany(t => t.GetComponentsInChildren<Collider>(true))
                .Any(c => c.enabled && !c.isTrigger), "A label, instruction board or support can still block the hands.");
            var fixture = new GameObject("Worktop reach test");
            var glove = new Material(Shader.Find("Standard"));
            var lip = GameObject.Find("Workbench edge").GetComponent<Collider>();
            try
            {
                for (int side = 0; side < 2; side++)
                {
                    var hand = new CabinHand(fixture.transform, side, glove);
                    for (int i = 0; i < 3; i++)
                    {
                        hand.ResetPose();
                        var start = new Vector3(room.Supplies[i].x, 1.00f, -.92f);
                        var end = start + Vector3.forward * .44f;
                        CabinGrip sample = default;
                        for (int frame = 0; frame < 40; frame++)
                        {
                            sample = new CabinGrip(Vector3.Lerp(start, end, frame / 28f), Quaternion.identity,
                                Vector3.forward, 0f, isController: true);
                            hand.Update(sample, true, start);
                        }
                        var contact = hand.Constrained(sample);
                        CheckBench(contact.Valid && FindCandidate(contact, false) == supplyItems[i],
                            $"Hand {side} cannot reach tray {i} through the former label position. Contact {contact.Position}");
                        foreach (var part in hand.ContactParts)
                            CheckBench(!Physics.ComputePenetration(part, part.transform.position, part.transform.rotation,
                                lip, lip.transform.position, lip.transform.rotation, out _, out float depth) || depth < .0005f,
                                "A hand penetrated the front edge.");
                        for (int frame = 0; frame < 12; frame++)
                            hand.Update(new CabinGrip(start, Quaternion.identity, Vector3.forward, 0f), true, start);
                        CheckBench(hand.Visible && hand.Position.z < -.84f, "The hand cannot withdraw from a tray.");
                    }
                    hand.ResetPose();
                }
                Debug.Log("[Cabin Verify] PASS both skinned hands reach all three trays and withdraw past display-only signs.");
            }
            finally
            {
                fixture.SetActive(false);
                Destroy(fixture);
                Destroy(glove);
            }
        }

        internal void VerifyBenchAndMotion()
        {
            VerifyReachAcrossLabels();
            VerifyReturningCake();
            VerifyCounterMotion();
        }

        private void VerifyReturningCake()
        {
            bool oldMode = FixedPlacement;
            bool automatic = Physics.autoSimulation;
            var tray = room.Supplies[0];
            var lifted = tray + Vector3.up * .42f;
            void FrameAt(Vector3 position, float gripStrength)
            {
                ProcessFrame(new CabinGrip(position, Quaternion.identity, Vector3.forward, gripStrength,
                    isController: true), default, .02f);
            }
            try
            {
                Physics.autoSimulation = false;
                FixedPlacement = false;
                var trayTop = GameObject.FindObjectsOfType<Collider>().Single(c => c.name == "Ingredient tray" &&
                    Mathf.Abs(c.transform.position.x - tray.x) < .001f).bounds.max.y;
                float maxGap = 0f;
                for (int frame = 0; frame < 70; frame++) Physics.Simulate(.0125f);
                for (int i = 0; i < supplyItems.Length; i++)
                {
                    var piece = supplyItems[i];
                    float top = i < 3 ? trayTop : GameObject.Find("Throwing counter").GetComponent<Collider>().bounds.max.y;
                    float initialGap = Mathf.Abs(piece.Body.position.y + piece.LocalBounds.min.y - top);
                    CheckBench(initialGap < .0025f && !piece.IsThrown && piece.Body.velocity.sqrMagnitude < .0025f,
                        $"Ingredient {i} did not settle on the supplied surface, gap {initialGap:F5} m.");
                }
                Debug.Log("[Cabin Verify] PASS all four fresh supplies settle on their actual counter surfaces.");
                for (int trial = 0; trial < 5; trial++)
                {
                    var cake = supplyItems[0];
                    FrameAt(tray, 0);
                    FrameAt(tray, .8f);
                    CheckBench(grip[0].Item == cake, "Cannot lift tray cake.");
                    for (int i = 1; i <= 20; i++) FrameAt(Vector3.Lerp(tray, lifted, i / 20f), .8f);
                    if (trial == 2 || trial == 3)
                    {
                        cake.Compress(.65f, Vector3.zero, .8f);
                        ApplyButtons(false, true, false, false);
                        CheckBench(grip[0].Item != null && grip[0].Item != cake, "Restore failed to replace the held cake.");
                        cake = grip[0].Item;
                    }
                    nextSupply[0] = .001f;
                    MaintainSupplies();
                    CheckBench(supplyItems[0] == cake && nextSupply[0] == 0 && items.Count == 4,
                        "Holding or restoring a block refilled its occupied tray.");
                    var dropPoint = tray + Vector3.up * .17f;
                    if (trial == 4)
                    {
                        FrameAt(dropPoint, .8f);
                        dropPoint = tray + Vector3.up * .025f;
                        CheckBench(grip[0].Velocity.y < -ThrowSpeed, "Quick return did not exceed the usual throw threshold.");
                    }
                    else for (int i = 0; i < 12; i++) FrameAt(dropPoint, .8f);
                    if ((trial & 1) != 0) ApplyButtons(true, false, false, false);
                    FrameAt(dropPoint, 0);
                    CheckBench(!cake.Body.isKinematic && cake.Body.useGravity && !fixedItems.Contains(cake) &&
                        !cake.IsThrown && grip[0].Item == null, "Return suspended the cake or treated it as a throw.");
                    for (int step = 0; step < 100; step++) Physics.Simulate(.0125f);
                    float gap = Mathf.Abs(cake.Body.position.y + cake.LocalBounds.min.y - trayTop);
                    maxGap = Mathf.Max(maxGap, gap);
                    MaintainSupplies();
                    CheckBench(gap < .006f && cake.Body.velocity.sqrMagnitude < .0025f && items.Count == 4,
                        $"Return {trial} left a gap of {gap:F4} m or an extra cake.");
                    ClearWorkshop();
                    FillTrays();
                }
                Debug.Log($"[Cabin Verify] PASS five cake returns with gravity, no duplicate, max gap {maxGap * 1000f:F2} mm.");

                // Transfer at the other counter, then release only the second hand.
                var source = supplyItems[3];
                var secondTray = room.Supplies[3];
                CabinGrip HoldAt(Vector3 point) => new CabinGrip(point, Quaternion.identity, Vector3.forward,
                    .8f, isController: true);
                ProcessFrame(HoldAt(secondTray), default, .02f);
                var raised = secondTray + Vector3.up * .45f;
                for (int i = 1; i <= 14; i++) ProcessFrame(HoldAt(Vector3.Lerp(secondTray, raised, i / 14f)), default, .02f);
                var right = HoldAt(raised + Vector3.right * .08f);
                ProcessFrame(HoldAt(raised), right, .02f);
                ProcessFrame(new CabinGrip(raised, Quaternion.identity, Vector3.forward, 0), right, .02f);
                nextSupply[3] = .001f;
                MaintainSupplies();
                CheckBench(grip[0].Item == null && grip[1].Item == source && supplyItems[3] == source && items.Count == 4,
                    "Passing the cake from left to right released its tray.");
                ApplyButtons(true, false, false, false);
                CheckBench(!source.Body.isKinematic && !source.IsThrown && !fixedItems.Contains(source),
                    "A transfer over the throwing counter did not enable gravity.");
                for (int step = 0; step < 100; step++) Physics.Simulate(.0125f);
                float height = GameObject.Find("Throwing counter").GetComponent<Collider>().bounds.max.y;
                CheckBench(Mathf.Abs(source.Body.position.y + source.LocalBounds.min.y - height) < .006f,
                    "The transferred cake did not return to its stand.");
                ProcessFrame(default, new CabinGrip(raised, Quaternion.identity, Vector3.forward, 0), .02f);
                ClearWorkshop();
                FillTrays();
                Debug.Log("[Cabin Verify] PASS handoff holds the throwing counter reservation until both hands release.");
            }
            finally
            {
                Physics.autoSimulation = automatic;
                FixedPlacement = oldMode;
            }
        }

        private void VerifyCounterMotion()
        {
            var move = Resources.FindObjectsOfTypeAll<CabinContinuousMove>().First(t => t.gameObject.scene.IsValid());
            var origin = move.system.xrOrigin;
            var root = origin.Origin.transform;
            var cam = origin.Camera.transform;
            var offset = origin.CameraFloorOffsetObject.transform;
            var oldRoot = new Pose(root.position, root.rotation);
            var oldCamera = new Pose(cam.localPosition, cam.localRotation);
            var oldOffset = offset.localPosition;
            var body = root.GetComponent<CharacterController>();
            var active = xrSetup.activeSelf;
            try
            {
                xrSetup.SetActive(true);
                offset.localPosition = Vector3.zero;
                cam.localRotation = Quaternion.identity;
                var method = typeof(CabinContinuousMove).GetMethod("MoveRig",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                float largestStep = 0f;
                void Step(Vector3 requested)
                {
                    player.Area.PrepareBody();
                    Vector3 start = cam.position;
                    method.Invoke(move, new object[] { requested });
                    player.Area.Enforce();
                    Vector3 actual = cam.position - start;
                    largestStep = Mathf.Max(largestStep, actual.magnitude);
                    CheckBench(actual.magnitude <= requested.magnitude + .0002f && Vector3.Dot(actual, requested) >= -.000001f
                        && Mathf.Abs(actual.y) < .0002f && !player.Area.WasRecovered, $"View jumped from {start} by {actual}.");
                }
                CheckBench(body.enabled && body.gameObject.activeInHierarchy, "Motion test needs an active tracking capsule.");
                foreach (float z in new[] { -1.08f, -.76f, -.60f, -.42f })
                {
                    root.SetPositionAndRotation(CabinPlayArea.Bench, Quaternion.identity);
                    cam.localPosition = new Vector3(-.52f, 1.55f, z - root.position.z);
                    player.Area.PrepareBody();
                    Physics.SyncTransforms();
                    Vector3 before = cam.position;
                    Step(Vector3.right * .009f);
                    CheckBench((cam.position - before - Vector3.right * .009f).magnitude < .00025f,
                        "Leaning blocked a sideways step or pushed the player away.");
                    for (int i = 0; i < 120; i++) Step(Vector3.forward * .009f);
                    float front = cam.position.z;
                    CheckBench(front <= Mathf.Max(z, -.89f) + .001f, "The walking capsule drifted through the worktop.");
                    for (int i = 0; i < 45; i++) Step(Vector3.back * .009f);
                    CheckBench(cam.position.z < front - .38f, "Could not back away from the table after leaning.");
                }
                Debug.Log($"[Cabin Verify] PASS four lean depths, sideways travel, sustained push and retreat. Max step {largestStep*1000f:F2} mm.");
                float worstRotationDrift = 0f;
                for (int side = -1; side <= 1; side += 2)
                {
                    root.SetPositionAndRotation(CabinPlayArea.Bench, Quaternion.identity);
                    cam.localPosition = Vector3.up * 1.58f;
                    cam.localRotation = Quaternion.identity;
                    player.Area.ReturnToBench();
                    Physics.SyncTransforms();
                    for (int i = 0; i < 120; i++) Step(new Vector3(side * .45f, 0, 1).normalized * .009f);
                    CheckBench(cam.position.z < -.89f && cam.position.x * side > .36f,
                        $"Glancing approach stuck or crossed desk on side {side} at {cam.position}.");
                    cam.localPosition += Vector3.forward * .42f;
                    player.Area.Enforce();
                    Vector3 leaned = cam.position;
                    for (int i = 0; i < 180; i++)
                    {
                        origin.RotateAroundCameraUsingOriginUp(.50f * side);
                        player.Area.Enforce();
                        Step(Vector3.forward * .008f);
                        worstRotationDrift = Mathf.Max(worstRotationDrift, Vector3.Distance(leaned, cam.position));
                    }
                    CheckBench(worstRotationDrift < .001f, $"Tracking space drifted {worstRotationDrift:F5} m while turning.");
                    for (int i = 0; i < 72; i++) Step(Vector3.back * .008f);
                    CheckBench(cam.position.z < leaned.z - .55f, "Cannot back away after leaning turn.");
                }
                Debug.Log($"[Cabin Verify] PASS diagonal approaches and 360 turning frames at the lip. Max drift {worstRotationDrift * 1000f:F4} mm.");
            }
            finally
            {
                xrSetup.SetActive(active);
                root.SetPositionAndRotation(oldRoot.position, oldRoot.rotation);
                cam.localPosition = oldCamera.position;
                cam.localRotation = oldCamera.rotation;
                offset.localPosition = oldOffset;
                player.Area.PrepareBody();
                Physics.SyncTransforms();
            }
        }

        internal void VerifyControllerContinuity()
        {
            var fixture = new GameObject("Hand tracking and withdrawal fixtures");
            var glove = new Material(Shader.Find("Standard"));
            var center = new Vector3(24f, 3f, 2f);
            CabinGrip At(Vector3 position, float strength = .6f) =>
                new CabinGrip(position, Quaternion.identity, Vector3.forward, strength, isController: true, pressure: 0f);
            var wall = fixture.AddComponent<BoxCollider>();
            fixture.transform.position = center;
            wall.center = Vector3.right * .30f;
            wall.size = new Vector3(.01f, 1.8f, 1.8f);
            var stable = At(center);
            var spike = At(center + Vector3.right * .95f);
            try
            {
                foreach (var rate in new[] { 60, 72, 90, 120 })
                {
                    float dt = 1f / rate;
                    var filter = new CabinTracking();
                    CheckBench(!At(Vector3.up * float.NaN).Valid &&
                        !new CabinGrip(center, default, Vector3.forward, .5f).Valid, "An invalid tracking pose was accepted.");
                    CheckBench(filter.Read(stable, dt).Valid && filter.ForDisplay(stable, dt).Valid, "Tracking did not initialise.");
                    CheckBench(!filter.Read(spike, dt).Valid && filter.ForDisplay(default, dt).Position == center,
                        "An isolated tracking spike moved the glove.");
                    CheckBench(filter.Read(stable, dt).Valid, "The controller remained frozen after a spike.");
                    var pinch = new CabinGrip(center, Quaternion.identity, Vector3.zero, 1f);
                    for (int i = 0; i < rate / 10; i++)
                        CheckBench(!filter.Read(pinch, dt).Valid, "An intermittent pinch took over the controller.");
                    CheckBench(filter.Read(stable, dt).Valid && !filter.ForDisplay(default, .10f).Valid,
                        "A stale hand persisted after tracking was lost.");
                    CheckBench(!filter.Read(spike, dt).Valid && filter.Read(spike, dt).Valid, "A confirmed new pose was never accepted.");
                    for (int i = 0; i < 15; i++)
                    {
                        var motion = At(spike.Position + Vector3.up * (6f * i * dt));
                        CheckBench(filter.Read(motion, dt).Position == motion.Position, "A fast normal swing was delayed.");
                    }
                }
                Debug.Log("[Cabin Verify] PASS dropout filtering, controller/pinch isolation and immediate 6 m/s swings at 60/72/90/120 Hz.");

                Physics.SyncTransforms();
                var hand = new CabinHand(fixture.transform, 1, glove);
                hand.Update(stable, true, center);
                for (int i = 0; i < 45; i++)
                {
                    hand.Update(spike, true, center, frameTime: .015f);
                    CheckBench(hand.Visible && hand.Position.x < wall.bounds.min.x, "A stationary blocked hand bypassed a solid wall.");
                }
                hand.Update(default, true, center);
                hand.Update(spike, true, center);
                CheckBench(hand.Position.x < wall.bounds.min.x, "Resuming tracking crossed a wall.");
                hand.Update(stable, true, center);
                CheckBench((hand.Constrained(stable).Position - center).magnitude < .005f, "Recovered hand failed to return.");
                var cake = Spawn(Ingredient.Cake, center);
                ProcessFrame(At(center, 0f), default, .02f);
                ProcessFrame(stable, default, .02f);
                CheckBench(grip[0].Item == cake, "Cannot test controller recovery without a grip.");
                ProcessFrame(default, default, .04f);
                ProcessFrame(spike, default, .02f);
                CheckBench(grip[0].Item == null && grip[0].PreventGrab && !cake.IsThrown && !cake.Body.isKinematic &&
                    cake.Body.velocity.sqrMagnitude < .001f && (cake.transform.position - center).magnitude < .01f,
                    "A distant tracking restart teleported or threw the cake.");
                ProcessFrame(stable, default, .02f);
                CheckBench(grip[0].Item == null, "A held button silently regrabbed after recovery.");
                ProcessFrame(At(center, 0f), default, .02f);
                ProcessFrame(stable, default, .02f);
                for (int i = 0; i < 3; i++) ProcessFrame(spike, default, .02f);
                CheckBench(grip[0].Item == cake && HandTarget(0).Position == spike.Position && cake.transform.position.x < wall.bounds.min.x,
                    "Brief obstruction pulled the controller back or immediately released a held cake.");
                for (int i = 0; i < 13; i++) ProcessFrame(spike, default, .02f);
                CheckBench(grip[0].Item == null && !cake.Body.isKinematic && !cake.IsThrown && cake.Body.useGravity &&
                    !cake.HasObstruction && grip[0].PreventGrab, "A persistently trapped item kept control of the glove.");
                RemoveMaterial(cake);
                Debug.Log("[Cabin Verify] PASS controller re-entry, short obstruction, collision-safe release and fresh-grip lock.");

                // Starting just under a shelf, then holding still above it, must
                // recover around the near edge without crossing any part of it.
                wall.center = new Vector3(0f, .22f, .221f);
                wall.size = new Vector3(1.4f, .025f, .50f);
                Physics.SyncTransforms();
                for (int side = 0; side < 2; side++)
                {
                    var testHand = new CabinHand(fixture.transform, side, glove);
                    Vector3 from = center + Vector3.back * .65f;
                    var below = At(center, 0f);
                    var above = At(center + Vector3.up * .51f, 0f);
                    testHand.Update(below, true, from, frameTime: .015f);
                    testHand.Update(above, true, from, frameTime: .015f);
                    CheckBench(testHand.Position.y < wall.bounds.min.y, $"The withdrawal fixture never caught hand {side}, wrist {testHand.Position-center}, bottom {wall.bounds.min-center}, top {wall.bounds.max-center}.");
                    for (int frame = 0; frame < 42; frame++)
                    {
                        Vector3 before = testHand.Position;
                        testHand.Update(above, true, from, frameTime: .015f);
                        CheckBench((testHand.Position - before).magnitude < .036f, "Recovery jumped across an edge in one frame.");
                        CheckBench(testHand.Visible && testHand.ContactParts.All(part => !Physics.ComputePenetration(part,
                            part.transform.position, part.transform.rotation, wall, wall.transform.position, wall.transform.rotation,
                            out _, out float depth) || depth <= .0005f), "Withdrawal intersected the shelf.");
                    }
                    CheckBench((testHand.Constrained(above).Position - above.Position).magnitude < .006f,
                        $"Hand {side} stayed hooked after its target stopped moving: {testHand.Position - center}.");
                }
                Debug.Log("[Cabin Verify] PASS both hands recover from under an edge with a stationary target and no penetration.");
                wall.enabled = false;
                foreach (Ingredient kind in new[] { Ingredient.Cake, Ingredient.Fondant })
                {
                    var shared = Spawn(kind, center);
                    var left = At(center + Vector3.left * .16f);
                    var right = At(center + Vector3.right * .16f);
                    ProcessFrame(At(left.Position, 0f), At(right.Position, 0f), .015f);
                    ProcessFrame(left, right, .015f);
                    CheckBench(grip[0].Item == shared && grip[1].Item == shared, "Two-hand fixture did not engage.");
                    for (int step = 1; step <= 16; step++)
                    {
                        Quaternion turned = Quaternion.Euler(0f, step * 3f, 0f);
                        var moving = new CabinGrip(left.Position + Vector3.up * (.007f * step), turned,
                            turned * Vector3.forward, .6f, isController: true, pressure: 0f);
                        ProcessFrame(moving, right, .015f);
                        CheckBench(HandTarget(1).Position == right.Position && HandTarget(1).Rotation == right.Rotation &&
                            HandTarget(0).Position == moving.Position && HandTarget(0).Rotation == moving.Rotation,
                            "One controller dragged the other wrist during a shared grip.");
                    }
                    DropHeldSafely();
                    RemoveMaterial(shared);
                }
                Debug.Log("[Cabin Verify] PASS independent wrist position and rotation during shared cake and fondant manipulation.");
            }
            finally
            {
                ProcessFrame(At(center, 0f), At(center, 0f), .02f);
                fixture.SetActive(false);
                Destroy(fixture);
                Destroy(glove);
            }
        }

        internal void VerifyFloorLift()
        {
            var view = player.View.transform;
            var initial = new Pose(view.position, view.rotation);
            var fixture = new GameObject("Floor pickup test");
            bool oldMode = FixedPlacement;
            bool automatic = Physics.autoSimulation;
            Vector3 eye = new Vector3(0f, 1.58f, -3.2f);
            Vector3 floor = new Vector3(0f, 0f, -2.27f);
            var cake = Spawn(Ingredient.Cake, floor + Vector3.up * .45f);
            var cakeCollider = cake.GetComponent<BoxCollider>();
            var blocker = fixture.AddComponent<BoxCollider>();
            blocker.enabled = false;
            void Land()
            {
                for (int i = 0; i < 115; i++) Physics.Simulate(.0125f);
                Physics.SyncTransforms();
                CheckBench(IsFloorCake(cake), $"Cake did not settle on floor: {cake.Surface.bounds.min.y:F3}, {cake.Body.velocity}.");
            }
            void Frame(int side, CabinGrip sample, bool desktop = false) =>
                ProcessFrame(side == 0 ? sample : default, side == 1 ? sample : default, .015f, desktop);
            try
            {
                Physics.autoSimulation = false;
                FixedPlacement = false;
                cake.Compress(.43f, Vector3.zero, .8f);
                float thickness = cake.Compression;
                for (int trial = 0; trial < 6; trial++)
                {
                    bool desktop = trial == 2;
                    int side = trial % 2;
                    Vector3 location = desktop ? eye + new Vector3(0f, -1.58f, .04f) : floor;
                    cake.Hold();
                    cake.Move(new Pose(location + Vector3.up * .5f, trial == 1 ? Quaternion.Euler(0, 30, 90) : Quaternion.identity), false);
                    if (trial == 1) cake.Launch(Vector3.zero, Vector3.zero);
                    else cake.Drop();
                    CheckBench(!IsFloorCake(cake), "A falling cake was selectable as a stationary one.");
                    Land();
                    Vector3 landed = cake.Surface.bounds.center;
                    Quaternion look = desktop ? Quaternion.Euler(75, 0, 0) : Quaternion.LookRotation(landed - eye);
                    view.SetPositionAndRotation(eye, look);
                    Vector3 wrist = desktop ? eye + view.forward * 1.2f : eye + new Vector3(side == 0 ? -.22f : .22f, -.48f, .34f);
                    Quaternion rotation = trial == 0 ? Quaternion.LookRotation(landed - wrist) :
                        trial == 3 ? Quaternion.Euler(-45f, 20f, 0f) :
                        trial == 4 ? Quaternion.Euler(5f, -85f, 10f) : desktop ? look : Quaternion.identity;
                    CabinGrip Sample(float strength) => new CabinGrip(wrist, rotation, rotation * Vector3.forward, strength,
                        isController: !desktop, pressure: 0f);
                    var glove = desktop ? null : new CabinHand(fixture.transform, side, room.HandGlow);
                    glove?.Update(Sample(0f), true, eye, frameTime: .015f);
                    Frame(side, Sample(0f), desktop);
                    CheckBench(floorFocus == cake && hovered == cake, $"Trial {trial}: floor cake was not highlighted.");
                    var card = GameObject.Find("地面拾取提示");
                    CheckBench(card != null && !card.GetComponentsInChildren<Collider>().Any(c => c.enabled),
                        "The pickup prompt is missing or blocks interaction.");
                    Frame(side, Sample(.45f), desktop);
                    CheckBench(grip[side].Item == cake && grip[side].Lifting && floorFocus == null && !card.activeSelf &&
                        !cake.IsThrown && (cake.Surface.bounds.center - landed).magnitude < .06f,
                        "Standing pickup jumped, failed or left a stale prompt.");
                    if (!desktop) CheckBench(HandTarget(side).Position == wrist, "Floor assist pulled the virtual hand down.");
                    ApplyButtons(true, false, false, false);
                    ApplyButtons(false, true, false, false);
                    CheckBench(grip[side].Item == cake && !fixedItems.Contains(cake) && cake.Socket == null, "Placement or restore interrupted a lift.");
                    for (int i = 0; i < 90 && grip[side].Lifting; i++)
                    {
                        var previous = cake.transform.position;
                        if (trial == 5) rotation = Quaternion.Euler(Mathf.Lerp(45f, -65f, i / 22f), i * 2f, 0f);
                        var sample = desktop ? new CabinGrip(eye + view.forward * .72f, look, view.forward, .45f) : Sample(.45f);
                        Frame(side, sample, desktop);
                        if (!desktop)
                        {
                            glove.Update(HandTarget(side), true, eye, cake, frameTime: .015f);
                            CheckBench(glove.Visible && (glove.Constrained(sample).Position - wrist).magnitude < .07f &&
                                glove.ContactParts.All(part => !Physics.ComputePenetration(part, part.transform.position,
                                    part.transform.rotation, cakeCollider, cakeCollider.transform.position, cakeCollider.transform.rotation,
                                    out _, out float depth) || depth <= .0005f),
                                $"Trial {trial}: glove displaced {(glove.Constrained(sample).Position - wrist).magnitude:F4} m or intersected the cake on frame {i}.");
                            CheckBench(Vector3.Dot(cake.transform.position - wrist, landed - wrist) >= -.001f,
                                $"Trial {trial}: gaze pickup crossed behind the hand.");
                        }
                        CheckBench((cake.transform.position - previous).magnitude <= .042f &&
                            !cake.HasObstruction && !cake.IsThrown, "Pickup tunneled, snapped or became a throw.");
                    }
                    CheckBench(grip[side].Item == cake && !grip[side].Lifting &&
                        (desktop ? Vector3.Distance(cake.transform.position, eye + view.forward * .72f) < .015f :
                            cake.DistanceFrom(wrist) < .17f) && Mathf.Abs(cake.Compression - thickness) < .001f,
                        $"Trial {trial}: lift incomplete. Held {grip[side].Item == cake}, lifting {grip[side].Lifting}, wrist gap {cake.DistanceFrom(wrist):F4}, pose {cake.transform.position}, compression {cake.Compression:F3}/{thickness:F3}.");
                    Frame(side, Sample(0f), desktop);
                    CheckBench(!cake.IsThrown && !cake.Body.isKinematic && cake.Body.useGravity, "Releasing a retrieved cake suspended or threw it.");
                }
                Debug.Log("[Cabin Verify] PASS six lifts: left/right, sideways missed throw, desktop underfoot, raised and sideways wrists, turning in flight, stable shape and gravity.");

                // When several fallen blocks are within the assist cone, an exact
                // crosshair hit must keep priority over one directly underfoot.
                cake.Hold();
                cake.Move(new Pose(new Vector3(eye.x, .09f, eye.z + .05f), Quaternion.identity), false);
                cake.Drop();
                Land();
                var aimed = Spawn(Ingredient.Cake, new Vector3(eye.x, .09f, eye.z + .42f));
                aimed.Drop();
                try
                {
                    view.SetPositionAndRotation(eye, Quaternion.Euler(75, 0, 0));
                    CabinGrip Mouse(float power) => new CabinGrip(eye + view.forward * .72f, view.rotation, view.forward, power);
                    Frame(0, Mouse(0), true);
                    CheckBench(floorFocus == aimed && hovered == aimed, "Prompt did not follow the exact crosshair hit.");
                    Frame(0, Mouse(.45f), true);
                    CheckBench(grip[0].Lifting && grip[0].Item == aimed && !cake.Body.isKinematic,
                        "The other floor cake was lifted instead of the highlighted one.");
                    Frame(0, Mouse(0), true);
                }
                finally { RemoveMaterial(aimed); }
                Debug.Log("[Cabin Verify] PASS multiple loose cakes: exact crosshair, prompt and selected block agree.");

                cake.Hold();
                cake.Move(new Pose(floor + Vector3.up * .32f, Quaternion.identity), false);
                cake.Drop();
                Land();
                Vector3 center = cake.Surface.bounds.center;
                Vector3 hand = eye + new Vector3(0f, -.53f, .28f);
                CabinGrip Aim(float power) => new CabinGrip(hand, Quaternion.LookRotation(center - hand),
                    (center - hand).normalized, power, isController: true, pressure: 0f);
                view.SetPositionAndRotation(eye, Quaternion.LookRotation(center - eye));
                fixedItems.Add(cake);
                CheckBench(FindFloorCake(Aim(0), false) == null, "Fixed cake got a floor prompt.");
                fixedItems.Remove(cake);
                fixture.transform.position = center + Vector3.up * .4f;
                blocker.size = new Vector3(1, .03f, 1);
                blocker.enabled = true;
                Frame(0, Aim(0));
                Frame(0, Aim(.8f));
                CheckBench(!HandsBusy && floorFocus == null, "Assist selected through a worktop.");
                blocker.enabled = false;
                Frame(0, Aim(.8f));
                CheckBench(!HandsBusy, "A previously held grip unexpectedly summoned a cake.");
                Frame(0, Aim(0));
                Frame(0, Aim(.8f));
                Frame(0, Aim(.8f));
                Frame(0, Aim(0));
                CheckBench(!HandsBusy && !cake.Body.isKinematic && !cake.IsThrown && cake.Body.velocity.sqrMagnitude < .001f,
                    "Early release did not cancel pickup.");
                Land();
                Frame(0, Aim(0));
                Frame(0, Aim(.8f));
                CheckBench(grip[0].Lifting, "Could not start a second pickup.");
                blocker.enabled = true;
                for (int i = 0; i < 45; i++) Frame(0, Aim(.8f));
                CheckBench(!HandsBusy && grip[0].PreventGrab && !cake.IsThrown && !cake.Body.isKinematic &&
                    cake.Surface.bounds.max.y < blocker.bounds.min.y + .002f, "A moving obstruction pinned the cake or allowed it through.");
                blocker.enabled = false;
                Land();
                Frame(0, Aim(0));
                var direct = Spawn(Ingredient.Chocolate, hand);
                Frame(0, Aim(.45f));
                CheckBench(grip[0].Item == direct && !grip[0].Lifting && !cake.Body.isKinematic, "Assist overrode a near-hand grab.");
                Frame(0, Aim(0f));
                RemoveMaterial(direct);
                var near = cake.Surface.bounds.center + Vector3.up * .08f;
                Frame(0, new CabinGrip(near, Quaternion.identity, Vector3.forward, .45f, isController: true, pressure: 0));
                CheckBench(grip[0].Item == cake && !grip[0].Lifting, "Bending down no longer permits direct pickup.");
                float beforeLift = cake.transform.position.y;
                Frame(0, new CabinGrip(near + Vector3.up * .25f, Quaternion.identity, Vector3.forward, .45f, isController: true, pressure: 0));
                CheckBench(cake.transform.position.y > beforeLift + .24f, "Direct lift stuck to a resting contact.");
                Frame(0, new CabinGrip(near - Vector3.up, Quaternion.identity, Vector3.forward, .45f, isController: true, pressure: 0));
                Physics.SyncTransforms();
                CheckBench(cake.Surface.bounds.min.y >= -.0005f && cake.Surface.bounds.min.y < .006f, "Downward motion crossed the floor.");
                Debug.Log("[Cabin Verify] PASS close grip priority, manual pickup, fixed props, fresh-grip gate, early release and moving barriers.");
            }
            finally
            {
                DropHeldSafely();
                RemoveMaterial(cake);
                fixture.SetActive(false);
                Destroy(fixture);
                view.SetPositionAndRotation(initial.position, initial.rotation);
                player.ResetReach(view.position + view.forward * 1.15f);
                ProcessFrame(new CabinGrip(eye, Quaternion.identity, Vector3.forward, 0f),
                    new CabinGrip(eye, Quaternion.identity, Vector3.forward, 0f), .015f);
                Physics.autoSimulation = automatic;
                FixedPlacement = oldMode;
            }
        }

        internal void VerifyWorkshopHistory()
        {
            void Check(bool pass, string message)
            {
                if (!pass) throw new System.InvalidOperationException(message);
            }
            var dir = System.IO.Path.Combine(Application.temporaryCachePath, "CabinSceneCheck-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                DropHeldSafely();
                if (helpVisible) ApplyButtons(false, false, false, true);
                var complete = CaptureWorkshop(true);
                complete.pieces.RemoveAll(p => p.slot < 0);
                Check(complete.pieces.Count == 4 && complete.hits == 5 && complete.cracked,
                    "Missing completed workshop before history check.");
                ClearWorkshop();
                var files = new CabinStorage(dir);
                Check(files.Save(JsonUtility.ToJson(complete)), "Could not create workshop test save.");
                ApplyProgress(new Workshop());
                OpenWorkshop(new CabinStorage(dir));
                Check(completedSteps == 6 && chairFinished && hits == 5 && items.Count == 8 &&
                    supplyItems.All(item => item != null) && room.Sockets.All(s => s.Occupant != null),
                    $"Load lost sockets, progress or trays: {completedSteps}/6, {items.Count} parts, {storageHint}.");
                Check(!items.Any(i => i.HasObstruction), "Reloaded parts are obstructed.");
                Debug.Log("[Cabin Verify] PASS six challenges, four occupied sockets, restored chair and unobstructed trays after loading.");

                var point = new Vector3(-3.2f, 1.5f, -3.5f);
                var block = Spawn(Ingredient.Cake, point);
                var hand = new CabinGrip(point, Quaternion.identity, Vector3.zero, 1f);
                Grab(0, block, hand, false);
                ChangeHistory(false);
                Check(grip[0].Item == block && undo.Count == 0, "Undo took a material out of a live grip.");
                block.Compress(.65f, Vector3.zero, .8f);
                ApplyButtons(true, false, false, false);
                FinishEdit();
                Check(!HandsBusy && fixedItems.Contains(block) && undo.Count == 1,
                    "Fixing compressed cake did not commit one edit.");
                ChangeHistory(false);
                Check(fixedItems.Count == 0 && items.Count == 9 && redo.Count == 1 &&
                    items.Last().Compression == 0f, "Undo duplicated or did not restore the loose source.");
                ChangeHistory(true);
                Check(fixedItems.Count == 1 && items.Count == 9 &&
                    Mathf.Abs(fixedItems.Single().Compression - .65f) < .0001f, "Redo lost the shape or duplicated a fixed block.");
                SaveBeforeExit();
                var chair = room.Sockets[0].Occupant;
                Grab(0, chair, new CabinGrip(chair.transform.position, Quaternion.identity, Vector3.zero, 1f), false);
                SaveBeforeExit();
                Check(room.Sockets[0].Occupant == null && savedJson == new CabinStorage(dir).Load(s => true)
                    && JsonUtility.FromJson<Workshop>(savedJson).pieces.Count == 5, "Suspending mid-grab overwrote the installed piece.");
                DropHeldSafely();
                FinishEdit();
                ChangeHistory(false);
                Check(room.Sockets[0].Occupant != null && chairFinished && items.Count == 9, "Undo did not reattach chair seat.");
                ApplyButtons(false, false, false, true);
                Check(room.HelpContents.Contains("可用") && room.HelpContents.Contains("重做") && room.HelpContents.Contains("本地存档"),
                    "Open guide did not display history and save status.");
                ApplyButtons(false, false, false, true);
                // Exercise the actual VR menu dispatcher without a live XR device.
                bool oldMode = player.UsingVr;
                var vr = typeof(CabinPlayer).GetProperty("UsingVr",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                try
                {
                    vr.SetValue(player, true);
                    SetGuideMode(true);
                    ApplyButtons(false, false, false, true);
                    ApplyButtons(false, true, false, false);
                    Check(helpVisible && !chairFinished && room.HelpContents.Contains("A  撤销 · 2 步可用"),
                        "B in the open VR guide did not redo the seat removal.");
                    ApplyButtons(true, false, false, false);
                    Check(helpVisible && chairFinished && room.HelpContents.Contains("B  重做 · 1 步可用"),
                        "A in the open VR guide did not undo the seat removal.");
                    Debug.Log("[Cabin Verify] PASS simulated VR guide A/B routing and live undo/redo step counts.");
                }
                finally
                {
                    if (helpVisible) ApplyButtons(false, false, false, true);
                    vr.SetValue(player, oldMode);
                    SetGuideMode(oldMode);
                }
                ResetWorkshop();
                Check(items.Count == 4 && hits == 0 && completedSteps == 0 && redo.Count == 0,
                    "Restart left old materials, score or stale redo history.");
                ChangeHistory(false);
                Check(completedSteps == 6 && fixedItems.Count == 1 && items.Count == 9, "Restart cannot be undone.");
                Debug.Log("[Cabin Verify] PASS grip transaction, shape redo, suspension mid-grab, socket reattach, history hint, branch and undoable restart.");

                var tray = supplyItems[0];
                Grab(0, tray, new CabinGrip(tray.transform.position, Quaternion.identity, Vector3.zero, 1f), false);
                ApplyButtons(true, false, false, false);
                SaveBeforeExit();
                Check(fixedItems.Count == 2 && redo.Count == 0, "New placement did not replace the redo branch.");
                ClearWorkshop();
                OpenWorkshop(new CabinStorage(dir));
                Check(fixedItems.Count == 2 && items.Count == 9 && supplyItems[0] == null,
                    "Startup respawned supplies inside a fixed construction.");
                var corrupt = CaptureWorkshop(true);
                corrupt.pieces.Add(corrupt.pieces.First(p => p.slot == 0));
                Check(storage.Save(JsonUtility.ToJson(corrupt)), "Test failed to write an invalid duplicate slot.");
                ClearWorkshop();
                OpenWorkshop(new CabinStorage(dir));
                Check(storage.HadError && fixedItems.Count == 2 && items.Count == 9 && completedSteps == 6,
                    "Invalid newer candidate left extra parts or damaged the fallback.");
                Debug.Log("[Cabin Verify] PASS persistent builds, occupied tray protection, duplicate socket rejection and full fallback without partial state.");
                // Undo while a reset is still being written must win on disk,
                // even if the restored state matches the previous generation.
                ResetWorkshop();
                StartSave();
                ChangeHistory(false);
                SaveBeforeExit();
                var last = JsonUtility.FromJson<Workshop>(new CabinStorage(dir).Load(s => true));
                Check(last.pieces.Count == 6 && last.hits == 5, "An in-flight save overwrote a later undo.");
                for (int edit = 0; edit < MaxEdits + 2; edit++)
                {
                    BeginEdit();
                    hits++;
                    FinishEdit();
                }
                Check(undo.Count == MaxEdits && undo[0].hits == 7 && redo.Count == 0, "Wrong history eviction order.");
                SaveBeforeExit();
                Debug.Log("[Cabin Verify] PASS in-flight save ordering, flush on exit and bounded 16-step history.");
            }
            finally
            {
                storage = null;
                foreach (string name in new[] { "workshop-0.json", "workshop-1.json" })
                    System.IO.File.Delete(System.IO.Path.Combine(dir, name));
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir);
            }
        }
    }

    internal sealed class CabinMoveInputProbe : UnityEngine.XR.Interaction.Toolkit.ContinuousMoveProviderBase
    {
        private Vector2 input;
        protected override Vector2 ReadInput() => input;
        internal void Tick(Vector2 value)
        {
            input = value;
            base.Update();
        }
    }
}
#endif
