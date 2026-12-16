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
        // Final art (cropped copies of ImportedAssets/Assets_RobotRescue) + the rigged robot.
        private const string Final = "Assets/ImportedAssets/0GameAssets/RobotRescue/Final/";
        private const string RobotFolder = "Assets/ImportedAssets/0GameAssets/RobotRescue/Robot";
        // Train the Robo rig (same bones as Build_A_Bot). It has two colour sets; the yellow one is the "_1" sprites.
        private const string RobotPrefab = "Assets/Scenes/Characters/Prefabs/Assets/TrainTheRobo.prefab";
        private const string RobotDanceClip = "Assets/Scenes/Characters/Animations/Assets/RobotDance1.anim";
        private const string RobotLayerName = "RobotRig";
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
            var userLayout = CaptureUserLayout(mainCanvas.transform);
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
            RestoreUserLayout(mainCanvas.transform, userLayout);

            ArrangeRoots();
            EditorSceneManager.MarkSceneDirty(mainCanvas.scene);
            EditorSceneManager.SaveScene(mainCanvas.scene);
            Debug.Log("[RobotRescueSceneBuilder] Scene built.\n" + AuditAspects());
        }

        // Objects the user places by hand in the scene. A rebuild keeps their rect (anchors, pivot, position, size,
        // scale) exactly as found, so hand-tuned layout is never reset by the builder's defaults.
        private static readonly string[] UserPlaced = { "LowerButton", "Vehicle", "RobotLedge", "Machine", "Crane",
                                                         "PlayschoolBackButton", "TimerPill", "LivesPill" };

        private struct RectState { public Vector2 aMin, aMax, pivot, pos, size; public Vector3 scale; }

        private static Dictionary<string, RectState> CaptureUserLayout(Transform root)
        {
            var found = new Dictionary<string, RectState>();
            foreach (string name in UserPlaced)
            {
                if (!(FindDeep(root, name) is RectTransform rt)) continue;
                found[name] = new RectState { aMin = rt.anchorMin, aMax = rt.anchorMax, pivot = rt.pivot, pos = rt.anchoredPosition,
                                              size = rt.sizeDelta, scale = rt.localScale };
            }
            return found;
        }

        private static void RestoreUserLayout(Transform root, Dictionary<string, RectState> layout)
        {
            foreach (var kv in layout)
            {
                if (!(FindDeep(root, kv.Key) is RectTransform rt)) continue;
                RectState st = kv.Value;
                rt.anchorMin = st.aMin; rt.anchorMax = st.aMax; rt.pivot = st.pivot;
                rt.sizeDelta = st.size; rt.anchoredPosition = st.pos; rt.localScale = st.scale;
                Debug.Log($"[RobotRescueSceneBuilder] kept the scene's layout for {kv.Key}: pos {st.pos}, size {st.size}");
            }
        }

        #region Assets
        private static void ConfigureSprites()
        {
            var paths = new List<string>();
            foreach (string folder in new[] { Gen, Reused, Final })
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
                (PartType.Axle, PartMaterial.Steel, Final + "axle_metal.png", new Vector2(180, 130)),
                (PartType.Gear, PartMaterial.Steel, Final + "gear_metal.png", new Vector2(120, 120)),
                (PartType.Bracket, PartMaterial.Steel, Final + "bracket_metal.png", new Vector2(125, 125)),
                (PartType.Bolt, PartMaterial.Steel, Final + "bolt_metal.png", new Vector2(110, 110)),
                (PartType.Washer, PartMaterial.Steel, Final + "washer_metal.png", new Vector2(115, 115)),
                (PartType.WoodCube, PartMaterial.Wood, Gen + "part_woodcube.png", new Vector2(125, 125)),
                (PartType.PlasticBall, PartMaterial.Plastic, Reused + "part_ball.png", new Vector2(120, 120)),
                (PartType.PlasticCap, PartMaterial.Plastic, Gen + "part_cap.png", new Vector2(120, 120)),
                // same shapes in plastic / wood: only the metal one sticks
                (PartType.AxlePlastic, PartMaterial.Plastic, Final + "axle_plastic.png", new Vector2(180, 130)),
                (PartType.AxleWood, PartMaterial.Wood, Final + "axle_wood.png", new Vector2(180, 130)),
                (PartType.GearPlastic, PartMaterial.Plastic, Final + "gear_plastic.png", new Vector2(120, 120)),
                (PartType.GearWood, PartMaterial.Wood, Final + "gear_wood.png", new Vector2(120, 120)),
                (PartType.BracketPlastic, PartMaterial.Plastic, Final + "bracket_plastic.png", new Vector2(125, 125)),
                (PartType.BracketWood, PartMaterial.Wood, Final + "bracket_wood.png", new Vector2(125, 125)),
                (PartType.BoltPlastic, PartMaterial.Plastic, Final + "bolt_plastic.png", new Vector2(110, 110)),
                (PartType.BoltWood, PartMaterial.Wood, Final + "bolt_wood.png", new Vector2(110, 110)),
                (PartType.WasherPlastic, PartMaterial.Plastic, Final + "washer_plastic.png", new Vector2(115, 115)),
                (PartType.WasherWood, PartMaterial.Wood, Final + "washer_wood.png", new Vector2(115, 115)),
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
                string cut = parts[i].sprite.Replace("_metal.png", "_cutout.png");
                e.FindPropertyRelative("cutout").objectReferenceValue = cut != parts[i].sprite ? S(cut) : null;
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
                    items = new[] { PartType.AxleWood, PartType.Axle, PartType.AxlePlastic }, tolerance = 95f, focus = IntroFocus.Magnet,
                    time = 30f, lives = 0 }, // easy: 30 s (tutorial keeps no lives so discovering wood/plastic costs nothing)
                // Level 2: Catch a moving target - axle + gear in either order.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Gear }, belt = BeltMode.Moving, speed = 95f, spacing = 300f,
                    items = new[] { PartType.Axle, PartType.GearWood, PartType.Gear, PartType.AxlePlastic }, tolerance = 80f, focus = IntroFocus.MovingBelt,
                    time = 30f, lives = 3 }, // easy: 30 s
                // Level 3: Repair order - axle, bracket, gear; washer goes to the spare tray.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear }, ordered = true, belt = BeltMode.Moving, speed = 95f, spacing = 270f,
                    items = new[] { PartType.Axle, PartType.BracketPlastic, PartType.Gear, PartType.Washer, PartType.Bracket, PartType.GearWood }, tolerance = 78f, focus = IntroFocus.RepairOrder,
                    time = 59f, lives = 3 }, // hard: 1 min, shown as 00:59
                // Level 4: Find the open window - repair order through a timed shutter.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear }, ordered = true, belt = BeltMode.Moving, speed = 115f, spacing = 270f, shutter = true, // faster belt on shutter levels
                    items = new[] { PartType.Axle, PartType.BracketWood, PartType.Bracket, PartType.AxlePlastic, PartType.Gear, PartType.Washer }, tolerance = 78f, focus = IntroFocus.Shutter,
                    time = 75f, lives = 3 }, // hard: 1:15 (faster belt + shutter)
                // Level 5: The reversing conveyor - four parts, shutter and periodic reversal.
                new LevelSpec { required = new[] { PartType.Axle, PartType.Bracket, PartType.Gear, PartType.Bolt }, ordered = true, belt = BeltMode.Moving, speed = 105f, spacing = 250f, shutter = true, reverses = true, // faster belt on shutter levels
                    items = new[] { PartType.Gear, PartType.Bolt, PartType.BoltWood, PartType.Axle, PartType.GearPlastic, PartType.Bracket, PartType.Washer }, tolerance = 78f, focus = IntroFocus.Reversal,
                    time = 90f, lives = 3 }, // hard: the belt keeps changing direction, so 1:30 instead of 1:00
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

        // Story slides = the slide voice lines (AudioXL slide1-slide3), word for word.
        [MenuItem("Tools/Robot Rescue/Update Story Only")]
        public static void UpdateStoryOnly()
        {
            StoryData story = BuildStory();
            StoryData outro = BuildOutro();
            AssetDatabase.SaveAssets();
            GameObject root = FindRoot("StoryCanvas_Root");
            if (root == null) return;
            Bind(root.GetComponent<StoryController>(), ("storyData", story), ("outroData", outro));
            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
        }

        // Ending story after the last rescue: one slide, caption = the "finaloutro" voice line.
        private static StoryData BuildOutro()
        {
            var outro = CreateOrReplace<StoryData>(DataFolder + "/RobotRescueOutro.asset");
            outro.slides = new[]
            {
                new StorySlide
                {
                    backgroundSprite = S(Final + "background.png"),
                    foregroundSprite = S(Final + "truck_body.png"), // the blue truck the child just fixed
                    captionText = "Amazing! You fixed the truck and saved the robot!",
                    displayDuration = 4f,
                    transitionIn = SlideTransitionType.FadeIn,
                    transitionOut = SlideTransitionType.FadeOut
                }
            };
            outro.isSkippable = true;
            EditorUtility.SetDirty(outro);
            return outro;
        }

        private const string Storyboard = "Assets/ImportedAssets/Assets_RobotRescue/"; // user's storyboard art

        private static StoryData BuildStory()
        {
            var story = CreateOrReplace<StoryData>(DataFolder + "/RobotRescueStory.asset");
            var slides = new (string fg, string caption)[]
            {
                (Storyboard + "Storyboard_1.png", "Iyer's rescue truck is broken. It needs new metal parts!"),
                (Storyboard + "Storyboard_2.png", "Let's use a magnet to find the metal parts and fix the truck!"),
            };
            foreach (var sl in slides) EnsureSprite(sl.fg);
            story.slides = new StorySlide[slides.Length];
            for (int i = 0; i < slides.Length; i++)
            {
                story.slides[i] = new StorySlide
                {
                    backgroundSprite = S(Final + "background.png"),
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
            public RectTransform[] chevrons, rollers, slats; public Image[] warningLights;
            // shutter
            public GameObject shutterRoot; public Image door, indicator, gauge; public Image[] timeDots; public RectTransform stopLine;
            // repair
            public RectTransform flyLayer;
            public RectTransform beltStation, machine, truckStation;
            public VehicleRig vehicle; public RectTransform vehicleRoot, robot, robotSpot; public RobotCharacter robotChar;
            // effects (Melt the Ice style pooled UI particles)
            public UiFx fx; public RectTransform fxLayer, ambientLayer;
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
            Image bg = Img("Background", bgPanel, S(Final + "background.png"), Vector2.zero, new Vector2(1920, 1080));
            Envelope(bg);

            RectTransform levelMain = Stretch(Node("LevelMain", canvas));
            // Slow glowing motes drift up behind the workshop.
            r.ambientLayer = Stretch(Node("AmbientFx", levelMain));
            r.playArea = Node("PlayArea", levelMain, Vector2.zero, PlayDesign);
            // Bottom-left anchored (user's layout); TabSwitcher moves it in by the safe area's left inset (notch).
            r.playArea.anchorMin = r.playArea.anchorMax = r.playArea.pivot = Vector2.zero;
            BuildStations(r);

            BuildWorkshop(r);
            BuildVehicle(r);
            BuildConveyor(r);
            BuildShutter(r);
            BuildCrane(r);
            BuildLowerButton(r);

            r.flyLayer = Stretch(Node("FlyLayer", r.playArea));

            Image hand = Img("TutorialHand", r.playArea, S(NewUI + "TutorialHand.png"), Vector2.zero, new Vector2(150, 150));
            hand.rectTransform.pivot = new Vector2(0.38f, 0.97f);
            r.hand = hand.rectTransform;

            // Sparks, stars, puffs, trails and confetti: full screen, above the workshop, below the HUD.
            r.fxLayer = Stretch(Node("FxLayer", levelMain));
            r.fx = r.fxLayer.gameObject.AddComponent<UiFx>();

            BuildHud(canvas, backButton, r);
        }

        private static void BuildWorkshop(Refs r)
        {
            // No spare tray (the user removed it): spare parts go back to their place on the belt.
            // The robot waits on a wall shelf; it is the rigged Build_A_Bot shown through a RenderTexture.
            RectTransform ledge = Node("RobotLedge", r.truckStation, new Vector2(74.4f, 190.2f), new Vector2(260, 108));
            Img("Ledge", ledge, S(Final + "robot_shelf.png"), new Vector2(0, -9), new Vector2(260, 108));
            r.robotSpot = Node("RobotSpot", ledge, new Vector2(0, 16), new Vector2(10, 10));
            r.robot = BuildRobot(r.robotSpot, r);

        }

        // ---- Rigged robot: prefab on its own layer far from the UI, a camera renders it into a RenderTexture shown by a RawImage ----
        private const float RobotViewSize = 190f;   // RawImage box (square, like the texture)
        // Right-hand side: the truck parks under the robot's shelf; the robot jumps straight down onto its roof.
        private const float TruckWidth = 700f;
        // Left-hand side: conveyor, shutter, crane and the LOWER button share one x.
        // Play area design: 2208 x 1080 (the layout was tuned on a 19.5:9 phone). TabSwitcher widens it on wider
        // screens and scales it down on narrower ones, so the belt station stays on the left edge and the truck
        // station on the right edge of every device.
        private static readonly Vector2 PlayDesign = new Vector2(2208f, 1080f);
        // Belt station (bottom-left): the conveyor, shutter and crane share one "Machine" node scaled up so the belt is
        // the main gameplay. Machine-local layout: conveyor at 0, shutter 220 above it, crane 207 above it.
        private static readonly Vector2 BeltStationSize = new Vector2(1400f, 1080f);
        private static readonly Vector2 MachinePos = new Vector2(679f, 127.5f); // from the station's bottom-left corner
        // CraneY 300 (user's layout): the crane sits higher for a longer, clearer magnet drop to the parts.
        private const float MachineScale = 1.35f, ShutterY = 250f, CraneY = 300f;
        // Magnet reach (crane-local x). Static trays keep parts within +-370; the left limit keeps the rail's end cap on
        // screen because the belt itself runs off the left edge. Rail, drag area and shutter are fitted to this reach.
        // +-340 keeps the drop marker (200 wide) on the belt surface, whose far edge is narrower (+-440).
        // With the crane up at CraneY 300 the carriage shares a row with the HUD back button (top-left), so its travel
        // stops at -260: the carriage (and the rail) stay clear of the back button on every phone.
        private const float ReachMin = -260f, ReachMax = 340f, CarriageHalf = 105f;
        private const float RailMin = ReachMin - CarriageHalf - 10f, RailMax = ReachMax + CarriageHalf + 10f;
        private const float DoorMin = -430f, DoorMax = 430f, DoorHeight = 120f, PostHeight = 150f;
        // Drop markers lie flat on the visible dark belt lane, between the back rim and the front body (lane centre y
        // 56-60 in the conveyor = -2 in Markers, about 49 tall; the brackets may overlap its edges a little).
        private static readonly Vector2 MarkerPos = new Vector2(0f, -2f), MarkerSize = new Vector2(200f, 64f);
        // Truck station (bottom-right): truck, robot shelf, spare tray and the LOWER button.
        private static readonly Vector2 TruckStationSize = new Vector2(900f, 1080f);
        private const float RobotCamSize = 12f;     // ortho half-height in rig units (the rig is ~21 units tall)
        private static readonly Vector3 RigOrigin = new Vector3(5000f, 0f, 0f);

        private static RectTransform BuildRobot(Transform spot, Refs r)
        {
            int layer = EnsureLayer(RobotLayerName);
            RenderTexture rt = RobotTexture();
            RuntimeAnimatorController controller = BuildRobotController();

            GameObject others = FindRoot("Others") ?? new GameObject("Others");
            Transform oldRig = others.transform.Find("RobotRig");
            if (oldRig != null) Object.DestroyImmediate(oldRig.gameObject);
            var rigRoot = new GameObject("RobotRig").transform;
            rigRoot.SetParent(others.transform, false);
            rigRoot.position = RigOrigin;
            var bot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab), rigRoot);
            bot.transform.localPosition = Vector3.zero;
            ShowYellowRobot(bot);
            var animator = bot.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            r.robotChar = bot.AddComponent<RobotCharacter>();
            Bind(r.robotChar, ("animator", animator));
            AddRobotFace(r.robotChar);

            var camGo = new GameObject("RobotRigCamera");
            camGo.transform.SetParent(rigRoot, false);
            camGo.transform.localPosition = new Vector3(0f, RobotCamSize - 0.8f, -50f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = RobotCamSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << layer;
            cam.targetTexture = rt;
            cam.depth = -10;
            foreach (Transform t in rigRoot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c != cam) c.cullingMask &= ~(1 << layer);

            var go = new GameObject("Robot", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(spot, false);
            rect.sizeDelta = new Vector2(RobotViewSize, RobotViewSize);
            // feet sit 0.8 rig units above the bottom of the camera view
            rect.pivot = new Vector2(0.5f, 0.8f / (RobotCamSize * 2f));
            rect.anchoredPosition = Vector2.zero;
            var raw = go.GetComponent<RawImage>();
            raw.texture = rt;
            raw.raycastTarget = false;
            rigRoot.gameObject.SetActive(false); // GameManager switches it on at runtime (see FixRobotForBundleBuild)
            return rect;
        }

        // Train the Robo ships a red set (Body, Head, ...) and a yellow set (Body_1, Head_1, ...): keep only the yellow one.
        // The red parts are deleted (prefab unpacked), not just hidden, so there are half as many skinned sprites.
        private static void ShowYellowRobot(GameObject bot)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(bot))
                PrefabUtility.UnpackPrefabInstance(bot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var red = new System.Collections.Generic.List<GameObject>();
            foreach (Transform part in bot.transform)
                if (part.GetComponent<SpriteRenderer>() != null)
                {
                    if (part.name.EndsWith("_1")) part.gameObject.SetActive(true);
                    else red.Add(part.gameObject);
                }
            foreach (GameObject g in red) Object.DestroyImmediate(g);
        }

        private const string FaceFolder = "Assets/Scenes/Characters/Prefabs/Assets/";

        // Worried / Normal face drawn on the yellow robot's screen. It sits under Face_Bone so it moves with the head.
        private static void AddRobotFace(RobotCharacter robot)
        {
            Transform bot = robot.transform;
            Transform faceBone = bot.Find("Base_Bone/Body_Bone/Face_Bone");
            var screen = bot.Find("Screen_1").GetComponent<SpriteRenderer>();
            Transform old = faceBone.Find("Face");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var worried = AssetDatabase.LoadAssetAtPath<Sprite>(FaceFolder + "Worried.png");
            var normal = AssetDatabase.LoadAssetAtPath<Sprite>(FaceFolder + "Normal.png");

            var go = new GameObject("Face", typeof(SpriteRenderer));
            go.layer = bot.gameObject.layer;
            go.transform.SetParent(faceBone, false);
            // Screen_1 centre in bind pose, relative to the robot root (the rig may be switched off, so no live bounds).
            go.transform.position = bot.position + new Vector3(0.06f, 15.91f, 0f);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.9f; // 512 px art at 100 ppu, eyes span ~4.4 units of the 5.8 screen
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = worried;
            sr.sortingLayerID = screen.sortingLayerID;
            sr.sortingOrder = screen.sortingOrder + 1; // over the screen, under the arms
            Bind(robot, ("face", sr), ("worriedFace", worried), ("normalFace", normal));
        }

        [MenuItem("Tools/Robot Rescue/Add Robot Face")]
        public static void AddRobotFaceOnly()
        {
            Transform rig = FindRoot("Others").transform.Find("RobotRig");
            AddRobotFace(rig.GetComponentInChildren<RobotCharacter>(true));
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            EditorSceneManager.SaveScene(rig.gameObject.scene);
        }

        // The rig is saved switched off (GameManager switches it on at runtime): 2D skinning running in the editor
        // during an asset bundle build throws IndexOutOfRangeException in SkinDeformBatchedJob.
        [MenuItem("Tools/Robot Rescue/Fix Robot For Bundle Build")]
        public static void FixRobotForBundleBuild()
        {
            Transform rig = FindRoot("Others").transform.Find("RobotRig");
            RobotCharacter ch = rig.GetComponentInChildren<RobotCharacter>(true);
            ShowYellowRobot(ch.gameObject);
            rig.gameObject.SetActive(false);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            EditorSceneManager.SaveScene(rig.gameObject.scene);
        }

        [MenuItem("Tools/Robot Rescue/Swap Robot Only")]
        public static void SwapRobotOnly()
        {
            Transform rig = FindRoot("Others").transform.Find("RobotRig");
            RobotCharacter oldChar = rig.GetComponentInChildren<RobotCharacter>(true);
            var oldAnimator = oldChar.GetComponent<Animator>();
            var bot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab), rig);
            bot.transform.localPosition = oldChar.transform.localPosition;
            bot.transform.SetSiblingIndex(oldChar.transform.GetSiblingIndex());
            ShowYellowRobot(bot);
            var animator = bot.GetComponent<Animator>();
            animator.runtimeAnimatorController = oldAnimator.runtimeAnimatorController;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var newChar = bot.AddComponent<RobotCharacter>();
            Bind(newChar, ("animator", animator));
            foreach (Transform t in bot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = oldChar.gameObject.layer;
            // Point everything that used the old robot at the new one.
            foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb == oldChar) continue;
                var so = new SerializedObject(mb);
                var it = so.GetIterator();
                bool changed = false;
                while (it.Next(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == oldChar) { it.objectReferenceValue = newChar; changed = true; }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
            Object.DestroyImmediate(oldChar.gameObject);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            EditorSceneManager.SaveScene(rig.gameObject.scene);
        }

        private static int EnsureLayer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var e = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(e.stringValue)) { e.stringValue = name; tagManager.ApplyModifiedPropertiesWithoutUndo(); return i; }
            }
            Debug.LogError("No free layer for " + name);
            return 0;
        }

        private static RenderTexture RobotTexture()
        {
            EnsureFolder(RobotFolder);
            string path = RobotFolder + "/RobotRig.renderTexture";
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
            if (rt == null)
            {
                rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32) { name = "RobotRig", antiAliasing = 2 };
                AssetDatabase.CreateAsset(rt, path);
            }
            return rt;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        // Idle / Sad / Lose are keyed on the rig's own bones (the package only ships RobotDance1).
        private const string BodyBone = "Base_Bone/Body_Bone", FaceBone = "Base_Bone/Body_Bone/Face_Bone",
            RArm = "Base_Bone/Body_Bone/Face_Bone/RightArm_Bone", LArm = "Base_Bone/Body_Bone/Face_Bone/LeftArm_Bone";

        private static RuntimeAnimatorController BuildRobotController()
        {
            EnsureFolder(RobotFolder);
            AnimationClip idle = SaveClip("RobotIdle", true, c =>
            {
                Rot(c, BodyBone, (0f, 359.34f), (1f, 357.6f), (2f, 361.1f), (3f, 359.34f));
                Rot(c, FaceBone, (0f, 359.97f), (1f, 363f), (2f, 357f), (3f, 359.97f));
                Rot(c, RArm, (0f, 145.38f), (1.5f, 150f), (3f, 145.38f));
                Rot(c, LArm, (0f, 214.69f), (1.5f, 210f), (3f, 214.69f));
                Pos(c, BodyBone, (0f, 0.62f), (0.75f, 0.45f), (1.5f, 0.62f), (2.25f, 0.45f), (3f, 0.62f));
            });
            AnimationClip sad = SaveClip("RobotSad", false, c =>
            {
                Rot(c, FaceBone, (0f, 359.97f), (0.12f, 370f), (0.28f, 350f), (0.44f, 368f), (0.6f, 352f), (0.8f, 359.97f));
                Rot(c, RArm, (0f, 145.38f), (0.3f, 160f), (0.8f, 145.38f));
                Rot(c, LArm, (0f, 214.69f), (0.3f, 200f), (0.8f, 214.69f));
            });
            AnimationClip lose = SaveClip("RobotLose", false, c =>
            {
                Rot(c, BodyBone, (0f, 359.34f), (0.8f, 353f));
                Rot(c, FaceBone, (0f, 359.97f), (0.5f, 348f), (0.8f, 344f));
                Rot(c, RArm, (0f, 145.38f), (0.8f, 172f));
                Rot(c, LArm, (0f, 214.69f), (0.8f, 190f));
                Pos(c, BodyBone, (0f, 0.62f), (0.8f, 0.05f));
            });
            var dance = AssetDatabase.LoadAssetAtPath<AnimationClip>(RobotDanceClip);

            string path = RobotFolder + "/RobotRescueBot.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (string p in new[] { "Idle", "Dance", "Sad", "Lose" }) ctrl.AddParameter(p, AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var sIdle = sm.AddState("Idle"); sIdle.motion = idle;
            var sDance = sm.AddState("Dance"); sDance.motion = dance;
            var sSad = sm.AddState("Sad"); sSad.motion = sad;
            var sLose = sm.AddState("Lose"); sLose.motion = lose;
            sm.defaultState = sIdle;
            foreach (var (state, trig) in new[] { (sIdle, "Idle"), (sDance, "Dance"), (sSad, "Sad"), (sLose, "Lose") })
            {
                var t = sm.AddAnyStateTransition(state);
                t.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, trig);
                t.duration = 0.12f; t.canTransitionToSelf = false; t.hasExitTime = false;
            }
            var back = sSad.AddTransition(sIdle);
            back.hasExitTime = true; back.exitTime = 1f; back.duration = 0.15f;
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        private static AnimationClip SaveClip(string name, bool loop, System.Action<AnimationClip> fill)
        {
            string path = RobotFolder + "/" + name + ".anim";
            AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { name = name, frameRate = 60 };
            fill(clip);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static void Rot(AnimationClip c, string bone, params (float t, float v)[] keys) => Curve(c, bone, "localEulerAnglesRaw.z", keys);
        private static void Pos(AnimationClip c, string bone, params (float t, float v)[] keys) => Curve(c, bone, "m_LocalPosition.x", keys);
        private static void Curve(AnimationClip c, string bone, string prop, (float t, float v)[] keys)
        {
            var curve = new AnimationCurve();
            foreach (var k in keys) curve.AddKey(new Keyframe(k.t, k.v));
            for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            c.SetCurve(bone, typeof(Transform), prop, curve);
        }

        // Left station (conveyor + shutter + crane) and right station (truck + robot + LOWER), anchored to the play
        // area's bottom corners.
        private static void BuildStations(Refs r)
        {
            r.beltStation = Node("BeltStation", r.playArea, Vector2.zero, BeltStationSize);
            Corner(r.beltStation, new Vector2(0f, 0f), Vector2.zero);
            r.machine = Node("Machine", r.beltStation, Vector2.zero, new Vector2(1200, 300));
            Corner(r.machine, new Vector2(0f, 0f), Vector2.zero);
            r.machine.pivot = new Vector2(0.5f, 0.5f);
            r.machine.anchoredPosition = MachinePos;
            r.machine.localScale = Vector3.one * MachineScale;

            r.truckStation = Node("TruckStation", r.playArea, Vector2.zero, TruckStationSize);
            Corner(r.truckStation, new Vector2(1f, 0f), Vector2.zero);
        }

        private static void BuildVehicle(Refs r)
        {
            // Truck body (Truck_WO_Tyre, 1282 x 727) + separate spinning tyres (270 px at x 346 / 974, y 742 of a
            // 1282 x 877 stack). The cargo panel (x 552-1237, y 114-459) holds the grey part cut-outs, centred.
            const float width = TruckWidth, k = width / 1282f;
            Vector2 size = new Vector2(width, 877f * k);
            r.vehicleRoot = Node("Vehicle", r.truckStation, new Vector2(71.7f, -127.2f), size);
            r.vehicle = r.vehicleRoot.gameObject.AddComponent<VehicleRig>();
            RectTransform body = Stretch(Node("Body", r.vehicleRoot));
            body.pivot = new Vector2(0.5f, 0f); // squash from the ground up

            Vector2 P(float x, float y) => new Vector2((x - 641f) * k, (877f * 0.5f - y) * k);
            // Tyres centred on the body's wheel arches (circle-fitted from truck_body.png: x 340 / 945, y 701).
            Image wheelFront = Img("WheelFront", body, S(Final + "tyre_front.png"), P(340, 701), new Vector2(270, 270) * k);
            Image wheelBack = Img("WheelBack", body, S(Final + "tyre_rear.png"), P(945, 701), new Vector2(270, 270) * k);
            Img("VehicleImage", body, S(Final + "truck_body.png"), P(641, 363.5f), new Vector2(1282, 727) * k);

            RectTransform slotArea = Node("PartSlots", body, P(894.5f, 286.5f), new Vector2(685, 345) * k);
            RectTransform seat = Node("RobotSeat", body, P(894.5f, 40), new Vector2(10, 10));

            Bind(r.vehicle, ("body", body), ("robotSeat", seat), ("slotArea", slotArea));
            BindArray(r.vehicle, "wheels", wheelBack.rectTransform, wheelFront.rectTransform);
        }

        // The belt surface without its painted slats, masking 11 separate slats that ConveyorController slides along.
        private static RectTransform[] BuildBeltSlats(Image surface)
        {
            EnsureSprite(Gen + "conveyor_surface_base.png");
            EnsureSprite(Gen + "conveyor_slat.png");
            surface.sprite = S(Gen + "conveyor_surface_base.png");
            Mask mask = surface.GetComponent<Mask>();
            if (mask == null) mask = surface.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            for (int i = surface.transform.childCount - 1; i >= 0; i--)
                if (surface.transform.GetChild(i).name == "Slat") Object.DestroyImmediate(surface.transform.GetChild(i).gameObject);
            var slats = new RectTransform[11];
            for (int i = 0; i < slats.Length; i++)
                slats[i] = Img("Slat", surface.rectTransform, S(Gen + "conveyor_slat.png"), new Vector2((i - 5) * 106f, 14f), new Vector2(54, 63)).rectTransform;
            return slats;
        }

        // Adds the moving slats to the scene as it is now, without a rebuild (keeps every hand-made layout change).
        [MenuItem("Tools/Robot Rescue/Add Moving Belt Slats")]
        public static void AddMovingBeltSlats()
        {
            GameObject mainCanvas = FindRoot("MainCanvas");
            var surface = FindDeep(mainCanvas.transform, "Surface").GetComponent<Image>();
            RectTransform[] slats = BuildBeltSlats(surface);
            var conveyor = Object.FindFirstObjectByType<ConveyorController>(FindObjectsInactive.Include);
            BindArray(conveyor, "slats", slats);
            EditorSceneManager.MarkSceneDirty(mainCanvas.scene);
            EditorSceneManager.SaveScene(mainCanvas.scene);
        }

        private static void BuildConveyor(Refs r)
        {
            // Layered conveyor from Assets_RobotRescue/Conveyor Belt (back rim, belt surface, front body with legs, two
            // end rollers), stacked like "Conveyor Belt.png". Coordinates are in pixels of that 1920 x 509 stack.
            RectTransform conveyor = Node("Conveyor", r.machine, Vector2.zero, new Vector2(1200, 300));
            const float bk = 1040f / 1920f, stackHalf = 509f * 0.5f;
            RectTransform belt = Node("Belt", conveyor, new Vector2(0, -27), new Vector2(1040, 509f * bk));
            r.beltVisual = belt.gameObject;
            Vector2 P(float x, float y) => new Vector2((x - 960f) * bk, (stackHalf - y) * bk);
            Img("BackRim", belt, S(Final + "conveyor_back.png"), P(960, 28), new Vector2(1707, 56) * bk);
            Image surface = Img("Surface", belt, S(Final + "conveyor_surface.png"), P(960, 107.5f), new Vector2(1876, 183) * bk);
            r.slats = BuildBeltSlats(surface);
            Img("Body", belt, S(Final + "conveyor_front.png"), P(960, 327.5f), new Vector2(1920, 363) * bk);
            // Rollers sit on the centres of the body's rounded ends (stack 112 / 1808, y 258). Spoked so the spin shows.
            EnsureSprite(Gen + "conveyor_roller_spin.png");
            Image rollerL = Img("RollerLeft", belt, S(Gen + "conveyor_roller_spin.png"), P(112, 258), new Vector2(160, 160) * bk);
            Image rollerR = Img("RollerRight", belt, S(Gen + "conveyor_roller_spin.png"), P(1808, 258), new Vector2(160, 160) * bk);
            r.rollers = new[] { rollerL.rectTransform, rollerR.rectTransform };
            // Direction chevrons and the warning lights sit on the blue body, so the belt surface stays clear for the parts.
            float bandY = P(0, 256).y;
            var chevrons = new List<RectTransform>();
            foreach (float x in new[] { -270f, 0f, 270f })
                chevrons.Add(Img("Chevron", belt, S(Gen + "chevron.png"), new Vector2(x, bandY), new Vector2(52, 42)).rectTransform);
            r.chevrons = chevrons.ToArray();
            var lights = new List<Image>();
            foreach (float x in new[] { -135f, 135f })
                lights.Add(Img("WarningLight", belt, S(Final + "lightpanel_round.png"), new Vector2(x, bandY), new Vector2(26, 26)));
            r.warningLights = lights.ToArray();

            // Raised so the tray floor centre lines up with the belt surface centre (where parts stand), not the back rim.
            Image workTray = Img("Tray", conveyor, S(Final + "work_tray.png"), new Vector2(0, 42), new Vector2(1000, 343f * 1000f / 1200f));
            r.trayVisual = workTray.gameObject;

            r.itemsLayer = Node("ItemsLayer", conveyor, new Vector2(0, 62), new Vector2(1000, 300));
            r.itemsLayer.gameObject.AddComponent<RectMask2D>();
            // Markers sit in an unmasked layer matching ItemsLayer, so they are never cut at the belt ends.
            // Parts stand on y = -10 (bottom pivot); the rest marker is raised so it frames a part, not its base line.
            // At runtime the marker only follows the crane carriage (never the belt or the parts).
            RectTransform markers = Node("Markers", conveyor, new Vector2(0, 62), new Vector2(1000, 300));
            markers.SetSiblingIndex(r.itemsLayer.GetSiblingIndex());
            SliceMarkerSprite(Final + "landing_mark.png");
            Image marker = Img("LandingMarker", markers, S(Final + "landing_mark.png"), MarkerPos, MarkerSize);
            MakeSliced(marker);
            marker.color = new Color(1f, 1f, 1f, 0.9f);
            r.landingMarker = marker.rectTransform;
            Image ghost = Img("GhostMarker", markers, S(Final + "landing_mark.png"), MarkerPos, MarkerSize);
            MakeSliced(ghost);
            ghost.color = new Color(0.3f, 1f, 0.4f, 1f);
            r.ghostMarker = ghost.rectTransform;
            Image item = Img("ItemTemplate", r.itemsLayer, S(Final + "gear_metal.png"), new Vector2(0, -10), new Vector2(130, 130));
            r.itemTemplate = item.gameObject.AddComponent<BeltItem>();
            r.pickupLine = Node("PickupLine", r.itemsLayer, new Vector2(0, 95), new Vector2(10, 4));
        }

        // Generated FX textures must import as sprites (no mipmaps, clamped) so the pooled UI particles can use them.
        private static void EnsureSprite(string path)
        {
            AssetDatabase.ImportAsset(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) { Debug.LogError("Missing texture " + path); return; }
            if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single && !importer.mipmapEnabled) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        // landing_mark.png is four corner brackets (500 x 185). A 9-slice border around them keeps the corners crisp
        // when the marker is resized to fit a part.
        private static void SliceMarkerSprite(string path) => SliceSprite(path, new Vector4(170, 92, 170, 92));

        private static void SliceSprite(string path, Vector4 border) // left, bottom, right, top
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null || importer.spriteBorder == border) return;
            importer.spriteBorder = border;
            importer.SaveAndReimport();
        }

        private static void MakeSliced(Image image)
        {
            image.type = Image.Type.Sliced;
            image.preserveAspect = false;
            image.fillCenter = false;
            image.pixelsPerUnitMultiplier = 3.2f; // corner brackets fit the 64-tall marker (2 x 92 px borders / 3.2 < 64)
        }

        private static void BuildShutter(Refs r)
        {
            // Door spans the magnet's reach and hangs just above the tallest part; posts frame it.
            const float doorX = (DoorMin + DoorMax) * 0.5f, doorW = DoorMax - DoorMin, postX = doorW * 0.5f + 24f;
            RectTransform shutter = Node("Shutter", r.machine, new Vector2(doorX, ShutterY), new Vector2(doorW + 96f, PostHeight));
            r.shutterRoot = shutter.gameObject;
            Image door = Img("Door", shutter, S(Gen + "shutter_door.png"), Vector2.zero, new Vector2(doorW, DoorHeight));
            door.preserveAspect = false; // stretched to the reach so it meets both posts
            door.type = Image.Type.Filled;
            door.fillMethod = Image.FillMethod.Vertical;
            door.fillOrigin = (int)Image.OriginVertical.Top;
            r.door = door;
            Img("PostLeft", shutter, S(Gen + "shutter_post.png"), new Vector2(-postX, 0), new Vector2(48, PostHeight));
            Img("PostRight", shutter, S(Gen + "shutter_post.png"), new Vector2(postX, 0), new Vector2(48, PostHeight));

            // Light panel from Assets_RobotRescue/Shutter light panel, laid out like its _ref image (490 x 897 px):
            // big lamp (dark ring + bright centre) = open / closed, three dots on the dark plate = time left.
            const float lk = 84f / 490f;
            Vector2 L(float x, float y) => new Vector2((x - 245f) * lk, (448.5f - y) * lk);
            // On top of the left post, just outside the magnet's reach.
            RectTransform indicator = Node("Indicator", shutter, new Vector2(-postX - 6f, PostHeight * 0.5f + 897f * lk * 0.5f * 0.85f - 6f), new Vector2(490, 897) * lk);
            indicator.localScale = Vector3.one * 0.85f;
            Img("LightPanel", indicator, S(Final + "lightpanel_body.png"), Vector2.zero, new Vector2(490, 897) * lk);
            Image gauge = Img("LampRing", indicator, S(Final + "lightpanel_round.png"), L(242, 238), new Vector2(324, 324) * lk);
            r.gauge = gauge;
            r.indicator = Img("Light", indicator, S(Final + "lightpanel_round.png"), L(242, 238), new Vector2(245, 245) * lk);
            Img("Plate", indicator, S(Final + "lightpanel_plate.png"), L(244, 605), new Vector2(432, 226) * lk);
            var dots = new List<Image>();
            foreach (float x in new[] { 119f, 244f, 369f })
                dots.Add(Img("TimeDot", indicator, S(Final + "lightpanel_round.png"), L(x, 605), new Vector2(104, 104) * lk));
            r.timeDots = dots.ToArray();
            r.stopLine = Node("StopLine", shutter, new Vector2(0, DoorHeight * 0.5f), new Vector2(10, 4));
        }

        private static void BuildCrane(Refs r)
        {
            r.craneRoot = Node("Crane", r.machine, new Vector2(0, CraneY), new Vector2(1240, 1080));
            Image drag = Img("DragArea", r.craneRoot, null, new Vector2((RailMin + RailMax) * 0.5f, 40), new Vector2(RailMax - RailMin + 40f, 740), raycast: true);
            drag.color = new Color(1f, 1f, 1f, 0f);
            r.dragHandle = drag.gameObject.AddComponent<CraneDragHandle>();

            Image rail = Img("Rail", r.craneRoot, S(Final + "rail.png"), new Vector2((RailMin + RailMax) * 0.5f, 340), new Vector2(RailMax - RailMin, 127f * 1200f / 1400f));
            // 9-sliced on its ~100 px end caps, so the caps keep their shape when the rail is shortened.
            SliceSprite(Final + "rail.png", new Vector4(105, 0, 105, 0));
            rail.sprite = S(Final + "rail.png");
            rail.type = Image.Type.Sliced;
            rail.preserveAspect = false;
            rail.pixelsPerUnitMultiplier = 1400f / 1200f; // caps drawn at the rail's height scale
            Image carriage = Img("Carriage", r.craneRoot, S(Final + "carriage.png"), new Vector2(0, 340), new Vector2(210, 110));
            r.carriage = carriage.rectTransform;
            Image cable = Img("Cable", r.carriage, null, new Vector2(0, -40), new Vector2(14, 120)); // plain bar: no sprite to stretch
            cable.color = new Color32(70, 80, 100, 255);
            cable.rectTransform.pivot = new Vector2(0.5f, 1f);
            cable.rectTransform.SetAsFirstSibling();
            r.cable = cable.rectTransform;
            Image magnet = Img("Magnet", r.carriage, S(Final + "magnet.png"), Vector2.zero, new Vector2(150, 150));
            magnet.rectTransform.pivot = new Vector2(0.5f, 0f);
            magnet.rectTransform.anchoredPosition = new Vector2(0, -200);
            r.magnet = magnet.rectTransform;
            r.holdPoint = Node("HoldPoint", r.magnet, Vector2.zero, new Vector2(10, 10));
            r.holdPoint.anchorMin = r.holdPoint.anchorMax = new Vector2(0.5f, 0f);
            r.holdPoint.anchoredPosition = new Vector2(0, 10);
        }

        private static void BuildLowerButton(Refs r)
        {
            // One-image machine panel (green push button + LOWER plate), big so it reads as the main control.
            EnsureSprite("Assets/ImportedAssets/Assets_RobotRescue/Green Button.png");
            Image bg = Img("LowerButton", r.truckStation, S("Assets/ImportedAssets/Assets_RobotRescue/Green Button.png"),
                           Vector2.zero, new Vector2(450, 250), raycast: true);
            Corner(bg.rectTransform, new Vector2(0.5f, 0f), new Vector2(-150f, -25f)); // user's layout (2026-12-14): under the truck
            bg.rectTransform.sizeDelta = new Vector2(450f, 250f); // user's size
            r.lowerButton = bg.gameObject.AddComponent<Button>();
            r.lowerButton.transition = Selectable.Transition.None; // the crane animates the press itself
        }

        private const float IconSize = 115f;
        private const float HudInsetX = 50f, HudInsetTop = 50f; // from the screen corners
        private const float PillPadLeft = 24f, PillPadRight = 30f, PillGap = 16f;
        private static readonly Vector2 TimerPillSize = new Vector2(PillPadLeft + 232f + PillPadRight, IconSize);
        private static readonly Vector2 LivesPillSize = new Vector2(PillPadLeft + 140f + PillPadRight, IconSize);

        // One white pill anchored to the top-right corner of the HUD.
        private static RectTransform HudPill(string name, Transform parent, Vector2 size, Vector2 pos)
        {
            Image pill = Sliced(name, parent, S(PillWide), Vector2.zero, size, 230f / IconSize);
            RectTransform rt = pill.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = pos;
            return rt;
        }

        // Turns the old shared, self-sizing lives+timer pill into two fixed pills, without rebuilding the scene.
        [MenuItem("Tools/Robot Rescue/Fix HUD Layout (fixed pills)")]
        public static void FixHudLayout()
        {
            GameObject canvasGo = FindRoot("MainCanvas") ?? Object.FindFirstObjectByType<Canvas>().gameObject;
            Transform old = FindDeep(canvasGo.transform, "TimerLivesPanel");
            if (old.GetComponent<HorizontalLayoutGroup>() == null) { Debug.Log("[RobotRescueSceneBuilder] HUD already uses fixed pills."); return; }
            Sprite pillSprite = old.GetComponent<Image>().sprite;
            Object.DestroyImmediate(old.GetComponent<ContentSizeFitter>());
            Object.DestroyImmediate(old.GetComponent<HorizontalLayoutGroup>());
            Object.DestroyImmediate(old.GetComponent<Image>());
            Object.DestroyImmediate(old.GetComponent<CanvasRenderer>());
            Stretch((RectTransform)old);

            void MakePill(Transform t, string name, Vector2 size, Vector2 pos)
            {
                var rt = (RectTransform)t;
                rt.name = name;
                var img = t.gameObject.AddComponent<Image>();
                img.sprite = pillSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 230f / IconSize; img.raycastTarget = false;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
                rt.sizeDelta = size; rt.anchoredPosition = pos;
                var icon = (RectTransform)t.GetChild(0); icon.anchoredPosition = new Vector2(PillPadLeft, 0f);
                var text = (RectTransform)t.GetChild(1); text.anchoredPosition = new Vector2(-PillPadRight, 2f);
            }
            Transform timer = old.Find("Timer"), lives = old.Find("Lives");
            MakePill(timer, "TimerPill", TimerPillSize, new Vector2(-40f, -30f));
            MakePill(lives, "LivesPill", LivesPillSize, new Vector2(-40f - TimerPillSize.x - PillGap, -30f));
            timer.GetComponentInChildren<TMPro.TMP_Text>(true).text = "00:30"; // what Level 1 shows at the start
            lives.GetComponentInChildren<TMPro.TMP_Text>(true).text = "3";
            EditorSceneManager.MarkSceneDirty(canvasGo.scene);
            EditorSceneManager.SaveScene(canvasGo.scene);
        }

        private static void BuildHud(Transform canvas, Transform backButton, Refs r)
        {
            // HUD lives inside the safe area so notches / punch holes never cover a button.
            // Full-screen HUD (no safe-area fitting): icons sit at fixed offsets from the screen corners, matching the
            // approved runtime screenshot, and never move at runtime. The corners stay clear of side notches.
            r.hud = Stretch(Node("HUD", canvas));

            // Back (top-left), 115 with the sprite's aspect.
            backButton.SetParent(r.hud, false);
            backButton.name = "PlayschoolBackButton";
            var backImg = backButton.GetComponent<Image>();
            backImg.sprite = S(NewUI + "BackButton.png");
            backImg.preserveAspect = true;
            var backRt = (RectTransform)backButton;
            Corner(backRt, new Vector2(0f, 1f), new Vector2(HudInsetX, -HudInsetTop));
            backRt.sizeDelta = Fit(backImg.sprite, new Vector2(IconSize, IconSize));
            r.backButton = backButton.GetComponent<Button>();

            // Lives and timer are two separate white NewUI pills in the top-right, each placed by its own rect: no layout
            // group or size fitter, so nothing moves or resizes at runtime. Level 1 has no lives: its pill is just
            // hidden and the timer stays put. Move / resize them freely in the scene (a rebuild keeps their rects).
            var group = Stretch(Node("TimerLivesPanel", r.hud));
            r.timerLivesPanel = group.gameObject;

            RectTransform timer = HudPill("TimerPill", group, TimerPillSize, new Vector2(-HudInsetX, -HudInsetTop));
            Image watch = Img("Stopwatch", timer, S(NewUI + "timerbutton.png"), Vector2.zero, new Vector2(80, 80));
            Corner(watch.rectTransform, new Vector2(0f, 0.5f), new Vector2(PillPadLeft, 0f));
            r.timerText = Txt("Text", timer, "00:30", Vector2.zero, new Vector2(144, 90), 54, Ink);
            Corner(r.timerText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-PillPadRight, 2f));

            RectTransform lives = HudPill("LivesPill", group, LivesPillSize, new Vector2(-HudInsetX - TimerPillSize.x - PillGap, -HudInsetTop));
            Image heart = Img("Heart", lives, S(NewUI + "lifebutton.png"), Vector2.zero, new Vector2(80, 80));
            Corner(heart.rectTransform, new Vector2(0f, 0.5f), new Vector2(PillPadLeft, 0f));
            r.livesText = Txt("Text", lives, "3", Vector2.zero, new Vector2(52, 90), 56, Ink);
            Corner(r.livesText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-PillPadRight, 2f));
            r.livesPill = lives;
            // No hint button: the idle tutorial (hand demo after ~10 s without a touch) is the help.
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
            bgm.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ImportedAssets/Robo Rescue SFX/BGM.mp3");
            bgm.loop = true; bgm.playOnAwake = false; bgm.volume = 0.3f; // under the voice lines
            AudioSource sfx = new GameObject("SFXSource").AddComponent<AudioSource>();
            sfx.transform.SetParent(r.soundManager.transform, false);
            sfx.playOnAwake = false;
            Bind(r.soundManager, ("bgmSource", bgm), ("sfxSource", sfx));

            // The user's "Robo Rescue SFX" set. The magnet grab is a trimmed, louder copy of "Magnet Grab 01" (the
            // original starts ~0.45 s late and is very quiet). Several entries of one type = one picked at random.
            const string Sfx = "Assets/ImportedAssets/Robo Rescue SFX/";
            var sfxList = new (SoundManager.SfxType type, string clip, float volume)[]
            {
                (SoundManager.SfxType.ButtonPress, Sfx + "Green Button Press 02.mp3", 0.8f),
                (SoundManager.SfxType.MetalClick, Sounds + "MagnetGrab01_trim.wav", 0.9f),
                (SoundManager.SfxType.EmptyHit, Sfx + "Empty hit 02.mp3", 1f),
                (SoundManager.SfxType.EmptyHit, Sfx + "Empty hit 04.mp3", 0.6f),
                (SoundManager.SfxType.Correct, Sfx + "Correct 01.mp3", 0.8f),
                (SoundManager.SfxType.Correct, Sfx + "Correct 02.mp3", 0.8f),
                (SoundManager.SfxType.Correct, Sfx + "Correct 03.mp3", 0.8f),
                (SoundManager.SfxType.Wrong, Sfx + "Wrong 01.mp3", 0.7f),
                (SoundManager.SfxType.Wrong, Sfx + "Wrong 02.mp3", 0.7f),
            };
            var so = new SerializedObject(r.soundManager);
            var arr = so.FindProperty("sfxData");
            arr.arraySize = sfxList.Length;
            for (int i = 0; i < sfxList.Length; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("type").enumValueIndex = (int)sfxList[i].type;
                e.FindPropertyRelative("clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(sfxList[i].clip);
                e.FindPropertyRelative("volume").floatValue = sfxList[i].volume;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetupStory(StoryData story, Refs r)
        {
            GameObject root = FindRoot("StoryCanvas_Root");
            if (root == null) return;
            r.story = root.GetComponent<StoryController>();
            Bind(r.story, ("storyData", story), ("outroData", BuildOutro()));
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
            Bind(r.gameManager, ("levelManager", r.levelManager), ("soundManager", r.soundManager), ("missionController", r.mission), ("robot", r.robotChar));
            Bind(r.levelManager, ("playSchoolBackButton", r.backButton), ("partCatalog", catalog), ("storyController", r.story), ("timerText", r.timerText));
            BindArray(r.levelManager, "levels", levels);

            Bind(r.mission, ("conveyor", r.conveyor), ("shutter", r.shutter), ("repairManager", r.repair), ("crane", r.crane),
                ("tutorial", r.tutorial), ("rescue", r.rescue), ("lives", r.lives), ("timerLivesPanel", r.timerLivesPanel));

            Bind(r.crane, ("craneRoot", r.craneRoot), ("carriage", r.carriage), ("cable", r.cable), ("magnet", r.magnet), ("holdPoint", r.holdPoint),
                ("landingMarker", r.landingMarker), ("lowerButton", r.lowerButton), ("conveyor", r.conveyor), ("shutter", r.shutter),
                ("repairManager", r.repair), ("tutorial", r.tutorial), ("pickupLine", r.pickupLine), ("lives", r.lives));
            SetFloat(r.crane, "magnetRestY", -200f);
            SetFloat(r.crane, "cableTopY", -40f);
            SetVector2(r.crane, "carriageRange", new Vector2(ReachMin, ReachMax));
            SetVector2(r.conveyor, "trayRange", new Vector2(ReachMin, ReachMax));
            Bind(r.dragHandle, ("crane", r.crane));

            BindArray(r.conveyor, "slats", r.slats);
            Bind(r.conveyor, ("itemsLayer", r.itemsLayer), ("itemTemplate", r.itemTemplate), ("beltVisual", r.beltVisual), ("trayVisual", r.trayVisual));
            BindArray(r.conveyor, "chevrons", r.chevrons);
            BindArray(r.conveyor, "warningLights", r.warningLights);
            BindArray(r.conveyor, "rollers", r.rollers);
            SetFloat(r.conveyor, "itemBaseY", -10f);

            Bind(r.shutter, ("shutterRoot", r.shutterRoot), ("door", r.door), ("indicatorLight", r.indicator), ("gaugeFill", r.gauge), ("stopLine", r.stopLine));
            BindArray(r.shutter, "timeDots", r.timeDots);

            Bind(r.repair, ("vehicle", r.vehicle), ("flyLayer", r.flyLayer));

            Bind(r.rescue, ("vehicle", r.vehicle), ("vehicleRoot", r.vehicleRoot), ("robot", r.robot), ("robotLedgeSpot", r.robotSpot));

            foreach (string fx in new[] { "fx_glow", "fx_ring", "fx_star", "fx_twinkle", "fx_puff", "fx_bolt" }) EnsureSprite(Gen + fx + ".png");
            // The next part on ordered levels sits on the rounded card the old repair list used (9-sliced to any size).
            SliceSprite(NewUI + "CommonButton.png", new Vector4(120, 130, 120, 120));
            Bind(r.vehicle, ("cardSprite", S(NewUI + "CommonButton.png")));
            Bind(r.fx, ("layer", r.fxLayer), ("ambientLayer", r.ambientLayer), ("glow", S(Gen + "fx_glow.png")), ("ring", S(Gen + "fx_ring.png")),
                ("star", S(Gen + "fx_star.png")), ("twinkle", S(Gen + "fx_twinkle.png")), ("puff", S(Gen + "fx_puff.png")), ("bolt", S(Gen + "fx_bolt.png")));
            BindArray(r.fx, "confettiShapes", null, null, S(NewUI + "Circle.png"), S(Gen + "fx_star.png"));

            Bind(r.lives, ("livesParent", r.livesPill), ("livesText", r.livesText));

            Bind(r.tutorial, ("hand", r.hand), ("ghostMarker", r.ghostMarker), ("crane", r.crane), ("conveyor", r.conveyor), ("repairManager", r.repair));
            SetVector2(r.tutorial, "handOffset", new Vector2(0f, -20f));

            Bind(r.hudController, ("hintButton", r.hintButton), ("repairManager", r.repair), ("missionController", r.mission), ("tutorial", r.tutorial));

            // the shared WinLosePanelScript popup is spawned and called by LevelManager (no EndPanelScript)
            Bind(r.levelManager, ("winLosePanelFallbackPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(WinLosePrefab)));

            TabSwitcher tab = mainCanvas.GetComponent<TabSwitcher>() ?? mainCanvas.AddComponent<TabSwitcher>();
            Bind(tab, ("canvasRect", (RectTransform)mainCanvas.transform));
            BindArray(tab, "scaleTargets", r.playArea);
            SetVector2(tab, "designSize", PlayDesign);
            var tabSo = new SerializedObject(tab);
            tabSo.FindProperty("minScale").floatValue = 0.5f;
            tabSo.FindProperty("resizeTargets").boolValue = true;
            tabSo.ApplyModifiedPropertiesWithoutUndo();

            // Poppins on every text in the gameplay canvas.
            foreach (TextMeshProUGUI t in mainCanvas.GetComponentsInChildren<TextMeshProUGUI>(true)) t.font = font;

            // Start states
            r.hand.gameObject.SetActive(false);
            r.ghostMarker.gameObject.SetActive(false);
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
