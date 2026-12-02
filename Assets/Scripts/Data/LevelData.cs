using UnityEngine;

namespace tmkoc.robotrescue
{
    public enum BeltMode
    {
        Stationary, // Level 1: a still tray
        Moving      // Levels 2-5: a looping conveyor
    }

    // The new constraint each level introduces; highlighted while the level intro line plays.
    public enum IntroFocus
    {
        None,
        Magnet,
        MovingBelt,
        RepairOrder,
        Shutter,
        Reversal
    }

    [CreateAssetMenu(fileName = "LevelData", menuName = "RobotRescue/Level Data")]
    public class LevelData : ScriptableObject
    {
        [Header("Repair")]
        [Tooltip("Parts the vehicle needs. The repair panel shows one slot per entry.")]
        [SerializeField] private PartType[] requiredParts;
        [Tooltip("Levels 3-5: parts must be collected in the order above.")]
        [SerializeField] private bool requireOrder;

        [Header("Belt")]
        [SerializeField] private BeltMode beltMode = BeltMode.Moving;
        [Tooltip("Objects on the tray / belt, left to right.")]
        [SerializeField] private PartType[] beltItems;
        [SerializeField] private float beltSpeed = 95f;
        [Tooltip("Gap between object centres on a moving belt (sets the loop length).")]
        [SerializeField] private float itemSpacing = 280f;

        [Header("Reversing belt (Level 5)")]
        [SerializeField] private bool reverses;
        [SerializeField] private float runDuration = 7f;
        [Tooltip("Amber light + chevron flash before every reversal.")]
        [SerializeField] private float warningDuration = 2.2f;
        [SerializeField] private float pauseDuration = 0.8f;

        [Header("Shutter (Levels 4-5)")]
        [SerializeField] private bool hasShutter;
        [SerializeField] private float shutterOpenDuration = 3.4f;
        [SerializeField] private float shutterClosedDuration = 2.4f;

        [Header("Crane")]
        [Tooltip("Crane start x relative to the first required part on the tray (Level 1 starts slightly beside the axle).")]
        [SerializeField] private float craneStartOffset = 140f;
        [Tooltip("How far (canvas units) the magnet may be from an object's centre and still reach it.")]
        [SerializeField] private float pickupTolerance = 80f;

        [Header("Timer + lives (0 = off, e.g. the tutorial level)")]
        [Tooltip("Seconds to finish the repair before the level is failed (BuildABot-style countdown).")]
        [SerializeField] private float timeLimit;
        [Tooltip("Wrong picks allowed: wood/plastic, or a repair part lifted too early.")]
        [SerializeField] private int lives;

        [Header("Intro")]
        [SerializeField] private IntroFocus introFocus;

        public PartType[] RequiredParts => requiredParts;
        public bool RequireOrder => requireOrder;
        public BeltMode BeltMode => beltMode;
        public PartType[] BeltItems => beltItems;
        public float BeltSpeed => beltSpeed;
        public float ItemSpacing => itemSpacing;
        public bool Reverses => reverses;
        public float RunDuration => runDuration;
        public float WarningDuration => warningDuration;
        public float PauseDuration => pauseDuration;
        public bool HasShutter => hasShutter;
        public float ShutterOpenDuration => shutterOpenDuration;
        public float ShutterClosedDuration => shutterClosedDuration;
        public float CraneStartOffset => craneStartOffset;
        public float PickupTolerance => pickupTolerance;
        public IntroFocus IntroFocus => introFocus;
        public float TimeLimit => timeLimit;
        public int Lives => lives;
    }
}
