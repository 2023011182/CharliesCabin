using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace CharliesCabin
{
    // One edit spans a complete grab, including a second hand, reshaping and
    // release. Session history includes loose pieces. Only builds go to disk.
    public sealed partial class CabinGame
    {
        [Serializable]
        private sealed class Piece
        {
            public CabinShapeData shape;
            public Vector3 position;
            public Quaternion rotation;
            public int slot;
            [NonSerialized] public int tray;
            [NonSerialized] public bool dynamicBody;
            [NonSerialized] public bool loose;
        }

        [Serializable]
        private sealed class Workshop
        {
            public int version;
            public int hits;
            public bool cracked;
            public List<Piece> pieces;
        }

        private const int MaxEdits = 16;
        private readonly List<Workshop> undo = new List<Workshop>(MaxEdits);
        private readonly List<Workshop> redo = new List<Workshop>(MaxEdits);
        private Workshop beforeEdit;
        private CabinStorage storage;
        private bool restoringWorkshop;
        private bool scoreChanged;
        private string savedJson;
        private string queuedJson;
        private string writingJson;
        private Task<bool> writing;
        private string storageHint = "尚未保存作品";
        private int queuedCount;
        private float saveAfter;
        private bool HandsBusy => grip[0].Item != null || grip[1].Item != null;

        private bool TrayBlocked(int i)
        {
            Vector3 half = CabinMaterial.InitialSize(SupplyKinds[i]) * .5f + Vector3.one * .001f;
            return Physics.CheckBox(room.Supplies[i], half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        }

        private void FillTrays()
        {
            Physics.SyncTransforms();
            for (int i = 0; i < supplyItems.Length && items.Count < Limits; i++)
                if (!TrayBlocked(i)) SpawnSupply(i);
        }

        private Workshop CaptureWorkshop(bool buildsOnly)
        {
            var state = new Workshop { version = 1, hits = hits, cracked = chocolateCracked,
                pieces = new List<Piece>(items.Count) };
            foreach (var item in items)
            {
                if (item == null || item.IsBroken) continue;
                bool loose = item.Socket == null && !fixedItems.Contains(item);
                if (buildsOnly && loose) continue;
                state.pieces.Add(new Piece
                {
                    shape = item.CaptureShape(),
                    position = item.transform.position,
                    rotation = item.transform.rotation,
                    slot = item.Socket == null ? -1 : room.Sockets.IndexOf(item.Socket),
                    tray = Array.IndexOf(supplyItems, item),
                    dynamicBody = !item.Body.isKinematic,
                    loose = loose
                });
            }
            return state;
        }

        private void ClearWorkshop()
        {
            ClearPreview();
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (item != null) RemoveMaterial(item);
                else items.RemoveAt(i);
            }
            fixedItems.Clear();
            Array.Clear(supplyItems, 0, supplyItems.Length);
            Array.Clear(nextSupply, 0, nextSupply.Length);
            capacityHintShown = false;
            FixedPlacement = false;
        }

        // A disk candidate is applied only at startup in an empty room. If a
        // shape, socket or clearance fails, discard that entire candidate first.
        private bool ReadBuild(string json)
        {
            bool accepted = false;
            try
            {
                var state = JsonUtility.FromJson<Workshop>(json);
                if (state == null || state.version != 1 || state.pieces == null ||
                    state.pieces.Count > Limits || state.hits < 0) return false;
                foreach (var part in state.pieces)
                {
                    if (part == null || part.shape == null || !part.shape.IsValid() ||
                        part.slot < -1 || part.slot >= room.Sockets.Count ||
                        !(part.position.sqrMagnitude < 100f) || part.position.y < 0f ||
                        !(Mathf.Abs(Quaternion.Dot(part.rotation, part.rotation) - 1f) < .001f))
                        return false;
                    if (part.shape.kind != Ingredient.ChocolateShard &&
                        part.shape.size != CabinMaterial.InitialSize(part.shape.kind)) return false;
                    part.tray = -1; // Nonserialized int fields can default to zero.
                    if (!RebuildPiece(part, true)) return false;
                }
                Physics.SyncTransforms();
                foreach (var item in items)
                    if (item.HasObstruction) return false;
                ApplyProgress(state);
                accepted = true;
                return true;
            }
            finally
            {
                if (!accepted) ClearWorkshop();
            }
        }

        private bool RebuildPiece(Piece part, bool fromDisk)
        {
            var shape = part.shape;
            var item = Spawn(shape.kind, part.position,
                shape.kind == Ingredient.ChocolateShard ? shape.size : (Vector3?)null);
            if (!item.RestoreShape(shape)) return false;
            if (part.slot >= 0)
            {
                var socket = room.Sockets[part.slot];
                if (fromDisk && !socket.Matches(item)) return false;
                socket.Place(item);
            }
            else
            {
                item.Move(new Pose(part.position, part.rotation), false);
                if (!part.loose) fixedItems.Add(item);
                // Resume gravity without replaying a throw or awarding a second hit.
                if (part.dynamicBody) item.Drop();
            }
            if (part.tray >= 0) supplyItems[part.tray] = item;
            return true;
        }

        private void ApplyProgress(Workshop state)
        {
            hits = state.hits;
            chocolateCracked = state.cracked;
            restoringWorkshop = true;
            try { UpdateInstructions(); }
            finally { restoringWorkshop = false; }
        }

        private void OpenWorkshop(CabinStorage files)
        {
            storage = files;
            savedJson = storage.Load(ReadBuild);
            if (savedJson != null)
            {
                storageHint = storage.HadError ? "已从备用存档恢复" : $"已恢复 · {items.Count} 件";
                ShowStatus(storageHint + $" · 挑战 {completedSteps}/6");
            }
            else if (storage.HadError)
            {
                storageHint = "存档不可用 · 本次从空白开始";
                ShowStatus(storageHint);
            }
            FillTrays();
            RefreshHistory();
        }

        private void BeginEdit()
        {
            if (storage != null && beforeEdit == null)
                beforeEdit = CaptureWorkshop(false);
        }

        private static void PushEdit(List<Workshop> stack, Workshop state)
        {
            if (stack.Count == MaxEdits) stack.RemoveAt(0);
            stack.Add(state);
        }

        private void FinishEdit()
        {
            if (storage == null) return;
            if ((beforeEdit != null || scoreChanged) && !HandsBusy)
            {
                if (beforeEdit != null)
                {
                    PushEdit(undo, beforeEdit);
                    redo.Clear();
                    beforeEdit = null;
                }
                scoreChanged = false;
                QueueBuild();
            }
            if (writing != null && writing.IsCompleted) CompleteSave();
            if (writing == null && queuedJson != null && Time.unscaledTime >= saveAfter) StartSave();
            if (helpVisible) room.SetHelpContext(grip[0].Item != null ? grip[0].Item : grip[1].Item);
        }

        private void QueueBuild()
        {
            var build = CaptureWorkshop(true);
            string json = JsonUtility.ToJson(build);
            queuedCount = build.pieces.Count;
            // Coalesce rapid edits. An undo back to the saved state also cancels
            // any pending write of the state that the player just left.
            queuedJson = writing == null && savedJson == json ? null : json;
            saveAfter = Time.unscaledTime + .35f;
            storageHint = queuedJson == null ? $"已保存 · {queuedCount} 件" : "正在自动保存";
            RefreshHistory();
        }

        // Keep file sync and checksums off the rendering thread. The worker sees
        // only an immutable string and the file store, never a scene object.
        private void StartSave()
        {
            var files = storage;
            string payload = writingJson = queuedJson;
            writing = Task.Run(() => files.Save(payload));
        }

        private void CompleteSave()
        {
            bool ok = writing.GetAwaiter().GetResult();
            writing = null;
            if (ok) savedJson = writingJson;
            if (queuedJson != writingJson && queuedJson != savedJson) return;
            if (queuedJson == savedJson)
            {
                storageHint = $"已自动保存 · {queuedCount} 件";
            }
            else
            {
                storageHint = "存档不可用 · 请检查剩余空间";
                if (room != null) ShowStatus(storageHint);
            }
            queuedJson = null;
            RefreshHistory();
        }

        private void FlushWorkshop()
        {
            if (storage == null) return;
            if (writing != null) CompleteSave();
            if (queuedJson == null) return;
            StartSave();
            CompleteSave();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveBeforeExit();
        }

        private void OnApplicationQuit() => SaveBeforeExit();

        private void SaveBeforeExit()
        {
            if (storage == null) return;
            FinishEdit();
            FlushWorkshop();
        }

        private void RefreshHistory()
        {
            room.SetHistoryHint(undo.Count, redo.Count, storageHint);
        }

        private bool CanEditHistory()
        {
            if (storage == null) return false;
            if (!HandsBusy)
            {
                FinishEdit();
                return true;
            }
            ShowStatus("先放下手中的材料再操作");
            Play(CabinSound.Limit, player.View.transform.position, .5f);
            return false;
        }

        private void ChangeHistory(bool forward)
        {
            if (!CanEditHistory()) return;
            var source = forward ? redo : undo;
            if (source.Count == 0)
            {
                ShowStatus(forward ? "没有可重做的步骤" : "没有可撤销的步骤");
                Play(CabinSound.Limit, player.View.transform.position, .5f);
                return;
            }
            PushEdit(forward ? undo : redo, CaptureWorkshop(false));
            var state = source[source.Count - 1];
            source.RemoveAt(source.Count - 1);
            ClearWorkshop();
            foreach (var part in state.pieces) RebuildPiece(part, false);
            Physics.SyncTransforms();
            ApplyProgress(state);
            player.ResetHands();
            QueueBuild();
            ShowStatus(forward ? "已重做上一步" : "已撤销上一步");
            Play(CabinSound.Click, player.View.transform.position);
            player.Buzz(1, .18f);
        }

        private void ResetWorkshop()
        {
            if (!CanEditHistory()) return;
            PushEdit(undo, CaptureWorkshop(false));
            redo.Clear();
            ClearWorkshop();
            ApplyProgress(new Workshop());
            FillTrays();
            ApplyButtons(false, false, true, false);
            QueueBuild();
            ShowStatus("工坊已重新开始 · Ctrl+Z 可以撤销");
        }
    }
}
