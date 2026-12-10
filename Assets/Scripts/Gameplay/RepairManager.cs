using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // Repair panel + vehicle + spare tray. Decides what happens to a steel part the magnet lifted:
    // fit it into the vehicle, send it back to the belt (too early), or drop it in the spare tray.
    public class RepairManager : MonoBehaviour
    {
        public enum Outcome { Fit, TooEarly, Spare }

        [Header("Repair panel")]
        [SerializeField] private RectTransform stepsParent;
        [SerializeField] private RepairStepSlot slotTemplate;

        [Header("Vehicle")]
        [SerializeField] private VehicleRig vehicle;

        [Header("Spare tray")]
        [Tooltip("Hidden until a magnetic part that is not needed (e.g. the washer) is dropped in.")]
        [SerializeField] private GameObject spareTrayRoot;
        [Tooltip("Has a HorizontalLayoutGroup so spares sit centred in the tray.")]
        [SerializeField] private RectTransform spareTrayContent;
        [SerializeField] private float spareScale = 0.5f;

        [Header("Flight")]
        [SerializeField] private RectTransform flyLayer;
        [SerializeField] private float flyDuration = 0.8f;
        [SerializeField] private float flyJump = 160f;

        private readonly List<RepairStepSlot> slots = new List<RepairStepSlot>();
        private readonly List<GameObject> spares = new List<GameObject>();
        private LevelData level;
        private int fittedCount;

        public event Action OnAllRepaired;
        public bool IsComplete => level != null && fittedCount >= slots.Count;
        public bool RequireOrder => level != null && level.RequireOrder;
        public VehicleRig Vehicle => vehicle;

        // The part the child should look for now (ordered levels), or the first missing one.
        public PartType CurrentTarget
        {
            get
            {
                foreach (RepairStepSlot s in slots) if (s.CurrentState != RepairStepSlot.State.Done) return s.Part;
                return PartType.None;
            }
        }

        public List<PartType> MissingParts
        {
            get
            {
                List<PartType> list = new List<PartType>();
                foreach (RepairStepSlot s in slots) if (s.CurrentState != RepairStepSlot.State.Done) list.Add(s.Part);
                return list;
            }
        }

        private void Awake()
        {
            slotTemplate.gameObject.SetActive(false);
        }

        public void Setup(LevelData data, PartCatalog catalog)
        {
            ClearAll();
            level = data;
            fittedCount = 0;
            for (int i = 0; i < data.RequiredParts.Length; i++)
            {
                RepairStepSlot slot = Instantiate(slotTemplate, stepsParent);
                slot.gameObject.SetActive(true);
                slot.Init(catalog.Get(data.RequiredParts[i]), i + 1, data.RequireOrder);
                slots.Add(slot);
            }
            RefreshSlotStates();
            vehicle.ResetRig();
            vehicle.ShowSilhouettes(data, catalog);

            // The spare tray only appears when a spare part (e.g. the washer) is actually dropped in.
            if (spareTrayRoot != null) spareTrayRoot.SetActive(false);
        }

        private void RefreshSlotStates()
        {
            bool currentAssigned = false;
            foreach (RepairStepSlot s in slots)
            {
                if (s.CurrentState == RepairStepSlot.State.Done) continue;
                if (!level.RequireOrder)
                {
                    s.SetState(RepairStepSlot.State.Waiting);
                }
                else if (!currentAssigned)
                {
                    s.SetState(RepairStepSlot.State.Current);
                    currentAssigned = true;
                }
                else
                {
                    s.SetState(RepairStepSlot.State.Waiting);
                }
            }
        }

        public Outcome Evaluate(PartType part)
        {
            RepairStepSlot slot = FindOpenSlot(part);
            if (slot == null) return Outcome.Spare;
            if (level.RequireOrder && part != CurrentTarget) return Outcome.TooEarly;
            return Outcome.Fit;
        }

        private RepairStepSlot FindOpenSlot(PartType part)
        {
            foreach (RepairStepSlot s in slots)
                if (s.Part == part && s.CurrentState != RepairStepSlot.State.Done) return s;
            return null;
        }

        // A useful part: its repair-panel step ticks, it flies onto its cut-out on the truck and the truck reacts.
        public IEnumerator FitPart(BeltItem item)
        {
            RepairStepSlot slot = FindOpenSlot(item.Type);
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Correct);
            slot.SetState(RepairStepSlot.State.Done);
            UiFx.Instance?.Tick(slot.transform.position);

            // Throw the part onto its grey cut-out on the truck; it lands exactly over it and replaces it.
            RectTransform fitPoint = vehicle.FitPointFor(item.Type);
            UiFx.Instance?.Follow(item.Rect, flyDuration, UiFx.Sun, new Color(1f, 0.6f, 0.2f, 0f));
            yield return FlyTo(item.Rect, fitPoint, fitPoint.rect.size, 1f);

            item.Rect.SetParent(fitPoint, true);
            item.Rect.anchoredPosition = Vector2.zero;
            item.Rect.localRotation = Quaternion.identity;
            vehicle.ClearSilhouette(item.Type);
            UiFx.Instance?.Fit(fitPoint.TransformPoint(fitPoint.rect.center), Mathf.Max(fitPoint.rect.width, fitPoint.rect.height));
            item.Rect.DOPunchScale(Vector3.one * 0.25f, 0.35f, 6, 0.6f).SetLink(item.gameObject);
            GameManager.Instance.Robot?.PlayDance(1.4f);
            sound.PlaySFX(SoundManager.SfxType.Repair);
            float voice = sound.PlayFitted(item.Type);
            yield return vehicle.PlayMechanism(item.Type);

            fittedCount++;
            RefreshSlotStates();
            if (IsComplete)
            {
                // Let the "it fits" line finish before the rescue starts.
                if (voice > 0f) yield return new WaitForSeconds(Mathf.Max(0f, voice - 1.2f));
                OnAllRepaired?.Invoke();
            }
        }

        // A spare steel part: magnetic, but not needed. It goes to the spare tray.
        public IEnumerator SendToSpare(BeltItem item)
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Spare);
            sound.PlaySpare();
            if (spareTrayRoot != null && !spareTrayRoot.activeSelf)
            {
                spareTrayRoot.SetActive(true);
                Transform tray = spareTrayRoot.transform;
                tray.DOKill(true);
                tray.localScale = Vector3.zero;
                tray.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetLink(spareTrayRoot);
            }
            int index = spares.Count;
            Vector2 slotSize = item.Rect.rect.size * spareScale;
            RectTransform target = new GameObject("SpareSlot_" + index, typeof(RectTransform)).GetComponent<RectTransform>();
            target.SetParent(spareTrayContent, false);
            target.sizeDelta = slotSize;
            spares.Add(target.gameObject);
            LayoutRebuilder.ForceRebuildLayoutImmediate(spareTrayContent);
            UiFx.Instance?.Follow(item.Rect, flyDuration, UiFx.Sky, new Color(0.45f, 0.85f, 1f, 0f), 34f);
            yield return FlyTo(item.Rect, target, slotSize, 1f);
            item.Rect.SetParent(target, true);
            UiFx.Instance?.Spare(target.position);
            item.Rect.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6, 0.6f).SetLink(item.gameObject);
        }

        // Too early in Levels 3-5: the current target pulses and the guide repeats its name.
        public void PlayTooEarly()
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Wrong);
            sound.PlayNotYet(CurrentTarget);
            PulseCurrentSlot();
        }

        public void PulseCurrentSlot()
        {
            foreach (RepairStepSlot s in slots)
            {
                if (s.CurrentState == RepairStepSlot.State.Done) continue;
                s.Attention();
                if (level.RequireOrder) return;
            }
        }

        private IEnumerator FlyTo(RectTransform item, RectTransform target, Vector2 size, float scale)
        {
            item.DOKill();
            item.SetParent(flyLayer, true);
            // Re-pivot to the centre without the part jumping on screen.
            Vector2 newPivot = new Vector2(0.5f, 0.5f);
            Vector2 shift = Vector2.Scale(newPivot - item.pivot, Vector2.Scale(item.rect.size, item.localScale));
            item.pivot = newPivot;
            item.localPosition += (Vector3)shift;
            Sequence seq = DOTween.Sequence().SetLink(item.gameObject);
            seq.Append(item.DOJump(target.position, flyJump * flyLayer.lossyScale.y, 1, flyDuration).SetEase(Ease.InOutSine));
            seq.Join(item.DOSizeDelta(size, flyDuration).SetEase(Ease.InOutSine));
            seq.Join(item.DOScale(scale, flyDuration));
            seq.Join(item.DOLocalRotate(new Vector3(0f, 0f, 360f), flyDuration, RotateMode.FastBeyond360));
            yield return seq.WaitForCompletion();
            item.anchorMin = item.anchorMax = new Vector2(0.5f, 0.5f);
        }

        private void ClearAll()
        {
            foreach (RepairStepSlot s in slots) if (s != null) Destroy(s.gameObject);
            slots.Clear();
            foreach (GameObject g in spares) if (g != null) Destroy(g);
            spares.Clear();
        }
    }
}
