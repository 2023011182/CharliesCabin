using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace CharliesCabin
{
    public sealed partial class CabinGame : MonoBehaviour
    {
        [SerializeField] private GameObject xrSetup;
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private Camera desktopCamera;
        [SerializeField] private Shader surfaceShader;

        private const float GrabThreshold = 0.34f;
        private const float ReleaseThreshold = 0.21f;
        private const float ThrowSpeed = 1.55f;
        private const float ReachRadius = 0.15f;
        private const int Limits = 64;
        private static readonly Ingredient[] SupplyKinds = { Ingredient.Cake, Ingredient.Chocolate, Ingredient.Fondant, Ingredient.Cake };
        private readonly List<CabinMaterial> items = new List<CabinMaterial>();
        private readonly CabinMaterial[] supplyItems = new CabinMaterial[SupplyKinds.Length];
        private readonly float[] nextSupply = new float[SupplyKinds.Length];
        private readonly HashSet<CabinMaterial> fixedItems = new HashSet<CabinMaterial>();
        private readonly CabinGrip[] input = new CabinGrip[2];
        private readonly GripState[] grip = { new GripState(), new GripState() };
        private CabinRoom room;
        private CabinPlayer player;
        private CabinAudio workshopAudio;
        private CabinMaterial hovered;
        private CabinMaterial floorFocus;
        private CabinSocket previewSocket;
        private string socketHint;
        private bool capacityHintShown;
        private bool chairFinished;
        private bool chocolateCracked;
        internal bool FixedPlacement { get; set; }
        private bool helpVisible;
        private int hits;
        private string status;
        private float statusUntil;
        private GUIStyle caption;
        private GUIStyle heading;
        private GUIStyle crosshair;
        private string currentGoal;
        private string desktopSummary;
        private string progressLabel;
        private int completedSteps;
        private int previousProgress = -1;
        private int previousHits = -1;
        private bool lastMode;
        private GUIStyle hudNote;
        private GUIStyle hudTask;
        internal int CompletedSteps => completedSteps;
        internal string CurrentGoal => currentGoal;
        internal CabinRoom Room => room;

        internal IReadOnlyList<CabinMaterial> Items => items;
        internal IReadOnlyList<CabinSocket> Sockets => room.Sockets;
        internal IReadOnlyList<CabinTarget> Targets => room.Targets;
        internal bool ChairFinished => chairFinished;
        internal int Hits => hits;
        internal bool OfflineTestMode { get; set; }
        internal CabinPlayer Player => player;

        private sealed class GripState
        {
            internal CabinMaterial Item;
            internal bool HadPosition;
            internal Vector3 Position;
            internal Vector3 Velocity;
            internal float Untracked;
            internal bool WasController;
            internal bool GripDown;
            internal bool Lifting;
            internal float LiftTime;
            internal Vector3 LiftOffset;
            internal float BlockedTime;
            internal Vector3 LocalOffset;
            internal Quaternion LocalRotation;
            internal int FondantEnd;
            internal bool Bending;
            internal Vector3 BendOffset;
            internal bool LimitBuzz;
            internal bool PreventGrab;
            internal float DeformationWork;
            internal float PairStartDistance;
            internal float PairStartLength;
            internal Vector3 PairLocalAxis;
            internal Vector3 PairLocalOffset;
            internal bool WaitForPressureRelease;
        }

        private void Awake()
        {
            room = new CabinRoom(this, surfaceShader);
            player = new CabinPlayer(xrSetup, xrOrigin.CameraFloorOffsetObject.transform, xrOrigin.Camera,
                desktopCamera, room.HandGlow);
            workshopAudio = new CabinAudio(transform);
            SetGuideMode(player.UsingVr);
            bool offline = Application.isBatchMode;
#if UNITY_EDITOR
            offline |= UnityEditor.SessionState.GetBool(CabinOfflineVerification.Scheduled, false);
#endif
            if (!offline) OpenWorkshop(new CabinStorage(Application.persistentDataPath));
            else FillTrays();
        }

        private void Update()
        {
            if (OfflineTestMode)
                return;

            player.Read(input, Time.deltaTime, grip[0].Lifting ? null : grip[0].Item, grip[1].Item);
            if (player.ModeChanged)
            {
                ReleaseForTrackingChange();
                helpVisible = false;
                room.ShowHelp(player.View.transform, false);
                statusUntil = 0f;
                SetGuideMode(player.UsingVr);
                return;
            }
            if (player.ReturnRequested || player.SafetyRecovery)
            {
                ApplyButtons(false, false, true, false);
                if (player.SafetyRecovery) ShowStatus("已回到操作台 · 房间边界保护");
                return;
            }
            if (player.ResetRequested)
            {
                ResetWorkshop();
                return;
            }
            if (player.UndoRequested || player.RedoRequested)
            {
                ChangeHistory(player.RedoRequested);
                return;
            }
            if (player.DesktopThrow && grip[0].Item != null && grip[0].Item.CanThrow && !grip[0].Lifting)
            {
                Vector3 direction = player.View.transform.forward;
                Release(1, true, Vector3.zero);
                Release(0, false, direction * 6.2f + Vector3.up * 0.6f, explicitThrow: true);
            }

            ProcessFrame(input[0], input[1], Time.deltaTime, !player.UsingVr);
            HandleButtons();
            MaintainSupplies();
            room.SetInteractionHint(CurrentHint());
        }

        private void LateUpdate()
        {
            if (!OfflineTestMode && player != null)
            {
                FinishEdit();
                player.RenderHands(HandTarget(0), HandTarget(1), grip[0].Item, grip[1].Item);
            }
        }

        // The wrist belongs to its own device, including when two hands deform
        // the same piece. Contact is resolved once, by CabinHand after all moves.
        internal CabinGrip HandTarget(int side) => input[side];

        private string CurrentHint()
        {
            if (previewSocket != null) return socketHint;
            if (floorFocus != null || grip[0].Lifting || grip[1].Lifting) return InteractionHint();
            return Time.time < statusUntil ? status : InteractionHint();
        }

        private string InteractionHint()
        {
            if (grip[0].Lifting || grip[1].Lifting)
                return player.UsingVr ? "保持侧握 · 蛋糕正在靠近" : "按住左键 · 蛋糕正在靠近";
            if (floorFocus != null)
                return player.UsingVr ? "地上的蛋糕 · 按住侧握键捡起" : "地上的蛋糕 · 按住左键捡起";
            var held = grip[0].Item != null ? grip[0].Item : grip[1].Item;
            if (held == null)
            {
                if (hovered != null)
                {
                    if (hovered.Kind == Ingredient.Cake) return player.UsingVr ? "海绵蛋糕 · 侧握拿起，扳机压薄" : "海绵蛋糕 · 按住左键拿起，Q 压薄";
                    if (hovered.Kind == Ingredient.Fondant) return player.UsingVr ? "翻糖 · 双手侧握，拉长或压短" : "翻糖 · 左键拿起，E 加滚轮拉压";
                    if (hovered.Kind == Ingredient.Chocolate) return player.UsingVr ? "巧克力 · 侧握轻拿，扳机捏碎" : "巧克力 · 左键轻拿，Q 捏碎";
                    return player.UsingVr ? "巧克力碎片 · 侧握拿起" : "巧克力碎片 · 按住左键拿起";
                }
                return IdleHint(player.UsingVr);
            }
            if (room.OverCounter(held.transform.position))
            {
                if (held.Kind == Ingredient.Cake)
                    return player.UsingVr ? "松开侧握放回 · 扳机压薄 · B 还原" : "松开左键放回 · Q 压薄 · Z 还原";
                if (held.Kind == Ingredient.Fondant)
                    return player.UsingVr ? "双手拉压 · 扳机弯曲 · 松手放回" : "E 加滚轮拉压 · F 弯曲 · 松手放回";
                if (held.Kind == Ingredient.ChocolateShard)
                    return player.UsingVr ? "松手放回 · 离开材料台按 A 固定" : "松手放回 · 离开材料台按回车固定";
                return player.UsingVr ? "扳机捏碎 · B 还原 · 松手放回" : "Q 捏碎 · Z 还原 · 松手放回";
            }
            if (!player.UsingVr)
            {
                if (held.Kind == Ingredient.Fondant) return "E 加滚轮拉压 · 按住 F 移动弯曲";
                if (held.Kind == Ingredient.ChocolateShard) return "碎片可摆放搭建 · 回车固定";
                if (held.Kind == Ingredient.Chocolate) return "轻拿可做桌面 · Q 捏碎 · Z 还原";
                return "Q 压薄 · 空格投掷 · Z 还原";
            }
            if (held.Kind == Ingredient.Fondant)
                return "双手拉长 / 推短 · 扳机弯曲 · A 固定 · B 还原";
            if (held.Kind == Ingredient.ChocolateShard)
                return "碎片可摆放搭建 · A 固定 · 松开侧握放下";
            return held.Kind == Ingredient.Cake ? "食指扳机捏薄 · A 固定 · B 还原" : "食指扳机捏碎 · A 固定 · B 还原";
        }

        private void HandleButtons()
        {
            ApplyButtons(player.PlaceRequested, player.RestoreRequested, false, player.HelpToggle);
        }

        internal void ReleaseForTrackingChange()
        {
            DropHeldSafely();
            player.ResetHands();
        }

        private void DropHeldSafely()
        {
            ClearPreview();
            SetFloorFocus(null);
            for (int side = 0; side < 2; side++)
            {
                Release(side, true, Vector3.zero);
                grip[side].HadPosition = false;
                grip[side].Velocity = Vector3.zero;
                grip[side].PreventGrab = true;
                grip[side].GripDown = true;
                grip[side].Untracked = 0;
                input[side] = default;
            }
        }

        internal void ApplyButtons(bool place, bool restore, bool returnToBench, bool help)
        {
            if (returnToBench)
            {
                DropHeldSafely();
                player.ReturnToBench();
                FixedPlacement = false;
                helpVisible = false;
                room.ShowHelp(player.View.transform, false);
                ShowStatus(player.UsingVr ? "已回到操作台 · 松开侧握键后重新拿取" : "已回到操作台 · 松开左键后重新拿取");
                Play(CabinSound.Click, player.View.transform.position, .7f);
                player.Buzz(0, .22f);
                return;
            }
            if (help)
            {
                helpVisible = !helpVisible;
                RefreshHistory();
                room.SetHelpContext(grip[0].Item != null ? grip[0].Item : grip[1].Item);
                room.ShowHelp(player.View.transform, helpVisible);
                ShowStatus(helpVisible ? (player.UsingVr ? "已打开本站玩法说明 · Y 关闭" : "已打开本站玩法说明 · H 关闭") :
                    "已关闭玩法说明", false);
                Play(CabinSound.Click, player.View.transform.position, .6f);
                player.Buzz(0, .12f);
                return;
            }
            if (helpVisible && player.UsingVr && (place || restore))
            {
                ChangeHistory(restore);
                return;
            }
            if (!place && !restore) return;
            bool changed = false;
            CabinMaterial handled = null;
            for (int side = 0; side < 2; side++)
            {
                var item = grip[side].Item;
                if (item == null || item.IsBroken || item == handled) continue;
                if (grip[side].Lifting || !input[side].Valid)
                {
                    changed = true;
                    continue;
                }
                handled = item;
                changed = true;
                if (place)
                {
                    string hint = room.PlacementHint(item);
                    if (!string.IsNullOrEmpty(hint))
                    {
                        ShowStatus(hint);
                        Play(CabinSound.Limit, item.transform.position, .6f);
                        player.Buzz(side, .15f);
                        continue;
                    }
                    // Over the supply tables an unsupported block is being put back.
                    // Elsewhere A still allows free construction and socket placement.
                    bool setDown = room.OverCounter(item.transform.position) && !item.HasFixedSupport;
                    bool originalMode = FixedPlacement;
                    FixedPlacement = !setDown;
                    for (int hand = 0; hand < 2; hand++)
                        if (grip[hand].Item == item)
                        {
                            Release(hand, false, Vector3.zero);
                            grip[hand].PreventGrab = true;
                            grip[hand].Velocity = Vector3.zero;
                        }
                    FixedPlacement = originalMode;
                    if (item.Socket == null && setDown)
                    {
                        ShowStatus("已松手 · 材料自然下落");
                    }
                    else if (item.Socket == null)
                    {
                        fixedItems.Add(item);
                        ShowStatus(player.UsingVr ? "已固定 · 侧握可再次拿起" : "已固定 · 松开左键后可重新拿取");
                    }
                }
                else
                {
                    Vector3 position = item.transform.position;
                    Quaternion rotation = item.transform.rotation;
                    Ingredient kind = item.Kind;
                    Vector3? shardSize = kind == Ingredient.ChocolateShard ? item.OriginalSize : (Vector3?)null;
                    // Test the full-sized replacement before discarding the held shape.
                    // A narrow space may accommodate compressed cake but not a new block.
                    item.gameObject.SetActive(false);
                    var replacement = Spawn(kind, position, shardSize);
                    replacement.transform.rotation = rotation;
                    replacement.ResolveOverlap();
                    if (replacement.HasObstruction)
                    {
                        RemoveMaterial(replacement);
                        item.gameObject.SetActive(true);
                        Physics.SyncTransforms();
                        ShowStatus("还原空间不足 · 移到空处再试");
                        Play(CabinSound.Limit, position, .6f);
                        player.Buzz(side, .15f);
                        continue;
                    }
                    for (int hand = 0; hand < 2; hand++)
                        if (grip[hand].Item == item)
                        {
                            grip[hand].Item = null;
                            grip[hand].PreventGrab = true;
                            grip[hand].Velocity = Vector3.zero;
                        }
                    // Shape restoration keeps the same tray reservation.
                    for (int slot = 0; slot < supplyItems.Length; slot++)
                        if (supplyItems[slot] == item) supplyItems[slot] = replacement;
                    item.Break();
                    Grab(side, replacement, input[side], !player.UsingVr);
                    grip[side].PreventGrab = false;
                    grip[side].WaitForPressureRelease = true;
                    ShowStatus(player.UsingVr ? "已还原 · 松开食指扳机后再塑形" : "已还原 · 松开 Q 或 F 后再塑形");
                    Play(CabinSound.Click, position, .65f);
                }
                player.Buzz(side, .22f);
            }
            if (changed) RefreshPreview();
            if (!changed)
            {
                ShowStatus(player.UsingVr ? (place ? "先用侧握键拿材料，再按 A 安装/固定" : "先拿起材料，再按 B 还原形状") :
                    (place ? "按住左键拿材料，再按回车安装或固定" : "按住左键拿材料，再按 Z 还原形状"));
                Play(CabinSound.Limit, player.View.transform.position, .5f);
            }
        }

        internal void ProcessFrame(CabinGrip left, CabinGrip right, float dt, bool desktop = false)
        {
            input[0] = left;
            input[1] = right;
            Physics.SyncTransforms();
            CabinMaterial highlight = null;
            CabinMaterial floorTarget = null;
            for (int side = 0; side < grip.Length; side++)
            {
                var state = grip[side];
                CabinGrip sample = input[side];
                if (state.Item == null || state.Item.IsBroken)
                {
                    state.Item = null;
                    state.Lifting = false;
                }
                if (!sample.Valid)
                {
                    state.HadPosition = false;
                    state.Velocity = Vector3.zero;
                    state.Untracked += dt;
                    if (state.Item != null && state.Untracked > (state.Lifting ? .18f : .45f))
                    {
                        Release(side, true, Vector3.zero);
                        state.PreventGrab = true;
                    }
                    continue;
                }

                float previouslyUntracked = state.Untracked;
                state.Untracked = 0;
                if (!desktop && state.Item != null && previouslyUntracked > 0f &&
                    (state.WasController != sample.IsController || (sample.Position - state.Position).sqrMagnitude > .32f * .32f))
                {
                    // A controller reacquired far away must not drag or fling a prop
                    // across the room. Require a new grip after this discontinuity.
                    Release(side, true, Vector3.zero);
                    state.PreventGrab = true;
                    ShowStatus("追踪已恢复 · 松开侧握键再抓取", false);
                }
                state.WasController = sample.IsController;
                bool freshGrip = sample.Strength >= GrabThreshold && !state.GripDown;
                if (sample.Strength >= GrabThreshold) state.GripDown = true;
                Vector3 velocity = state.HadPosition && dt > 0.0001f
                    ? Vector3.ClampMagnitude((sample.Position - state.Position) / dt, 8f)
                    : Vector3.zero;
                state.Velocity = Vector3.Lerp(state.Velocity, velocity, 1f - Mathf.Exp(-21f * dt));
                state.HadPosition = true;
                state.Position = sample.Position;
                if (sample.Strength <= ReleaseThreshold)
                {
                    state.GripDown = false;
                    if (state.Item != null)
                        Release(side, previouslyUntracked > 0f || state.Lifting, desktop ? Vector3.zero : state.Velocity);
                    state.PreventGrab = false;
                }
                if (state.Item != null)
                    continue;
                if (helpVisible)
                {
                    if (sample.Strength >= GrabThreshold) state.PreventGrab = true;
                    continue;
                }

                var other = grip[1 - side].Item;
                CabinGrip contact = !desktop && !OfflineTestMode ? player.ContactGrip(side, sample) : sample;
                if (!desktop && (!contact.Valid || (contact.Position - sample.Position).sqrMagnitude > .28f * .28f))
                    continue;
                CabinMaterial candidate = desktop && side == 1 ? other :
                    contact.Valid ? FindCandidate(contact, desktop) : null;
                if (candidate != null && candidate == other && grip[1 - side].Lifting)
                    continue;
                // Normal near-hand contact always wins over the standing assist.
                bool assist = desktop && side == 0 && IsFloorCake(candidate);
                if (candidate == null && (!desktop || side == 0))
                {
                    candidate = FindFloorCake(sample, desktop);
                    assist = candidate != null;
                }
                if (candidate == null) continue;
                if (assist)
                {
                    if (freshGrip && !state.PreventGrab)
                        Grab(side, candidate, sample, desktop, lift: true);
                    else if (!state.GripDown && floorTarget == null) floorTarget = candidate;
                    continue;
                }
                highlight = candidate;
                if (sample.Strength >= GrabThreshold && !state.PreventGrab)
                    Grab(side, candidate, sample, desktop);
            }

            if (floorTarget != null && (grip[0].Item == floorTarget || grip[1].Item == floorTarget))
                floorTarget = null;
            SetFloorFocus(floorTarget);
            if (floorTarget != null) highlight = floorTarget;
            if (hovered != highlight)
            {
                if (hovered != null)
                    hovered.SetHighlight(false);
                hovered = highlight;
                if (hovered != null)
                    hovered.SetHighlight(true);
            }

            var first = grip[0].Item;
            var second = grip[1].Item;
            if (first != null && !first.IsBroken)
                UpdateHeld(first, 0, second == first ? 1 : -1, dt, desktop);
            if (second != null && second != first && !second.IsBroken)
                UpdateHeld(second, 1, -1, dt, desktop);
            RefreshPreview();
        }

        private void ClearPreview()
        {
            previewSocket?.Preview(false);
            previewSocket = null;
            socketHint = null;
        }

        private void RefreshPreview()
        {
            CabinMaterial selected = grip[0].Lifting ? null : grip[0].Item;
            var next = selected != null && !selected.IsBroken ? NearbySocket(selected) : null;
            if (next == null && !grip[1].Lifting && grip[1].Item != null && !grip[1].Item.IsBroken)
            {
                selected = grip[1].Item;
                next = NearbySocket(selected);
            }
            if (previewSocket != next)
            {
                ClearPreview();
                previewSocket = next;
                if (next != null)
                    socketHint = "已对准" + next.Label + (player.UsingVr ? " · 按 A 或松手安装" : " · 回车或松开左键安装");
            }
            next?.ShowShape(selected);
        }

        private CabinMaterial FindCandidate(CabinGrip sample, bool desktop)
        {
            if (!desktop)
            {
                CabinMaterial closest = null;
                float distance = ReachRadius;
                foreach (var material in items)
                {
                    if (material.IsBroken || material.Surface.bounds.SqrDistance(sample.Position) > distance * distance)
                        continue;
                    float near = material.DistanceFrom(sample.Position);
                    if (near < distance)
                    {
                        if (Physics.Linecast(sample.Position, material.ClosestPoint(sample.Position),
                            out RaycastHit obstruction, ~0, QueryTriggerInteraction.Ignore) &&
                            obstruction.collider.GetComponentInParent<CabinMaterial>() != material)
                            continue;
                        closest = material;
                        distance = near;
                    }
                }
                if (closest != null)
                    return closest;
            }

            if (!desktop) return null;
            Vector3 origin = player.View.transform.position;
            if (sample.Direction.sqrMagnitude > 0.1f &&
                Physics.Raycast(origin, sample.Direction, out RaycastHit hit, desktop ? 3.25f : 1.7f,
                    ~0, QueryTriggerInteraction.Ignore))
                return hit.collider.GetComponentInParent<CabinMaterial>();
            return null;
        }

        private readonly RaycastHit[] sightHits = new RaycastHit[16];

        private bool IsFloorCake(CabinMaterial item)
        {
            if (item == null || item.IsBroken || item.Kind != Ingredient.Cake ||
                item.Body.isKinematic || !item.Body.useGravity || item.Socket != null ||
                fixedItems.Contains(item) || item == grip[0].Item || item == grip[1].Item ||
                item.transform.position.y > .30f) return false;
            float bottom = item.Surface.bounds.min.y;
            return bottom >= -.025f && bottom <= .035f && item.Body.velocity.sqrMagnitude < .09f &&
                item.Body.angularVelocity.sqrMagnitude < 2.25f;
        }

        private bool ClearSight(Vector3 from, Vector3 to, CabinMaterial target)
        {
            Vector3 path = to - from;
            float length = path.magnitude;
            if (length < .001f) return true;
            int count = Physics.RaycastNonAlloc(from, path / length, sightHits, length, ~0, QueryTriggerInteraction.Ignore);
            if (count == sightHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!(sightHits[i].collider is CharacterController) && sightHits[i].rigidbody != target.Body)
                    return false;
            return true;
        }

        private CabinMaterial FindFloorCake(CabinGrip sample, bool desktop)
        {
            Transform view = player.View.transform;
            Vector3 aim = sample.Direction.normalized;
            if (view.forward.y > -.22f && (desktop || aim.y > -.25f)) return null;
            CabinMaterial best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var item in items)
            {
                if (!IsFloorCake(item)) continue;
                Vector3 center = item.Surface.bounds.center;
                Vector3 eyePath = center - view.position;
                float horizontal = eyePath.x * eyePath.x + eyePath.z * eyePath.z;
                bool focused = item == floorFocus;
                float range = focused ? 2f : 1.9f;
                if (horizontal > range * range) continue;
                // Desktop pitch stops at 75 degrees, so widen the cone directly
                // underfoot. Prefer the centre of gaze when both hands can reach.
                float gaze = Vector3.Dot(view.forward, eyePath.normalized);
                float pointing = Vector3.Dot(aim, (center - sample.Position).normalized);
                float margin = focused ? .006f : 0f;
                bool looking = gaze + margin >= (horizontal < .25f ? .945f : .977f);
                if (!looking && (desktop || aim.y > -.25f || pointing + margin < .96f || gaze < .68f)) continue;
                float score = (looking ? gaze + 1f : pointing) - .003f * horizontal + margin;
                if (score <= bestScore || !ClearSight(view.position, center, item) ||
                    (!desktop && !ClearSight(sample.Position, center, item))) continue;
                best = item;
                bestScore = score;
            }
            return best;
        }

        private void SetFloorFocus(CabinMaterial item)
        {
            if (item == null && floorFocus == null) return;
            floorFocus = item;
            room.ShowFloorPickup(item, player.View.transform, player.UsingVr);
        }

        private void BeginLift(int side, CabinGrip sample, bool desktop)
        {
            GripState state = grip[side];
            var cake = state.Item;
            if (desktop)
            {
                Transform view = player.View.transform;
                Vector3 point = view.position + view.forward * .72f;
                player.ResetReach(point);
                sample = new CabinGrip(point, view.rotation, view.forward, sample.Strength, sample.Bend);
                input[side] = sample;
                state.LiftOffset = Vector3.zero;
            }
            else
            {
                state.LiftOffset = LiftContact(cake, sample);
            }
            state.Velocity = Vector3.zero;
            state.Position = sample.Position;
            player.Buzz(side, .10f);
        }

        private static Vector3 LiftContact(CabinMaterial cake, CabinGrip sample)
        {
            // Aim with the eyes even when the wrist faces elsewhere. Stay on
            // the incoming side of the hand, including for a sideways landing.
            Vector3 approach = (cake.transform.position - sample.Position).normalized;
            Vector3 axis = cake.transform.InverseTransformDirection(approach);
            Bounds bounds = cake.LocalBounds;
            int face = Mathf.Abs(axis.x) > Mathf.Abs(axis.y) ? 0 : 1;
            if (Mathf.Abs(axis.z) > Mathf.Abs(axis[face])) face = 2;
            Vector3 contact = bounds.center;
            contact[face] -= Mathf.Sign(axis[face]) * bounds.extents[face];
            float clearance = Vector3.Dot(sample.Rotation * Vector3.forward, approach) < -.45f ? .12f : .085f;
            return approach * clearance - cake.transform.TransformDirection(contact);
        }

        private void UpdateLift(int side, CabinGrip sample, float dt)
        {
            var state = grip[side];
            var cake = state.Item;
            float step = Mathf.Clamp(dt, 0f, .04f);
            state.LiftTime += step;
            state.Velocity = Vector3.zero;
            Vector3 start = cake.transform.position;
            // Keep a world-space approach until actual contact. Turning the
            // controller mid-lift must not swing the cake through the glove.
            if (state.LiftOffset != Vector3.zero && Vector3.Dot(start - sample.Position, state.LiftOffset) < 0f)
                state.LiftOffset = LiftContact(cake, sample);
            Vector3 goal = sample.Position + state.LiftOffset;
            float distance = Vector3.Distance(start, goal);
            float travel = Mathf.Min(2.75f, .55f + distance * 6f) * step;
            // Use the same full-volume sweep as ordinary carrying. Never pin to
            // a socket, squeeze, or pull the user's glove down during the lift.
            cake.Move(new Pose(Vector3.MoveTowards(start, goal, travel), cake.transform.rotation));
            float remaining = Vector3.Distance(cake.transform.position, goal);
            if (remaining <= .012f)
            {
                Physics.SyncTransforms();
                state.Lifting = false;
                state.BlockedTime = 0f;
                Reanchor(state, cake, sample);
                state.WaitForPressureRelease = Pressure(sample) > .15f;
                Play(CabinSound.Pickup, cake.transform.position, .8f);
                player.Buzz(side, .2f);
                UpdateInstructions();
                return;
            }
            state.BlockedTime = distance - remaining < travel * .1f ? state.BlockedTime + step : 0f;
            if (state.BlockedTime >= .16f || state.LiftTime >= 1.65f)
                CancelBlockedGrip(side);
        }

        private void CancelBlockedGrip(int side)
        {
            Release(side, true, Vector3.zero);
            grip[side].PreventGrab = true;
            grip[side].Velocity = Vector3.zero;
            player.Buzz(side, .14f);
            ShowStatus(player.UsingVr ? "有遮挡 · 松开侧握键，换个角度再抓" : "有遮挡 · 松开左键，换个角度再抓");
        }

        private void Grab(int side, CabinMaterial item, CabinGrip sample, bool desktop, bool lift = false)
        {
            var state = grip[side];
            bool sharing = grip[1 - side].Item == item;
            if (sharing && item.Kind != Ingredient.Cake && item.Kind != Ingredient.Fondant)
                return;
            BeginEdit();
            input[side] = sample;
            state.WasController = sample.IsController;
            state.Untracked = 0f;
            state.Item = item;
            state.Lifting = lift;
            state.BlockedTime = 0f;
            state.LiftTime = 0f;
            state.LimitBuzz = false;
            state.DeformationWork = 0f;
            state.Bending = false;
            state.WaitForPressureRelease = false;
            if (!sharing)
            {
                fixedItems.Remove(item);
                item.Hold();
                if (lift)
                {
                    BeginLift(side, sample, desktop);
                    return;
                }
                if (desktop)
                {
                    player.ResetReach(item.transform.position);
                    sample = new CabinGrip(item.transform.position, sample.Rotation, sample.Direction, sample.Strength, sample.Bend);
                    input[side] = sample;
                }
                Reanchor(state, item, sample);
                state.FondantEnd = item.NearestEnd(sample.Position);
                Play(CabinSound.Pickup, item.transform.position, .75f);
                player.Buzz(side, 0.16f);
                UpdateInstructions();
            }
            else
            {
                Reanchor(state, item, sample);
                state.FondantEnd = 3 - grip[1 - side].FondantEnd;
                Vector3 span = input[1].Position - input[0].Position;
                Vector3 midpoint = (input[1].Position + input[0].Position) * .5f;
                Quaternion inverse = Quaternion.Inverse(item.transform.rotation);
                for (int hand = 0; hand < 2; hand++)
                {
                    // Desktop span may already include this frame's first scroll tick.
                    grip[hand].PairStartDistance = desktop ? item.Length : span.magnitude;
                    grip[hand].PairStartLength = item.Length;
                    grip[hand].PairLocalAxis = inverse * span.normalized;
                    grip[hand].PairLocalOffset = inverse * (item.transform.position - midpoint);
                }
            }
        }

        private static void Reanchor(GripState state, CabinMaterial item, CabinGrip sample)
        {
            Quaternion inverse = Quaternion.Inverse(sample.Rotation);
            state.LocalOffset = inverse * (item.transform.position - sample.Position);
            state.LocalRotation = inverse * item.transform.rotation;
        }

        private void UpdateHeld(CabinMaterial item, int primary, int secondary, float dt, bool desktop)
        {
            CabinGrip first = input[primary];
            if (!first.Valid || (secondary >= 0 && !input[secondary].Valid))
                return;
            if (grip[primary].Lifting)
            {
                UpdateLift(primary, first, dt);
                return;
            }
            float oldCompression = item.Compression;
            float oldCracks = item.CrackAmount;
            float oldLength = item.Length;
            float oldBend = item.CurveBend;
            float oldThickness = item.Thickness;
            GripState primaryState = grip[primary];
            Vector3 firstPoint = first.Position;
            Vector3 secondPoint = secondary >= 0 ? input[secondary].Position : firstPoint;
            float pullDistance = Vector3.Distance(firstPoint, secondPoint);
            float strength = secondary >= 0 ? Mathf.Max(first.Strength, input[secondary].Strength) : first.Strength;
            float pressure = Pressure(first);
            if (primaryState.WaitForPressureRelease && pressure <= .15f)
                primaryState.WaitForPressureRelease = false;
            bool deformationLocked = primaryState.WaitForPressureRelease;
            if (secondary >= 0)
            {
                float secondPressure = Pressure(input[secondary]);
                if (grip[secondary].WaitForPressureRelease && secondPressure <= .15f)
                    grip[secondary].WaitForPressureRelease = false;
                deformationLocked |= grip[secondary].WaitForPressureRelease;
                pressure = Mathf.Max(pressure, secondPressure);
            }
            if (deformationLocked) pressure = 0f;
            bool bend = secondary < 0 && item.Kind == Ingredient.Fondant &&
                !deformationLocked &&
                (first.Bend || (!first.IsController && !desktop && strength > 0.74f)) &&
                (primaryState.Bending || desktop || item.DistanceFrom(firstPoint) < .19f);
            if (bend && !primaryState.Bending)
                primaryState.BendOffset = item.EndWorldPosition(primaryState.FondantEnd) - firstPoint;
            primaryState.Bending = bend;

            if (secondary >= 0 && item.Kind == Ingredient.Fondant)
            {
                // Start from the actual grip, which can be asymmetric or off-axis.
                // Joining a second hand must not snap the material to a new midpoint.
                Vector3 axis = (input[1].Position - input[0].Position).normalized;
                Quaternion rotation = item.transform.rotation;
                if (pullDistance > .025f && primaryState.PairLocalAxis.sqrMagnitude > .5f)
                    rotation = Quaternion.FromToRotation(rotation * primaryState.PairLocalAxis, axis) * rotation;
                Vector3 midpoint = (firstPoint + secondPoint) * .5f;
                item.Move(new Pose(midpoint + rotation * primaryState.PairLocalOffset, rotation));
                float desiredLength = primaryState.PairStartLength + pullDistance - primaryState.PairStartDistance;
                item.Stretch(desiredLength);
                if ((desiredLength >= CabinMaterial.FondantLimit || desiredLength <= CabinMaterial.FondantMinimum) && !primaryState.LimitBuzz)
                {
                    primaryState.LimitBuzz = true;
                    Play(CabinSound.Limit, item.transform.position, .65f);
                    player.Buzz(primary, 0.25f);
                    bool shortest = desiredLength <= CabinMaterial.FondantMinimum;
                    ShowStatus(desktop ? (shortest ? "已压到最短 · 按 E 向上滚动可拉长" : "已拉到最长 · 按 E 向下滚动可压短") :
                        (shortest ? "已压到最短 · 分开双手可重新拉长" : "已拉到最长 · 收拢双手可压短"));
                }
                else if (desiredLength < CabinMaterial.FondantLimit - .03f && desiredLength > CabinMaterial.FondantMinimum + .03f)
                {
                    primaryState.LimitBuzz = false;
                }
            }
            else if (bend)
            {
                item.Bend(primaryState.FondantEnd,
                    item.transform.InverseTransformPoint(firstPoint + primaryState.BendOffset));
                Reanchor(primaryState, item, first);
            }
            else
            {
                Vector3 position = firstPoint + (first.Rotation * primaryState.LocalOffset);
                if (secondary >= 0)
                    position = (position + secondPoint + (input[secondary].Rotation * grip[secondary].LocalOffset)) * 0.5f;
                item.Move(new Pose(position, first.Rotation * primaryState.LocalRotation));
            }

            if (item.Kind == Ingredient.Cake)
            {
                if (secondary >= 0 && !deformationLocked)
                    pressure = Mathf.Max(pressure, Mathf.InverseLerp(0.25f, 0.075f, pullDistance));
                item.Compress(pressure, item.transform.InverseTransformPoint(firstPoint), dt);
            }
            else if (item.Kind == Ingredient.Fondant)
            {
                item.Thin(pressure, dt);
            }
            else if (item.SqueezeChocolate(pressure, dt))
            {
                Shatter(item, primary);
            }
            if (!item.IsBroken)
            {
                item.ResolveOverlap();
                if (secondary < 0 && !desktop && !bend)
                {
                    Vector3 mismatch = firstPoint + first.Rotation * primaryState.LocalOffset - item.transform.position;
                    bool separated = mismatch.sqrMagnitude > .32f * .32f && item.DistanceFrom(firstPoint) > .26f;
                    primaryState.BlockedTime = separated ? primaryState.BlockedTime + Mathf.Min(.05f, dt) : 0f;
                    if (primaryState.BlockedTime >= .24f)
                    {
                        CancelBlockedGrip(primary);
                        return;
                    }
                }
                else primaryState.BlockedTime = 0f;
                primaryState.DeformationWork += Mathf.Abs(item.Compression - oldCompression)
                    + Mathf.Abs(item.CrackAmount - oldCracks) + Mathf.Abs(item.Length - oldLength)
                    + Mathf.Abs(item.CurveBend - oldBend) * 2f + Mathf.Abs(item.Thickness - oldThickness);
                if (primaryState.DeformationWork >= .045f)
                {
                    CabinSound sound = item.Kind == Ingredient.Cake ? CabinSound.Squish :
                        item.Kind == Ingredient.Fondant ? CabinSound.Stretch : CabinSound.Crack;
                    Play(sound, item.transform.position, Mathf.Lerp(.45f, .8f, pressure));
                    primaryState.DeformationWork = 0f;
                }
            }
        }

        private void Release(int side, bool cancelled, Vector3 velocity, bool explicitThrow = false)
        {
            var state = grip[side];
            CabinMaterial item = state.Item;
            cancelled |= state.Lifting;
            state.Lifting = false;
            state.BlockedTime = 0f;
            state.Item = null;
            if (item == null || item.IsBroken)
                return;

            int other = 1 - side;
            if (grip[other].Item == item)
            {
                if (input[other].Valid)
                    Reanchor(grip[other], item, input[other]);
                return;
            }

            if (!cancelled)
            {
                var socket = NearbySocket(item);
                if (socket != null)
                {
                    socket.Place(item);
                    ShowStatus(socket.Label + "已吸附");
                    Play(CabinSound.Place, item.transform.position);
                    player.Buzz(side, 0.2f);
                    UpdateInstructions();
                    return;
                }
                // A brisk, mainly downward return over a tray is not a forward throw.
                bool lowering = !explicitThrow && velocity.y < 0f && velocity.y * velocity.y > .5f * velocity.sqrMagnitude
                    && room.OverCounter(item.transform.position);
                if (item.CanThrow && !lowering && velocity.sqrMagnitude >= ThrowSpeed * ThrowSpeed)
                {
                    item.Launch(Vector3.ClampMagnitude(velocity, 8f), Vector3.Cross(Vector3.up, velocity));
                    ShowStatus("蛋糕已投出", false);
                    Play(CabinSound.Throw, item.transform.position, .65f);
                    return;
                }
            }

            if (!cancelled && FixedPlacement)
            {
                item.Settle();
                Play(CabinSound.Place, item.transform.position, .55f);
            }
            else
                item.Drop();
            if (item.Surface.bounds.min.y < 0.005f)
                item.transform.position += Vector3.up * (0.005f - item.Surface.bounds.min.y);
        }

        private static float Pressure(CabinGrip sample)
        {
            return sample.IsController ? sample.Pressure : Mathf.InverseLerp(.55f, .98f, sample.Strength);
        }

        private CabinSocket NearbySocket(CabinMaterial item)
        {
            CabinSocket closest = null;
            float distance = 0.26f * 0.26f;
            foreach (var socket in room.Sockets)
            {
                if (!socket.Matches(item))
                    continue;
                float near = (socket.Position - item.Surface.bounds.center).sqrMagnitude;
                if (near < distance && socket.CanPlace(item))
                {
                    distance = near;
                    closest = socket;
                }
            }
            return closest;
        }

        private void Shatter(CabinMaterial item, int side)
        {
            Vector3 position = item.transform.position;
            Quaternion rotation = item.transform.rotation;
            item.Break();
            grip[side].Item = null;
            grip[side].PreventGrab = true;
            PruneMaterials();
            int fragments = Mathf.Min(9, EnsureMaterialCapacity(9));
            int created = 0;
            for (int row = -1; row <= 1 && created < fragments; row++)
            {
                for (int column = -1; column <= 1 && created < fragments; column++)
                {
                    Vector3 offset = new Vector3(column * .098f + row * .012f, .018f, row * .075f);
                    var shard = Spawn(Ingredient.ChocolateShard, position + rotation * offset,
                        new Vector3(.092f, .028f, .068f));
                    shard.transform.rotation = rotation * Quaternion.Euler(14f * row, 13f * column, 12f * row);
                    shard.Launch(rotation * (offset * 5f + Vector3.up * .30f),
                        new Vector3(row, column, row - column) * 2f);
                    created++;
                }
            }
            chocolateCracked = true;
            ShowStatus("巧克力已碎裂，可以捡起碎片摆放");
            Play(CabinSound.Shatter, position);
            player.Buzz(side, 0.48f);
            UpdateInstructions();
        }

        private void SpawnSupply(int slot)
        {
            supplyItems[slot] = Spawn(SupplyKinds[slot], room.Supplies[slot]);
            // Tray coordinates leave a small clearance for the occupancy query.
            // Let each new piece settle onto the actual surface before pickup.
            supplyItems[slot].Drop();
            nextSupply[slot] = 0f;
        }

        internal CabinMaterial Spawn(Ingredient kind, Vector3 location, Vector3? shardSize = null)
        {
            Material material = kind == Ingredient.Cake ? room.Cake :
                kind == Ingredient.Fondant ? room.Fondant : room.Chocolate;
            var item = CabinMaterial.Create(transform, kind, location, material, room.Crack, shardSize);
            item.Impact = PlayImpact;
            items.Add(item);
            return item;
        }

        internal void MaintainSupplies()
        {
            // Broken/restored props must stop occupying the budget before checking
            // replenishment. Previously a world at exactly 64 props could never refill.
            PruneMaterials();
            for (int i = 0; i < supplyItems.Length; i++)
            {
                var item = supplyItems[i];
                // Only start the refill delay after the player has let go away from
                // the tray. A return trip must not spawn a second block underneath.
                if (item != null && !item.IsBroken && (grip[0].Item == item || grip[1].Item == item ||
                    (item.transform.position - room.Supplies[i]).sqrMagnitude < .10f))
                {
                    nextSupply[i] = 0f;
                    continue;
                }
                if (nextSupply[i] <= 0f)
                    nextSupply[i] = Time.time + 1.5f;
                if (Time.time < nextSupply[i]) continue;
                // A sphere around a thin bar overlaps the tray itself. Test the
                // full horizontal footprint and only the height of this ingredient.
                if (TrayBlocked(i))
                {
                    nextSupply[i] = Time.time + .25f;
                    continue;
                }
                if (EnsureMaterialCapacity(1) > 0)
                {
                    SpawnSupply(i);
                    capacityHintShown = false;
                }
                else if (!capacityHintShown)
                {
                    capacityHintShown = true;
                    ShowStatus("材料数量已满 · 放下多余材料后会自动补充");
                }
            }
        }

        private void PruneMaterials()
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (item == null)
                {
                    fixedItems.Remove(item);
                    items.RemoveAt(i);
                    continue;
                }
                Vector3 location = item.transform.position;
                if (item.IsBroken || location.y < -1.5f || Mathf.Abs(location.x) > 9f || Mathf.Abs(location.z) > 9f)
                    RemoveMaterial(item);
            }
        }

        private int EnsureMaterialCapacity(int requested)
        {
            // Prefer old loose fragments, then other abandoned props. Never remove
            // a held item, an installed part, an A-fixed construction, or a live tray.
            for (int pass = 0; pass < 2 && items.Count + requested > Limits; pass++)
                for (int i = 0; i < items.Count && items.Count + requested > Limits;)
                {
                    var item = items[i];
                    bool protectedItem = item == hovered || grip[0].Item == item || grip[1].Item == item ||
                        item.Socket != null || fixedItems.Contains(item);
                    for (int slot = 0; slot < supplyItems.Length && !protectedItem; slot++)
                        protectedItem = supplyItems[slot] == item &&
                            (item.transform.position - room.Supplies[slot]).sqrMagnitude < .10f;
                    bool liveThrow = item.IsThrown && item.Body.velocity.sqrMagnitude > .04f;
                    if (!protectedItem && !liveThrow && (pass == 1 || item.Kind == Ingredient.ChocolateShard))
                        RemoveMaterial(item);
                    else i++;
                }
            return Mathf.Max(0, Limits - items.Count);
        }

        private void RemoveMaterial(CabinMaterial item)
        {
            if (item.Socket != null) item.Socket.Clear(item);
            fixedItems.Remove(item);
            if (hovered == item) hovered = null;
            if (floorFocus == item) SetFloorFocus(null);
            item.Break();
            items.Remove(item);
            Destroy(item.gameObject);
        }

        internal void ScoreHit(CabinMaterial cake, Vector3 position)
        {
            if (cake == null || cake.IsBroken || !cake.IsThrown)
                return;
            cake.Break();
            hits++;
            scoreChanged = true;
            ShowStatus(hits == 5 ? "五次命中！打靶挑战完成" : $"命中靶子 · {hits} 分");
            UpdateInstructions();
            Play(hits == 5 ? CabinSound.Success : CabinSound.Hit, position);
            for (int i = 0; i < 9; i++)
            {
                var crumb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                crumb.name = "Cake crumb";
                crumb.transform.SetParent(transform, false);
                crumb.transform.position = position + Vector3.back * .06f;
                crumb.transform.localScale = Vector3.one * .038f;
                crumb.GetComponent<Collider>().enabled = false;
                crumb.GetComponent<Renderer>().sharedMaterial = room.Crumb;
                var body = crumb.AddComponent<Rigidbody>();
                body.velocity = new Vector3(Mathf.Cos(i * 2.4f), 0.4f + i * .085f, -0.65f) * 1.4f;
                Destroy(crumb, 0.65f);
            }
        }

        private static string IdleHint(bool vr) => vr ? "按住侧握键拿起 · Y 本站步骤 · X 回操作台" :
            "按住左键拿起 · H 本站步骤 · Home 回操作台";

        internal void SetGuideMode(bool vr)
        {
            room.SetControlMode(vr);
            room.SetInteractionHint(IdleHint(vr));
            UpdateInstructions(vr);
        }

        private void UpdateInstructions() => UpdateInstructions(player.UsingVr);

        private void UpdateInstructions(bool vr)
        {
            bool seat = room.Sockets[0].Occupant != null;
            bool arm = room.Sockets[1].Occupant != null;
            bool table = room.Sockets[2].Occupant != null;
            bool wall = room.Sockets[3].Occupant != null;
            int progress = (seat ? 1 : 0) | (arm ? 2 : 0) | (chocolateCracked ? 4 : 0) |
                (table ? 8 : 0) | (wall ? 16 : 0) | (hits >= 5 ? 32 : 0);
            if (progress == previousProgress && hits == previousHits && vr == lastMode) return;
            bool justFinishedChair = seat && arm && !chairFinished;
            chairFinished = seat && arm;
            bool allDone = progress == 63 && previousProgress != progress;
            previousProgress = progress;
            previousHits = hits;
            lastMode = vr;
            room.Score.text = hits < 5 ? $"命中  {hits} / 5" : $"完成 · {hits} 次";
            completedSteps = 0;
            for (int mask = progress; mask > 0; mask >>= 1) completedSteps += mask & 1;
            progressLabel = $"工坊进度  {completedSteps} / 6";

            currentGoal = !seat ? "蛋糕椅垫" : !arm ? "翻糖扶手" : !chocolateCracked ? "巧克力碎裂" :
                !table ? "巧克力桌面" : !wall ? "修补墙面" : hits < 5 ? "蛋糕打靶" : "自由搭建";
            string next = !seat ? (vr ? "扳机压薄蛋糕，装上右侧椅垫" : "按 Q 压薄蛋糕，装上右侧椅垫") :
                !arm ? (vr ? "翻糖拉至半米，单手扳机弯曲" : "E 加滚轮拉长，按 F 移动弯曲") :
                !chocolateCracked ? (vr ? "拿起巧克力，慢按扳机捏碎" : "拿起巧克力，按住 Q 捏碎") :
                !table ? "轻拿完整巧克力，装到右侧小桌" :
                !wall ? "取一块蛋糕，填入右后方墙框" :
                hits < 5 ? (vr ? $"左侧挥手投蛋糕，已命中 {hits}/5" : $"左侧空格投蛋糕，已命中 {hits}/5") :
                "全部完成！继续搭建你的家具";
            room.Instructions.text = $"{progressLabel}  ·  {currentGoal}\n{next}";
            desktopSummary = next;
            if (!restoringWorkshop && (justFinishedChair || allDone))
            {
                Play(CabinSound.Success, room.Sockets[0].Position, .85f);
                ShowStatus(allDone ? "工坊挑战全部完成！继续自由搭建" : "椅子完成！试试巧克力或自由搭建");
            }
        }

        private void ShowStatus(string message, bool popup = true)
        {
            status = message;
            statusUntil = Time.time + 2.2f;
            room.SetInteractionHint(message);
            if (popup && !OfflineTestMode && player != null && player.UsingVr && !helpVisible)
                room.ShowAction(player.View.transform, message);
        }

        private void Play(CabinSound sound, Vector3 position, float intensity = 1f)
        {
            if (!OfflineTestMode) workshopAudio.Play(sound, position, intensity);
        }

        private void PlayImpact(Ingredient kind, Vector3 position, float speed)
        {
            CabinSound sound = kind == Ingredient.Chocolate || kind == Ingredient.ChocolateShard
                ? CabinSound.Crack : CabinSound.Impact;
            Play(sound, position, Mathf.Clamp(speed / 4f, .18f, .8f));
        }

        private void OnGUI()
        {
            if (player == null || player.UsingVr || OfflineTestMode || Event.current.type != EventType.Repaint ||
                (helpVisible && player.ResetProgress <= 0f))
                return;
            if (caption == null)
            {
                caption = new GUIStyle(GUI.skin.label)
                {
                    font = room.Instructions.font, fontSize = 16, wordWrap = false,
                    alignment = TextAnchor.MiddleLeft, padding = new RectOffset()
                };
                caption.normal.textColor = new Color(1f, .94f, .83f);
                heading = new GUIStyle(caption) { fontSize = 22, fontStyle = FontStyle.Bold };
                hudNote = new GUIStyle(caption) { fontSize = 14 };
                hudNote.normal.textColor = new Color(.80f, .88f, .86f);
                hudTask = new GUIStyle(caption) { alignment = TextAnchor.MiddleRight, fontSize = 14 };
                hudTask.normal.textColor = new Color(1f, .78f, .44f);
                crosshair = new GUIStyle(heading) { alignment = TextAnchor.MiddleCenter };
            }
            Matrix4x4 before = GUI.matrix;
            Color tint = GUI.color;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 840f, Screen.height / 520f), .1f, 1.25f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            float h = Screen.height / scale;
            var dark = new Color(.075f, .155f, .17f, .93f);
            var gold = new Color(1f, .72f, .37f);
            var sugar = new Color(.49f, .91f, .78f);
            if (player.ResetProgress > 0f)
            {
                var x = (w - 382) * .5f;
                DrawBlock(new Rect(x, h - 90, 382, 56), dark);
                DrawBlock(new Rect(x, h - 39, 382 * player.ResetProgress, 5), gold);
                GUI.Label(new Rect(x + 20, h - 88, 352, 44), "按住 R 两秒重新开始 · 松开取消 · 可撤销", caption);
                GUI.matrix = before;
                return;
            }
            DrawBlock(new Rect(20, 20, 368, 159), dark);
            DrawBlock(new Rect(20, 20, 4, 159), gold);
            GUI.Label(new Rect(42, 30, 210, 34), currentGoal, heading);
            GUI.Label(new Rect(236, 32, 132, 28), progressLabel, hudTask);
            for (int i = 0; i < 6; i++)
                DrawBlock(new Rect(42 + i * 55, 69, 51, 5), i < completedSteps ? sugar : new Color(.26f, .36f, .37f));
            GUI.Label(new Rect(42, 79, 332, 30), desktopSummary, caption);
            GUI.Label(new Rect(42, 112, 337, 22), "WASD 移动    左键抓放    滚轮调距离", hudNote);
            GUI.Label(new Rect(42, 139, 337, 22), "回车安装或固定    Z 还原    H 帮助    Home 回台", hudNote);
            bool confirmed = previewSocket != null || floorFocus != null;
            string prompt = CurrentHint();
            DrawBlock(new Rect(w * .5f - 221, h - 66, 442, 44), dark);
            DrawBlock(new Rect(w * .5f - 221, h - 66, 4, 44), confirmed ? sugar : gold);
            GUI.Label(new Rect(w * .5f - 201, h - 66, 406, 44), prompt, caption);
            GUI.color = confirmed ? sugar : Color.white;
            GUI.Label(new Rect(w * .5f - 16, h * .5f - 16, 32, 32), confirmed ? "◆" : "+", crosshair);
            GUI.color = tint;
            GUI.matrix = before;
        }

        private static void DrawBlock(Rect area, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void OnDestroy()
        {
            FlushWorkshop();
            player?.Dispose();
            room?.Dispose();
        }
    }
}
