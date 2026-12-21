using System.Collections.Generic;
using UnityEngine;

namespace CharliesCabin
{
    internal sealed class CabinSocket
    {
        internal string Label { get; }
        internal Vector3 Position { get; private set; }
        internal void Offset(Vector3 delta) { Position += delta; }
        internal Quaternion Rotation { get; }
        internal bool IsRequired { get; }
        internal CabinMaterial Occupant { get; private set; }

        private readonly Ingredient kind;
        private readonly Renderer[] markers;
        private readonly Material quiet;
        private readonly Material ready;
        private readonly MeshFilter shape;
        internal MeshFilter PreviewShape => shape;

        internal CabinSocket(string label, Ingredient kind, Vector3 position, Quaternion rotation, Renderer[] markers,
            Material quiet, Material ready, bool required, Transform parent, Material preview)
        {
            Label = label;
            this.kind = kind;
            Position = position;
            Rotation = rotation;
            this.markers = markers;
            this.quiet = quiet;
            this.ready = ready;
            IsRequired = required;
            shape = new GameObject(label + " · 安装预览").AddComponent<MeshFilter>();
            shape.transform.SetParent(parent, false);
            var renderer = shape.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = preview;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            shape.gameObject.SetActive(false);
        }

        internal bool Matches(CabinMaterial item)
        {
            if (Occupant != null || item.Kind != kind)
                return false;
            if (kind == Ingredient.Cake && IsRequired)
                return item.Compression >= CabinMaterial.SeatCompression;
            if (kind == Ingredient.Fondant && IsRequired)
                return item.Length >= CabinMaterial.ArmLength && item.CurveBend >= 0.016f;
            return kind != Ingredient.Chocolate || item.CrackAmount < 0.91f;
        }

        internal string MissingRequirement(CabinMaterial item, bool desktop = false)
        {
            if (item.Kind != kind)
                return kind == Ingredient.Cake ? "这里需要海绵蛋糕 · 请更换材料" :
                    kind == Ingredient.Fondant ? "这里需要翻糖 · 请更换材料" : "这里需要完整巧克力 · 请更换材料";
            if (IsRequired && kind == Ingredient.Cake && item.Compression < CabinMaterial.SeatCompression)
                return desktop ? "蛋糕还不够薄 · 按住 Q 捏薄" : "蛋糕还不够薄 · 按食指扳机捏薄";
            if (IsRequired && kind == Ingredient.Fondant)
            {
                if (item.Length < CabinMaterial.ArmLength) return desktop ? "翻糖还不够长 · E 加滚轮拉到约半米" : "翻糖还不够长 · 双手拉到约半米";
                if (item.CurveBend < .016f) return desktop ? "扶手需要弧度 · 按住 F 移动鼠标弯曲" : "扶手需要弧度 · 留一手握住，按扳机移动弯曲";
            }
            if (kind == Ingredient.Chocolate && item.CrackAmount >= .91f)
                return desktop ? "巧克力裂纹过多 · 按 Z 还原" : "巧克力裂纹过多 · 按 B 还原或更换材料";
            return null;
        }

        internal void Preview(bool active)
        {
            if (!active)
            {
                shape.gameObject.SetActive(false);
                shape.sharedMesh = null;
            }
            foreach (var marker in markers)
            {
                if (marker == null) continue;
                marker.enabled = Occupant == null;
                marker.sharedMaterial = active ? ready : quiet;
            }
        }

        private Pose PlacementPose(CabinMaterial item)
        {
            Bounds bounds = item.LocalBounds;
            Vector3 anchor = Position;
            Quaternion facing = Rotation;
            if (kind == Ingredient.Fondant)
                return item.ArmrestPose(Position, Rotation);
            else if (kind == Ingredient.Cake && IsRequired)
                anchor.y = .578f - bounds.min.y; // seat frame top + 2 mm
            else if (kind == Ingredient.Chocolate)
                anchor.y = .7945f - bounds.min.y; // side table top + 2 mm
            else if (kind == Ingredient.Cake)
                anchor.z = 3.44f * 1.45f - .002f - bounds.max.y; // inner wall
            return new Pose(anchor, facing);
        }

        internal bool CanPlace(CabinMaterial item) => Matches(item) && item.CanPlaceAt(PlacementPose(item));

        internal void ShowShape(CabinMaterial item)
        {
            if (!shape.gameObject.activeSelf)
            {
                Preview(true);
                shape.gameObject.SetActive(true);
            }
            if (shape.sharedMesh != item.ShapeMesh) shape.sharedMesh = item.ShapeMesh;
            Pose pose = PlacementPose(item);
            shape.transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        internal void Place(CabinMaterial item)
        {
            Occupant = item;
            item.Socket = this;
            item.Settle();
            item.Move(PlacementPose(item), false);
            Preview(false);
        }

        internal void Clear(CabinMaterial item)
        {
            if (Occupant != item)
                return;
            Occupant = null;
            item.Socket = null;
            Preview(false);
        }
    }

    internal sealed class CabinTarget : MonoBehaviour
    {
        internal Vector3 AimPoint => transform.position;
        private CabinGame game;
        private Renderer indicator;
        private Material idle;
        private Material hit;
        private float readyAt;

        internal void Setup(CabinGame owner, Renderer center, Material idleMaterial, Material hitMaterial)
        {
            game = owner;
            indicator = center;
            idle = idleMaterial;
            hit = hitMaterial;
        }

        private void OnCollisionEnter(Collision other)
        {
            var cake = other.rigidbody != null ? other.rigidbody.GetComponent<CabinMaterial>() : null;
            if (cake == null || !cake.IsThrown || Time.time < readyAt)
                return;
            readyAt = Time.time + 0.8f;
            indicator.sharedMaterial = hit;
            game.ScoreHit(cake, transform.position);
        }

        private void Update()
        {
            if (readyAt > 0f && Time.time >= readyAt)
            {
                readyAt = 0f;
                indicator.sharedMaterial = idle;
            }
        }
    }

    internal sealed class CabinRoom
    {
        // World-space limits leave room for the player's body inside the closed wall loop.
        internal static readonly Vector3 WorkbenchStand = new Vector3(0, 0, -1.05f);
        internal static readonly Bounds SafeWalkingBounds = new Bounds(new Vector3(0, 0, -.25f), new Vector3(11.6f, 4f, 9.8f));
        internal readonly List<CabinSocket> Sockets = new List<CabinSocket>();
        internal readonly List<CabinTarget> Targets = new List<CabinTarget>();
        private Collider worktop;
        private Collider throwingCounter;

        internal bool OverCounter(Vector3 point)
        {
            return Above(worktop.bounds, point) || Above(throwingCounter.bounds, point);
        }

        private static bool Above(Bounds surface, Vector3 point)
        {
            // Include the front lip when the centre of a block is just past the edge.
            const float margin = .075f;
            return point.y >= surface.max.y && Mathf.Abs(point.x - surface.center.x) <= surface.extents.x + margin &&
                Mathf.Abs(point.z - surface.center.z) <= surface.extents.z + margin;
        }

        internal readonly Vector3[] Supplies =
        {
            new Vector3(-0.52f, 1.02f, -0.40f), new Vector3(0f, 0.96f, -0.40f),
            new Vector3(0.52f, 0.968f, -0.40f), new Vector3(-1.68f, 1.00f, 0.26f)
        };

