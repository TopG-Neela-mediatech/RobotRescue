using System;
using UnityEngine;

namespace tmkoc.robotrescue
{
    public enum PartType
    {
        None,
        Axle,
        Gear,
        Bracket,
        Bolt,
        Washer,
        WoodCube,
        PlasticBall,
        PlasticCap,
        // Look-alikes of the repair parts in plastic and wood: same shape, but the magnet can't lift them.
        AxlePlastic,
        AxleWood,
        GearPlastic,
        GearWood,
        BracketPlastic,
        BracketWood,
        BoltPlastic,
        BoltWood,
        WasherPlastic,
        WasherWood
    }

    public enum PartMaterial
    {
        Steel,
        Wood,
        Plastic
    }

    [Serializable]
    public class PartInfo
    {
        public PartType type;
        public PartMaterial material;
        public Sprite sprite;
        [Tooltip("Grey cut-out shown on the truck until this part is fitted (metal parts only).")]
        public Sprite cutout;
        public Vector2 size = new Vector2(130f, 130f);

        // Only steel sticks to the magnet; wood and plastic stay behind.
        public bool IsMagnetic => material == PartMaterial.Steel;
    }

    // One entry per object the child can see on the tray / belt.
    [CreateAssetMenu(fileName = "PartCatalog", menuName = "RobotRescue/Part Catalog")]
    public class PartCatalog : ScriptableObject
    {
        [SerializeField] private PartInfo[] parts;

        public PartInfo Get(PartType type)
        {
            foreach (PartInfo info in parts)
            {
                if (info.type == type) return info;
            }
            Debug.LogError("PartCatalog: no entry for " + type, this);
            return null;
        }
    }
}
