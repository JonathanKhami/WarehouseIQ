using UnityEngine;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// All shared materials in one asset. The editor SceneBuilder creates the asset and every
    /// material in it, so the 3D view never depends on manual setup or paid art.
    /// </summary>
    [CreateAssetMenu(menuName = "WarehouseIQ/Material Library")]
    public sealed class MaterialLibrary : ScriptableObject
    {
        public Material floor;
        public Material floorMarkingYellow;
        public Material floorMarkingWhite;
        public Material wall;
        public Material shelfFrame;
        public Material shelfBoard;
        public Material package;
        public Material packageTape;
        public Material chargerPad;
        public Material chargerPost;
        public Material chargerLight;
        public Material dockPad;
        public Material dockStripeDark;
        public Material conveyor;
        public Material pillar;
        public Material barrier;
        public Material robotBody;
        public Material robotDark;
        public Material robotAccent;
        public Material statusLight;
        public Material batteryBack;
        public Material batteryFill;
        public Material selectionRing;
        public Material pathLine;
        public Material cursorValid;
        public Material cursorInvalid;
    }
}