        internal TextMesh Instructions { get; private set; }
        internal TextMesh Score { get; private set; }
        internal TextMesh Help { get; private set; }
        internal TextMesh Feedback { get; private set; }
        internal string HelpContents => helpPanel != null && helpPanel.gameObject.activeSelf
            ? string.Join("\n", helpHeading.text, helpMode.text, helpStationTitle.text, helpRecipeNote.text,
                Help.text, helpHistoryHeading.text, helpHistory.text, helpHistoryNote.text,
                helpControlsHeading.text, helpControls.text, helpStorage.text)
            : string.Empty;
        private Transform helpPanel;
        private TextMesh helpHeading;
        private TextMesh helpMode;
        private TextMesh helpStationTitle;
        private TextMesh helpRecipeNote;
        private TextMesh helpHistoryHeading;
        private TextMesh helpHistory;
        private TextMesh helpHistoryNote;
        private TextMesh helpControlsHeading;
        private TextMesh helpControls;
        private TextMesh helpStorage;
        private int undoSteps;
        private int redoSteps;
        private string storageHint = "尚未保存作品";
        private Transform actionPanel;
        private Transform floorPickup;
        private TextMesh floorPrompt;
        private Transform actionBacking;
        private TextMesh actionLabel;
        private Coroutine actionTimeout;
        private bool usingVr = true;
        private bool controlModeSet;
        private CabinMaterial helpContext;
        private StationGuide activeGuide;
        private readonly List<StationGuide> guides = new List<StationGuide>();
        private sealed class StationGuide
        {
            internal int Number;
            internal string Title;
            internal string Steps;
            internal string VrSteps;
            internal string DesktopSteps;
            internal Transform Panel;
            internal Transform OperationPoint;
            internal TextMesh Body;
            internal float Width;
        }
        private readonly Font chineseFont = Resources.Load<Font>("NotoSansSC-Regular");
        private readonly Material worldTextMaterial;
        private readonly Material helpTextMaterial;
        private readonly Material helpBackingMaterial;
        private readonly Material actionTextMaterial;
        private readonly Material actionBackingMaterial;
        internal Material Crack { get; private set; }
        internal Material Cake { get; private set; }
        internal Material Chocolate { get; private set; }
        internal Material Fondant { get; private set; }
        internal Material HandGlow { get; private set; }
        internal Material Crumb { get; private set; }

        private readonly List<Material> materials = new List<Material>();
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private readonly List<Mesh> batchedMeshes = new List<Mesh>();
        private string lastFeedback;
        private readonly Transform room;
        private readonly CabinGame game;
        private readonly Shader surfaceShader;
        private readonly Material wood;
        private readonly Material darkWood;
        private readonly Material cream;
        private readonly Material coral;
        private readonly Material mint;
        private readonly Material blue;
        private readonly Material brass;
        private readonly Material quietSocket;
        private readonly Material hotSocket;
        private readonly Material placementGlaze;
        private readonly Material contactShade;

        internal CabinRoom(CabinGame game, Shader surfaceShader)
        {
            this.game = game;
            this.surfaceShader = surfaceShader;
            Shader textShader = Resources.Load<Shader>("CabinWorldText");
            if (textShader == null) textShader = Shader.Find("Unlit/Transparent");
            worldTextMaterial = new Material(textShader) { name = "Depth-tested workshop labels" };
            worldTextMaterial.mainTexture = chineseFont.material.mainTexture;
            materials.Add(worldTextMaterial);
            Font.textureRebuilt += RefreshFontTexture;
            room = new GameObject("Sugar workshop").transform;
            room.SetParent(game.transform, false);
            wood = Mat("Honey wood", 175, 108, 68);
            darkWood = Mat("Baked cocoa wood", 94, 61, 54);
            cream = Mat("Sugar glaze", 255, 229, 187);
            coral = Mat("Berry icing", 190, 69, 86);
            mint = Mat("Pistachio glaze", 116, 163, 145);
            blue = Mat("Blueberry ice", 46, 79, 98);
            helpTextMaterial = OverlayMaterial(worldTextMaterial, 4001, false);
            helpBackingMaterial = OverlayMaterial(worldTextMaterial, 4000, true);
            actionTextMaterial = OverlayMaterial(worldTextMaterial, 4011, false);
            actionBackingMaterial = OverlayMaterial(worldTextMaterial, 4010, true);
            brass = Mat("Caramel trim", 250, 174, 83);
            quietSocket = Mat("Connection marker", 112, 170, 151, 0.05f);
            hotSocket = Mat("Connection ready", 255, 210, 114, 0.22f);
            placementGlaze = new Material(Resources.Load<Shader>("CabinPlacement")) { name = "薄荷糖安装预览" };
            materials.Add(placementGlaze);
            // A single soft texture grounds the furniture without shadow-map shimmer.
            contactShade = new Material(textShader) { name = "家具接触阴影", renderQueue = 2950 };
            contactShade.color = new Color(.12f, .055f, .045f, .4f);
            contactShade.mainTexture = MakeTexture("柔和投影", (x, y) =>
            {
                float u = (x - 47.5f) / 47.5f, v = (y - 47.5f) / 47.5f;
                float alpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(u * u + v * v));
                return new Color(1f, 1f, 1f, alpha);
            });
            materials.Add(contactShade);
            Crack = Mat("Inside the crack", 28, 13, 18);
            Cake = Mat("Sponge cake", 255, 194, 106, 0.015f);
            Chocolate = Mat("Chocolate", 104, 52, 39, 0.015f);
            Fondant = Mat("Strawberry fondant", 238, 117, 150, 0.015f);
            HandGlow = Mat("奶油色烘焙手套", 247, 224, 191, 0.03f);
            Crumb = Mat("Sponge crumbs", 250, 162, 83);
            ApplyIngredientTextures();
            MakeShell();
            Decorate();
            var shell = new GameObject("加宽的甜品工坊").transform;
            shell.SetParent(room, false);
            var architecture = new List<Transform>();
            foreach (Transform child in room)
                if (child != shell) architecture.Add(child);
            foreach (Transform child in architecture) child.SetParent(shell, true);
            shell.localScale = new Vector3(1.45f, 1.12f, 1.45f);
            BatchArchitecture(shell);
            Box("Front boundary", new Vector3(0, 1.5f, -5.55f), new Vector3(12.7f, 3f, .15f), cream, true);
            Box("Continuous safety foundation", new Vector3(0, -.40f, .1f), new Vector3(14.2f, .5f, 13.2f), darkWood, true);
            MakeBench();
            int first = room.childCount;
            MakeChair();
            ShiftStation(first, new Vector3(.6f, 0, .3f), 0, 2);
            first = room.childCount;
            MakeThrowArea();
            ShiftStation(first, new Vector3(-1.4f, 0, .8f), 2, 0);
            Supplies[3] += new Vector3(-1.4f, 0, .8f);
            first = room.childCount;
            MakeFreeBuildArea();
            ShiftStation(first, new Vector3(1.3f, 0, 1.3f), 2, 2);
            MakeHelp();
        }

        private void ShiftStation(int first, Vector3 delta, int socketStart, int socketCount)
        {
            for (int i = first; i < room.childCount; i++) room.GetChild(i).position += delta;
            for (int i = socketStart; i < socketStart + socketCount; i++) Sockets[i].Offset(delta);
        }

