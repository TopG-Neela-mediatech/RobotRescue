using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    /// <summary>
    /// UI particle effects for the workshop, made the same way as Melt the Ice: pooled UI images on a stretched layer
    /// in the PlayArea (no ParticleSystem), so they look identical on every device and scale with the play area.
    /// All positions are world positions (RectTransform.position).
    ///  - Sparks / twinkles / puffs / stars: one shared pool with gravity, drag, spin, scale and colour over life.
    ///  - Ring + flash pops for impacts.
    ///  - Trails that follow a flying RectTransform.
    ///  - Melt-style confetti cannons for the level win.
    ///  - Tap ripples wherever the child touches, and a few slow ambient motes.
    /// </summary>
    public class UiFx : MonoBehaviour
    {
        public static UiFx Instance { get; private set; }

        [Header("Layers")]
        [Tooltip("Stretched over the PlayArea, drawn above the workshop.")]
        [SerializeField] private RectTransform layer;
        [Tooltip("Stretched layer behind the workshop for the slow ambient motes.")]
        [SerializeField] private RectTransform ambientLayer;

        [Header("Sprites (white, tinted at runtime)")]
        [SerializeField] private Sprite glow;
        [SerializeField] private Sprite ring;
        [SerializeField] private Sprite star;
        [SerializeField] private Sprite twinkle;
        [SerializeField] private Sprite puff;
        [Tooltip("Cartoon lightning bolt (already coloured, drawn untinted) for the magnet grab.")]
        [SerializeField] private Sprite bolt;
        [Tooltip("Confetti shapes; an empty entry draws a plain rectangle.")]
        [SerializeField] private Sprite[] confettiShapes;

        [Header("Pools")]
        [SerializeField] private int particleCount = 160;
        [SerializeField] private int popCount = 20;
        [SerializeField] private int confettiCount = 110;

        [Header("Ambient")]
        [SerializeField] private int moteCount = 10;
        [SerializeField] private float moteAlpha = 0.22f;

        [Header("Tap ripple")]
        [SerializeField] private bool tapRipples = true;

        public static readonly Color Gold = new Color(1f, 0.82f, 0.2f, 1f);
        public static readonly Color Sun = new Color(1f, 0.95f, 0.55f, 1f);
        public static readonly Color Sky = new Color(0.45f, 0.85f, 1f, 1f);
        public static readonly Color Pink = new Color(1f, 0.45f, 0.6f, 1f);
        public static readonly Color Mint = new Color(0.45f, 0.95f, 0.6f, 1f);
        public static readonly Color Dust = new Color(0.86f, 0.88f, 0.94f, 1f);
        public static readonly Color Ember = new Color(1f, 0.6f, 0.2f, 1f);
        private static readonly Color[] Party =
        {
            new Color32(0xFF, 0x5A, 0x5F, 255), new Color32(0xFF, 0xC1, 0x07, 255), new Color32(0x4C, 0xD9, 0x64, 255),
            new Color32(0x00, 0x84, 0xF0, 255), new Color32(0xB2, 0x6B, 0xFF, 255), new Color32(0xFF, 0x8A, 0x1F, 255),
        };

        private struct P
        {
            public Image img;
            public Vector2 vel;
            public float age, life, gravity, drag, spin, scale0, scale1, alpha;
            public Color c0, c1;
            public bool alive;
        }

        private class Piece { public Image image; public Vector2 velocity; public float spin, flutter, phase, age, life; public bool alive; }

        private class Trail { public RectTransform target; public float until, timer, interval, size; public Color c0, c1; public bool alive; }

        private class Mote { public Image img; public float speed, sway, phase; }

        private P[] parts;
        private int next;
        private Image[] pops;
        private int nextPop;
        private Piece[] confetti;
        private int confettiAlive;
        private readonly Trail[] trails = new Trail[6];
        private Mote[] motes;

        #region Setup
        private void Awake()
        {
            Instance = this;
            parts = new P[particleCount];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].img = NewImage("Fx", layer, glow);
                parts[i].img.gameObject.SetActive(false);
            }
            pops = new Image[popCount];
            for (int i = 0; i < pops.Length; i++)
            {
                pops[i] = NewImage("Pop", layer, ring);
                pops[i].gameObject.SetActive(false);
            }
            confetti = new Piece[confettiCount];
            for (int i = 0; i < confetti.Length; i++)
            {
                Image img = NewImage("Confetti", layer, null);
                img.gameObject.SetActive(false);
                confetti[i] = new Piece { image = img };
            }
            for (int i = 0; i < trails.Length; i++) trails[i] = new Trail();
            BuildMotes();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (pops != null) foreach (Image p in pops) if (p != null) { p.rectTransform.DOKill(); p.DOKill(); }
        }

        private static Image NewImage(string name, RectTransform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        private void BuildMotes()
        {
            if (ambientLayer == null || glow == null || moteCount <= 0) return;
            motes = new Mote[moteCount];
            Rect r = ambientLayer.rect;
            for (int i = 0; i < moteCount; i++)
            {
                Image img = NewImage("Mote", ambientLayer, glow);
                float s = Random.Range(14f, 34f);
                img.rectTransform.sizeDelta = new Vector2(s, s);
                img.rectTransform.anchoredPosition = new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));
                img.color = new Color(1f, 1f, 1f, moteAlpha * Random.Range(0.5f, 1f));
                motes[i] = new Mote { img = img, speed = Random.Range(12f, 30f), sway = Random.Range(10f, 26f), phase = Random.Range(0f, 10f) };
            }
        }

        public void Clear()
        {
            for (int i = 0; i < parts.Length; i++) { parts[i].alive = false; parts[i].img.gameObject.SetActive(false); }
            foreach (Image p in pops) { p.rectTransform.DOKill(); p.DOKill(); p.gameObject.SetActive(false); }
            foreach (Piece c in confetti) { c.alive = false; c.image.gameObject.SetActive(false); }
            confettiAlive = 0;
            foreach (Trail t in trails) t.alive = false;
        }
        #endregion

        #region Building blocks
        private Vector2 Local(Vector3 world) => layer.InverseTransformPoint(world);

        private void Emit(Sprite sprite, Vector2 at, Vector2 vel, float size, float life, Color c0, Color c1,
                          float gravity = 0f, float drag = 2f, float spin = 0f, float scale0 = 1f, float scale1 = 0.2f, float alpha = 1f)
        {
            P p = parts[next];
            p.img.sprite = sprite;
            p.img.gameObject.SetActive(true);
            RectTransform rt = p.img.rectTransform;
            rt.SetAsLastSibling();
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(size, size);
            rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            rt.localScale = Vector3.one * scale0;
            p.vel = vel; p.age = 0f; p.life = Mathf.Max(0.05f, life);
            p.gravity = gravity; p.drag = drag; p.spin = spin;
            p.scale0 = scale0; p.scale1 = scale1; p.alpha = alpha;
            p.c0 = c0; p.c1 = c1; p.alive = true;
            p.img.color = new Color(c0.r, c0.g, c0.b, c0.a * alpha);
            parts[next] = p;
            next = (next + 1) % parts.Length;
        }

        // A sprite that grows and fades in place (ring, flash).
        private void Pop(Sprite sprite, Vector2 at, Vector2 size, Color colour, float from, float to, float time, float angle = 0f)
        {
            Image img = pops[nextPop];
            nextPop = (nextPop + 1) % pops.Length;
            RectTransform rt = img.rectTransform;
            rt.DOKill(); img.DOKill();
            img.sprite = sprite;
            img.gameObject.SetActive(true);
            rt.SetAsLastSibling();
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            rt.localEulerAngles = new Vector3(0f, 0f, angle);
            rt.localScale = Vector3.one * from;
            img.color = colour;
            rt.DOScale(to, time).SetEase(Ease.OutQuad).SetLink(img.gameObject);
            img.DOFade(0f, time).SetEase(Ease.InQuad).SetLink(img.gameObject).OnComplete(() => img.gameObject.SetActive(false));
        }

        private static Vector2 Dir(float degrees) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
        private static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);
        #endregion

        #region Effects (called by gameplay)
        /// <summary>Steel sticks to the magnet: a cartoon "ZAP" - lightning bolts crackle out around the magnet (two quick
        /// flickers), then a bright ring, a soft flash and blue + yellow twinkles snapping outwards.</summary>
        public void MagnetGrab(Vector3 world)
        {
            Vector2 at = Local(world);
            if (bolt != null)
            {
                Zap(at, Random.Range(0f, 90f), 4, 1f);
                DOVirtual.DelayedCall(0.1f, () => Zap(at, Random.Range(0f, 90f), 3, 0.7f), false).SetLink(gameObject);
            }
            Pop(ring, at, new Vector2(150f, 150f), A(Sun, 0.7f), 0.3f, 1.1f, 0.35f);
            Pop(glow, at, new Vector2(170f, 170f), A(Color.white, 0.5f), 0.4f, 1.1f, 0.28f);
            for (int i = 0; i < 10; i++)
            {
                float ang = i * 36f + Random.Range(-10f, 10f);
                Color c = i % 2 == 0 ? Color.white : Sun;
                Emit(twinkle, at, Dir(ang) * Random.Range(180f, 280f), Random.Range(18f, 26f), Random.Range(0.35f, 0.5f),
                     c, A(c, 0f), gravity: 0f, drag: 4.5f, spin: Random.Range(-240f, 240f), scale0: 1f, scale1: 0.3f, alpha: 0.85f);
            }
        }

        // One flicker of bolts radiating from a point, each pointing outwards.
        private void Zap(Vector2 at, float offset, int count, float alpha)
        {
            Pop(glow, at, new Vector2(130f, 130f), A(Sun, 0.45f * alpha), 0.6f, 1.05f, 0.16f);
            for (int i = 0; i < count; i++)
            {
                float ang = offset + i * 360f / count + Random.Range(-15f, 15f);
                Vector2 pos = at + Dir(ang) * Random.Range(62f, 78f);
                float len = Random.Range(62f, 82f);
                Pop(bolt, pos, new Vector2(len * 0.5f, len), new Color(1f, 1f, 1f, 0.85f * alpha), 0.75f, 1.05f, Random.Range(0.16f, 0.22f), ang + 90f);
            }
        }

        /// <summary>Wood / plastic does not stick: a soft grey puff - never scary, just "nope".</summary>
        public void NoStick(Vector3 world)
        {
            Vector2 at = Local(world);
            for (int i = 0; i < 10; i++)
            {
                float ang = Random.Range(10f, 170f);
                Emit(puff, at + Random.insideUnitCircle * 20f, Dir(ang) * Random.Range(70f, 160f), Random.Range(60f, 92f),
                     Random.Range(0.55f, 0.8f), A(Color.white, 0.95f), A(Dust, 0f), gravity: -40f, drag: 2.5f,
                     spin: Random.Range(-60f, 60f), scale0: 0.6f, scale1: 1.4f);
            }
        }

        /// <summary>The magnet touched an empty bit of belt.</summary>
        public void EmptyTouch(Vector3 world)
        {
            Vector2 at = Local(world);
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Emit(puff, at, new Vector2(side * Random.Range(70f, 140f), Random.Range(10f, 50f)), Random.Range(40f, 60f),
                     0.5f, A(Color.white, 0.85f), A(Dust, 0f), drag: 3f, scale0: 0.5f, scale1: 1.3f);
            }
        }

        /// <summary>The closed shutter blocks the magnet: a little shower of orange sparks.</summary>
        public void Clang(Vector3 world)
        {
            Vector2 at = Local(world);
            Pop(glow, at, new Vector2(120f, 120f), A(Ember, 0.6f), 0.4f, 1f, 0.22f);
            for (int i = 0; i < 10; i++)
                Emit(glow, at, Dir(Random.Range(200f, 340f)) * Random.Range(160f, 320f) + Vector2.up * 120f, Random.Range(10f, 18f),
                     Random.Range(0.35f, 0.5f), i % 2 == 0 ? Ember : Sun, A(Ember, 0f), gravity: 900f, drag: 1.5f, scale1: 0.4f);
        }

        /// <summary>A part fills its cut-out on the truck: ring, gold flash and a fountain of stars + twinkles.</summary>
        public void Fit(Vector3 world, float size)
        {
            Vector2 at = Local(world);
            float s = Mathf.Clamp(size, 100f, 220f) * 0.75f;
            Pop(ring, at, new Vector2(s * 1.15f, s * 1.15f), A(Gold, 0.65f), 0.4f, 1.1f, 0.35f);
            Pop(glow, at, new Vector2(s * 1.3f, s * 1.3f), A(Sun, 0.4f), 0.4f, 1.05f, 0.3f);
            for (int i = 0; i < 6; i++)
            {
                float ang = 90f + Random.Range(-70f, 70f);
                Color c = Party[i % Party.Length];
                Emit(star, at, Dir(ang) * Random.Range(160f, 280f), Random.Range(16f, 24f), Random.Range(0.5f, 0.7f),
                     c, A(c, 0f), gravity: 700f, drag: 1.5f, spin: Random.Range(-300f, 300f), scale0: 1f, scale1: 0.5f, alpha: 0.9f);
            }
            for (int i = 0; i < 5; i++)
            {
                Color c = i % 2 == 0 ? Sun : Color.white;
                Emit(twinkle, at + Random.insideUnitCircle * s * 0.35f, Random.insideUnitCircle * 50f, Random.Range(14f, 20f),
                     Random.Range(0.4f, 0.6f), c, A(c, 0f), drag: 2f, spin: Random.Range(-180f, 180f), scale0: 0.4f, scale1: 1f, alpha: 0.85f);
            }
        }

        /// <summary>A small star pop on a repair-panel step as it ticks.</summary>
        public void Tick(Vector3 world)
        {
            Vector2 at = Local(world);
            Pop(ring, at, new Vector2(150f, 150f), A(Mint, 1f), 0.3f, 1.15f, 0.4f);
            for (int i = 0; i < 10; i++)
            {
                Color c = i % 2 == 0 ? Gold : Mint;
                Emit(star, at, Dir(i * 36f + Random.Range(-10f, 10f)) * Random.Range(180f, 280f), Random.Range(20f, 30f), 0.55f,
                     c, A(c, 0f), drag: 3.5f, spin: Random.Range(-300f, 300f), scale1: 0.3f);
            }
        }

        /// <summary>The green LOWER push button is pressed: a green ring squeezes in, then sparks and twinkles burst out
        /// and white chevron-like sparks drop downwards ("machine going down").</summary>
        public void ButtonPress(Vector3 world)
        {
            Vector2 at = Local(world);
            Pop(ring, at, new Vector2(150f, 150f), A(Mint, 1f), 0.25f, 1.35f, 0.4f);
            Pop(glow, at, new Vector2(200f, 200f), A(Mint, 0.7f), 0.4f, 1.15f, 0.3f);
            for (int i = 0; i < 14; i++)
            {
                float ang = i * 360f / 14f + Random.Range(-8f, 8f);
                Color c = i % 2 == 0 ? Mint : Sun;
                Emit(twinkle, at, Dir(ang) * Random.Range(260f, 420f), Random.Range(22f, 34f), Random.Range(0.4f, 0.55f),
                     c, A(c, 0f), drag: 4.5f, spin: Random.Range(-240f, 240f), scale0: 1.1f, scale1: 0.3f);
            }
            for (int i = 0; i < 6; i++)
                Emit(star, at + new Vector2(Random.Range(-60f, 60f), -20f), new Vector2(Random.Range(-40f, 40f), -Random.Range(220f, 340f)),
                     Random.Range(18f, 26f), Random.Range(0.45f, 0.6f), Color.white, A(Mint, 0f), gravity: 500f, drag: 1.5f,
                     spin: Random.Range(-200f, 200f), scale1: 0.4f);
        }

        /// <summary>A spare part drops into the spare tray.</summary>
        public void Spare(Vector3 world)
        {
            Vector2 at = Local(world);
            Pop(ring, at, new Vector2(120f, 120f), A(Sky, 0.8f), 0.3f, 1f, 0.3f);
            for (int i = 0; i < 6; i++)
                Emit(twinkle, at, Dir(Random.Range(30f, 150f)) * Random.Range(80f, 160f), Random.Range(14f, 22f), 0.45f,
                     Sky, A(Sky, 0f), drag: 3f, spin: 120f, scale1: 0.3f);
        }

        /// <summary>Dust kicked out sideways when something lands (robot on the roof).</summary>
        public void Landing(Vector3 world, float width = 160f)
        {
            Vector2 at = Local(world);
            for (int i = 0; i < 10; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Emit(puff, at + new Vector2(side * Random.Range(0f, width * 0.3f), 0f),
                     new Vector2(side * Random.Range(120f, 260f), Random.Range(20f, 80f)), Random.Range(40f, 70f),
                     Random.Range(0.45f, 0.65f), A(Color.white, 0.85f), A(Color.white, 0f), gravity: 60f, drag: 3.2f,
                     scale0: 0.5f, scale1: 1.4f);
            }
        }

        /// <summary>Big star burst around a point (robot rescued).</summary>
        public void Celebrate(Vector3 world)
        {
            Vector2 at = Local(world);
            Pop(ring, at, new Vector2(320f, 320f), A(Gold, 1f), 0.3f, 1.3f, 0.5f);
            Pop(glow, at, new Vector2(360f, 360f), A(Sun, 0.7f), 0.3f, 1.2f, 0.45f);
            for (int i = 0; i < 18; i++)
            {
                Color c = Party[i % Party.Length];
                Emit(star, at, Dir(i * 20f + Random.Range(-8f, 8f)) * Random.Range(320f, 520f), Random.Range(30f, 46f),
                     Random.Range(0.8f, 1.1f), c, A(c, 0f), gravity: 380f, drag: 1.6f, spin: Random.Range(-300f, 300f), scale1: 0.5f);
            }
            for (int i = 0; i < 14; i++)
                Emit(twinkle, at + Random.insideUnitCircle * 140f, Random.insideUnitCircle * 60f, Random.Range(20f, 34f),
                     Random.Range(0.6f, 1f), Sun, A(Sun, 0f), drag: 1.5f, spin: 150f, scale0: 0.3f, scale1: 1.1f);
        }

        /// <summary>A few shimmering glints over a shiny metal part.</summary>
        public void Shine(Vector3 world, float size)
        {
            Vector2 at = Local(world);
            for (int i = 0; i < 2; i++)
                Emit(twinkle, at + Random.insideUnitCircle * size * 0.35f, Vector2.zero, Random.Range(22f, 32f), 0.7f,
                     Color.white, A(Color.white, 0f), drag: 0f, spin: 90f, scale0: 0.2f, scale1: 1f, alpha: 0.9f);
        }

        /// <summary>Little ripple + twinkles wherever the child taps.</summary>
        public void TapRipple(Vector2 screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out Vector2 at)) return;
            Pop(ring, at, new Vector2(90f, 90f), A(Color.white, 0.8f), 0.3f, 1f, 0.3f);
            for (int i = 0; i < 5; i++)
            {
                Color c = Party[Random.Range(0, Party.Length)];
                Emit(star, at, Dir(i * 72f + Random.Range(-15f, 15f)) * Random.Range(110f, 180f), Random.Range(12f, 18f), 0.42f,
                     c, A(c, 0f), drag: 4f, spin: 300f, scale1: 0.3f);
            }
        }

        /// <summary>Twinkles left behind a flying object for `seconds`.</summary>
        public void Follow(RectTransform target, float seconds, Color c0, Color c1, float size = 40f, float interval = 0.022f)
        {
            Trail t = null;
            foreach (Trail x in trails) if (!x.alive) { t = x; break; }
            if (t == null) t = trails[0];
            t.target = target; t.until = Time.time + seconds; t.timer = 0f; t.interval = interval;
            t.size = size; t.c0 = c0; t.c1 = c1; t.alive = true;
        }

        /// <summary>Melt the Ice confetti: two cannons in the bottom corners, paper flutters down.</summary>
        public void Confetti(float amount = 1f)
        {
            Rect r = layer.rect;
            int n = Mathf.Clamp(Mathf.RoundToInt(confetti.Length * amount), 1, confetti.Length);
            for (int i = 0; i < n; i++)
            {
                Piece p = confetti[i];
                bool left = i % 2 == 0;
                Vector2 origin = new Vector2(left ? r.xMin - 20f : r.xMax + 20f, r.yMin + r.height * 0.12f);
                float angle = Random.Range(18f, 42f) * Mathf.Deg2Rad;
                float power = r.height * Random.Range(0.95f, 1.45f);
                p.velocity = new Vector2(Mathf.Sin(angle) * (left ? 1f : -1f), Mathf.Cos(angle)) * power;
                RectTransform rt = p.image.rectTransform;
                rt.anchoredPosition = origin + Random.insideUnitCircle * 30f;
                Sprite s = confettiShapes != null && confettiShapes.Length > 0 ? confettiShapes[Random.Range(0, confettiShapes.Length)] : null;
                p.image.sprite = s;
                float w = Random.Range(22f, 34f);
                rt.sizeDelta = s == null ? new Vector2(w, w * Random.Range(0.45f, 0.65f)) : new Vector2(w, w);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                rt.localScale = Vector3.one;
                p.image.color = Party[Random.Range(0, Party.Length)];
                p.spin = Random.Range(-540f, 540f);
                p.flutter = Random.Range(40f, 110f);
                p.phase = Random.Range(0f, 10f);
                p.age = 0f;
                p.life = 3f * Random.Range(0.8f, 1.1f);
                if (!p.alive) confettiAlive++;
                p.alive = true;
                rt.SetAsLastSibling();
                p.image.gameObject.SetActive(true);
            }
        }
        #endregion

        #region Update
        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateParts(dt);
            UpdateTrails(dt);
            UpdateConfetti(dt);
            UpdateMotes(dt);
            if (tapRipples && Input.GetMouseButtonDown(0)) TapRipple(Input.mousePosition);
        }

        private void UpdateParts(float dt)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                P p = parts[i];
                if (!p.alive) continue;
                p.age += dt;
                float k = p.age / p.life;
                if (k >= 1f) { p.alive = false; p.img.gameObject.SetActive(false); parts[i] = p; continue; }
                p.vel.y -= p.gravity * dt;
                p.vel *= 1f / (1f + p.drag * dt);
                RectTransform rt = p.img.rectTransform;
                rt.anchoredPosition += p.vel * dt;
                if (p.spin != 0f) rt.Rotate(0f, 0f, p.spin * dt);
                rt.localScale = Vector3.one * Mathf.Lerp(p.scale0, p.scale1, k);
                Color c = Color.Lerp(p.c0, p.c1, k);
                c.a *= p.alpha * (k < 0.1f ? k / 0.1f : 1f); // quick fade-in so nothing pops
                p.img.color = c;
                parts[i] = p;
            }
        }

        private void UpdateTrails(float dt)
        {
            foreach (Trail t in trails)
            {
                if (!t.alive) continue;
                if (t.target == null || !t.target.gameObject.activeInHierarchy || Time.time > t.until) { t.alive = false; continue; }
                t.timer -= dt;
                if (t.timer > 0f) continue;
                t.timer = t.interval;
                Vector2 at = Local(t.target.TransformPoint(t.target.rect.center)) + Random.insideUnitCircle * 14f;
                bool sparkle = Random.value < 0.5f;
                Emit(sparkle ? twinkle : glow, at, Random.insideUnitCircle * 40f + Vector2.down * 30f,
                     t.size * (sparkle ? Random.Range(0.9f, 1.3f) : Random.Range(1.4f, 2f)), Random.Range(0.4f, 0.6f), t.c0, t.c1, drag: 1.5f,
                     spin: sparkle ? 180f : 0f, scale0: 1f, scale1: 0.25f, alpha: sparkle ? 1f : 0.85f);
            }
        }

        private void UpdateConfetti(float dt)
        {
            if (confettiAlive == 0) return;
            for (int i = 0; i < confetti.Length; i++)
            {
                Piece p = confetti[i];
                if (!p.alive) continue;
                p.age += dt;
                if (p.age >= p.life) { p.alive = false; p.image.gameObject.SetActive(false); confettiAlive--; continue; }
                // Heavy drag once falling, so the paper drifts down instead of dropping like a stone.
                p.velocity.y -= 1500f * dt;
                float drag = p.velocity.y < 0f ? 3.2f : 1.1f;
                p.velocity *= 1f / (1f + drag * dt);
                float sway = Mathf.Sin((p.age + p.phase) * 6f) * p.flutter;
                RectTransform rt = p.image.rectTransform;
                rt.anchoredPosition += (p.velocity + new Vector2(sway, 0f)) * dt;
                rt.Rotate(0f, 0f, p.spin * dt);
                Vector3 sc = rt.localScale; sc.x = Mathf.Cos((p.age + p.phase) * 9f); rt.localScale = sc;
                Color c = p.image.color; c.a = Mathf.Clamp01((p.life - p.age) / 0.5f); p.image.color = c;
            }
        }

        // Slow glowing dust motes floating up through the workshop light.
        private void UpdateMotes(float dt)
        {
            if (motes == null) return;
            Rect r = ambientLayer.rect;
            foreach (Mote m in motes)
            {
                RectTransform rt = m.img.rectTransform;
                Vector2 p = rt.anchoredPosition;
                p.y += m.speed * dt;
                p.x += Mathf.Sin(Time.time * 0.6f + m.phase) * m.sway * dt;
                if (p.y > r.yMax + 40f) { p.y = r.yMin - 40f; p.x = Random.Range(r.xMin, r.xMax); }
                rt.anchoredPosition = p;
            }
        }
        #endregion
    }
}
