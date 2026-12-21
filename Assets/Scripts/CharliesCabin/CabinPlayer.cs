using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit;
using XRDevice = UnityEngine.XR.InputDevice;
using XRUsage = UnityEngine.XR.CommonUsages;

namespace CharliesCabin
{
    internal readonly struct CabinGrip
    {
        internal readonly bool Valid;
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly Vector3 Direction;
        internal readonly float Strength;
        internal readonly bool Bend;
        internal readonly bool IsController;
        internal readonly float Pressure;

        internal CabinGrip(Vector3 position, Quaternion rotation, Vector3 direction, float strength,
            bool bend = false, bool isController = false, float pressure = -1f)
        {
            // A lost device can briefly report an uninitialised pose. Keep those
            // samples out of the solver, velocity history and throw calculation.
            float norm = Quaternion.Dot(rotation, rotation);
            Valid = position.sqrMagnitude < 1e6f && direction.sqrMagnitude < 1e6f &&
                norm > .98f && norm < 1.02f && Mathf.Abs(strength) < 2f && Mathf.Abs(pressure) < 2f;
            Position = position;
            Rotation = rotation;
            Direction = direction;
            Strength = strength;
            Bend = bend;
            IsController = isController;
            Pressure = pressure < 0 ? strength : pressure;
        }
    }

    // Per-hand filter. Valid motion passes through without averaging or a frame of
    // latency. Only discontinuities require a second, consistent observation.
    internal struct CabinTracking
    {
        private CabinGrip accepted;
        private CabinGrip pending;
        private CabinGrip displayed;
        private float lostTime;
        private float displayGap;

        internal CabinGrip Read(CabinGrip sample, float dt)
        {
            dt = Mathf.Clamp(dt, .001f, .05f);
            if (!sample.Valid)
            {
                lostTime += dt;
                pending = default;
                return default;
            }
            if (accepted.Valid)
            {
                // A momentarily occluded Touch controller must not become a
                // tracked pinch and send unrelated pressure or release events.
                bool sourceChanged = accepted.IsController != sample.IsController;
                float limit = .13f + 11f * dt;
                bool jump = (sample.Position - accepted.Position).sqrMagnitude > limit * limit ||
                    Mathf.Abs(Quaternion.Dot(sample.Rotation, accepted.Rotation)) < .65f;
                bool confirmed = pending.Valid && pending.IsController == sample.IsController &&
                    (pending.Position - sample.Position).sqrMagnitude <= limit * limit &&
                    Mathf.Abs(Quaternion.Dot(pending.Rotation, sample.Rotation)) >= .65f;
                if ((sourceChanged && lostTime < .18f) || ((sourceChanged || jump) && !confirmed))
                {
                    pending = sample;
                    lostTime += dt;
                    return default;
                }
            }
            accepted = sample;
            pending = default;
            lostTime = 0f;
            return sample;
        }

        // Mask a dropped frame visually only. Never replay a stale button to gameplay.
        internal CabinGrip ForDisplay(CabinGrip target, float dt)
        {
            if (target.Valid)
            {
                displayed = target;
                displayGap = 0f;
            }
            else if ((displayGap += dt) > .085f) displayed = default;
            return displayed;
        }
    }

    internal sealed class CabinPlayer
    {
        private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        private readonly List<XRHandSubsystem> handSubsystems = new List<XRHandSubsystem>();
        private readonly Transform trackingSpace;
        private readonly GameObject rig;
        private readonly Camera desktopCamera;
        private readonly Camera vrCamera;
        private readonly CabinHand[] gloves = new CabinHand[2];
        private readonly CabinTracking[] tracking = new CabinTracking[2];
        private readonly bool[] previousButtons = new bool[4];
        private readonly bool[] waitForButtonRelease = new bool[4];
        private readonly bool[] waitForDesktopButtonRelease = new bool[5];
        private readonly bool[] waitForDesktopModifierRelease = new bool[3];
        internal bool PlaceRequested { get; private set; }
        internal bool ReturnRequested { get; private set; }
        internal bool RestoreRequested { get; private set; }
        internal bool HelpToggle { get; private set; }
        internal bool UndoRequested { get; private set; }
        internal bool RedoRequested { get; private set; }
        internal bool SafetyRecovery { get; private set; }
        internal bool ModeChanged { get; private set; }
        internal CabinPlayArea Area { get; private set; }
        private bool spawnAligned;
        private readonly XRNode[] nodes = { XRNode.LeftHand, XRNode.RightHand };
        private XRHandSubsystem hands;
        private bool forceDesktop;
        private float nextXrCheck;
        private float lastTracked;
        private float desktopStrength;
        private float desktopReach = 1.15f;
        private float desktopSpan = 0.30f;
        private bool waitForMouseUp;
        private bool desktopStretching;
        private float heading;
        private float pitch = 24f;
        private const float ResetHoldSeconds = 2f;
        private float resetHeldTime;
        private bool waitForResetRelease = true;
        private bool resetConsumed;
        private bool desktopFocusInterrupted;
        // Optional deterministic focus source for offline keyboard tests.
        internal System.Func<bool> DesktopFocusCheck { get; set; }
        private bool DesktopFocused => DesktopFocusCheck != null ? DesktopFocusCheck() : Application.isFocused;

