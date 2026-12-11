using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // The rescue truck. At the start of a level a grey cut-out of every part it needs is laid out, centred, on the
    // cargo panel. A fitted part flies into its own cut-out and replaces it; the truck bounces and its wheels turn.
    public class VehicleRig : MonoBehaviour
    {
        [SerializeField] private RectTransform body;
        [SerializeField] private RectTransform[] wheels;
        [SerializeField] private RectTransform robotSeat;

        [Header("Part cut-outs")]
        [Tooltip("Rect over the cargo panel; the cut-outs are laid out centred inside it.")]
        [SerializeField] private RectTransform slotArea;
        [SerializeField] private float slotGap = 14f;
        [Tooltip("Largest share of the slot area a single row of cut-outs may take (keeps a margin round them).")]
        [SerializeField] private float fill = 0.86f;
        [Tooltip("Parts wider than this (width / height) get a row of their own when there are three or more parts.")]
        [SerializeField] private float wideAspect = 1.8f;
        [Tooltip("A row of only wide parts (the axle) may take at most this share of the slot area's width.")]
        [SerializeField] private float wideFill = 0.6f;

        [Header("Next part (ordered levels)")]
        [Tooltip("Rounded card (9-sliced) drawn behind the cut-out of the part to pick next, like the old repair list.")]
        [SerializeField] private Sprite cardSprite;
        [SerializeField] private Color cardColor = new Color(0.62f, 0.93f, 0.6f, 1f);
        [SerializeField] private Vector2 cardPadding = new Vector2(34f, 26f);
        [Tooltip("Corner size of the sliced card (higher = smaller corners).")]
        [SerializeField] private float cardCornerScale = 4f;
        [Tooltip("Alpha of cut-outs that have to wait their turn.")]
        [SerializeField] private float waitingAlpha = 0.35f;

        private const string SilhouetteName = "Silhouette", GlowName = "NextCard";
        private readonly Dictionary<PartType, RectTransform> slots = new Dictionary<PartType, RectTransform>();
        private PartType highlighted = PartType.None;

        public RectTransform Body => body;
        public RectTransform RobotSeat => robotSeat;

        public void ResetRig()
        {
            DOTween.Kill(this);
            foreach (RectTransform w in wheels) { w.DOKill(); w.localRotation = Quaternion.identity; }
            body.DOKill(true);
            body.anchoredPosition = Vector2.zero;
            body.localScale = Vector3.one;
            slots.Clear();
            highlighted = PartType.None;
            // Unparent first: Destroy is deferred and the new cut-outs are added in the same frame.
            for (int i = slotArea.childCount - 1; i >= 0; i--) { Transform c = slotArea.GetChild(i); c.SetParent(null, false); Destroy(c.gameObject); }
        }

        // Lays out one grey cut-out per needed part. One row when it fits; with three or more parts the wide ones
        // (the axle) take the top row and the rest sit centred underneath.
        public void ShowSilhouettes(LevelData data, PartCatalog catalog)
        {
            var parts = new List<PartInfo>();
            foreach (PartType p in data.RequiredParts)
            {
                PartInfo info = catalog.Get(p);
                if (info != null && !slots.ContainsKey(p) && !parts.Contains(info)) parts.Add(info);
            }
            if (parts.Count == 0) return;

            var rows = new List<List<PartInfo>>();
            var wide = parts.FindAll(p => Aspect(p) > wideAspect);
            if (parts.Count >= 3 && wide.Count > 0 && wide.Count < parts.Count)
            {
                rows.Add(wide);
                rows.Add(parts.FindAll(p => Aspect(p) <= wideAspect));
            }
            else rows.Add(parts);

            Vector2 area = slotArea.rect.size;
            float rowMax = (area.y * fill - slotGap * (rows.Count - 1)) / rows.Count;
            var heights = new float[rows.Count];
            float total = slotGap * (rows.Count - 1);
            for (int r = 0; r < rows.Count; r++)
            {
                float aspectSum = 0f;
                bool allWide = true;
                foreach (PartInfo p in rows[r]) { aspectSum += Aspect(p); allWide &= Aspect(p) > wideAspect; }
                float widthLimit = area.x * (allWide ? wideFill : fill);
                heights[r] = Mathf.Min(rowMax, (widthLimit - slotGap * (rows[r].Count - 1)) / aspectSum);
                total += heights[r];
            }

            float y = total * 0.5f;
            for (int r = 0; r < rows.Count; r++)
            {
                float h = heights[r];
                float rowWidth = slotGap * (rows[r].Count - 1);
                foreach (PartInfo p in rows[r]) rowWidth += h * Aspect(p);
                float x = -rowWidth * 0.5f;
                foreach (PartInfo p in rows[r])
                {
                    float w = h * Aspect(p);
                    slots[p.type] = MakeSlot(p, new Vector2(x + w * 0.5f, y - h * 0.5f), new Vector2(w, h));
                    x += w + slotGap;
                }
                y -= h + slotGap;
            }
        }

        private RectTransform MakeSlot(PartInfo info, Vector2 pos, Vector2 size)
        {
            var slot = new GameObject("Slot_" + info.type, typeof(RectTransform)).GetComponent<RectTransform>();
            slot.SetParent(slotArea, false);
            slot.anchoredPosition = pos;
            slot.sizeDelta = size;

            var go = new GameObject(SilhouetteName, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(slot, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = info.cutout != null ? info.cutout : info.sprite;
            img.color = info.cutout != null ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f);
            img.preserveAspect = true;
            img.raycastTarget = false;
            // Cut-outs pop in one by one; HighlightNext then sets how each one breathes.
            rt.localScale = Vector3.zero;
            rt.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetDelay(0.3f + (slotArea.childCount - 1) * 0.1f).SetLink(go);

            // Green card behind the cut-out, shown only while this is the part to pick next.
            if (cardSprite != null)
            {
                var cardGo = new GameObject(GlowName, typeof(RectTransform), typeof(Image));
                var g = (RectTransform)cardGo.transform;
                g.SetParent(slot, false);
                g.SetAsFirstSibling();
                g.sizeDelta = size + cardPadding;
                var gi = cardGo.GetComponent<Image>();
                gi.sprite = cardSprite;
                gi.type = Image.Type.Sliced;
                gi.pixelsPerUnitMultiplier = cardCornerScale;
                gi.color = new Color(cardColor.r, cardColor.g, cardColor.b, 0f);
                gi.raycastTarget = false;
                cardGo.SetActive(false);
            }
            return slot;
        }

        // Ordered levels: the next part's cut-out sits on a green card, gently grows and shrinks and stays bright;
        // the later ones wait dimmed.
        // PartType.None (any order) = every cut-out softly breathes "fill me".
        public void HighlightNext(PartType next)
        {
            highlighted = next;
            foreach (KeyValuePair<PartType, RectTransform> pair in slots)
            {
                RectTransform slot = pair.Value;
                Transform sil = slot.Find(SilhouetteName);
                Transform glow = slot.Find(GlowName);
                bool isNext = next != PartType.None && pair.Key == next;
                if (sil != null)
                {
                    var img = sil.GetComponent<Image>();
                    DOTween.Kill(img);
                    if (next == PartType.None)
                    {
                        img.DOFade(1f, 0.25f).SetLink(img.gameObject).OnComplete(() =>
                            img.DOFade(0.6f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(img.gameObject));
                    }
                    else img.DOFade(isNext ? 1f : waitingAlpha, 0.3f).SetLink(img.gameObject);
                }
                slot.DOKill();
                if (isNext)
                {
                    slot.localScale = Vector3.one;
                    slot.DOScale(1.08f, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(0.5f).SetLink(slot.gameObject);
                }
                else slot.DOScale(1f, 0.25f).SetLink(slot.gameObject);
                if (glow != null)
                {
                    var gi = glow.GetComponent<Image>();
                    DOTween.Kill(gi);
                    if (isNext)
                    {
                        glow.gameObject.SetActive(true);
                        gi.DOFade(cardColor.a, 0.3f).SetLink(glow.gameObject);
                    }
                    else gi.DOFade(0f, 0.2f).SetLink(glow.gameObject).OnComplete(() => glow.gameObject.SetActive(false));
                }
            }
        }

        // "This one!": a quick hop of a cut-out (intro, idle reminder, a part picked too early).
        public void Attention(PartType part)
        {
            if (!slots.TryGetValue(part, out RectTransform slot)) return;
            Transform sil = slot.Find(SilhouetteName);
            if (sil == null) return;
            sil.DOKill(true);
            sil.localScale = Vector3.one;
            sil.DOPunchScale(Vector3.one * 0.3f, 0.6f, 6, 0.5f).SetLink(sil.gameObject);
            if (part == highlighted || highlighted == PartType.None)
                UiFx.Instance?.Shine(slot.TransformPoint(slot.rect.center), Mathf.Max(slot.rect.width, slot.rect.height));
        }

        private static float Aspect(PartInfo p)
        {
            Sprite s = p.cutout != null ? p.cutout : p.sprite;
            return s != null ? s.rect.width / s.rect.height : 1f;
        }

        public RectTransform FitPointFor(PartType part) => slots.TryGetValue(part, out RectTransform slot) ? slot : slotArea;

        // The part has landed on its cut-out: the grey shape gives way to the real part.
        public void ClearSilhouette(PartType part)
        {
            RectTransform slot = FitPointFor(part);
            if (slot == null) return;
            slot.DOKill();
            slot.localScale = Vector3.one;
            foreach (string n in new[] { SilhouetteName, GlowName })
            {
                Transform s = slot.Find(n);
                if (s == null) continue;
                s.SetParent(null, false);
                Destroy(s.gameObject);
            }
        }

        public IEnumerator PlayMechanism(PartType part)
        {
            body.DOKill(true);
            body.DOPunchScale(new Vector3(0.05f, -0.06f, 0f), 0.4f, 6, 0.6f).SetLink(gameObject);
            yield return SpinWheels(part == PartType.Axle ? 2 : 1, part == PartType.Axle ? 1.1f : 0.6f);
        }

        public YieldInstruction SpinWheels(int turns, float duration)
        {
            Tween last = null;
            foreach (RectTransform w in wheels)
            {
                w.DOKill();
                last = w.DOLocalRotate(new Vector3(0f, 0f, -360f * turns), duration, RotateMode.FastBeyond360)
                    .SetRelative(true).SetEase(Ease.InOutSine).SetLink(gameObject);
            }
            return last?.WaitForCompletion();
        }

        // The robot lands on the roof: the truck squashes a little under it.
        public void PlayLanding()
        {
            body.DOKill(true);
            body.DOPunchScale(new Vector3(0.06f, -0.08f, 0f), 0.45f, 5, 0.5f).SetLink(gameObject);
        }
    }
}
