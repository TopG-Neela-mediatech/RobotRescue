using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // One slot on the repair panel: silhouette until collected, then filled with a tick.
    public class RepairStepSlot : MonoBehaviour
    {
        public enum State { Waiting, Current, Done }

        [SerializeField] private Image background;
        [SerializeField] private Image icon;
        [SerializeField] private Image tick;
        [SerializeField] private GameObject numberBadge;
        [SerializeField] private TextMeshProUGUI numberText;

        [SerializeField] private Color waitingColour = new Color(0.86f, 0.9f, 0.96f, 1f);
        [SerializeField] private Color currentColour = new Color(1f, 0.9f, 0.35f, 1f);
        [SerializeField] private Color doneColour = new Color(0.72f, 0.93f, 0.74f, 1f);
        [SerializeField] private Color silhouetteColour = new Color(0.1f, 0.14f, 0.24f, 0.55f);
        [SerializeField] private Color inactiveSilhouetteColour = new Color(0.1f, 0.14f, 0.24f, 0.25f);

        public PartType Part { get; private set; }
        public State CurrentState { get; private set; }
        public RectTransform IconRect => icon.rectTransform;
        private const string PulseId = "SlotPulse";
        private bool ordered;
        private Vector2 iconBox;

        public void Init(PartInfo info, int number, bool showNumber)
        {
            Part = info.type;
            ordered = showNumber;
            icon.sprite = info.sprite;
            icon.preserveAspect = true;
            // Size the icon rect to the part's own aspect inside the slot's icon box.
            if (iconBox == Vector2.zero) iconBox = icon.rectTransform.sizeDelta;
            float aspect = info.sprite.rect.width / info.sprite.rect.height;
            icon.rectTransform.sizeDelta = iconBox.x / iconBox.y > aspect
                ? new Vector2(iconBox.y * aspect, iconBox.y)
                : new Vector2(iconBox.x, iconBox.x / aspect);
            numberBadge.SetActive(showNumber);
            numberText.text = number.ToString();
            gameObject.name = "Slot_" + number + "_" + info.type;
            SetState(State.Waiting);
        }

        public void SetState(State state)
        {
            CurrentState = state;
            transform.DOKill(true);
            DOTween.Kill(PulseId + GetInstanceID());
            transform.localScale = Vector3.one;
            tick.gameObject.SetActive(state == State.Done);
            switch (state)
            {
                case State.Waiting:
                    background.color = waitingColour;
                    // In repair-order levels later steps stay visibly inactive.
                    icon.color = ordered ? inactiveSilhouetteColour : silhouetteColour;
                    break;
                case State.Current:
                    background.color = currentColour;
                    icon.color = silhouetteColour;
                    transform.DOScale(1.1f, 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                        .SetId(PulseId + GetInstanceID()).SetLink(gameObject);
                    break;
                case State.Done:
                    background.color = doneColour;
                    icon.color = Color.white;
                    tick.rectTransform.localScale = Vector3.zero;
                    tick.rectTransform.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetLink(gameObject);
                    transform.DOPunchScale(Vector3.one * 0.2f, 0.4f, 6, 0.6f).SetLink(gameObject);
                    break;
            }
        }

        // "The current target pulses": a strong attention punch on top of the idle pulse.
        public void Attention()
        {
            icon.rectTransform.DOKill(true);
            icon.rectTransform.DOPunchScale(Vector3.one * 0.35f, 0.6f, 5, 0.5f).SetLink(gameObject);
        }
    }
}