        internal bool UsingVr { get; private set; }
        internal bool DesktopThrow { get; private set; }
        internal bool ResetRequested { get; private set; }
        internal float ResetProgress => Mathf.Clamp01(resetHeldTime / ResetHoldSeconds);
        internal Camera View => UsingVr ? vrCamera : desktopCamera;

        internal CabinPlayer(GameObject rig, Transform trackingSpace, Camera vrCamera, Camera desktopCamera,
            Material handGlow)
        {
            this.rig = rig;
            this.trackingSpace = trackingSpace;
            this.desktopCamera = desktopCamera;
            this.vrCamera = vrCamera;
            desktopCamera.transform.SetPositionAndRotation(CabinPlayArea.Bench + Vector3.up * 1.58f, Quaternion.Euler(24, 0, 0));
            QualitySettings.antiAliasing = 4;
            QualitySettings.pixelLightCount = 2;
            QualitySettings.shadowDistance = 15f;
            foreach (var camera in new[] { vrCamera, desktopCamera })
            {
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 30f;
                camera.allowHDR = false;
                camera.allowMSAA = true;
                camera.renderingPath = RenderingPath.Forward;
            }
            forceDesktop = System.Array.Exists(System.Environment.GetCommandLineArgs(), arg => arg == "-cabin-desktop");
            for (int side = 0; side < gloves.Length; side++)
                gloves[side] = new CabinHand(rig.transform.parent, side, handGlow);
            foreach (var controller in rig.GetComponentsInChildren<XRBaseController>(true))
                controller.hideControllerModel = true;
            foreach (var line in rig.GetComponentsInChildren<XRInteractorLineVisual>(true))
                line.enabled = false;
            foreach (var ray in rig.GetComponentsInChildren<XRRayInteractor>(true)) ray.enabled = false;
            foreach (var teleport in rig.GetComponentsInChildren<TeleportationProvider>(true)) teleport.enabled = false;
            foreach (var snap in rig.GetComponentsInChildren<SnapTurnProviderBase>(true))
                snap.enabled = false;
            foreach (var turn in rig.GetComponentsInChildren<ContinuousTurnProviderBase>(true))
                turn.enabled = false;
            foreach (var move in rig.GetComponentsInChildren<ContinuousMoveProviderBase>(true)) move.enabled = false;
            foreach (var driver in rig.GetComponentsInChildren<CharacterControllerDriver>(true)) driver.enabled = false;
            var locomotion = rig.GetComponentInChildren<LocomotionSystem>(true);
            if (locomotion != null)
            {
                Area = locomotion.xrOrigin.gameObject.AddComponent<CabinPlayArea>();
                Area.Configure(locomotion.xrOrigin);
                var move = locomotion.gameObject.AddComponent<CabinContinuousMove>();
                move.system = locomotion;
                move.moveSpeed = .65f;
                move.forwardSource = vrCamera.transform;
                move.useGravity = false;
                move.gravityApplicationMode = ContinuousMoveProviderBase.GravityApplicationMode.AttemptingMove;
                move.enableFly = false;
                move.Area = Area;
                var turn = locomotion.gameObject.AddComponent<CabinContinuousTurn>();
                turn.system = locomotion;
                turn.turnSpeed = 30f;
                foreach (var vignette in rig.GetComponentsInChildren<TunnelingVignetteController>(true))
                {
                    vignette.locomotionVignetteProviders = new List<LocomotionVignetteProvider>
                    {
                        new LocomotionVignetteProvider { locomotionProvider = move, enabled = true },
                        new LocomotionVignetteProvider { locomotionProvider = turn, enabled = true }
                    };
                    vignette.defaultParameters.apertureSize = .8f;
                    vignette.defaultParameters.featheringEffect = .3f;
                    vignette.defaultParameters.easeInTime = .2f;
                    vignette.defaultParameters.easeOutTime = .25f;
                }
            }
            SelectMode(true);
            Application.focusChanged += HandleDesktopFocusChanged;
        }

