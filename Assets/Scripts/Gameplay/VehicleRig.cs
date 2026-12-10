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

        private const string SilhouetteName = "Silhouette";
        private readonly Dictionary<PartType, RectTransform> slots = new Dictionary<PartType, RectTransform>();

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
                foreach (PartInfo p in rows[r]) aspectSum += Aspect(p);
                heights[r] = Mathf.Min(rowMax, (area.x * fill - slotGap * (rows[r].Count - 1)) / aspectSum);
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
            // Cut-outs pop in one by one, then softly breathe: "fill me".
            rt.localScale = Vector3.zero;
            rt.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetDelay(0.3f + (slotArea.childCount - 1) * 0.1f).SetLink(go);
            img.DOFade(0.6f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(0.8f).SetLink(go);
            return slot;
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
            Transform s = slot != null ? slot.Find(SilhouetteName) : null;
            if (s == null) return;
            s.SetParent(null, false);
            Destroy(s.gameObject);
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
