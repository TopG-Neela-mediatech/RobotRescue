using System;
using UnityEngine;

namespace tmkoc.robotrescue
{
    /// <summary>
    /// Detects phone vs tablet and fits the gameplay to the view.
    /// The canvas matches height (1920x1080 reference), so on phones (16:9 and wider) the 1920x1080 play area
    /// already fits and keeps scale 1. Tablets (4:3, 3:2, 16:10, or a large physical screen) have less width,
    /// so the play area is scaled down until it fits. HUD buttons stay anchored to the screen corners.
    /// Re-applies whenever the resolution changes (rotation, split screen, editor Game view).
    /// </summary>
    [ExecuteAlways]
    public class TabSwitcher : MonoBehaviour
    {
        public enum DeviceKind { Mobile, Tablet }
        public enum ForceMode { Auto, Mobile, Tablet }

        [Tooltip("Gameplay roots designed at the reference resolution. Scaled uniformly on tablets.")]
        [SerializeField] private RectTransform[] scaleTargets;
        [SerializeField] private RectTransform canvasRect;
        [SerializeField] private Vector2 designSize = new Vector2(1920f, 1080f);
        [Tooltip("Also resize the targets to fill the view (at least designSize), so children anchored to their edges " +
                 "hug the screen edges on wider screens.")]
        [SerializeField] private bool resizeTargets;

        [Header("Detection")]
        [Tooltip("Width/height below this is treated as a tablet (16:9 = 1.78, 16:10 = 1.6, 3:2 = 1.5, 4:3 = 1.33).")]
        [SerializeField] private float tabletAspectThreshold = 1.7f;
        [Tooltip("Screens with a diagonal at least this big (inches, when the device reports its DPI) are tablets.")]
        [SerializeField] private float tabletDiagonalInches = 7f;
        [SerializeField] private ForceMode forceMode = ForceMode.Auto;

        [Header("Tablet scaling")]
        [Tooltip("Extra margin on tablets so nothing touches the screen edge.")]
        [SerializeField, Range(0.8f, 1f)] private float tabletFitPadding = 0.97f;
        [SerializeField, Range(0.5f, 1f)] private float minScale = 0.7f;

        public static DeviceKind Current { get; private set; } = DeviceKind.Mobile;
        public static float CurrentScale { get; private set; } = 1f;
        public static event Action<DeviceKind> OnDeviceChanged;

        private Vector2Int lastScreen;
        private Vector2 lastCanvasSize;

        private void OnEnable()
        {
            Apply(true);
        }

        private void Update()
        {
            Vector2 canvasSize = canvasRect != null ? canvasRect.rect.size : Vector2.zero;
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height || canvasSize != lastCanvasSize)
            {
                Apply(false);
            }
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled) Apply(false);
        }

        public void Apply(bool force)
        {
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            lastCanvasSize = canvasRect != null ? canvasRect.rect.size : Vector2.zero;

            DeviceKind kind = Detect();

            // Available canvas units inside the safe area (the canvas matches height, so width varies with aspect).
            Vector2 available = lastCanvasSize.x > 0f ? lastCanvasSize : new Vector2(designSize.y * Aspect, designSize.y);
            if (Screen.width > 0 && Screen.height > 0)
            {
                Rect safe = Screen.safeArea;
                available.x *= safe.width / Screen.width;
                available.y *= safe.height / Screen.height;
            }
            float fit = Mathf.Min(available.x / designSize.x, available.y / designSize.y);

            // Phones keep scale 1 unless a notch eats into the play area; tablets always fit with a margin.
            float scale = kind == DeviceKind.Tablet
                ? Mathf.Clamp(fit * tabletFitPadding, minScale, 1f)
                : Mathf.Clamp(fit, minScale, 1f);

            // Left edge of the safe area in canvas units (the notch side on phones, 0 elsewhere).
            float safeLeft = Screen.width > 0 && lastCanvasSize.x > 0f ? Screen.safeArea.xMin / Screen.width * lastCanvasSize.x : 0f;

            if (scaleTargets != null)
            {
                foreach (RectTransform target in scaleTargets)
                {
                    if (target == null) continue;
                    target.localScale = new Vector3(scale, scale, 1f);
                    if (!resizeTargets) continue;
                    target.sizeDelta = new Vector2(Mathf.Max(designSize.x, available.x / scale), Mathf.Max(designSize.y, available.y / scale));
                    // Bottom-left anchored targets start at the safe area's left edge, so nothing hides under a notch.
                    if (target.anchorMin == Vector2.zero && target.anchorMax == Vector2.zero && target.pivot == Vector2.zero)
                        target.anchoredPosition = new Vector2(safeLeft, target.anchoredPosition.y);
                }
            }

            bool changed = kind != Current || !Mathf.Approximately(scale, CurrentScale);
            Current = kind;
            CurrentScale = scale;
            if ((changed || force) && Application.isPlaying)
            {
                Debug.Log($"[TabSwitcher] {Screen.width}x{Screen.height} aspect {Aspect:0.00} dpi {Screen.dpi:0} -> {kind}, play area scale {scale:0.00}");
                OnDeviceChanged?.Invoke(kind);
            }
        }

        private static float Aspect
        {
            get
            {
                float w = Mathf.Max(Screen.width, Screen.height);
                float h = Mathf.Max(1, Mathf.Min(Screen.width, Screen.height));
                return w / h;
            }
        }

        private DeviceKind Detect()
        {
            if (forceMode == ForceMode.Mobile) return DeviceKind.Mobile;
            if (forceMode == ForceMode.Tablet) return DeviceKind.Tablet;

            if (Aspect < tabletAspectThreshold) return DeviceKind.Tablet;
            // The editor reports the monitor's DPI, not the simulated device's, so only trust it on device.
            if (!Application.isEditor && Screen.dpi > 0f)
            {
                float inches = Mathf.Sqrt(Screen.width * Screen.width + Screen.height * Screen.height) / Screen.dpi;
                if (inches >= tabletDiagonalInches) return DeviceKind.Tablet;
            }
            return DeviceKind.Mobile;
        }
    }
}