        private void MakeHelp()
        {
            helpPanel = new GameObject("中文操作说明").transform;
            helpPanel.SetParent(room, false);
            // All manual layers use explicit queues. The cards and dividing rules
            // must never cover text when the whole manual is drawn over the room.
            helpBackingMaterial.color = new Color(.065f, .12f, .16f);
            helpTextMaterial.renderQueue = 4006;
            var card = new Material(helpBackingMaterial)
            {
                name = "配方手册纸页", renderQueue = 4002, color = new Color(.115f, .205f, .25f)
            };
            var gold = new Material(helpBackingMaterial)
            {
                name = "配方手册金色分隔", renderQueue = 4003, color = new Color(.88f, .62f, .30f)
            };
            materials.Add(card);
            materials.Add(gold);
            HelpPlate("操作说明板", Vector3.zero, new Vector3(2.08f, 1.42f, .055f), helpBackingMaterial);
            HelpPlate("本站配方纸页", new Vector3(-.50f, -.055f, -.038f), new Vector3(.98f, .96f, .016f), card);
            HelpPlate("手册按键纸页", new Vector3(.54f, -.055f, -.038f), new Vector3(.88f, .96f, .016f), card);
            HelpPlate("手册标题金线", new Vector3(0, .465f, -.05f), new Vector3(1.88f, .012f, .006f), gold);
            HelpPlate("按键分隔线", new Vector3(.54f, -.14f, -.05f), new Vector3(.76f, .008f, .006f), gold);
            HelpPlate("存档分隔线", new Vector3(0, -.565f, -.05f), new Vector3(1.88f, .008f, .006f), gold);

            Color titleColor = new Color(1f, .82f, .49f);
            Color quietColor = new Color(.66f, .83f, .78f);
            helpHeading = HelpLabel("手册总标题", new Vector2(-.94f, .625f), .062f, titleColor);
            helpMode = HelpLabel("手册输入方式", new Vector2(.15f, .602f), .038f, quietColor);
            helpStationTitle = HelpLabel("本站配方标题", new Vector2(-.91f, .35f), .065f, titleColor);
            helpRecipeNote = HelpLabel("配方阅读说明", new Vector2(-.91f, .255f), .030f, quietColor);
            Help = HelpLabel("本站配方正文", new Vector2(-.91f, .165f), .048f, cream.color);
            Help.lineSpacing = 1.18f;
            helpHistoryHeading = HelpLabel("手册内快捷键标题", new Vector2(.15f, .35f), .043f, titleColor);
            helpHistory = HelpLabel("撤销重做快捷键", new Vector2(.15f, .255f), .040f, cream.color);
            helpHistoryNote = HelpLabel("历史操作条件", new Vector2(.15f, -.05f), .034f, quietColor);
            helpControlsHeading = HelpLabel("关闭后操作标题", new Vector2(.15f, -.19f), .034f, titleColor);
            helpControls = HelpLabel("常用操作按键", new Vector2(.15f, -.26f), .036f, cream.color);
            helpStorage = HelpLabel("本地自动存档状态", new Vector2(-.91f, -.603f), .038f, quietColor);
            SetFittedText(helpHeading, "甜品工坊 / 配方手册", .062f, 1.05f, .105f);
            SetFittedText(helpRecipeNote, "关闭手册后，再按下方步骤操作", .030f, .84f, .05f);
            SetFittedText(helpHistoryHeading, "手册打开时", .043f, .77f, .07f);
            helpPanel.gameObject.SetActive(false);
            Feedback = Text("侧握拿起 · 松手落下 · A 安装/固定", new Vector3(0, 1.175f, .31f), .040f, cream.color);
        }

        private void HelpPlate(string name, Vector3 position, Vector3 size, Material material)
        {
            var plate = Box(name, Vector3.zero, size, material);
            plate.transform.SetParent(helpPanel, false);
            plate.transform.localPosition = position;
        }

        private TextMesh HelpLabel(string name, Vector2 position, float size, Color color)
        {
            var label = Text("", Vector3.zero, size, color);
            label.name = name;
            label.GetComponent<Renderer>().sharedMaterial = helpTextMaterial;
            label.anchor = TextAnchor.UpperLeft;
            label.alignment = TextAlignment.Left;
            label.lineSpacing = 1.12f;
            label.transform.SetParent(helpPanel, false);
            label.transform.localPosition = new Vector3(position.x, position.y, -.07f);
            return label;
        }

        internal void ShowHelp(Transform view, bool visible)
        {
            if (visible && view == null) return;
            helpPanel.gameObject.SetActive(visible);
            if (!visible) return;
            if (floorPickup != null) floorPickup.gameObject.SetActive(false);
            if (actionPanel != null) actionPanel.gameObject.SetActive(false);
            if (actionTimeout != null)
            {
                game.StopCoroutine(actionTimeout);
                actionTimeout = null;
            }
            activeGuide = FindHelpGuide(view.position);
            RefreshHelpText();
            // Place it in the gaze used to open it, including when looking down at
            // a workpiece. It stays still afterwards rather than following head jitter.
            Vector3 forward = view.forward.normalized;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > .97f ? view.up : Vector3.up;
            helpPanel.SetPositionAndRotation(view.position + forward * 1.60f,
                Quaternion.LookRotation(forward, up));
            helpPanel.localScale = Vector3.one;
        }

        internal void SetControlMode(bool usingVr)
        {
            if (controlModeSet && this.usingVr == usingVr) return;
            this.usingVr = usingVr;
            controlModeSet = true;
            foreach (var guide in guides)
            {
                guide.Steps = usingVr ? guide.VrSteps : guide.DesktopSteps;
                SetFittedText(guide.Body, guide.Steps, .043f, guide.Width * .88f, .38f);
            }
            if (helpPanel.gameObject.activeSelf) RefreshHelpText();
        }

        internal void SetHelpContext(CabinMaterial held)
        {
            CabinMaterial next = held != null && !held.IsBroken ? held : null;
            if (helpContext == next) return;
            helpContext = next;
            if (helpPanel.gameObject.activeSelf) RefreshHistoryText();
        }

        internal void SetHistoryHint(int undoCount, int redoCount, string storage)
        {
            storage = string.IsNullOrWhiteSpace(storage) ? "尚未保存作品" : storage;
            if (undoSteps == undoCount && redoSteps == redoCount && storageHint == storage) return;
            undoSteps = undoCount;
            redoSteps = redoCount;
            storageHint = storage;
            if (helpPanel.gameObject.activeSelf) RefreshHistoryText();
        }

        private StationGuide FindHelpGuide(Vector3 viewerPosition)
        {
            StationGuide nearest = null;
            float distance = float.PositiveInfinity;
            foreach (var guide in guides)
            {
                // Signs sit above and beside the work. Select by the actual work area,
                // independent of eye height and of which side carries its sign.
                Vector3 offset = guide.OperationPoint.position - viewerPosition;
                offset.y = 0;
                float squared = offset.sqrMagnitude;
                if (squared < distance) { nearest = guide; distance = squared; }
            }
            if (nearest != null && (nearest.Number == 2 || nearest.Number == 3))
            {
                int chairStep = 2;
                if (helpContext != null && !helpContext.IsBroken && helpContext.Kind == Ingredient.Fondant)
                    chairStep = 3;
                else if (helpContext != null && !helpContext.IsBroken && helpContext.Kind == Ingredient.Cake)
                    chairStep = 2;
                else if (Sockets.Count > 1 && Sockets[0].Occupant != null && Sockets[1].Occupant == null)
                    chairStep = 3;
                foreach (var guide in guides)
                    if (guide.Number == chairStep) return guide;
            }
            return nearest;
        }

        private void RefreshHelpText()
        {
            SetFittedText(helpMode, usingVr ? "VR 手柄  /  Y 关闭" : "键盘鼠标  /  H 关闭", .038f, .79f, .065f);
            SetFittedText(helpStationTitle, activeGuide != null ? activeGuide.Title : "自由练习", .065f, .84f, .09f);
            string goal;
            switch (activeGuide != null ? activeGuide.Number : 0)
            {
                case 1: goal = "目标：认识三种材料，\n练习压薄、拉压与碎裂。"; break;
                case 2: goal = "目标：压薄蛋糕，\n补齐柔软的椅垫。"; break;
                case 3: goal = "目标：拉长并弯曲翻糖，\n补齐椅子的扶手。"; break;
                case 4: goal = "目标：保持巧克力完整，\n为小桌装好桌面。"; break;
                case 5: goal = "目标：用蛋糕填入缺口，\n把墙面修补完整。"; break;
                case 6: goal = "目标：把蛋糕投向靶子，\n累计命中 5 次。"; break;
                default: goal = "目标：选择喜欢的材料，\n完成工坊中的作品。"; break;
            }
            SetFittedText(Help, goal + (activeGuide != null ? "\n\n" + activeGuide.Steps : ""), .048f, .84f, .65f);
            SetFittedText(helpControlsHeading, usingVr ? "看向地上的蛋糕，按住侧握键捡起" :
                "瞄准地上的蛋糕，按住左键捡起", .034f, .77f, .055f);
            string controls = usingVr
                ? "侧握抓取 · 松开放下\n扳机塑形 · A 安装/固定\nB 还原 · X 回操作台\n左摇杆移动 · 右摇杆连续转向"
                : "按住左键抓取 · 松开放下\nQ 塑形 · E + 滚轮拉压\nF + 鼠标弯曲 · 滚轮调远近\nEnter 安装/固定 · Z 还原\nWASD 移动 · 空格投掷";
            SetFittedText(helpControls, controls, .036f, .77f, .245f);
            RefreshHistoryText();
        }

