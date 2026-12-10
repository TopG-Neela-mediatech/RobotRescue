using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // The tray (Level 1) or looping conveyor (Levels 2-5). Items live in itemsLayer (masked),
    // move along x and wrap around, so missed objects come back on the next pass.
    public class ConveyorController : MonoBehaviour
    {
        [Header("Layers")]
        [SerializeField] private RectTransform itemsLayer;
        [SerializeField] private BeltItem itemTemplate;
        [Tooltip("y (in itemsLayer) where item bottoms rest.")]
        [SerializeField] private float itemBaseY = -10f;

        [Header("Visuals")]
        [SerializeField] private GameObject beltVisual;
        [SerializeField] private GameObject trayVisual;
        [SerializeField] private RectTransform[] chevrons;
        [SerializeField] private Image[] warningLights;
        [SerializeField] private RectTransform[] rollers;

        [Header("Colours")]
        [SerializeField] private Color lightIdle = new Color(0.45f, 0.45f, 0.45f, 1f);
        [SerializeField] private Color lightRunning = new Color(1f, 0.62f, 0.1f, 1f);
        [SerializeField] private Color lightWarning = new Color(1f, 0.75f, 0f, 1f);

        [Header("Timing")]
        [SerializeField] private float speedChangeDuration = 0.5f;
        [Tooltip("Objects fade out / in over this distance at the ends of the belt instead of being cut off.")]
        [SerializeField] private float edgeFade = 110f;

        private readonly List<BeltItem> items = new List<BeltItem>();
        private LevelData level;
        private float loopLength;
        private float direction = 1f;
        private float speedMultiplier;
        private bool running;
        private Coroutine reverseRoutine;
        private Tween speedTween;
        private const string WarningId = "BeltWarning";
        [Tooltip("Average seconds between metal glints.")]
        [SerializeField] private float shineInterval = 1.6f;
        private float shineTimer = 1f;

        public float Direction => direction;
        public float CurrentSpeed => running && level != null && level.BeltMode == BeltMode.Moving ? level.BeltSpeed * speedMultiplier * direction : 0f;
        public bool IsWarning { get; private set; }
        public RectTransform ItemsLayer => itemsLayer;
        public float ItemBaseY => itemBaseY;
        public IReadOnlyList<BeltItem> Items => items;

        private void Awake()
        {
            itemTemplate.gameObject.SetActive(false);
        }

        public void Setup(LevelData data, PartCatalog catalog)
        {
            ResetBelt();
            level = data;
            bool moving = data.BeltMode == BeltMode.Moving;
            beltVisual.SetActive(moving);
            trayVisual.SetActive(!moving);
            foreach (RectTransform c in chevrons) c.gameObject.SetActive(moving);
            foreach (Image l in warningLights) l.gameObject.SetActive(moving);

            float visibleWidth = itemsLayer.rect.width;
            int count = data.BeltItems.Length;
            if (moving)
            {
                loopLength = Mathf.Max(visibleWidth + 260f, count * data.ItemSpacing);
            }
            for (int i = 0; i < count; i++)
            {
                BeltItem item = Instantiate(itemTemplate, itemsLayer);
                item.gameObject.SetActive(true);
                item.Init(catalog.Get(data.BeltItems[i]));
                float x;
                if (moving)
                {
                    // Even gaps around the whole loop, starting at the left edge of the visible belt.
                    x = Wrap(-visibleWidth * 0.5f + 60f + i * (loopLength / count));
                }
                else
                {
                    float span = Mathf.Min(visibleWidth - 260f, (count - 1) * 300f);
                    x = count == 1 ? 0f : -span * 0.5f + i * span / (count - 1);
                }
                item.Rect.anchoredPosition = new Vector2(x, itemBaseY);
                items.Add(item);
                ApplyEdgeFade(item);
                // Parts pop onto the belt one after another at the start of the level.
                item.Rect.localScale = Vector3.zero;
                item.Rect.DOScale(1f, 0.4f).SetEase(Ease.OutBack).SetDelay(0.15f + i * 0.07f).SetLink(item.gameObject);
            }
            direction = 1f;
            ApplyDirectionVisuals();
            SetLights(lightIdle);
        }

        public void StartBelt()
        {
            if (level == null || level.BeltMode != BeltMode.Moving) return;
            running = true;
            SetSpeed(1f);
            SetLights(lightRunning);
            if (level.Reverses) reverseRoutine = StartCoroutine(ReverseRoutine());
        }

        public void StopBelt()
        {
            if (reverseRoutine != null) { StopCoroutine(reverseRoutine); reverseRoutine = null; }
            StopWarning();
            SetSpeed(0f);
            SetLights(lightIdle);
        }

        private void SetSpeed(float target)
        {
            speedTween?.Kill();
            speedTween = DOTween.To(() => speedMultiplier, v => speedMultiplier = v, target, speedChangeDuration).SetLink(gameObject);
        }

        private void Update()
        {
            UpdateShine();
            if (!running || level == null || level.BeltMode != BeltMode.Moving) return;
            float dx = CurrentSpeed * Time.deltaTime;
            if (Mathf.Approximately(dx, 0f)) return;
            foreach (BeltItem item in items)
            {
                Vector2 p = item.Rect.anchoredPosition;
                p.x = Wrap(p.x + dx);
                item.Rect.anchoredPosition = p;
                ApplyEdgeFade(item);
            }
            foreach (RectTransform r in rollers) r.Rotate(0f, 0f, -dx * 1.2f);
        }

        // Metal is shiny: now and then a visible steel part glints.
        private void UpdateShine()
        {
            if (level == null || items.Count == 0 || UiFx.Instance == null) return;
            shineTimer -= Time.deltaTime;
            if (shineTimer > 0f) return;
            shineTimer = Random.Range(shineInterval * 0.7f, shineInterval * 1.3f);
            int start = Random.Range(0, items.Count);
            for (int n = 0; n < items.Count; n++)
            {
                BeltItem item = items[(start + n) % items.Count];
                if (!item.IsMagnetic || !IsVisible(item, 120f) || item.Rect.localScale.x < 0.9f) continue;
                UiFx.Instance.Shine(item.Rect.TransformPoint(item.Rect.rect.center), Mathf.Min(item.Rect.rect.width, 160f));
                return;
            }
        }

        private float Wrap(float x)
        {
            if (loopLength <= 0f) return x;
            float half = loopLength * 0.5f;
            while (x > half) x -= loopLength;
            while (x < -half) x += loopLength;
            return x;
        }

        // Level 5: run, warn (amber light + flashing chevrons), slow, pause, reverse, speed up.
        private IEnumerator ReverseRoutine()
        {
            while (true)
            {
                yield return new WaitForSeconds(Mathf.Max(0.5f, level.RunDuration - level.WarningDuration));
                StartWarning();
                GameManager.Instance.SoundManager.PlaySFX(SoundManager.SfxType.Warning);
                GameManager.Instance.SoundManager.PlayReverseWarning();
                yield return new WaitForSeconds(level.WarningDuration);
                SetSpeed(0f);
                yield return new WaitForSeconds(speedChangeDuration + level.PauseDuration);
                direction = -direction;
                ApplyDirectionVisuals();
                StopWarning();
                SetSpeed(1f);
            }
        }

        public void StartWarning()
        {
            IsWarning = true;
            foreach (Image l in warningLights)
            {
                l.DOKill();
                l.color = lightWarning;
                l.DOFade(0.25f, 0.25f).SetLoops(-1, LoopType.Yoyo).SetId(WarningId).SetLink(l.gameObject);
            }
            foreach (RectTransform c in chevrons)
            {
                c.DOKill(true);
                c.DOScale(1.2f, 0.25f).SetLoops(-1, LoopType.Yoyo).SetId(WarningId).SetLink(c.gameObject);
            }
        }

        private void StopWarning()
        {
            IsWarning = false;
            DOTween.Kill(WarningId);
            foreach (RectTransform c in chevrons) c.localScale = Vector3.one;
            SetLights(running ? lightRunning : lightIdle);
        }

        private void ApplyDirectionVisuals()
        {
            foreach (RectTransform c in chevrons)
            {
                Vector3 s = c.localScale;
                c.localEulerAngles = new Vector3(0f, 0f, direction > 0f ? 0f : 180f);
                c.localScale = s;
            }
        }

        private void SetLights(Color colour)
        {
            foreach (Image l in warningLights)
            {
                l.DOKill();
                l.color = colour;
            }
        }

        // Highlight used by the level intro demo.
        public void PulseChevrons()
        {
            foreach (RectTransform c in chevrons)
            {
                c.DOKill(true);
                c.DOPunchScale(Vector3.one * 0.35f, 1.2f, 4, 0.5f).SetLink(c.gameObject);
            }
        }

        // Nearest object whose centre is within tolerance (canvas units) of the given world x.
        public BeltItem FindItemAt(float worldX, float tolerance)
        {
            float localX = itemsLayer.InverseTransformPoint(new Vector3(worldX, 0f, 0f)).x;
            BeltItem best = null;
            float bestDistance = tolerance;
            foreach (BeltItem item in items)
            {
                float d = Mathf.Abs(item.Rect.anchoredPosition.x - localX);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = item;
                }
            }
            return best;
        }

        private void ApplyEdgeFade(BeltItem item)
        {
            float half = itemsLayer.rect.width * 0.5f;
            float a = Mathf.Clamp01((half - Mathf.Abs(item.Rect.anchoredPosition.x)) / Mathf.Max(1f, edgeFade));
            Color c = item.Image.color;
            c.a = a;
            item.Image.color = c;
        }

        public void Detach(BeltItem item)
        {
            items.Remove(item);
            item.Rect.DOKill(true);
            Color c = item.Image.color; c.a = 1f; item.Image.color = c;
        }

        // An early repair part (or any dropped part) lands back on the belt below where it was released.
        public void ReturnItem(BeltItem item, float dropDuration)
        {
            Vector3 world = item.Rect.position;
            item.Rect.SetParent(itemsLayer, true);
            item.Rect.localScale = Vector3.one;
            item.Rect.localRotation = Quaternion.identity;
            float localX = item.Rect.anchoredPosition.x;
            item.Rect.DOAnchorPos(new Vector2(localX, itemBaseY), dropDuration)
                .SetEase(Ease.OutBounce)
                .SetLink(item.gameObject)
                .OnComplete(() =>
                {
                    if (!items.Contains(item)) items.Add(item);
                });
        }

        // Where an item will be (world x) after `seconds`, following the belt. Ignores reversals.
        public float PredictWorldX(BeltItem item, float seconds)
        {
            float localX = Wrap(item.Rect.anchoredPosition.x + CurrentSpeed * seconds);
            return itemsLayer.TransformPoint(new Vector3(localX, 0f, 0f)).x;
        }

        public bool IsVisible(BeltItem item, float margin = 80f)
        {
            float half = itemsLayer.rect.width * 0.5f - margin;
            return Mathf.Abs(item.Rect.anchoredPosition.x) <= half;
        }

        public BeltItem FindFirst(PartType type)
        {
            foreach (BeltItem item in items) if (item.Type == type) return item;
            return null;
        }

        public void ResetBelt()
        {
            running = false;
            if (reverseRoutine != null) { StopCoroutine(reverseRoutine); reverseRoutine = null; }
            speedTween?.Kill();
            speedMultiplier = 0f;
            StopWarning();
            foreach (BeltItem item in items)
            {
                if (item == null) continue;
                item.Rect.DOKill();
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
            items.Clear();
        }
    }
}
