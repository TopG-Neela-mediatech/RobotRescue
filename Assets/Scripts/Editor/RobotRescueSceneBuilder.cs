#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue.EditorTools
{
    /// <summary>
    /// Builds the Robot Rescue gameplay scene (UI only) and its data assets with temporary art.
    /// Tools > Robot Rescue > Build Scene. Safe to re-run: it rebuilds MainCanvas and Scripts and
    /// overwrites the generated assets; the Playschool back button, Others and the story canvas are kept.
    /// Every image keeps its sprite's aspect: Simple/Filled rects are sized to the sprite ratio, pills and
    /// panels are 9-sliced (corners never stretch) and full-screen backgrounds use an envelope fitter.
    /// The build ends with an aspect audit (Tools > Robot Rescue > Audit Image Aspects).
    /// </summary>
    public static class RobotRescueSceneBuilder
    {
        private const string Gen = "Assets/ImportedAssets/0GameAssets/RobotRescue/Generated/";
        private const string Reused = "Assets/ImportedAssets/0GameAssets/RobotRescue/Reused/";
        private const string NewUI = "Assets/ImportedAssets/NewUI/";
        private const string Sounds = "Assets/ImportedAssets/00Sounds/";
        private const string DataFolder = "Assets/ScriptableObjects/RobotRescue";
        private const string FontPath = "Assets/APIs/PlayschoolFonts/Poppins/Poppins-SemiBold SDF.asset";
        private const string ShinePath = "Assets/ImportedAssets/0GameAssets/EndPanelAssets/Shine.png";
        private const string WinLosePrefab = "Assets/Prefabs/WinLosePanelCanvas.prefab";

        // NewUI pills / panels and their 9-slice borders (px in the source image).
        private const string PillWide = NewUI + "Frame 1171276660.png";   // 1000x230 white pill (BuildABot timer / AnimalClaw lives frame)
        private const string PanelFrame = NewUI + "Frame 1171276659.png"; // 475x285 white rounded panel
        private static readonly Dictionary<string, Vector4> SliceBorders = new Dictionary<string, Vector4>
        {
            { PillWide, new Vector4(115, 115, 115, 115) },
            { PanelFrame, new Vector4(70, 70, 70, 70) },
        };

        private static readonly Color Ink = new Color32(0x00, 0x84, 0xF0, 255); // UI text colour (Playschool 0084F0)
        private static TMP_FontAsset font;

        [MenuItem("Tools/Robot Rescue/Build Scene")]
        public static void Build()
        {
            ConfigureSprites();
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            PartCatalog catalog = BuildPartCatalog();
            LevelData[] levels = BuildLevels();
            StoryData story = BuildStory();

            GameObject mainCanvas = FindRoot("MainCanvas");
            Transform backButton = FindDeep(mainCanvas.transform, "PlayschoolBackButton");
            backButton.SetParent(null, false);
            for (int i = mainCanvas.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(mainCanvas.transform.GetChild(i).gameObject);

            GameObject oldScripts = FindRoot("Scripts");
            if (oldScripts != null) Object.DestroyImmediate(oldScripts);

            Canvas canvas = mainCanvas.GetComponent<Canvas>();
            canvas.sortingOrder = 0;
            CanvasScaler scaler = mainCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // height: phones keep scale 1, TabSwitcher fits tablets

            var refs = new Refs();
            BuildCanvas(mainCanvas.transform, backButton, refs);
            BuildScripts(refs);
            SetupStory(story, refs);
            WireAll(refs, catalog, levels, mainCanvas);

            ArrangeRoots();
            EditorSceneManager.MarkSceneDirty(mainCanvas.scene);
            EditorSceneManager.SaveScene(mainCanvas.scene);
            Debug.Log("[RobotRescueSceneBuilder] Scene built.\n" + AuditAspects());
        }

        #region Assets
        private static void ConfigureSprites()
        {
            var paths = new List<string>();
            foreach (string folder in new[] { Gen, Reused })
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder.TrimEnd('/') }))
                    paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            foreach (string path in paths) Import(path, Vector4.zero);
            foreach (var kv in SliceBorders) Import(kv.Key, kv.Value);
        }

        private static void Import(string path, Vector4 border)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) { Debug.LogError("Missing texture " + path); return; }
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.spriteBorder != border) { importer.spriteBorder = border; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        private static Sprite S(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) Debug.LogError("Missing sprite " + path);
            return sprite;
        }

        // Largest size with the sprite's aspect that fits inside the box.
        private static Vector2 Fit(Sprite sprite, Vector2 box)
        {
            if (sprite == null) return box;
            float aspect = sprite.rect.width / sprite.rect.height;
            return box.x / box.y > aspect ? new Vector2(box.y * aspect, box.y) : new Vector2(box.x, box.x / aspect);
        }

        private static T CreateOrReplace<T>(string path) where T : ScriptableObject
        {
            if (!AssetDatabase.IsValidFolder("Assets/ScriptableObjects")) AssetDatabase.CreateFolder("Assets", "ScriptableObjects");
            if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/ScriptableObjects", "RobotRescue");
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static PartCatalog BuildPartCatalog()
        {
            var catalog = CreateOrReplace<PartCatalog>(DataFolder + "/PartCatalog.asset");
            // Box each part must fit in; the stored size keeps the sprite's own aspect.
            var parts = new (PartType type, PartMaterial mat, string sprite, Vector2 box)[]
            {
                (PartType.Axle, PartMaterial.Steel, Gen + "part_axle.png", new Vector2(180, 130)),
                (PartType.Gear, PartMaterial.Steel, Gen + "part_gear.png", new Vector2(130, 130)),
                (PartType.Bracket, PartMaterial.Steel, Gen + "part_bracket.png", new Vector2(125, 125)),
                (PartType.Bolt, PartMaterial.Steel, Gen + "part_bolt.png", new Vector2(120, 120)),
                (PartType.Washer, PartMaterial.Steel, Gen + "part_washer.png", new Vector2(115, 115)),
                (PartType.WoodCube, PartMaterial.Wood, Gen + "part_woodcube.png", new Vector2(125, 125)),
                (PartType.PlasticBall, PartMaterial.Plastic, Reused + "part_ball.png", new Vector2(120, 120)),
                (PartType.PlasticCap, PartMaterial.Plastic, Gen + "part_cap.png", new Vector2(120, 120)),
            };
            var so = new SerializedObject(catalog);
            var arr = so.FindProperty("parts");
            arr.arraySize = parts.Length;
            for (int i = 0; i < parts.Length; i++)
            {
                Sprite sprite = S(parts[i].sprite);
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("type").enumValueIndex = (int)parts[i].type;
                e.FindPropertyRelative("material").enumValueIndex = (int)parts[i].mat;
                e.FindPropertyRelative("sprite").objectReferenceValue = sprite;
                e.FindPropertyRelative("size").vector2Value = Fit(sprite, parts[i].box);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
            return catalog;
        }

        private static LevelData[] BuildLevels()
        {
            var specs = new[]
            {
                // Level 1: Learn the magnetic grab - stationary tray, one axle. Tutorial: no timer, no lives.
                new LevelSpec { required = new[] { PartType.Axle }, belt = BeltMode.Stationary,
                    items = new[] { PartType.WoodCube, PartType.Axle, PartType.PlasticBall }, tolerance = 95f, focus = IntroFocus.Magnet,
                    time = 30f, lives = 0 }, // easy: 30 s (tutorial keeps no lives so discovering wood/plastic costs nothing)
                // Level 2: Catch a moving target - axle + gear in either order.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Gear }, belt = BeltMode.Moving, speed = 95f, spacing = 300f,
                    items = new[] { PartType.Axle, PartType.WoodCube, PartType.Gear, PartType.PlasticCap }, tolerance = 80f, focus = IntroFocus.MovingBelt,
                    time = 30f, lives = 3 }, // easy: 30 s
                // Level 3: Repair order - axle, bracket, gear; washer goes to the spare tray.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear }, ordered = true, belt = BeltMode.Moving, speed = 95f, spacing = 270f,
                    items = new[] { PartType.Axle, PartType.PlasticBall, PartType.Gear, PartType.Washer, PartType.Bracket, PartType.WoodCube }, tolerance = 78f, focus = IntroFocus.RepairOrder,
                    time = 59f, lives = 3 }, // hard: 1 min, shown as 00:59
                // Level 4: Find the open window - repair order through a timed shutter.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear }, ordered = true, belt = BeltMode.Moving, speed = 95f, spacing = 270f, shutter = true,
                    items = new[] { PartType.Axle, PartType.WoodCube, PartType.Bracket, PartType.PlasticCap, PartType.Gear, PartType.Washer }, tolerance = 78f, focus = IntroFocus.Shutter,
                    time = 59f, lives = 3 }, // hard
                // Level 5: The reversing conveyor - four parts, shutter and periodic reversal.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear, PartType.Bolt }, ordered = true, belt = BeltMode.Moving, speed = 85f, spacing = 250f, shutter = true, reverses = true,
                    items = new[] { PartType.Gear, PartType.Bolt, PartType.WoodCube, PartType.Axle, PartType.PlasticCap, PartType.Bracket, PartType.Washer }, tolerance = 78f, focus = IntroFocus.Reversal,
                    time = 59f, lives = 3 }, // hard
            };
            var levels = new LevelData[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                LevelSpec s = specs[i];
                var level = CreateOrReplace<LevelData>($"{DataFolder}/Level{i + 1}.asset");
                var so = new SerializedObject(level);
                SetEnumArray(so.FindProperty("requiredParts"), s.required);
                so.FindProperty("requireOrder").boolValue = s.ordered;
                so.FindProperty("beltMode").enumValueIndex = (int)s.belt;
                SetEnumArray(so.FindProperty("beltItems"), s.items);
                so.FindProperty("beltSpeed").floatValue = s.speed;
                so.FindProperty("itemSpacing").floatValue = s.spacing;
                so.FindProperty("reverses").boolValue = s.reverses;
                so.FindProperty("runDuration").floatValue = 7f;
                so.FindProperty("warningDuration").floatValue = 2.2f;
                so.FindProperty("pauseDuration").floatValue = 0.8f;
                so.FindProperty("hasShutter").boolValue = s.shutter;
                so.FindProperty("shutterOpenDuration").floatValue = 3.4f;
                so.FindProperty("shutterClosedDuration").floatValue = 2.4f;
                so.FindProperty("craneStartOffset").floatValue = 150f;
                so.FindProperty("pickupTolerance").floatValue = s.tolerance;
                so.FindProperty("timeLimit").floatValue = s.time;
                so.FindProperty("lives").intValue = s.lives;
                so.FindProperty("introFocus").enumValueIndex = (int)s.focus;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(level);
                levels[i] = level;
            }
            AssetDatabase.SaveAssets();
            return levels;
        }

        private class LevelSpec
        {
            public PartType[] required;
            public bool ordered;
            public BeltMode belt;
            public PartType[] items;
            public float speed = 95f;
            public float spacing = 280f;
            public bool shutter;
            public bool reverses;
            public float tolerance = 80f;
            public IntroFocus focus;
            public float time;
            public int lives;
        }

        private static void SetEnumArray(SerializedProperty prop, PartType[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).enumValueIndex = (int)values[i];
        }

        private static StoryData BuildStory()
        {
            var story = CreateOrReplace<StoryData>(DataFolder + "/RobotRescueStory.asset");
            var slides = new (string fg, string caption)[]
            {
                (Reused + "StrandedRobot.png", "Beep beep! A little robot is stuck on a rocky ledge. It calls Iyer for help!"),
                (Reused + "Iyer.png", "Iyer tries to start the rescue vehicle, but it needs to be repaired."),
                (Gen + "part_gear.png", "The workshop has spare parts mixed up with wooden and plastic things."),
                (Gen + "magnet.png", "Iyer rolls out the magnet crane. Let's collect the parts shown on the repair panel!"),
            };
            story.slides = new StorySlide[slides.Length];
            for (int i = 0; i < slides.Length; i++)
            {
                story.slides[i] = new StorySlide
                {
                    backgroundSprite = S(Reused + "WorkshopBG.png"),
                    foregroundSprite = S(slides[i].fg),
                    captionText = slides[i].caption,
                    displayDuration = 4f,
                    transitionIn = SlideTransitionType.FadeIn,
                    transitionOut = SlideTransitionType.FadeOut
                };
            }
            story.isSkippable = true;
            EditorUtility.SetDirty(story);
            return story;
        }
        #endregion

        #region Hierarchy
        private class Refs
        {
            public RectTransform playArea, hud;
            // crane
            public RectTransform craneRoot, carriage, cable, magnet, holdPoint, landingMarker, ghostMarker, pickupLine;
            public Button lowerButton; public CraneDragHandle dragHandle;
            // conveyor
            public RectTransform itemsLayer; public BeltItem itemTemplate; public GameObject beltVisual, trayVisual;
            public RectTransform[] chevrons, rollers; public Image[] warningLights;
            // shutter
            public GameObject shutterRoot; public Image door, indicator, gauge; public RectTransform stopLine;
            // repair
            public GameObject spareTray; public RectTransform stepsParent, spareContent, flyLayer; public RepairStepSlot slotTemplate; public CanvasGroup repairGroup;
            public VehicleRig vehicle; public RectTransform vehicleRoot, ledgeStop, robot, robotSpot;
            // celebration
            public RectTransform starParent; public Image starTemplate;
            public CanvasGroup medalPanel; public RectTransform medal, medalRays, medalTitleRoot; public TextMeshProUGUI medalTitle;
            // hud
            public Button backButton, hintButton; public TextMeshProUGUI timerText, livesText; public RectTransform livesPill; public GameObject timerLivesPanel;
            public RectTransform hand;
            // scripts
            public GameManager gameManager; public LevelManager levelManager; public SoundManager soundManager;
            public RescueMissionController mission; public CraneController crane; public ConveyorController conveyor;
            public ShutterController shutter; public RepairManager repair; public RescueSequence rescue;
            public TutorialController tutorial; public HUDController hudController;
            public LivesController lives; public StoryController story;
        }

        private static void BuildCanvas(Transform canvas, Transform backButton, Refs r)
        {
            // Background fills any aspect without stretching (envelope).
            RectTransform bgPanel = Stretch(Node("BGPanel", canvas));
            Image bg = Img("Background", bgPanel, S(Reused + "WorkshopBG.png"), Vector2.zero, new Vector2(1920, 1080));
            Envelope(bg);

            RectTransform levelMain = Stretch(Node("LevelMain", canvas));
            r.playArea = Node("PlayArea", levelMain, Vector2.zero, new Vector2(1920, 1080));

            BuildWorkshop(r);
            BuildRepairPanel(r);
            BuildVehicle(r);
            BuildConveyor(r);
            BuildShutter(r);
            BuildCrane(r);
            BuildLowerButton(r);

            r.flyLayer = Stretch(Node("FlyLayer", r.playArea));
            r.starParent = Stretch(Node("StarBurst", r.playArea));
            r.starTemplate = Img("StarTemplate", r.starParent, S(NewUI + "Star.png"), Vector2.zero, new Vector2(64, 64));

            Image hand = Img("TutorialHand", r.playArea, S(NewUI + "TutorialHand.png"), Vector2.zero, new Vector2(150, 150));
            hand.rectTransform.pivot = new Vector2(0.38f, 0.97f);
            r.hand = hand.rectTransform;

            BuildHud(canvas, backButton, r);
            BuildMedalPanel(canvas, r);
        }

        private static void BuildWorkshop(Refs r)
        {
            RectTransform workshop = Node("Workshop", r.playArea);

            RectTransform tray = Node("SpareTray", workshop, new Vector2(290, -462), new Vector2(240, 150));
            Img("TrayImage", tray, S(Reused + "SpareTray.png"), Vector2.zero, new Vector2(240, 150));
            r.spareTray = tray.gameObject;
            r.spareContent = Node("Content", tray, new Vector2(0, 12), new Vector2(200, 80));
            var spareLayout = r.spareContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            spareLayout.spacing = 6;
            spareLayout.childAlignment = TextAnchor.MiddleCenter;
            spareLayout.childControlWidth = spareLayout.childControlHeight = false;
            spareLayout.childForceExpandWidth = spareLayout.childForceExpandHeight = false;

            RectTransform ledge = Node("RobotLedge", workshop, new Vector2(590, 175), new Vector2(340, 142));
            Img("Ledge", ledge, S(Gen + "rock_ledge.png"), Vector2.zero, new Vector2(340, 142));
            r.robotSpot = Node("RobotSpot", ledge, new Vector2(0, 45), new Vector2(10, 10));
            Image robot = Img("Robot", r.robotSpot, S(Reused + "StrandedRobot.png"), Vector2.zero, new Vector2(200, 160));
            robot.rectTransform.pivot = new Vector2(0.5f, 0.02f);
            r.robot = robot.rectTransform;

            r.ledgeStop = Node("LedgeStop", workshop, new Vector2(600, -100), new Vector2(10, 10));
        }

        private static void BuildRepairPanel(Refs r)
        {
            // The panel hugs its slots (1-4 parts) instead of leaving an empty pill.
            Image panel = Sliced("RepairPanel", r.playArea, S(PanelFrame), new Vector2(690, 5), new Vector2(300, 150), 2f);
            panel.color = new Color(1f, 1f, 1f, 0.95f);
            r.repairGroup = panel.gameObject.AddComponent<CanvasGroup>();
            r.stepsParent = panel.rectTransform;
            var layout = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(26, 26, 18, 18);
            layout.spacing = 10;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image slotBg = Img("SlotTemplate", r.stepsParent, S(NewUI + "CommonButton.png"), Vector2.zero, new Vector2(106, 106));
            RepairStepSlot slot = slotBg.gameObject.AddComponent<RepairStepSlot>();
            Image icon = Img("Icon", slotBg.rectTransform, null, new Vector2(0, 5), new Vector2(78, 78));
            Image badge = Img("NumberBadge", slotBg.rectTransform, S(NewUI + "Circle.png"), new Vector2(-40, 40), new Vector2(36, 36));
            TextMeshProUGUI number = Txt("Number", badge.rectTransform, "1", Vector2.zero, new Vector2(36, 36), 22, Ink);
            Image tick = Img("Tick", slotBg.rectTransform, S(NewUI + "checkbutton.png"), new Vector2(38, -36), new Vector2(40, 40));
            Bind(slot, ("background", slotBg), ("icon", icon), ("tick", tick), ("numberBadge", badge.gameObject), ("numberText", number));
            r.slotTemplate = slot;
        }

        private static void BuildVehicle(Refs r)
        {
            Sprite vehicleSprite = S(Reused + "RescueVehicle.png");
            Vector2 size = Fit(vehicleSprite, new Vector2(460, 460));
            r.vehicleRoot = Node("Vehicle", r.playArea, new Vector2(650, -305), size);
            r.vehicle = r.vehicleRoot.gameObject.AddComponent<VehicleRig>();
            RectTransform body = Stretch(Node("Body", r.vehicleRoot));

            Image arm = Img("Arm", body, S(Gen + "vehicle_arm.png"), new Vector2(70, 102), new Vector2(46, 184));
            arm.rectTransform.pivot = new Vector2(0.5f, 0f);
            arm.rectTransform.anchoredPosition = new Vector2(70, 10);
            arm.type = Image.Type.Filled;
            arm.fillMethod = Image.FillMethod.Vertical;
            arm.fillOrigin = (int)Image.OriginVertical.Bottom;
            Image winch = Img("Winch", body, S(Gen + "vehicle_winch.png"), new Vector2(-150, 112), new Vector2(84, 84));
            Img("VehicleImage", body, vehicleSprite, Vector2.zero, size);
            // Wheel overlays sit on the drawn wheels (measured on the cropped vehicle image).
            float k = size.x / vehicleSprite.rect.width;
            Vector2 back = new Vector2((221 - vehicleSprite.rect.width * 0.5f) * k, (vehicleSprite.rect.height * 0.5f - 535) * k);
            Vector2 front = new Vector2((733 - vehicleSprite.rect.width * 0.5f) * k, back.y);
            float wheelSize = 195 * k;
            Image wheelBack = Img("WheelBack", body, S(Gen + "vehicle_wheel.png"), back, new Vector2(wheelSize, wheelSize));
            Image wheelFront = Img("WheelFront", body, S(Gen + "vehicle_wheel.png"), front, new Vector2(wheelSize, wheelSize));

            RectTransform fit = Node("FitPoints", body);
            RectTransform axle = Node("AxlePoint", fit, new Vector2(-12, back.y - 18), new Vector2(120, 60));
            RectTransform gear = Node("GearPoint", fit, new Vector2(-150, 112), new Vector2(76, 76));
            RectTransform bracket = Node("BracketPoint", fit, new Vector2(70, 112), new Vector2(70, 70));
            RectTransform bolt = Node("BoltPoint", fit, new Vector2(110, 122), new Vector2(52, 52));
            RectTransform seat = Node("RobotSeat", body, new Vector2(-10, size.y * 0.5f), new Vector2(10, 10));

            Bind(r.vehicle, ("body", body), ("winch", winch.rectTransform), ("arm", arm), ("robotSeat", seat),
                ("axlePoint", axle), ("gearPoint", gear), ("bracketPoint", bracket), ("boltPoint", bolt));
            BindArray(r.vehicle, "wheels", wheelBack.rectTransform, wheelFront.rectTransform);
        }

        private static void BuildConveyor(Refs r)
        {
            RectTransform conveyor = Node("Conveyor", r.playArea, new Vector2(-220, -250), new Vector2(1200, 300));
            Image belt = Img("Belt", conveyor, S(Gen + "conveyor_belt.png"), new Vector2(0, -20), new Vector2(1180, 220));
            r.beltVisual = belt.gameObject;
            Img("LegLeft", belt.rectTransform, S(Gen + "conveyor_leg.png"), new Vector2(-360, -130), new Vector2(45, 120)).transform.SetAsFirstSibling();
            Img("LegRight", belt.rectTransform, S(Gen + "conveyor_leg.png"), new Vector2(360, -130), new Vector2(45, 120)).transform.SetAsFirstSibling();
            Image rollerL = Img("RollerLeft", belt.rectTransform, S(Gen + "vehicle_wheel.png"), new Vector2(-490, 0), new Vector2(118, 118));
            Image rollerR = Img("RollerRight", belt.rectTransform, S(Gen + "vehicle_wheel.png"), new Vector2(490, 0), new Vector2(118, 118));
            r.rollers = new[] { rollerL.rectTransform, rollerR.rectTransform };
            var chevrons = new List<RectTransform>();
            foreach (float x in new[] { -300f, 0f, 300f })
                chevrons.Add(Img("Chevron", belt.rectTransform, S(Gen + "chevron.png"), new Vector2(x, -52), new Vector2(84, 68)).rectTransform);
            r.chevrons = chevrons.ToArray();
            var lights = new List<Image>();
            foreach (float x in new[] { -150f, 150f })
            {
                Img("LightGlow", belt.rectTransform, S(Gen + "light_glow.png"), new Vector2(x, -52), new Vector2(80, 80)).color = new Color(1f, 0.7f, 0.1f, 0.45f);
                lights.Add(Img("WarningLight", belt.rectTransform, S(Gen + "light_bulb.png"), new Vector2(x, -52), new Vector2(44, 44)));
            }
            r.warningLights = lights.ToArray();

            Image workTray = Img("Tray", conveyor, S(Gen + "work_tray.png"), new Vector2(0, 60), new Vector2(1000, 240));
            r.trayVisual = workTray.gameObject;
            Img("LegLeft", workTray.rectTransform, S(Gen + "conveyor_leg.png"), new Vector2(-400, -160), new Vector2(45, 120)).transform.SetAsFirstSibling();
            Img("LegRight", workTray.rectTransform, S(Gen + "conveyor_leg.png"), new Vector2(400, -160), new Vector2(45, 120)).transform.SetAsFirstSibling();

            r.itemsLayer = Node("ItemsLayer", conveyor, new Vector2(0, 75), new Vector2(1000, 300));
            r.itemsLayer.gameObject.AddComponent<RectMask2D>();
            // Markers sit in an unmasked layer matching ItemsLayer, so they are never cut at the belt ends.
            RectTransform markers = Node("Markers", conveyor, new Vector2(0, 75), new Vector2(1000, 300));
            markers.SetSiblingIndex(r.itemsLayer.GetSiblingIndex());
            Image marker = Img("LandingMarker", markers, S(Gen + "landing_marker.png"), new Vector2(0, -24), new Vector2(200, 75));
            marker.color = new Color(1f, 1f, 1f, 0.9f);
            r.landingMarker = marker.rectTransform;
            Image ghost = Img("GhostMarker", markers, S(Gen + "landing_marker.png"), new Vector2(0, -24), new Vector2(200, 75));
            ghost.color = new Color(0.3f, 1f, 0.4f, 1f);
            r.ghostMarker = ghost.rectTransform;
            Image item = Img("ItemTemplate", r.itemsLayer, S(Gen + "part_gear.png"), new Vector2(0, -10), new Vector2(130, 130));
            r.itemTemplate = item.gameObject.AddComponent<BeltItem>();
            r.pickupLine = Node("PickupLine", r.itemsLayer, new Vector2(0, 95), new Vector2(10, 4));
        }

        private static void BuildShutter(Refs r)
        {
            RectTransform shutter = Node("Shutter", r.playArea, new Vector2(-220, 30), new Vector2(1180, 192));
            r.shutterRoot = shutter.gameObject;
            Image door = Img("Door", shutter, S(Gen + "shutter_door.png"), Vector2.zero, new Vector2(1080, 150));
            door.type = Image.Type.Filled;
            door.fillMethod = Image.FillMethod.Vertical;
            door.fillOrigin = (int)Image.OriginVertical.Top;
            r.door = door;
            Img("PostLeft", shutter, S(Gen + "shutter_post.png"), new Vector2(-564, 0), new Vector2(48, 192));
            Img("PostRight", shutter, S(Gen + "shutter_post.png"), new Vector2(564, 0), new Vector2(48, 192));

            RectTransform indicator = Node("Indicator", shutter, new Vector2(-564, 140), new Vector2(80, 80));
            Image gaugeBg = Img("GaugeBG", indicator, S(NewUI + "Circle.png"), Vector2.zero, new Vector2(80, 80));
            gaugeBg.color = new Color(0.1f, 0.14f, 0.24f, 0.6f);
            Image gauge = Img("GaugeFill", indicator, S(NewUI + "Circle.png"), Vector2.zero, new Vector2(80, 80));
            gauge.type = Image.Type.Filled;
            gauge.fillMethod = Image.FillMethod.Radial360;
            gauge.fillOrigin = (int)Image.Origin360.Top;
            gauge.fillClockwise = false;
            r.gauge = gauge;
            r.indicator = Img("Light", indicator, S(Gen + "light_bulb.png"), Vector2.zero, new Vector2(50, 50));
            r.stopLine = Node("StopLine", shutter, new Vector2(0, 75), new Vector2(10, 4));
        }

        private static void BuildCrane(Refs r)
        {
            r.craneRoot = Node("Crane", r.playArea, new Vector2(-220, 0), new Vector2(1240, 1080));
            Image drag = Img("DragArea", r.craneRoot, null, new Vector2(0, 40), new Vector2(1240, 740), raycast: true);
            drag.color = new Color(1f, 1f, 1f, 0f);
            r.dragHandle = drag.gameObject.AddComponent<CraneDragHandle>();

            Img("Rail", r.craneRoot, S(Gen + "crane_rail.png"), new Vector2(0, 340), new Vector2(1200, 44));
            Image carriage = Img("Carriage", r.craneRoot, S(Gen + "crane_carriage.png"), new Vector2(0, 340), new Vector2(200, 110));
            r.carriage = carriage.rectTransform;
            Image cable = Img("Cable", r.carriage, null, new Vector2(0, -40), new Vector2(14, 120)); // plain bar: no sprite to stretch
            cable.color = new Color32(70, 80, 100, 255);
            cable.rectTransform.pivot = new Vector2(0.5f, 1f);
            cable.rectTransform.SetAsFirstSibling();
            r.cable = cable.rectTransform;
            Image magnet = Img("Magnet", r.carriage, S(Gen + "magnet.png"), Vector2.zero, new Vector2(150, 150));
            magnet.rectTransform.pivot = new Vector2(0.5f, 0f);
            magnet.rectTransform.anchoredPosition = new Vector2(0, -200);
            r.magnet = magnet.rectTransform;
            r.holdPoint = Node("HoldPoint", r.magnet, Vector2.zero, new Vector2(10, 10));
            r.holdPoint.anchorMin = r.holdPoint.anchorMax = new Vector2(0.5f, 0f);
            r.holdPoint.anchoredPosition = new Vector2(0, 10);
        }

        private static void BuildLowerButton(Refs r)
        {
            Image bg = Img("LowerButton", r.playArea, S(NewUI + "button.png"), new Vector2(-220, -462), new Vector2(360, 150), raycast: true);
            r.lowerButton = bg.gameObject.AddComponent<Button>();
            Image arrow = Img("Arrow", bg.rectTransform, S(NewUI + "up-chevron 1.png"), new Vector2(-104, 4), new Vector2(60, 60));
            arrow.rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            arrow.color = Ink;
            Txt("Label", bg.rectTransform, "LOWER", new Vector2(34, 6), new Vector2(220, 90), 56, Ink);
        }

        private const float IconSize = 115f;

        private static void BuildHud(Transform canvas, Transform backButton, Refs r)
        {
            // HUD lives inside the safe area so notches / punch holes never cover a button.
            r.hud = Stretch(Node("HUD", canvas));
            r.hud.gameObject.AddComponent<SafeAreaFitter>();

            // Back (top-left), 115 with the sprite's aspect.
            backButton.SetParent(r.hud, false);
            backButton.name = "PlayschoolBackButton";
            var backImg = backButton.GetComponent<Image>();
            backImg.sprite = S(NewUI + "BackButton.png");
            backImg.preserveAspect = true;
            var backRt = (RectTransform)backButton;
            Corner(backRt, new Vector2(0f, 1f), new Vector2(40f, -30f));
            backRt.sizeDelta = Fit(backImg.sprite, new Vector2(IconSize, IconSize));
            r.backButton = backButton.GetComponent<Button>();

            // Lives + timer share one white NewUI pill in the top-right (CountWithMe / Pattern Matching layout),
            // heart on the left of the timer. The pill hugs whichever groups are shown (tutorial level: timer only).
            Image panel = Sliced("TimerLivesPanel", r.hud, S(PillWide), Vector2.zero, new Vector2(446, IconSize), 230f / IconSize);
            Corner(panel.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -30f));
            var row = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(24, 30, 0, 0);
            row.spacing = 26;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fit = panel.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            r.timerLivesPanel = panel.gameObject;

            RectTransform lives = Node("Lives", panel.rectTransform, Vector2.zero, new Vector2(140, IconSize));
            Image heart = Img("Heart", lives, S(NewUI + "lifebutton.png"), Vector2.zero, new Vector2(80, 80));
            Corner(heart.rectTransform, new Vector2(0f, 0.5f), Vector2.zero);
            r.livesText = Txt("Text", lives, "3", Vector2.zero, new Vector2(52, 90), 56, Ink);
            Corner(r.livesText.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, 2f));
            r.livesPill = lives;

            RectTransform timer = Node("Timer", panel.rectTransform, Vector2.zero, new Vector2(232, IconSize));
            Image watch = Img("Stopwatch", timer, S(NewUI + "timerbutton.png"), Vector2.zero, new Vector2(80, 80));
            Corner(watch.rectTransform, new Vector2(0f, 0.5f), Vector2.zero);
            r.timerText = Txt("Text", timer, "00:59", Vector2.zero, new Vector2(144, 90), 54, Ink);
            Corner(r.timerText.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, 2f));

            // Hint (bottom-left, the emptiest corner): replays the voice guidance + hand demo.
            Image hint = Img("HintButton", r.hud, S(NewUI + "HintButtonIcon.png"), Vector2.zero, new Vector2(IconSize, IconSize), raycast: true);
            Corner(hint.rectTransform, new Vector2(0f, 0f), new Vector2(40f, 40f));
            r.hintButton = hint.gameObject.AddComponent<Button>();
        }

        private static void BuildMedalPanel(Transform canvas, Refs r)
        {
            RectTransform panel = Stretch(Node("MedalPanel", canvas));
            r.medalPanel = panel.gameObject.AddComponent<CanvasGroup>();
            Image dim = Img("Dim", panel, null, Vector2.zero, Vector2.zero, raycast: true);
            Stretch(dim.rectTransform);
            dim.color = new Color(0f, 0f, 0f, 0.7f);
            Image rays = Img("Rays", panel, S(ShinePath), new Vector2(0, 60), new Vector2(950, 950));
            rays.color = new Color(1f, 0.92f, 0.5f, 0.85f);
            r.medalRays = rays.rectTransform;
            r.medal = Img("Medal", panel, S(Gen + "medal_hero.png"), new Vector2(0, 60), new Vector2(330, 440)).rectTransform;
            Image ribbon = Sliced("TitleRibbon", panel, S(PillWide), new Vector2(0, -330), new Vector2(940, 140), 230f / 140f);
            r.medalTitleRoot = ribbon.rectTransform;
            r.medalTitle = Txt("Title", ribbon.rectTransform, "Magnetic Rescue Hero!", new Vector2(0, 4), new Vector2(880, 120), 72, Ink);
        }
        #endregion

        #region Scripts + wiring
        private static void BuildScripts(Refs r)
        {
            Transform scripts = new GameObject("Scripts").transform;
            T Add<T>(string name) where T : Component
            {
                var go = new GameObject(name);
                go.transform.SetParent(scripts, false);
                return go.AddComponent<T>();
            }
            r.gameManager = Add<GameManager>("GameManager");
            r.levelManager = Add<LevelManager>("LevelManager");
            r.mission = Add<RescueMissionController>("RescueMissionController");
            r.crane = Add<CraneController>("CraneController");
            r.conveyor = Add<ConveyorController>("ConveyorController");
            r.shutter = Add<ShutterController>("ShutterController");
            r.repair = Add<RepairManager>("RepairManager");
            r.rescue = Add<RescueSequence>("RescueSequence");
            r.lives = Add<LivesController>("LivesController");
            r.tutorial = Add<TutorialController>("TutorialController");
            r.hudController = Add<HUDController>("HUDController");
            r.soundManager = Add<SoundManager>("SoundManager");

            AudioSource bgm = new GameObject("BGMSource").AddComponent<AudioSource>();
            bgm.transform.SetParent(r.soundManager.transform, false);
            bgm.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + "BGM.mp3");
            bgm.loop = true; bgm.playOnAwake = false; bgm.volume = 0.35f;
            AudioSource sfx = new GameObject("SFXSource").AddComponent<AudioSource>();
            sfx.transform.SetParent(r.soundManager.transform, false);
            sfx.playOnAwake = false;
            Bind(r.soundManager, ("bgmSource", bgm), ("sfxSource", sfx));

            var sfxList = new (SoundManager.SfxType type, string clip, float volume)[]
            {
                (SoundManager.SfxType.Click, "Click.mp3", 1f),
                (SoundManager.SfxType.MagnetDown, "Click.mp3", 0.4f),
                (SoundManager.SfxType.MetalClick, "Click.mp3", 1f),
                (SoundManager.SfxType.Thud, "Incorrect.mp3", 0.6f),
                (SoundManager.SfxType.Correct, "Correct.mp3", 1f),
                (SoundManager.SfxType.Wrong, "Incorrect.mp3", 0.8f),
                (SoundManager.SfxType.Clang, "Incorrect.mp3", 0.7f),
                (SoundManager.SfxType.Spare, "Click.mp3", 0.8f),
                (SoundManager.SfxType.Warning, "Incorrect.mp3", 0.6f),
                (SoundManager.SfxType.Engine, "Siren.mp3", 0.5f),
                (SoundManager.SfxType.Cheer, "Correct.mp3", 1f),
                (SoundManager.SfxType.Repair, "Correct.mp3", 0.6f),
            };
            var so = new SerializedObject(r.soundManager);
            var arr = so.FindProperty("sfxData");
            arr.arraySize = sfxList.Length;
            for (int i = 0; i < sfxList.Length; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("type").enumValueIndex = (int)sfxList[i].type;
                e.FindPropertyRelative("clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sounds + sfxList[i].clip);
                e.FindPropertyRelative("volume").floatValue = sfxList[i].volume;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetupStory(StoryData story, Refs r)
        {
            GameObject root = FindRoot("StoryCanvas_Root");
            if (root == null) return;
            r.story = root.GetComponent<StoryController>();
            Bind(r.story, ("storyData", story));
            root.GetComponent<Canvas>().sortingOrder = 10;
            foreach (TextMeshProUGUI t in root.GetComponentsInChildren<TextMeshProUGUI>(true)) t.font = font;

            Transform skip = FindDeep(root.transform, "Button_Skip");
            if (skip != null)
            {
                var skipImg = skip.GetComponent<Image>();
                skipImg.sprite = S(NewUI + "skip1.png");
                skipImg.type = Image.Type.Simple;
                skipImg.color = Color.white;
                skipImg.preserveAspect = true;
                var rt = (RectTransform)skip;
                rt.sizeDelta = Fit(skipImg.sprite, new Vector2(110, 110));
                foreach (TextMeshProUGUI t in skip.GetComponentsInChildren<TextMeshProUGUI>(true)) t.gameObject.SetActive(false);
            }
            // Slide images never stretch: full-screen ones envelope the screen, the rest keep their aspect.
            foreach (Image img in root.GetComponentsInChildren<Image>(true))
            {
                if (img.type != Image.Type.Simple || img.transform == skip) continue;
                var rt = img.rectTransform;
                bool fullScreen = rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one;
                if (img.name.Contains("Background") && fullScreen) Envelope(img);
                else if (img.sprite != null || img.name == "Image_Foreground") img.preserveAspect = true;
            }
            root.SetActive(false); // LevelManager turns it on for a first launch
        }

        private static void WireAll(Refs r, PartCatalog catalog, LevelData[] levels, GameObject mainCanvas)
        {
            Bind(r.gameManager, ("levelManager", r.levelManager), ("soundManager", r.soundManager), ("missionController", r.mission));
            Bind(r.levelManager, ("playSchoolBackButton", r.backButton), ("partCatalog", catalog), ("storyController", r.story), ("timerText", r.timerText));
            BindArray(r.levelManager, "levels", levels);

            Bind(r.mission, ("conveyor", r.conveyor), ("shutter", r.shutter), ("repairManager", r.repair), ("crane", r.crane),
                ("tutorial", r.tutorial), ("rescue", r.rescue), ("lives", r.lives), ("timerLivesPanel", r.timerLivesPanel));

            Bind(r.crane, ("craneRoot", r.craneRoot), ("carriage", r.carriage), ("cable", r.cable), ("magnet", r.magnet), ("holdPoint", r.holdPoint),
                ("landingMarker", r.landingMarker), ("lowerButton", r.lowerButton), ("conveyor", r.conveyor), ("shutter", r.shutter),
                ("repairManager", r.repair), ("tutorial", r.tutorial), ("pickupLine", r.pickupLine), ("lives", r.lives));
            SetFloat(r.crane, "magnetRestY", -200f);
            SetFloat(r.crane, "cableTopY", -40f);
            SetVector2(r.crane, "carriageRange", new Vector2(-490f, 490f));
            Bind(r.dragHandle, ("crane", r.crane));

            Bind(r.conveyor, ("itemsLayer", r.itemsLayer), ("itemTemplate", r.itemTemplate), ("beltVisual", r.beltVisual), ("trayVisual", r.trayVisual));
            BindArray(r.conveyor, "chevrons", r.chevrons);
            BindArray(r.conveyor, "warningLights", r.warningLights);
            BindArray(r.conveyor, "rollers", r.rollers);
            SetFloat(r.conveyor, "itemBaseY", -10f);

            Bind(r.shutter, ("shutterRoot", r.shutterRoot), ("door", r.door), ("indicatorLight", r.indicator), ("gaugeFill", r.gauge), ("stopLine", r.stopLine));

            Bind(r.repair, ("stepsParent", r.stepsParent), ("slotTemplate", r.slotTemplate), ("vehicle", r.vehicle), ("spareTrayContent", r.spareContent), ("flyLayer", r.flyLayer), ("spareTrayRoot", r.spareTray));

            Bind(r.rescue, ("vehicle", r.vehicle), ("vehicleRoot", r.vehicleRoot), ("robot", r.robot), ("robotLedgeSpot", r.robotSpot), ("ledgeStop", r.ledgeStop),
                ("repairPanelGroup", r.repairGroup), ("starBurstParent", r.starParent), ("starTemplate", r.starTemplate), ("medalPanel", r.medalPanel),
                ("medal", r.medal), ("medalRays", r.medalRays), ("medalTitle", r.medalTitle), ("medalTitleRoot", r.medalTitleRoot));

            Bind(r.lives, ("livesParent", r.livesPill), ("livesText", r.livesText));

            Bind(r.tutorial, ("hand", r.hand), ("ghostMarker", r.ghostMarker), ("crane", r.crane), ("conveyor", r.conveyor), ("repairManager", r.repair));
            SetVector2(r.tutorial, "handOffset", new Vector2(0f, -20f));

            Bind(r.hudController, ("hintButton", r.hintButton), ("repairManager", r.repair), ("missionController", r.mission), ("tutorial", r.tutorial));

            // the shared WinLosePanelScript popup is spawned and called by LevelManager (no EndPanelScript)
            Bind(r.levelManager, ("winLosePanelFallbackPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(WinLosePrefab)));

            TabSwitcher tab = mainCanvas.GetComponent<TabSwitcher>() ?? mainCanvas.AddComponent<TabSwitcher>();
            Bind(tab, ("canvasRect", (RectTransform)mainCanvas.transform));
            BindArray(tab, "scaleTargets", r.playArea);

            // Poppins on every text in the gameplay canvas.
            foreach (TextMeshProUGUI t in mainCanvas.GetComponentsInChildren<TextMeshProUGUI>(true)) t.font = font;

            // Start states
            r.hand.gameObject.SetActive(false);
            r.ghostMarker.gameObject.SetActive(false);
            r.medalPanel.gameObject.SetActive(false);
            r.trayVisual.SetActive(false);
        }

        private static void ArrangeRoots()
        {
            string[] order = { "Others", "MainCanvas", "StoryCanvas_Root", "Scripts" };
            for (int i = 0; i < order.Length; i++)
            {
                GameObject go = FindRoot(order[i]);
                if (go != null) go.transform.SetSiblingIndex(i);
            }
        }

        private static GameObject FindRoot(string name)
        {
            foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == name) return go;
            return null;
        }
        #endregion

        #region Aspect audit
        /// <summary>
        /// Lists every Simple/Filled image whose rect does not match its sprite's aspect (>2%) and has no
        /// preserveAspect / AspectRatioFitter to protect it. Sliced images are 9-sliced and are skipped.
        /// </summary>
        [MenuItem("Tools/Robot Rescue/Audit Image Aspects")]
        public static void AuditMenu() => Debug.Log(AuditAspects());

        public static string AuditAspects()
        {
            var sb = new StringBuilder("[Aspect audit] ");
            int bad = 0, checkedCount = 0;
            foreach (string rootName in new[] { "MainCanvas", "StoryCanvas_Root" })
            {
                GameObject root = FindRoot(rootName);
                if (root == null) continue;
                foreach (Image img in root.GetComponentsInChildren<Image>(true))
                {
                    if (img.sprite == null || img.type == Image.Type.Sliced || img.type == Image.Type.Tiled) continue;
                    if (img.GetComponent<AspectRatioFitter>() != null) continue;
                    checkedCount++;
                    Vector2 size = img.rectTransform.rect.size;
                    if (size.x <= 0 || size.y <= 0) continue;
                    float spriteAspect = img.sprite.rect.width / img.sprite.rect.height;
                    float rectAspect = size.x / size.y;
                    float diff = Mathf.Abs(rectAspect - spriteAspect) / spriteAspect;
                    if (diff > 0.02f)
                    {
                        string shown = img.preserveAspect ? " (drawn correctly: preserveAspect, rect larger than art)" : " STRETCHED";
                        sb.Append($"\n  {Path(img.transform)} rect {rectAspect:0.00} vs sprite {spriteAspect:0.00}{shown}");
                        if (!img.preserveAspect) bad++;
                    }
                }
            }
            sb.Insert(0, bad == 0 ? $"OK - {checkedCount} images, none stretched." : $"{bad} stretched image(s).");
            return sb.ToString();
        }

        private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
        #endregion

        #region Helpers
        private static RectTransform Node(string name, Transform parent, Vector2? pos = null, Vector2? size = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos ?? Vector2.zero;
            rt.sizeDelta = size ?? new Vector2(100, 100);
            return rt;
        }

        private static RectTransform Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private static void Corner(RectTransform rt, Vector2 anchor, Vector2 pos)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
        }

        // Simple image whose rect is the sprite's aspect, fitted inside the requested box.
        private static Image Img(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 box, bool raycast = false)
        {
            RectTransform rt = Node(name, parent, pos, sprite != null ? Fit(sprite, box) : box);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = sprite != null;
            img.raycastTarget = raycast;
            return img;
        }

        // 9-sliced image: any size, corners drawn at the sprite's own shape. ppum scales the border so the
        // rounded ends match the requested height.
        private static Image Sliced(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size, float pixelsPerUnitMultiplier)
        {
            RectTransform rt = Node(name, parent, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            img.raycastTarget = false;
            return img;
        }

        private static void Envelope(Image img)
        {
            img.preserveAspect = false;
            var fitter = img.GetComponent<AspectRatioFitter>() ?? img.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = img.sprite != null ? img.sprite.rect.width / img.sprite.rect.height : 16f / 9f;
        }

        private static TextMeshProUGUI Txt(string name, Transform parent, string text, Vector2 pos, Vector2 size, float fontSize, Color colour)
        {
            RectTransform rt = Node(name, parent, pos, size);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = text;
            t.fontSize = fontSize;
            t.color = colour;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private static void Bind(Object target, params (string name, Object value)[] fields)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in fields)
            {
                var p = so.FindProperty(name);
                if (p == null) { Debug.LogError($"{target.GetType().Name}: no field '{name}'"); continue; }
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindArray(Object target, string name, params Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogError($"{target.GetType().Name}: no array '{name}'"); return; }
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string name, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(name).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetVector2(Object target, string name, Vector2 value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(name).vector2Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        #endregion
    }
}
#endif