        private void RefreshHistoryText()
        {
            bool holding = helpContext != null && !helpContext.IsBroken;
            string undoState = holding ? "先放下材料" : undoSteps == 0 ? "暂无" : $"{undoSteps} 步可用";
            string redoState = holding ? "先放下材料" : redoSteps == 0 ? "暂无" : $"{redoSteps} 步可用";
            string history = usingVr
                ? "A  撤销 · " + undoState + "\nB  重做 · " + redoState + "\nX  关闭并回操作台\nY  关闭手册"
                : "Ctrl+Z  撤销 · " + undoState + "\nCtrl+Y  重做 · " + redoState + "\nHome  回操作台\nH  关闭手册";
            SetFittedText(helpHistory, history, .040f, .77f, .27f);
            SetFittedText(helpHistoryNote, usingVr ? "空手操作 · 可回退 16 步" : "空手操作 · 关手册后也能撤销",
                .034f, .77f, .065f);
            helpStorage.color = storageHint.Contains("不可用")
                ? new Color(1f, .75f, .55f) : new Color(.66f, .83f, .78f);
            SetFittedText(helpStorage, "本地存档 · " + storageHint +
                "      保存安装件、固定件和挑战进度", .038f, 1.82f, .08f);
        }

        internal void ShowFloorPickup(CabinMaterial cake, Transform view, bool vr)
        {
            if (cake == null || helpPanel.gameObject.activeSelf)
            {
                if (floorPickup != null) floorPickup.gameObject.SetActive(false);
                return;
            }
            if (floorPickup == null)
            {
                floorPickup = new GameObject("地面拾取提示").transform;
                floorPickup.SetParent(room, false);
                var plate = Box("拾取提示底板", Vector3.zero, new Vector3(.53f, .105f, .014f), blue);
                plate.transform.SetParent(floorPickup, false);
                var accent = Box("拾取标记", new Vector3(-.25f, 0, -.009f), new Vector3(.018f, .105f, .006f), brass);
                accent.transform.SetParent(floorPickup, false);
                floorPrompt = Text("", new Vector3(.01f, 0, -.013f), .052f, cream.color);
                floorPrompt.name = "拾取操作";
                floorPrompt.transform.SetParent(floorPickup, false);
                foreach (var visual in floorPickup.GetComponentsInChildren<Renderer>())
                    visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            string prompt = vr ? "按住侧握键捡起" : "按住左键捡起";
            if (floorPrompt.text != prompt) SetFittedText(floorPrompt, prompt, .052f, .45f, .075f);
            Vector3 center = cake.Surface.bounds.center;
            Vector3 forward = (center - view.position).normalized;
            Quaternion facing = Quaternion.LookRotation(forward, view.up);
            // Keep the card above the silhouette even when looking straight down.
            Vector3 position = center + facing * Vector3.up * .285f - forward * .08f;
            floorPickup.SetPositionAndRotation(position, facing);
            floorPickup.gameObject.SetActive(true);
        }

        internal void SetInteractionHint(string message)
        {
            if (lastFeedback == message) return;
            lastFeedback = message;
            SetFittedText(Feedback, message ?? "", .040f, 1.64f, .07f);
        }

        internal string PlacementHint(CabinMaterial item)
        {
            CabinSocket nearest = null;
            float nearestSquared = .30f * .30f;
            Vector3 center = item.Surface.bounds.center;
            foreach (var socket in Sockets)
            {
                if (socket.Occupant != null) continue;
                float squared = (socket.Position - center).sqrMagnitude;
                if (squared < .26f * .26f && socket.CanPlace(item)) return null;
                if (squared >= nearestSquared) continue;
                nearest = socket;
                nearestSquared = squared;
            }
            if (nearest == null) return null;
            if (nearestSquared < .26f * .26f && nearest.Matches(item))
                return "安装位置被挡住了 · 先移开障碍物";
            return nearest.MissingRequirement(item, !usingVr) ?? (usingVr ? "再靠近安装框一点 · 框变亮后按 A" : "再靠近安装框一点 · 框变亮后按回车");
        }

        private void BatchArchitecture(Transform architecture)
        {
            // Only immutable architecture is combined. All materials, sockets,
            // targets and interactive labels keep their independent renderers.
            var originals = new HashSet<Mesh>();
            foreach (var filter in architecture.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null) originals.Add(filter.sharedMesh);
            StaticBatchingUtility.Combine(architecture.gameObject);
            var combined = new HashSet<Mesh>();
            foreach (var filter in architecture.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null && !originals.Contains(filter.sharedMesh) && combined.Add(filter.sharedMesh))
                    batchedMeshes.Add(filter.sharedMesh);
        }

        internal void ShowAction(Transform view, string message)
        {
            if (view == null || string.IsNullOrEmpty(message)) return;
            // The intentionally opened guide has priority; results remain on the
            // workbench feedback strip without adding another overlay over its text.
            if (helpPanel != null && helpPanel.gameObject.activeSelf) return;
            if (actionPanel == null)
            {
                actionPanel = new GameObject("操作结果提示").transform;
                actionPanel.SetParent(room, false);
                var backing = Box("操作结果底板", Vector3.zero, new Vector3(.96f, .28f, .035f), actionBackingMaterial);
                backing.transform.SetParent(actionPanel, false);
                backing.transform.localPosition = Vector3.zero;
                actionBacking = backing.transform;
                actionLabel = Text("", new Vector3(0, 0, -.035f), .036f, cream.color);
                actionLabel.GetComponent<Renderer>().sharedMaterial = actionTextMaterial;
                actionLabel.transform.SetParent(actionPanel, false);
                actionLabel.transform.localPosition = new Vector3(0, 0, -.035f);
                actionLabel.lineSpacing = 1.1f;
            }
            var wrapped = new System.Text.StringBuilder();
            float column = 0;
            int lines = 1;
            foreach (char letter in message)
            {
                if (letter == '\r') continue;
                float width = letter <= 127 ? .55f : 1f;
                if (letter == '\n' || column + width > 16f)
                {
                    if (lines == 3) { wrapped.Append('…'); break; }
                    wrapped.Append('\n');
                    column = 0;
                    lines++;
                    if (letter == '\n') continue;
                }
                wrapped.Append(letter);
                column += width;
            }
            float height = Mathf.Max(.23f, lines * .095f + .10f);
            actionBacking.localScale = new Vector3(.96f, height, .035f);
            SetFittedText(actionLabel, wrapped.ToString(), .036f, .84f, height - .09f);
            Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            actionPanel.SetPositionAndRotation(view.position + forward * 1.25f + right * .50f + Vector3.up * .26f,
                Quaternion.LookRotation(forward, Vector3.up));
            actionPanel.gameObject.SetActive(true);
            if (actionTimeout != null) game.StopCoroutine(actionTimeout);
            actionTimeout = game.StartCoroutine(HideAction());
        }

        private System.Collections.IEnumerator HideAction()
        {
            yield return new WaitForSecondsRealtime(2.2f);
            if (actionPanel != null) actionPanel.gameObject.SetActive(false);
            actionTimeout = null;
        }

        private void MakeShell()
        {
            RenderSettings.ambientLight = new Color(0.62f, 0.62f, 0.67f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            var main = new GameObject("Window light").AddComponent<Light>();
            main.transform.SetParent(room, false);
            main.transform.rotation = Quaternion.Euler(48, -35, 0);
            main.type = LightType.Directional;
            main.color = new Color(1f, 0.92f, 0.83f);
            main.intensity = 0.86f;
            // Stylized ambient lighting avoids moving shadow-map edges on thin wall trim in VR.
            main.shadows = LightShadows.None;
            var floor = Box("Floor", new Vector3(0, -.11f, .15f), new Vector3(8.8f, .22f, 8f), darkWood, true);
            floor.GetComponent<Renderer>().enabled = false;
            var amberPlank = Mat("Amber plank", 159, 105, 78);
            amberPlank.mainTexture = wood.mainTexture;
            for (int x = -5; x <= 5; x++)
            {
                var plank = x % 2 == 0 ? wood : amberPlank;
                Box("Floorboard", new Vector3(x * .8f, -.009f, .15f), new Vector3(.8f, .018f, 8f), plank);
            }

            Box("Back wall", new Vector3(0, 1.65f, 3.55f), new Vector3(8.8f, 3.3f, .22f), cream, true);
            Box("Left wall", new Vector3(-4.35f, 1.65f, .15f), new Vector3(.22f, 3.3f, 8f), cream, true);
            Box("Right wall", new Vector3(4.35f, 1.65f, .15f), new Vector3(.22f, 3.3f, 8f), cream, true);
            Box("Back plinth", new Vector3(0, .39f, 3.40f), new Vector3(8.49f, .76f, .08f), darkWood);
            for (int i = -6; i <= 6; i++)
                Box("Wall panel", new Vector3(i * .64f, .39f, 3.345f), new Vector3(.58f, .62f, .035f),
                    i % 2 == 0 ? wood : darkWood);
            Box("Glaze rail", new Vector3(0, .8f, 3.37f), new Vector3(8.48f, .11f, .17f), wood);
            Box("Top beam", new Vector3(0, 3.11f, 3.32f), new Vector3(8.56f, .19f, .25f), darkWood);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 4.21f;
                Box("Side wall cocoa panel", new Vector3(x, .36f, -.03f), new Vector3(.065f, .70f, 6.9f), darkWood);
                Box("Side wall caramel rail", new Vector3(x - side * .043f, .73f, -.03f), new Vector3(.096f, .085f, 6.87f), wood);
                for (int i = 0; i < 5; i++)
                    Box("Side timber post", new Vector3(x, 1.87f, -2.69f + i * 1.39f),
                        new Vector3(.124f, 2.72f, .15f), wood);
            }
            foreach (float x in new[] { -4.14f, -1.98f, 1.97f, 4.14f })
                Box("Timber post", new Vector3(x, 1.97f, 3.36f), new Vector3(.14f, 2.62f, .16f), darkWood);

            Box("Shop window frame", new Vector3(0, 1.91f, 3.39f), new Vector3(2.2f, 1.35f, .12f), darkWood);
            Box("Shop window sky", new Vector3(0, 1.91f, 3.31f), new Vector3(2.03f, 1.18f, .06f), blue);
            Box("Snow outside", new Vector3(0, 1.45f, 3.27f), new Vector3(2.01f, .2f, .04f), mint);
            Box("Window divider", new Vector3(0, 1.91f, 3.25f), new Vector3(.055f, 1.19f, .05f), wood);
            Box("Window divider", new Vector3(0, 1.92f, 3.25f), new Vector3(2.02f, .055f, .05f), wood);
            Box("Windowsill", new Vector3(0, 1.21f, 3.30f), new Vector3(2.25f, .10f, .28f), wood);
            for (int i = -4; i <= 4; i++)
            {
                float y = 2.83f - .12f * (1f - Mathf.Abs(i) / 4f);
                var candy = Primitive(PrimitiveType.Sphere, "Icing garland", new Vector3(i * .41f, y, 3.28f),
                    new Vector3(.12f, .12f, .12f), i % 2 == 0 ? coral : mint);
                candy.transform.localRotation = Quaternion.Euler(0, i * 12, 0);
            }

            BiColorPole(new Vector3(3.84f, 0, 2.95f));
            BiColorPole(new Vector3(-3.84f, 0, 2.95f));
            var glow = new GameObject("Pendant lamp").AddComponent<Light>();
            glow.transform.SetParent(room, false);
            glow.transform.position = new Vector3(0, 2.6f, .25f);
            glow.type = LightType.Point;
            glow.color = new Color(1.0f, .76f, .47f);
            glow.intensity = 1.35f;
            glow.range = 5f;
            Box("灯杆", new Vector3(0, 3f, .25f), new Vector3(.041f, .46f, .041f), darkWood);
            Primitive(PrimitiveType.Cylinder, "灯罩", new Vector3(0, 2.82f, .25f), new Vector3(.5f, .074f, .5f), coral);
            Primitive(PrimitiveType.Sphere, "Caramel pendant", glow.transform.position + Vector3.up * .15f,
                new Vector3(.42f, .19f, .42f), Mat("暖糖灯", 255, 216, 148, .74f));
        }

        private void Decorate()
        {
            var berryShadow = Mat("Black cherry", 111, 51, 65);
            var parchment = Mat("Wafer paper", 249, 211, 153);
            var snow = Mat("Winter window light", 161, 213, 216, 0.20f);
            var pine = Mat("Winter forest", 44, 100, 107);
            var icingPink = Mat("Icing pink", 239, 152, 149);

            for (int i = 0; i < 4; i++)
            {
                float z = 3.22f - i * 1.65f;
                Box("Ceiling rafter", new Vector3(0f, 3.14f, z), new Vector3(8.42f, .19f, .16f), darkWood);
            }
            Box("Ceiling glaze", new Vector3(0f, 3.3f, 0f), new Vector3(8.51f, .09f, 7.18f), parchment);
            for (int i = 0; i < 20; i++)
            {
                float x = -4.01f + i * .422f;
                Primitive(PrimitiveType.Sphere, "Icing scallop", new Vector3(x, 3.004f, 3.27f),
                    new Vector3(.405f, .105f, .105f), i % 5 == 0 ? brass : cream);
            }

            var tree = new Mesh { name = "窗外雪松剪影" };
            tree.vertices = new[]
            {
                new Vector3(-.50f, 0f), new Vector3(0f, .57f), new Vector3(.50f, 0f),
                new Vector3(-.40f, .27f), new Vector3(0f, .82f), new Vector3(.40f, .27f),
                new Vector3(-.30f, .53f), new Vector3(0f, 1f), new Vector3(.30f, .53f)
            };
            tree.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            tree.RecalculateNormals();
            tree.RecalculateBounds();
            batchedMeshes.Add(tree);
            for (int i = 0; i < 7; i++)
            {
                float x = -.89f + i * .28f;
                float y = 1.51f + Mathf.Sin(i * 1.8f) * .06f;
                // Low-poly silhouettes share one mesh and one material in the static batch.
                var peak = new GameObject("窗外松林");
                peak.transform.SetParent(room, false);
                peak.transform.localPosition = new Vector3(x, 1.41f, 3.217f);
                peak.transform.localScale = new Vector3(.265f, .34f + (y - 1.51f) * 2f, 1f);
                peak.AddComponent<MeshFilter>().sharedMesh = tree;
                peak.AddComponent<MeshRenderer>().sharedMaterial = pine;
            }
            Primitive(PrimitiveType.Sphere, "Window moon", new Vector3(.61f, 2.23f, 3.255f),
                new Vector3(.15f, .15f, .018f), snow);
            for (int i = 0; i < 9; i++)
            {
                float x = -.93f + i * .226f;
                float y = 1.96f + Mathf.Sin(i * 9.13f) * .39f;
                Primitive(PrimitiveType.Sphere, "Snow sparkle", new Vector3(x, y, 3.24f),
                    new Vector3(.023f, .023f, .01f), snow);
            }

            foreach (float x in new[] { -1.53f, 1.55f })
            {
                Box("Recipe shelf", new Vector3(x, 1.30f, 3.23f), new Vector3(.71f, .064f, .30f), wood);
                for (int i = 0; i < 4; i++)
                {
                    float height = .20f + (i % 3) * .072f;
                    float jarX = x + (i - 1.5f) * .139f;
                    Primitive(PrimitiveType.Cylinder, "Sweet jar",
                        new Vector3(jarX, 1.335f + height * .5f, 3.12f),
                        new Vector3(.11f, height * .5f, .104f), i % 2 == 0 ? coral : mint);
                    Primitive(PrimitiveType.Cylinder, "Sweet jar lid",
                        new Vector3(jarX, 1.34f + height, 3.12f),
                        new Vector3(.119f, .017f, .111f), brass);
                }
            }

            foreach (float side in new[] { -1f, 1f })
            {
                float x = 4.11f * side;
                Box("Spice alcove frame", new Vector3(x, 1.78f, 1.46f), new Vector3(.14f, .91f, 1.35f), darkWood);
                Box("Spice alcove inset", new Vector3(x - side * .081f, 1.78f, 1.46f), new Vector3(.045f, .77f, 1.21f), parchment);
                Box("Spice alcove shelf", new Vector3(x - side * .18f, 1.545f, 1.46f), new Vector3(.27f, .057f, 1.24f), wood);
                for (int index = 0; index < 7; index++)
                {
                    float z = .958f + index * .166f;
                    var color = index % 3 == 0 ? icingPink : index % 3 == 1 ? mint : brass;
                    Primitive(PrimitiveType.Cylinder, "Spice tin", new Vector3(x - side * .19f, 1.636f, z),
                        new Vector3(.126f, .066f + (index % 2) * .014f, .122f), color);
                    Primitive(PrimitiveType.Sphere, "Icing canopy", new Vector3(x - side * .130f, 2.228f, z),
                        new Vector3(.17f, .096f, .175f), index % 2 == 0 ? cream : icingPink);
                }
            }

            Board("查理的甜品工坊", new Vector3(0, 2.64f, 3.24f), 1.82f, berryShadow);
            for (int i = 0; i < 6; i++)
            {
                float x = -1.24f + i * .49f;
                Box("Workbench runner tile", new Vector3(x, .011f, -.82f),
                    new Vector3(.49f, .014f, .58f), i % 2 == 0 ? berryShadow : coral);
            }
        }

        private void BiColorPole(Vector3 basePosition)
        {
            for (int i = 0; i < 10; i++)
                Primitive(PrimitiveType.Cylinder, "Candy cane stripe", basePosition + Vector3.up * (.09f + i * .17f),
                    new Vector3(.13f, .082f, .13f), i % 2 == 0 ? coral : cream);
            Primitive(PrimitiveType.Sphere, "Candy finial", basePosition + Vector3.up * 1.78f,
                Vector3.one * .19f, brass);
        }

        private void GroundShade(Vector3 position, float width, float depth)
        {
            var shade = Primitive(PrimitiveType.Quad, "柔和接触阴影", position,
                new Vector3(width, depth, 1f), contactShade);
            shade.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private void MakeBench()
        {
            GroundShade(new Vector3(0, .004f, -.24f), 3.15f, 1.52f);
            worktop = Box("Workbench", new Vector3(0, .85f, -.25f), new Vector3(2.0f, .10f, .75f), wood, true).GetComponent<Collider>();
            Box("Workbench edge", new Vector3(0, .86f, -.64f), new Vector3(2.05f, .11f, .045f), darkWood, true);
            foreach (float x in new[] { -.90f, .90f })
                foreach (float z in new[] { -.54f, .04f })
                    Box("Bench leg", new Vector3(x, .41f, z), new Vector3(.13f, .84f, .13f), darkWood, true);
            for (int i = 0; i < 3; i++)
            {
                Vector3 position = Supplies[i];
                Box("Ingredient tray", new Vector3(position.x, .912f, -.37f), new Vector3(.47f, .028f, .34f), mint, true);
                IngredientNameplate(i == 0 ? "海绵蛋糕" : i == 1 ? "巧克力" : "翻糖",
                    new Vector3(position.x, .861f, -.685f));
            }
            GuideBoard(1, "材料台 · 取材与塑形",
                "侧握拿起 · 松开放回 · B 还原\n01 扳机压薄海绵蛋糕\n02 双手拉长翻糖，靠拢压短\n03 巧克力轻压开裂，重压碎裂",
                "左键拿起 · 松开放回 · Z 还原\n01 按 Q 压薄海绵蛋糕\n02 E + 滚轮拉长或压短翻糖\n03 按住 Q 将巧克力捏碎",
                new Vector3(-1.55f, 1.32f, .22f), 1.32f, blue, WorkbenchStand, new Vector3(0, 0, -.40f));
            foreach (float x in new[] { -.78f, .78f })
                Box("进度牌支架", new Vector3(x, .88f, .26f), new Vector3(.065f, .065f, .37f), darkWood);
            Box("Current project strip", new Vector3(0, 1.07f, .36f), new Vector3(1.80f, .34f, .04f), blue);
            Instructions = Text("", new Vector3(0, 1.025f, .325f), .048f, cream.color);
        }

        private void MakeChair()
        {
            var center = new Vector3(1.50f, 0f, .76f);
            GroundShade(center + Vector3.up * .018f, 1.22f, 1.12f);
            var rug = Primitive(PrimitiveType.Cylinder, "Berry rug", center + Vector3.up * .006f,
                new Vector3(1.21f, .008f, 1.21f), coral);
            rug.transform.rotation = Quaternion.identity;
            foreach (float x in new[] { -.145f, .145f })
                foreach (float z in new[] { -.17f, .17f })
                    Box("Chair leg", center + new Vector3(x, .28f, z), new Vector3(.074f, .56f, .075f), darkWood, true);
            Box("Chair seat frame", center + Vector3.up * .55f, new Vector3(.39f, .052f, .43f), wood, true);
            Box("Back cushion", center + new Vector3(0f, .87f, .205f), new Vector3(.38f, .31f, .075f), mint, true);
            Box("Existing arm", center + new Vector3(-.21f, .76f, .015f), new Vector3(.062f, .055f, .46f), cream, true);
            Box("Arm support", center + new Vector3(.21f, .667f, -.15f), new Vector3(.05f, .22f, .055f), darkWood, true);
            Box("Arm support", center + new Vector3(.21f, .667f, .193f), new Vector3(.05f, .22f, .055f), darkWood, true);
            AddSocket("椅垫", Ingredient.Cake, center + new Vector3(0, .638f, 0), Quaternion.identity,
                new Vector3(.31f, .025f, .31f), true);
            AddSocket("扶手", Ingredient.Fondant, center + new Vector3(.213f, .788f, .022f), Quaternion.Euler(0, 90, 0),
                new Vector3(.04f, .028f, .44f), true);
            GuideBoard(2, "01 蛋糕椅垫",
                "① 侧握拿蛋糕，扳机压薄\n② 对准椅垫框，按 A\n未压够：继续按扳机\n完成：椅垫装好，框消失",
                "① 按住左键拿蛋糕，Q 压薄\n② 对准椅垫框，按 Enter\n未压够：继续按 Q\n完成：椅垫装好，框消失",
                center + new Vector3(-.63f, 1.32f, .77f), 1.18f, blue, center + new Vector3(0, 0, -.65f), center);
            GuideBoard(3, "02 翻糖扶手",
                "① 双手侧握，拉长约半米\n② 留一手握住，扳机弯曲\n③ 对准扶手框，按 A\n完成：扶手装好，框消失",
                "① 按住左键，E + 滚轮拉长\n② 按 F 并移动鼠标弯曲\n③ 对准扶手框，按 Enter\n完成：扶手装好，框消失",
                center + new Vector3(.63f, 1.32f, .77f), 1.18f, blue, center + new Vector3(0, 0, -.65f), center);
        }

        private void MakeThrowArea()
        {
            GroundShade(new Vector3(-1.68f, .004f, .26f), .9f, .86f);
            throwingCounter = Box("Throwing counter", new Vector3(-1.68f, .81f, .26f), new Vector3(.54f, .19f, .56f), wood, true).GetComponent<Collider>();
            Box("Throwing stand", new Vector3(-1.68f, .36f, .26f), new Vector3(.12f, .72f, .12f), darkWood, true);
            Box("靶场记分牌", new Vector3(-2.61f, 1.955f, 2.74f), new Vector3(1.64f, .50f, .07f), blue);
            Text("蛋糕打靶", new Vector3(-2.61f, 2.055f, 2.685f), .091f, cream.color);
            Score = Text("命中  0 / 5", new Vector3(-2.61f, 1.855f, 2.685f), .112f, new Color(1f,.8f,.44f));
            GuideBoard(6, "06 蛋糕打靶",
                "① 侧握拿起投掷台的蛋糕\n② 对准靶子，向前挥手\n③ 挥动时松开侧握键\n完成：累计命中 5 次",
                "① 按住左键拿投掷台蛋糕\n② 鼠标对准靶子\n③ 按空格投掷\n完成：累计命中 5 次",
                new Vector3(-.88f, 1.38f, 1.83f), 1.24f, blue, new Vector3(-2.2f, 0, -.2f), new Vector3(-1.68f, 0, .26f));
            Box("Throw line", new Vector3(-2.59f, .007f, .02f), new Vector3(1.86f, .012f, .042f), brass);
            for (int index = 0; index < 3; index++)
            {
                var pos = new Vector3(-3.33f + index * .72f, 1.16f + (index % 2) * .15f, 2.63f);
                Box("Target post", new Vector3(pos.x, .55f, pos.z + .075f), new Vector3(.08f, 1.1f, .08f), darkWood);
                var target = Primitive(PrimitiveType.Cylinder, "Biscuit target", pos, new Vector3(.45f, .032f, .45f), coral);
                target.transform.rotation = Quaternion.Euler(90f, 0, 0);
                target.AddComponent<BoxCollider>().size = new Vector3(.88f, 2f, .88f);
                var center = Primitive(PrimitiveType.Cylinder, "Bullseye", pos + Vector3.back * .033f,
                    new Vector3(.16f, .006f, .16f), cream);
                center.transform.rotation = target.transform.rotation;
                var scoreTarget = target.AddComponent<CabinTarget>();
                scoreTarget.Setup(game, center.GetComponent<Renderer>(), cream, brass);
                Targets.Add(scoreTarget);
            }
        }

        private void MakeFreeBuildArea()
        {
            Box("Build mat", new Vector3(2.98f, .016f, 1.55f), new Vector3(1.63f, .026f, 2.18f), mint);
            GroundShade(new Vector3(2.97f, .033f, 1.37f), 1.37f, 1.16f);
            Box("Side table", new Vector3(2.97f, .76f, 1.37f), new Vector3(.67f, .065f, .57f), wood, true);
            foreach (float x in new[] { 2.73f, 3.21f })
                foreach (float z in new[] { 1.18f, 1.56f })
                    Box("Side table leg", new Vector3(x, .37f, z), new Vector3(.075f, .74f, .075f), darkWood, true);
            AddSocket("巧克力桌面", Ingredient.Chocolate, new Vector3(2.97f, .827f, 1.37f), Quaternion.identity,
                new Vector3(.31f, .012f, .24f), false);
            AddSocket("墙面填充", Ingredient.Cake, new Vector3(3.25f, 1.23f, 3.59f), Quaternion.Euler(90, 0, 0),
                new Vector3(.32f, .013f, .32f), false);
            GuideBoard(4, "04 巧克力桌面",
                "① 侧握拿完整巧克力\n② 保持轻拿，不按扳机\n③ 对准小桌框，按 A\n完成：桌面装好，框消失",
                "① 按住左键拿完整巧克力\n② 保持完整，不按 Q\n③ 对准小桌框，按 Enter\n完成：桌面装好，框消失",
                new Vector3(3.59f, 1.34f, 1.92f), 1.28f, blue, new Vector3(2.97f, 0, .72f), new Vector3(2.97f, 0, 1.37f));
            GuideBoard(5, "05 修补墙面",
                "① 侧握拿一块蛋糕\n② 移到墙上的绿色框\n③ 对准后按 A 安装\n完成：蛋糕固定，框消失",
                "① 按住左键拿一块蛋糕\n② 移到墙上的绿色框\n③ 对准后按 Enter 安装\n完成：蛋糕固定，框消失",
                new Vector3(3.50f, 2.06f, 3.60f), 1.25f, blue, new Vector3(3.50f, 0, 2.65f), new Vector3(3.25f, 0, 3.59f));
        }

        private void AddSocket(string label, Ingredient kind, Vector3 position, Quaternion rotation,
            Vector3 markerSize, bool required)
        {
            var markerRoot = new GameObject(label + "安装框").transform;
            markerRoot.SetParent(room, false);
            bool wall = kind == Ingredient.Cake && !required;
            markerRoot.SetPositionAndRotation(position + (wall ? Vector3.back * .025f : Vector3.up * .008f),
                wall ? rotation : Quaternion.identity);
            float width = Mathf.Max(markerSize.x, .065f);
            float depth = Mathf.Max(markerSize.z, .065f);
            const float rail = .014f;
            var markers = new List<Renderer>(4);
            for (int side = -1; side <= 1; side += 2)
            {
                var horizontal = Box(label + "安装框横边", Vector3.zero, new Vector3(width + rail, .012f, rail), quietSocket);
                horizontal.transform.SetParent(markerRoot, false);
                horizontal.transform.localPosition = new Vector3(0, 0, side * depth * .5f);
                markers.Add(horizontal.GetComponent<Renderer>());
                var vertical = Box(label + "安装框竖边", Vector3.zero, new Vector3(rail, .012f, depth - rail), quietSocket);
                vertical.transform.SetParent(markerRoot, false);
                vertical.transform.localPosition = new Vector3(side * width * .5f, 0, 0);
                markers.Add(vertical.GetComponent<Renderer>());
            }
            Sockets.Add(new CabinSocket(label, kind, position, rotation, markers.ToArray(),
                quietSocket, hotSocket, required, room, placementGlaze));
        }

        private void IngredientNameplate(string title, Vector3 position)
        {
            var holder = new GameObject(title + "标牌").transform;
            holder.SetParent(room, false);
            holder.position = position;
            // Keep the entire label below the edge so it does not occupy the reach path.
            var plate = Box(title + "标牌底座", position, new Vector3(.36f, .078f, .012f), blue);
            plate.transform.SetParent(holder, true);
            var text = Text(title, position + Vector3.back * .010f, .036f, cream.color);
            text.transform.SetParent(holder, true);
            holder.rotation = Quaternion.Euler(37, 0, 0);
        }

        private void GuideBoard(int number, string title, string vrSteps, string desktopSteps, Vector3 position,
            float width, Material backing, Vector3 observer, Vector3 operationPosition)
        {
            var panelRoot = new GameObject(title + " · 玩法").transform;
            panelRoot.SetParent(room, false);
            panelRoot.position = position;
            // Instructions are display-only, including their stands.
            var border = Box(title + "说明框", position, new Vector3(width + .05f, .67f, .075f), darkWood);
            border.transform.SetParent(panelRoot, true);
            var panel = Box(title + "说明底板", position + Vector3.back * .046f,
                new Vector3(width, .615f, .025f), backing);
            panel.transform.SetParent(panelRoot, true);
            var heading = Text(title, position + new Vector3(-width * .44f, .215f, -.072f), .064f, new Color(1f,.8f,.44f));
            heading.anchor = TextAnchor.MiddleLeft;
            heading.alignment = TextAlignment.Left;
            heading.transform.SetParent(panelRoot, true);
            string steps = usingVr ? vrSteps : desktopSteps;
            var body = Text(steps, position + new Vector3(-width * .44f, .122f, -.072f), .043f, cream.color);
            body.anchor = TextAnchor.UpperLeft;
            body.alignment = TextAlignment.Left;
            body.lineSpacing = 1.20f;
            body.transform.SetParent(panelRoot, true);
            Vector3 outward = Vector3.ProjectOnPlane(position - observer, Vector3.up).normalized;
            if (outward.sqrMagnitude > .1f) panelRoot.rotation = Quaternion.LookRotation(outward, Vector3.up);
            panelRoot.localScale = Vector3.one * .84f;
            if (number != 5)
            {
                float height = position.y - .24f;
                var post = Box(title + "立柱", new Vector3(position.x, height * .5f, position.z),
                    new Vector3(.085f, height, .085f), darkWood);
                post.transform.SetParent(panelRoot, true);
                var foot = Primitive(PrimitiveType.Cylinder, title + "底座",
                    new Vector3(position.x, .038f, position.z), new Vector3(.32f, .038f, .32f), wood);
                foot.transform.SetParent(panelRoot, true);
            }
            var operationPoint = new GameObject(title + "操作位置").transform;
            operationPoint.position = operationPosition;
            operationPoint.SetParent(panelRoot, true);
            SetFittedText(heading, title, .064f, width * .88f, .09f);
            SetFittedText(body, steps, .043f, width * .88f, .38f);
            guides.Add(new StationGuide
            {
                Number = number, Title = title, Steps = steps, VrSteps = vrSteps, DesktopSteps = desktopSteps,
                Panel = panelRoot, OperationPoint = operationPoint, Body = body, Width = width
            });
        }

        private void Board(string name, Vector3 position, float width, Material material)
        {
            Box(name + " border", position, new Vector3(width + .055f, .25f, .055f), brass);
            Box(name + " board", position + Vector3.back * .03f, new Vector3(width, .205f, .035f), material);
            Text(name, position + Vector3.back * .067f, .085f, cream.color);
        }

        private TextMesh Text(string value, Vector3 position, float size, Color color)
        {
            var label = new GameObject(value.Length == 0 ? "Instructions" : value).AddComponent<TextMesh>();
            label.transform.SetParent(room, false);
            label.transform.position = position;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.font = chineseFont;
            var renderer = label.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = worldTextMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            label.fontSize = 96;
            label.characterSize = size / 4.5f * (56f / 96f);
            label.color = color;
            label.text = value;
            return label;
        }

        private static void SetFittedText(TextMesh label, string value, float size, float maxWidth, float maxHeight)
        {
            // Reset before fitting, so switching input modes cannot repeatedly shrink
            // a label. Measure glyph bounds in label space rather than rotated world AABBs.
            label.characterSize = size / 4.5f * (56f / 96f);
            label.font.RequestCharactersInTexture(value, label.fontSize, label.fontStyle);
            label.text = value;
            Vector3 bounds = label.GetComponent<Renderer>().localBounds.size;
            float scale = 1f;
            if (bounds.x > maxWidth) scale = Mathf.Min(scale, maxWidth / bounds.x);
            if (bounds.y > maxHeight) scale = Mathf.Min(scale, maxHeight / bounds.y);
            label.characterSize *= scale;
        }

        private GameObject Box(string name, Vector3 position, Vector3 size, Material material, bool solid = false) =>
            Primitive(PrimitiveType.Cube, name, position, size, material, solid);

        private GameObject Primitive(PrimitiveType type, string name, Vector3 position, Vector3 scale,
            Material material, bool solid = false)
        {
            var item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(room, false);
            item.transform.position = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid)
                item.GetComponent<Collider>().enabled = false;
            return item;
        }

        private Material Mat(string name, byte r, byte g, byte b, float emission = 0f)
        {
            var material = new Material(surfaceShader) { name = name, color = new Color32(r, g, b, 255) };
            material.SetFloat("_Glossiness", 0.24f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", material.color * emission);
            materials.Add(material);
            return material;
        }

        private Material OverlayMaterial(Material source, int queue, bool backing)
        {
            var material = new Material(source) { name = backing ? "Readable pop-up backing" : "Readable pop-up text", renderQueue = queue };
            material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            if (backing)
            {
                material.mainTexture = Texture2D.whiteTexture;
                material.SetColor("_Color", blue.color);
            }
            materials.Add(material);
            return material;
        }

        private void ApplyIngredientTextures()
        {
            // Broad, low-contrast bands share a mipmapped texture across all woodwork.
            wood.mainTexture = MakeTexture("蜂蜜木纹", (x, y) =>
            {
                float u = x / 96f * Mathf.PI * 2f;
                float v = y / 96f * Mathf.PI * 2f;
                float grain = v * 6f + .65f * Mathf.Sin(u + v) + .35f * Mathf.Sin(2f * u - v);
                float t = .94f + .031f * Mathf.Sin(grain) + .017f * Mathf.Cos(grain * 2f + u);
                return new Color(t, t, t, 1f);
            });
            darkWood.mainTexture = wood.mainTexture;
            Cake.mainTexture = MakeTexture("Sponge pores", (x, y) =>
            {
                float speckle = Mathf.PerlinNoise(x * .22f, y * .24f);
                float pores = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.58f, .83f, speckle));
                float crust = Mathf.Abs((y + .5f) / 96f - .5f) > .43f ? .08f : 0f;
                return new Color(1f, .97f - pores * .17f - crust * .5f, .89f - pores * .25f - crust);
            });
            Chocolate.mainTexture = MakeTexture("Scored chocolate", (x, y) =>
            {
                float u = (x % 32) / 32f;
                float v = (y % 32) / 32f;
                float border = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                float tint = Mathf.Lerp(.70f, .91f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .15f, border)));
                return new Color(tint, tint * .92f, tint * .87f);
            });
            Fondant.mainTexture = MakeTexture("Fondant ribbons", (x, y) =>
            {
                float streak = .79f + .21f * (.5f + .5f * Mathf.Sin(x * .19f + y * .14f));
                return new Color(1f, streak, streak * .955f);
            });
        }

        private Texture2D MakeTexture(string name, System.Func<int, int, Color> pixel)
        {
            const int size = 96;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var colors = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    colors[y * size + x] = pixel(x, y);
            texture.SetPixels(colors);
            texture.Apply(true, true);
            textures.Add(texture);
            return texture;
        }

        internal void Dispose()
        {
            Font.textureRebuilt -= RefreshFontTexture;
            foreach (var material in materials)
                Object.Destroy(material);
            foreach (var texture in textures)
                Object.Destroy(texture);
            foreach (var mesh in batchedMeshes)
                Object.Destroy(mesh);
        }

        private void RefreshFontTexture(Font font)
        {
            if (font == chineseFont && worldTextMaterial != null)
            {
                worldTextMaterial.mainTexture = chineseFont.material.mainTexture;
                if (helpTextMaterial != null) helpTextMaterial.mainTexture = chineseFont.material.mainTexture;
                if (actionTextMaterial != null) actionTextMaterial.mainTexture = chineseFont.material.mainTexture;
            }
        }
    }
}