        internal void Read(CabinGrip[] output, float deltaTime, CabinMaterial desktopMaterial, CabinMaterial rightHeld)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && (UsingVr || DesktopFocused) && keyboard.f2Key.wasPressedThisFrame)
            {
                forceDesktop = !forceDesktop;
                nextXrCheck = 0;
            }
            ModeChanged = false;
            SelectMode(false);
            if (UsingVr) Area?.Enforce();
            SafetyRecovery = Area != null && Area.ConsumeRecovery();
            ClearRequests();
            if (UsingVr)
            {
                CancelResetHold(true);
                for (int side = 0; side < tracking.Length; side++)
                    output[side] = tracking[side].Read(ReadSide(side), Time.unscaledDeltaTime);
                PlaceRequested = Pressed(XRNode.RightHand, XRUsage.primaryButton, 0);
                RestoreRequested = Pressed(XRNode.RightHand, XRUsage.secondaryButton, 1);
                ReturnRequested = Pressed(XRNode.LeftHand, XRUsage.primaryButton, 2);
                HelpToggle = Pressed(XRNode.LeftHand, XRUsage.secondaryButton, 3);
            }
            else
            {
                ReadDesktop(output, deltaTime, desktopMaterial, keyboard, Mouse.current);
            }

        }

        internal CabinGrip ContactGrip(int side, CabinGrip raw)
        {
            return UsingVr ? gloves[side].Constrained(raw) : raw;
        }

        internal void RenderHands(CabinGrip left, CabinGrip right, CabinMaterial leftHeld, CabinMaterial rightHeld)
        {
            if (UsingVr) Area?.Enforce();
            if (UsingVr) Physics.SyncTransforms();
            for (int side = 0; side < gloves.Length; side++)
                gloves[side].Update(tracking[side].ForDisplay(side == 0 ? left : right, Time.unscaledDeltaTime),
                    UsingVr, View.transform.position,
                    side == 0 ? leftHeld : rightHeld, physicsSynchronized: true);
        }

        internal void ReturnToBench()
        {
            Area?.ReturnToBench();
            desktopCamera.transform.SetPositionAndRotation(CabinPlayArea.Bench + Vector3.up * 1.58f,
                Quaternion.Euler(24, 0, 0));
            heading = 0;
            pitch = 24;
            ResetHands();
        }

        internal void ResetHands()
        {
            ClearRequests();
            CancelResetHold(true);
            ResetDesktopGrip(true);
            for (int button = 0; button < previousButtons.Length; button++)
            {
                previousButtons[button] = false;
                waitForButtonRelease[button] = true;
            }
            for (int button = 0; button < waitForDesktopButtonRelease.Length; button++)
                waitForDesktopButtonRelease[button] = true;
            for (int modifier = 0; modifier < waitForDesktopModifierRelease.Length; modifier++)
                waitForDesktopModifierRelease[modifier] = true;
            for (int side = 0; side < gloves.Length; side++)
            {
                tracking[side] = default;
                gloves[side].ResetPose();
            }
        }

        internal void HandleDesktopFocusChanged(bool focused)
        {
            if (focused)
            {
                desktopFocusInterrupted = false;
                return;
            }
            // Desktop focus is not the headset's focus; do not disturb VR grips.
            CancelResetHold(true);
            if (UsingVr || desktopFocusInterrupted) return;
            desktopFocusInterrupted = true;
            ResetHands();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal void Dispose()
        {
            Application.focusChanged -= HandleDesktopFocusChanged;
        }

        private bool Pressed(XRNode side, InputFeatureUsage<bool> feature, int index)
        {
            XRDevice controller = InputDevices.GetDeviceAtXRNode(side);
            if (!UsingVr || !controller.isValid ||
                (controller.TryGetFeatureValue(XRUsage.isTracked, out bool tracked) && !tracked) ||
                !controller.TryGetFeatureValue(feature, out bool down))
            {
                previousButtons[index] = false;
                waitForButtonRelease[index] = true;
                return false;
            }
            if (waitForButtonRelease[index])
            {
                if (!down) waitForButtonRelease[index] = false;
                return false;
            }
            bool pressed = down && !previousButtons[index];
            previousButtons[index] = down;
            return pressed;
        }

        internal static bool HeadTracked()
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return head.isValid && head.TryGetFeatureValue(XRUsage.isTracked, out bool tracked) && tracked;
        }

        private void SelectMode(bool initial)
        {
            if (!initial && Time.unscaledTime < nextXrCheck)
                return;
            nextXrCheck = Time.unscaledTime + 0.5f;
            SubsystemManager.GetSubsystems(displays);
            bool active = displays.Exists(display => display.running) && HeadTracked();
            if (active)
                lastTracked = Time.unscaledTime;
            // Link can briefly lose the display as well as the pose. Avoid flashing
            // back to the separate desktop camera during that same grace period.
            bool running = !forceDesktop && (active || (UsingVr && Time.unscaledTime < lastTracked + 2f));
            if (initial || UsingVr != running)
            {
                ModeChanged = !initial && UsingVr != running;
                UsingVr = running;
                rig.SetActive(running);
                desktopCamera.gameObject.SetActive(!running);
                if (running && !spawnAligned)
                {
                    Area?.ReturnToBench();
                    spawnAligned = true;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (running && (hands == null || !hands.running))
            {
                SubsystemManager.GetSubsystems(handSubsystems);
                hands = handSubsystems.Find(subsystem => subsystem.running);
            }
        }

        private CabinGrip ReadSide(int side)
        {
            XRDevice controller = InputDevices.GetDeviceAtXRNode(nodes[side]);
            const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
            if (controller.isValid &&
                (!controller.TryGetFeatureValue(XRUsage.trackingState, out InputTrackingState state) ||
                    (state & required) == required) &&
                controller.TryGetFeatureValue(XRUsage.devicePosition, out Vector3 position) &&
                controller.TryGetFeatureValue(XRUsage.deviceRotation, out Quaternion rotation) &&
                (!controller.TryGetFeatureValue(XRUsage.isTracked, out bool tracked) || tracked) &&
                controller.TryGetFeatureValue(XRUsage.grip, out float grip))
            {
                controller.TryGetFeatureValue(XRUsage.trigger, out float trigger);
                Quaternion worldRotation = trackingSpace.rotation * rotation;
                return new CabinGrip(trackingSpace.TransformPoint(position) + worldRotation * new Vector3(0, 0, 0.035f),
                    worldRotation, worldRotation * Vector3.forward, grip, bend: trigger > .55f, isController: true, pressure: trigger);
            }

            if (hands == null || !hands.running)
                return default;
            XRHand hand = side == 0 ? hands.leftHand : hands.rightHand;
            if (!hand.isTracked ||
                !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose index) ||
                !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out Pose thumb))
                return default;

            Vector3 center = (index.position + thumb.position) * 0.5f;
            Vector3 pinchOrigin = trackingSpace.TransformPoint(center);
            Quaternion pose = trackingSpace.rotation * hand.rootPose.rotation;
            float pinch = Mathf.InverseLerp(0.052f, 0.012f, Vector3.Distance(index.position, thumb.position));
            return new CabinGrip(pinchOrigin, pose, Vector3.zero, pinch);
        }

        // Explicit devices make the keyboard/mouse path testable without a headset.
        internal void ReadDesktop(CabinGrip[] output, float deltaTime, CabinMaterial material, Keyboard keyboard, Mouse mouse)
        {
            output[0] = default;
            output[1] = default;
            ClearRequests();
            if (UsingVr)
            {
                CancelResetHold(true);
                return;
            }
            if (!DesktopFocused || (keyboard != null && !keyboard.enabled))
            {
                HandleDesktopFocusChanged(false);
                return;
            }
            HandleDesktopFocusChanged(true);
            bool escape = keyboard != null && keyboard.escapeKey.isPressed;
            ReadDesktopButtons(keyboard, deltaTime, escape);
            if (mouse == null || keyboard == null)
            {
                ResetDesktopGrip(false);
                return;
            }

            if (escape)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ResetDesktopGrip(false);
                ClearRequests();
            }
            else if (mouse.rightButton.wasPressedThisFrame || mouse.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            Transform view = desktopCamera.transform;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 motion = mouse.delta.ReadValue();
                heading += motion.x * 0.14f;
                pitch = Mathf.Clamp(pitch - motion.y * 0.14f, -75f, 75f);
                view.rotation = Quaternion.Euler(pitch, heading, 0);
            }

            float side = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float forward = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            Vector3 motionDirection = Quaternion.Euler(0, heading, 0) *
                Vector3.ClampMagnitude(new Vector3(side, 0, forward), 1f);
            Vector3 step = motionDirection * (escape ? 0f : CabinPlayArea.MotionTime(deltaTime) * 1.85f);
            Vector3 next = view.position + (Area != null ? Area.DesktopStep(view.position, step) : step);
            view.position = new Vector3(Mathf.Clamp(next.x, -CabinPlayArea.XLimit, CabinPlayArea.XLimit), next.y,
                Mathf.Clamp(next.z, CabinPlayArea.Front, CabinPlayArea.Back));

            bool squeeze = DesktopModifier(0, keyboard.qKey.isPressed);
            bool bend = DesktopModifier(1, keyboard.fKey.isPressed);
            bool stretchKey = DesktopModifier(2, keyboard.eKey.isPressed);
            float scroll = escape ? 0f : mouse.scroll.ReadValue().y;
            bool stretch = stretchKey && material != null && material.Kind == Ingredient.Fondant;
            if (stretch && !desktopStretching)
                desktopSpan = material.Length;
            desktopStretching = stretch;
            if (stretch)
                desktopSpan = Mathf.Clamp(desktopSpan + scroll * 0.0012f, CabinMaterial.FondantMinimum, CabinMaterial.FondantLimit);
            else
                desktopReach = Mathf.Clamp(desktopReach + scroll * 0.0012f, 0.40f, 2.75f);

            if (!mouse.leftButton.isPressed)
                waitForMouseUp = false;
            bool command = ReturnRequested || ResetRequested || RestoreRequested || PlaceRequested || HelpToggle ||
                UndoRequested || RedoRequested || keyboard.rKey.isPressed || HasShortcutModifier(keyboard);
            if (!escape && !command && !waitForMouseUp && material != null && material.CanThrow &&
                keyboard.spaceKey.wasPressedThisFrame)
            {
                DesktopThrow = true;
                waitForMouseUp = true;
            }
            bool holding = !waitForMouseUp && mouse.leftButton.isPressed;
            float targetStrength = holding ? (squeeze ? 1f : 0.46f) : 0f;
            desktopStrength = Mathf.MoveTowards(desktopStrength, targetStrength, deltaTime * 3.8f);
            Vector3 point = view.position + view.forward * desktopReach;
            var aim = view.forward;
            output[0] = new CabinGrip(point, view.rotation, aim, holding ? desktopStrength : 0f, bend);
            if (stretch && holding)
                output[1] = new CabinGrip(point + view.right * desktopSpan, view.rotation, Vector3.zero, desktopStrength);
            else
                output[1] = new CabinGrip(point + view.right * desktopSpan, view.rotation, Vector3.zero, 0f);
        }

        private void ClearRequests()
        {
            PlaceRequested = RestoreRequested = ReturnRequested = HelpToggle = false;
            UndoRequested = RedoRequested = false;
            ResetRequested = DesktopThrow = false;
        }

        private void ReadDesktopButtons(Keyboard keyboard, float deltaTime, bool escape)
        {
            if (keyboard == null)
            {
                for (int button = 0; button < waitForDesktopButtonRelease.Length; button++)
                    waitForDesktopButtonRelease[button] = true;
                CancelResetHold(true);
                return;
            }
            if (escape)
            {
                // Esc unlocks the mouse; it never confirms a pending restart or edit.
                CancelResetHold(keyboard.rKey.isPressed);
                waitForDesktopButtonRelease[0] = keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed;
                waitForDesktopButtonRelease[1] = keyboard.zKey.isPressed;
                waitForDesktopButtonRelease[2] = keyboard.homeKey.isPressed;
                waitForDesktopButtonRelease[3] = keyboard.hKey.isPressed;
                waitForDesktopButtonRelease[4] = keyboard.yKey.isPressed;
                return;
            }
            bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            bool modifier = HasShortcutModifier(keyboard);
            bool historyModifier = control && !keyboard.leftAltKey.isPressed && !keyboard.rightAltKey.isPressed &&
                !keyboard.leftMetaKey.isPressed && !keyboard.rightMetaKey.isPressed;
            bool place = DesktopButton(0, keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed,
                keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) && !modifier;
            // One Z edge serves both shortcuts and bare-Z restore. Releasing Ctrl
            // while Z remains held must never turn Undo into Restore.
            bool z = DesktopButton(1, keyboard.zKey.isPressed, keyboard.zKey.wasPressedThisFrame);
            bool y = DesktopButton(4, keyboard.yKey.isPressed, keyboard.yKey.wasPressedThisFrame);
            bool restore = !modifier && z;
            bool redo = historyModifier && (y || (shift && z));
            bool undo = historyModifier && !shift && z && !redo;
            bool returnToBench = DesktopButton(2, keyboard.homeKey.isPressed, keyboard.homeKey.wasPressedThisFrame);
            bool help = DesktopButton(3, keyboard.hKey.isPressed, keyboard.hKey.wasPressedThisFrame) && !modifier;

            // One discrete command per frame; safety return wins over editing or restarting.
            ReturnRequested = returnToBench;
            if (returnToBench || undo || redo || restore || place || help)
                CancelResetHold(keyboard.rKey.isPressed);
            else
                UpdateResetHold(keyboard.rKey.isPressed, modifier || shift, deltaTime);
            RedoRequested = !returnToBench && !ResetRequested && redo;
            UndoRequested = !returnToBench && !ResetRequested && undo;
            RestoreRequested = !returnToBench && !ResetRequested && !undo && !redo && restore;
            PlaceRequested = !returnToBench && !ResetRequested && !undo && !redo && !restore && place;
            HelpToggle = !returnToBench && !ResetRequested && !undo && !redo && !restore && !place && help;
            if (RestoreRequested || UndoRequested || RedoRequested)
            {
                waitForDesktopModifierRelease[0] = keyboard.qKey.isPressed;
                waitForDesktopModifierRelease[1] = keyboard.fKey.isPressed;
                waitForDesktopModifierRelease[2] = keyboard.eKey.isPressed;
            }
        }

        private static bool HasShortcutModifier(Keyboard keyboard)
        {
            return keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed ||
                keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed ||
                keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed;
        }

        private void CancelResetHold(bool requireRelease)
        {
            resetHeldTime = 0f;
            resetConsumed = false;
            waitForResetRelease = requireRelease;
        }

        private void UpdateResetHold(bool down, bool modified, float deltaTime)
        {
            if (!down)
            {
                CancelResetHold(false);
                waitForResetRelease = false;
                return;
            }
            if (modified)
            {
                CancelResetHold(true);
                return;
            }
            if (waitForResetRelease || resetConsumed) return;
            if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
                resetHeldTime = Mathf.Min(ResetHoldSeconds, resetHeldTime + deltaTime);
            if (resetHeldTime >= ResetHoldSeconds)
            {
                ResetRequested = true;
                resetConsumed = true;
            }
        }

        private bool DesktopButton(int index, bool down, bool pressed)
        {
            if (waitForDesktopButtonRelease[index])
            {
                if (!down) waitForDesktopButtonRelease[index] = false;
                return false;
            }
            return pressed;
        }

        private bool DesktopModifier(int index, bool down)
        {
            if (waitForDesktopModifierRelease[index])
            {
                if (!down) waitForDesktopModifierRelease[index] = false;
                return false;
            }
            return down;
        }

        private void ResetDesktopGrip(bool resetReach)
        {
            desktopStrength = 0f;
            desktopSpan = .30f;
            desktopStretching = false;
            waitForMouseUp = true;
            if (resetReach) desktopReach = 1.15f;
        }

        internal void ResetReach(Vector3 target)
        {
            if (!UsingVr)
                desktopReach = Mathf.Clamp(Vector3.Distance(desktopCamera.transform.position, target), 0.40f, 2.75f);
        }

        internal void Buzz(int side, float strength)
        {
            if (UsingVr)
                InputDevices.GetDeviceAtXRNode(nodes[side]).SendHapticImpulse(0, strength, 0.075f);
        }
    }
}
