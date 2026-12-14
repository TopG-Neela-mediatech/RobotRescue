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
        [Tooltip("Crane reach (conveyor x): the static tray spreads its parts inside it.")]
        [SerializeField] private Vector2 trayRange = new Vector2(-340f, 340f);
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
        [Tooltip("Slats on the belt surface. They slide with the parts (same distance each frame), in step with the rollers.")]
        [SerializeField] private RectTransform[] slats;
        [SerializeField] private float slatSpacing = 106f;
        [Tooltip("Half the belt surface width: slats lean outwards towards the ends, like the perspective of the art.")]
        [SerializeField] private float slatHalfSpan = 508f;
        [SerializeField] private float slatLean = 24f;
        [SerializeField] private float slatY = 14f;
        private float slatOffset;

        [Header("Colours")]
        [SerializeField] private Color lightIdle = new Color(0.45f, 0.45f, 0.45f, 1f);
        [SerializeField] private Color lightRunning = new Color(1f, 0.62f, 0.1f, 1f);
        [SerializeField] private Color lightWarning = new Color(1f, 0.75f, 0f, 1f);

        [Header("Timing")]
        [SerializeField] private float speedChangeDuration = 0.5f;
        [Tooltip("Objects fade out / in over this distance at the ends of the belt instead of being cut off.")]
        [SerializeField] private float edgeFade = 110f;

        private readonly List<BeltItem> items = new List<BeltItem>();
        // Where each lifted part belongs on the belt (itemsLayer x), kept moving with the belt until it is fitted or returned.
        private readonly Dictionary<BeltItem, float> slots = new Dictionary<BeltItem, float>();
        private readonly List<BeltItem> slotKeys = new List<BeltItem>();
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
            MoveSlats(0f);
            bool moving = data.BeltMode == BeltMode.Moving;
            // The conveyor belt is shown on every level (Level 1's belt just stands still); no tray.
            beltVisual.SetActive(true);
            if (trayVisual != null) trayVisual.SetActive(false);
            foreach (RectTransform c in chevrons) c.gameObject.SetActive(true);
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
                    // Centred in the magnet's reach so every tray part sits under a full drop marker.
                    float mid = (trayRange.x + trayRange.y) * 0.5f;
                    float span = Mathf.Min(trayRange.y - trayRange.x, (count - 1) * 300f);
                    x = count == 1 ? mid : mid - span * 0.5f + i * span / (count - 1);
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
            // Lifted parts keep their gap on the belt: the empty slot rides along with the others.
            if (slots.Count > 0)
            {
                slotKeys.Clear();
                slotKeys.AddRange(slots.Keys);
                foreach (BeltItem key in slotKeys) slots[key] = Wrap(slots[key] + dx);
            }
            foreach (RectTransform r in rollers) r.Rotate(0f, 0f, -dx * 1.2f);
            MoveSlats(dx);
        }

        // Slide the slats by the same distance as the parts and wrap them round, so the belt surface visibly runs.
        private void MoveSlats(float dx)
        {
            if (slats == null || slats.Length == 0) return;
            float loop = slats.Length * slatSpacing;
            slatOffset = Mathf.Repeat(slatOffset + dx, loop);
            for (int i = 0; i < slats.Length; i++)
            {
                float x = Mathf.Repeat(i * slatSpacing + slatOffset + loop * 0.5f, loop) - loop * 0.5f;
                slats[i].anchoredPosition = new Vector2(x, slatY);
                slats[i].localRotation = Quaternion.Euler(0f, 0f, slatLean * Mathf.Clamp(x / slatHalfSpan, -1.2f, 1.2f));
            }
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
            slots[item] = item.Rect.anchoredPosition.x; // its place on the belt is kept free while it is lifted
            item.Rect.DOKill(true);
            Color c = item.Image.color; c.a = 1f; item.Image.color = c;
        }

        // A part picked too early hops back into its own place on the belt (which kept moving with the belt while it was
        // lifted), so it never lands on top of another part.
        public void ReturnItem(BeltItem item, float dropDuration)
        {
            item.Rect.DOKill();
            // Hop in the unmasked conveyor layer (ItemsLayer clips anything above the belt), positioned in ItemsLayer
            // coordinates, then drop into ItemsLayer on landing.
            item.Rect.SetParent(itemsLayer.parent, true);
            item.Rect.SetSiblingIndex(itemsLayer.GetSiblingIndex() + 1);
            item.Rect.localScale = Vector3.one;
            item.Rect.localRotation = Quaternion.identity;
            Vector2 start = itemsLayer.InverseTransformPoint(item.Rect.position);
            if (!slots.ContainsKey(item)) slots[item] = start.x;
            float hop = Mathf.Max(40f, (start.y - itemBaseY) * 0.25f);
            float t = 0f;
            DOTween.To(() => t, v =>
                {
                    t = v;
                    if (item == null) return;
                    // Follow the moving slot: shortest way round the loop from where the part was let go.
                    float target = slots.TryGetValue(item, out float sx) ? sx : start.x;
                    float x = start.x + Wrap(target - start.x) * Ease01(v);
                    float y = Mathf.Lerp(start.y, itemBaseY, v * v) + Mathf.Sin(v * Mathf.PI) * hop;
                    item.Rect.position = itemsLayer.TransformPoint(new Vector3(Wrap(x), y, 0f));
                    ApplyEdgeFade(item);
                }, 1f, dropDuration)
                .SetEase(Ease.Linear)
                .SetTarget(item.Rect)
                .SetLink(item.gameObject)
                .OnComplete(() =>
                {
                    float x = slots.TryGetValue(item, out float sx) ? sx : start.x;
                    slots.Remove(item);
                    item.Rect.SetParent(itemsLayer, false);
                    item.Rect.localScale = Vector3.one;
                    item.Rect.anchoredPosition = new Vector2(x, itemBaseY);
                    item.Rect.DOPunchScale(new Vector3(0.12f, -0.12f, 0f), 0.25f, 6, 0.5f).SetLink(item.gameObject);
                    ApplyEdgeFade(item);
                    if (!items.Contains(item)) items.Add(item);
                });
        }

        private static float Ease01(float v) => v * v * (3f - 2f * v);

        // A lifted part that went to the truck or the spare tray frees its place on the belt.
        public void Forget(BeltItem item) => slots.Remove(item);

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
            // A part still hopping back to the belt is not in `items` yet.
            foreach (BeltItem item in slots.Keys)
            {
                if (item == null || item.Rect.parent != itemsLayer.parent) continue;
                item.Rect.DOKill();
                Destroy(item.gameObject);
            }
            slots.Clear();
        }
    }
}
