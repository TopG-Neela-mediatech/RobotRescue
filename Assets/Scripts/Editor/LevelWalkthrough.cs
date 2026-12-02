#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace tmkoc.robotrescue.EditorTools
{
    /// <summary>
    /// Dev tool (play mode, Device Simulator): plays all five levels with a bot and captures the key moments
    /// of each level on a notch phone and a 4:3 tablet, plus a layout report for each capture.
    /// Captures go to Temp/LevelWalkthrough, the report to the console (and SessionState "RobotRescueWalkthrough").
    /// The bot lifts a spare washer first (when the level has one) so the spare tray is shown filled.
    /// </summary>
    public static class LevelWalkthrough
    {
        const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;
        public static int PhoneDevice = 25;  // Apple iPhone X (notch)
        public static int TabletDevice = 0;  // Apple iPad (5th gen), 4:3
        const string Folder = "Temp/LevelWalkthrough/";

        enum Step { LoadLevel, PhoneStart, TabletStart, BackToPhone, Play, Done }

        static Step step;
        static int level, frameMark;
        static readonly HashSet<string> shots = new HashSet<string>();
        static readonly StringBuilder report = new StringBuilder();
        static bool spareDone;
        static float nextTry;

        [MenuItem("Tools/Robot Rescue/Level Walkthrough (all levels, play mode)")]
        public static void Run()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[LevelWalkthrough] Enter play mode first."); return; }
            Application.runInBackground = true;
            var story = Object.FindFirstObjectByType<StoryController>(FindObjectsInactive.Include);
            if (story != null && story.gameObject.activeInHierarchy) story.SkipStory();
            report.Clear(); report.AppendLine("[LevelWalkthrough]");
            shots.Clear();
            level = 0; step = Step.LoadLevel;
            SessionState.EraseString("RobotRescueWalkthrough");
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static bool FramesPassed(int n) => Time.frameCount - frameMark >= n;
        static void Mark() => frameMark = Time.frameCount;

        static void Tick()
        {
            if (!Application.isPlaying) { EditorApplication.update -= Tick; return; }
            EditorApplication.QueuePlayerLoopUpdate();
            var lm = GameManager.Instance != null ? GameManager.Instance.LevelManager : null;
            if (lm == null) return;

            switch (step)
            {
                case Step.LoadLevel:
                    typeof(LevelManager).GetProperty("currentLevelIndex").SetValue(lm, level);
                    lm.RetryLevel();
                    spareDone = false; nextTry = 0f;
                    SimulatorUiCheck.SetDevice(PhoneDevice);
                    Mark(); step = Step.PhoneStart;
                    break;

                case Step.PhoneStart:
                    // Let the previous win pop-up finish sliding away first.
                    if (!FramesPassed(90)) return;
                    Shot("1_start_phone");
                    SimulatorUiCheck.SetDevice(TabletDevice);
                    Mark(); step = Step.TabletStart;
                    break;

                case Step.TabletStart:
                    if (!FramesPassed(8)) return;
                    Shot("1_start_tablet");
                    SimulatorUiCheck.SetDevice(PhoneDevice);
                    Mark(); step = Step.BackToPhone;
                    break;

                case Step.BackToPhone:
                    if (!FramesPassed(8)) return;
                    step = Step.Play;
                    break;

                case Step.Play:
                    Play(lm);
                    break;
            }
        }

        static void Play(LevelManager lm)
        {
            var crane = Object.FindFirstObjectByType<CraneController>();
            var conv = Object.FindFirstObjectByType<ConveyorController>();
            var repair = Object.FindFirstObjectByType<RepairManager>();
            var shutter = Object.FindFirstObjectByType<ShutterController>();
            var mission = Object.FindFirstObjectByType<RescueMissionController>();

            // Moments worth a picture.
            if (repair.MissingParts.Count < lm.CurrentLevelData.RequiredParts.Length && repair.MissingParts.Count > 0) Shot("2_progress");
            if (shutter.IsActive && !shutter.IsOpen) Shot("3_shutter_closed");
            if (conv.IsWarning) Shot("4_reverse_warning");
            var robot = GameObject.Find("Robot");
            if (robot != null && robot.transform.parent.name == "RobotSeat") Shot("5_rescue");
            var medal = GameObject.Find("MedalPanel");
            var ribbon = medal != null ? medal.transform.Find("TitleRibbon") : null;
            if (ribbon != null && medal.GetComponent<CanvasGroup>().alpha > 0.95f && ribbon.localScale.x > 0.99f) Shot("6_medal");

            // Win pop-up: next level (or finish).
            var wl = WinLosePanelScript.Instance;
            if (wl != null && !mission.LevelActive)
            {
                var b = (UnityEngine.UI.Button)typeof(WinLosePanelScript).GetField("nextOrRestartButton", NP).GetValue(wl);
                if (b.enabled && b.transform.localScale.x > 0.99f)
                {
                    Shot("7_popup");
                    report.AppendLine($"Level {level + 1}: complete at t={Time.time:0}");
                    level++;
                    b.onClick.Invoke();
                    if (level >= lm.TotalLevels) Finish();
                    else { step = Step.LoadLevel; }
                    return;
                }
            }

            // Bot: aim ahead of the part, lower when it will arrive under the magnet and the opening is clear.
            if (!crane.InputEnabled || crane.IsBusy || Time.time < nextTry) return;
            var missing = repair.MissingParts;
            if (missing.Count == 0) return;
            PartType want = repair.RequireOrder ? repair.CurrentTarget : missing[0];
            if (!spareDone && conv.FindFirst(PartType.Washer) != null) want = PartType.Washer;
            var item = conv.FindFirst(want);
            if (item == null) { if (want == PartType.Washer) spareDone = true; return; }
            var root = (RectTransform)crane.Carriage.parent;
            float aim = root.InverseTransformPoint(new Vector3(conv.PredictWorldX(item, crane.LowerDuration + 0.3f), 0, 0)).x;
            if (Mathf.Abs(aim) > 480f) return;
            typeof(CraneController).GetField("targetX", NP).SetValue(crane, aim);
            float predicted = root.InverseTransformPoint(new Vector3(conv.PredictWorldX(item, crane.LowerDuration), 0, 0)).x;
            if (Mathf.Abs(crane.Carriage.anchoredPosition.x - predicted) < 25f && (!shutter.IsActive || shutter.IsOpen) && !conv.IsWarning)
            {
                crane.Lower();
                if (want == PartType.Washer) spareDone = true;
                nextTry = Time.time + 0.5f;
            }
        }

        static void Shot(string name)
        {
            string key = level + name;
            if (!shots.Add(key)) return;
            string file = $"{Folder}L{level + 1}_{name}.png";
            SimulatorUiCheck.Capture(file);
            report.Append($"L{level + 1} {name}: ").Append(SimulatorUiCheck.Report());
        }

        static void Finish()
        {
            step = Step.Done;
            EditorApplication.update -= Tick;
            SessionState.SetString("RobotRescueWalkthrough", report.ToString());
            Debug.Log(report.ToString());
        }
    }
}
#endif
