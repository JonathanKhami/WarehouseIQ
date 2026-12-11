using System.Collections.Generic;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Builds the 3D warehouse from the simulation's grid using simple primitives, and keeps the
    /// dynamic parts (package stock, lane barriers, robots) in sync with the simulation.
    ///
    /// Coordinate convention: grid cell (x, y) maps to world (x, 0, -y). One cell = one meter.
    /// </summary>
    public sealed class WarehouseView : MonoBehaviour
    {
        public MaterialLibrary materials;
        public RobotView robotPrefab;

        private Transform staticRoot;
        private Transform dynamicRoot;
        private ShiftSimulation sim;
        private readonly Dictionary<string, GameObject[]> packageBoxes = new Dictionary<string, GameObject[]>();
        private readonly Dictionary<GridPosition, GameObject> barriers = new Dictionary<GridPosition, GameObject>();
        private readonly List<RobotView> robotViews = new List<RobotView>();
        private GameObject cursor;
        private Renderer cursorRenderer;

        public IReadOnlyList<RobotView> RobotViews => robotViews;
        public const int MaxBoxesShown = 4;

        public static Vector3 CellToWorld(GridPosition p, float height = 0f) => new Vector3(p.X, height, -p.Y);

        public static GridPosition WorldToCell(Vector3 world) =>
            new GridPosition(Mathf.RoundToInt(world.x), Mathf.RoundToInt(-world.z));

        // =====================================================================
        //  Build / clear
        // =====================================================================

        public void Build(ShiftSimulation simulation)
        {
            Clear();
            sim = simulation;
            staticRoot = new GameObject("Environment").transform;
            staticRoot.SetParent(transform, false);
            dynamicRoot = new GameObject("Dynamic").transform;
            dynamicRoot.SetParent(transform, false);

            var grid = sim.Grid;
            BuildFloor(grid);
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    BuildCell(grid, new GridPosition(x, y));
            BuildShelfRuns(grid);
            BuildOneWayArrows(grid);
            BuildPackages();

            foreach (var robot in sim.Robots)
            {
                var view = Instantiate(robotPrefab, dynamicRoot);
                view.Bind(robot, this);
                robotViews.Add(view);
            }

            cursor = Box("LaneCursor", dynamicRoot, Vector3.zero, new Vector3(0.96f, 0.04f, 0.96f), materials.cursorValid);
            cursorRenderer = cursor.GetComponent<Renderer>();
            cursor.SetActive(false);

            sim.Inventory.StockChanged += OnStockChanged;
            sim.Grid.LaneBlockChanged += OnLaneBlockChanged;
        }

        public void Clear()
        {
            if (sim != null)
            {
                sim.Inventory.StockChanged -= OnStockChanged;
                sim.Grid.LaneBlockChanged -= OnLaneBlockChanged;
            }
            sim = null;
            packageBoxes.Clear();
            barriers.Clear();
            robotViews.Clear();
            if (staticRoot != null) Destroy(staticRoot.gameObject);
            if (dynamicRoot != null) Destroy(dynamicRoot.gameObject);
            staticRoot = null;
            dynamicRoot = null;
        }

        public RobotView FindRobotView(int robotId)
        {
            foreach (var v in robotViews) if (v.Agent != null && v.Agent.Id == robotId) return v;
            return null;
        }

        public void ShowCursor(GridPosition? cell, bool valid)
        {
            if (cursor == null) return;
            if (cell == null) { cursor.SetActive(false); return; }
            cursor.SetActive(true);
            cursor.transform.position = CellToWorld(cell.Value, 0.03f);
            cursorRenderer.sharedMaterial = valid ? materials.cursorValid : materials.cursorInvalid;
        }

        // =====================================================================
        //  Static geometry
        // =====================================================================

        private void BuildFloor(WarehouseGrid grid)
        {
            var center = new Vector3((grid.Width - 1) / 2f, -0.05f, -(grid.Height - 1) / 2f);
            Box("Floor", staticRoot, center, new Vector3(grid.Width, 0.1f, grid.Height), materials.floor);
        }

        private void BuildCell(WarehouseGrid grid, GridPosition p)
        {
            var node = grid.GetNode(p);
            Vector3 c = CellToWorld(p);
            switch (node.Type)
            {
                case CellType.Wall:
                    Box("Wall", staticRoot, c + Vector3.up * 0.6f, new Vector3(1f, 1.2f, 1f), materials.wall);
                    break;
                case CellType.Pillar:
                    var pillar = Primitive(PrimitiveType.Cylinder, "Pillar", staticRoot, c + Vector3.up * 1.0f, new Vector3(0.55f, 1.0f, 0.55f), materials.pillar);
                    Primitive(PrimitiveType.Cylinder, "PillarBand", pillar.transform.parent, c + Vector3.up * 0.25f, new Vector3(0.6f, 0.15f, 0.6f), materials.floorMarkingYellow);
                    break;
                case CellType.ChargingStation:
                    BuildCharger(grid, p, c);
                    break;
                case CellType.ShippingDock:
                    BuildDock(grid, p, c);
                    break;
                case CellType.Parking:
                    BuildParking(c);
                    break;
            }
        }

        private void BuildCharger(WarehouseGrid grid, GridPosition p, Vector3 c)
        {
            Box("ChargerPad", staticRoot, c + Vector3.up * 0.015f, new Vector3(0.9f, 0.03f, 0.9f), materials.chargerPad);
            // The charging post stands against the wall side of the pad.
            Vector3 wallDir = FindWallDirection(grid, p);
            Box("ChargerPost", staticRoot, c + wallDir * 0.42f + Vector3.up * 0.45f, new Vector3(0.5f, 0.9f, 0.12f), materials.chargerPost, wallDir);
            Box("ChargerLight", staticRoot, c + wallDir * 0.35f + Vector3.up * 0.7f, new Vector3(0.3f, 0.12f, 0.04f), materials.chargerLight, wallDir);
            Box("ChargerContact", staticRoot, c + Vector3.up * 0.035f, new Vector3(0.35f, 0.01f, 0.35f), materials.chargerLight);
        }

        private void BuildDock(WarehouseGrid grid, GridPosition p, Vector3 c)
        {
            Box("DockPad", staticRoot, c + Vector3.up * 0.012f, new Vector3(0.94f, 0.024f, 0.94f), materials.dockPad);
            Vector3 wallDir = FindWallDirection(grid, p);
            Vector3 side = Vector3.Cross(Vector3.up, wallDir).normalized;
            // Hazard stripes on the approach edge.
            for (int i = 0; i < 6; i++)
            {
                var mat = i % 2 == 0 ? materials.floorMarkingYellow : materials.dockStripeDark;
                Box("DockStripe", staticRoot, c - wallDir * 0.43f + side * (-0.375f + i * 0.15f) + Vector3.up * 0.03f,
                    new Vector3(0.15f, 0.01f, 0.1f), mat, wallDir);
            }
            // Outbound conveyor built into the wall behind the dock.
            Box("Conveyor", staticRoot, c + wallDir * 0.75f + Vector3.up * 0.35f, new Vector3(0.9f, 0.12f, 0.6f), materials.conveyor, wallDir);
            Box("ConveyorFrame", staticRoot, c + wallDir * 0.75f + Vector3.up * 0.15f, new Vector3(0.8f, 0.3f, 0.5f), materials.chargerPost, wallDir);
        }

        private void BuildParking(Vector3 c)
        {
            // White bay lines on both sides of each parking spot.
            Box("BayLine", staticRoot, c + new Vector3(-0.48f, 0.012f, 0f), new Vector3(0.04f, 0.01f, 0.9f), materials.floorMarkingWhite);
            Box("BayLine", staticRoot, c + new Vector3(0.48f, 0.012f, 0f), new Vector3(0.04f, 0.01f, 0.9f), materials.floorMarkingWhite);
            Box("BayLine", staticRoot, c + new Vector3(0f, 0.012f, 0.46f), new Vector3(0.96f, 0.01f, 0.04f), materials.floorMarkingWhite);
        }

        /// <summary>Shelves are drawn per horizontal run: uprights at each cell boundary plus two long decks.</summary>
        private void BuildShelfRuns(WarehouseGrid grid)
        {
            for (int y = 0; y < grid.Height; y++)
            {
                int x = 0;
                while (x < grid.Width)
                {
                    if (grid.GetNode(new GridPosition(x, y)).Type != CellType.Shelf) { x++; continue; }
                    int start = x;
                    while (x < grid.Width && grid.GetNode(new GridPosition(x, y)).Type == CellType.Shelf) x++;
                    int end = x - 1;
                    BuildShelfRun(grid, y, start, end);
                }
            }
        }

        private void BuildShelfRun(WarehouseGrid grid, int y, int startX, int endX)
        {
            float length = endX - startX + 1;
            float centerX = (startX + endX) / 2f;
            var center = new Vector3(centerX, 0f, -y);
            Box("ShelfDeckLow", staticRoot, center + Vector3.up * 0.08f, new Vector3(length - 0.06f, 0.06f, 0.86f), materials.shelfBoard);
            Box("ShelfDeckHigh", staticRoot, center + Vector3.up * 0.78f, new Vector3(length - 0.06f, 0.05f, 0.86f), materials.shelfBoard);
            for (int i = 0; i <= endX - startX + 1; i++)
            {
                float px = startX - 0.47f + i * 1f;
                if (i == endX - startX + 1) px = endX + 0.47f;
                Box("Upright", staticRoot, new Vector3(px, 0.75f, -y + 0.4f), new Vector3(0.06f, 1.5f, 0.06f), materials.shelfFrame);
                Box("Upright", staticRoot, new Vector3(px, 0.75f, -y - 0.4f), new Vector3(0.06f, 1.5f, 0.06f), materials.shelfFrame);
            }
            Box("ShelfBeam", staticRoot, center + new Vector3(0f, 1.48f, 0.4f), new Vector3(length - 0.06f, 0.05f, 0.05f), materials.shelfFrame);
            Box("ShelfBeam", staticRoot, center + new Vector3(0f, 1.48f, -0.4f), new Vector3(length - 0.06f, 0.05f, 0.05f), materials.shelfFrame);

            // Yellow safety line along every open side of the run.
            foreach (int dy in new[] { -1, 1 })
            {
                var side = new GridPosition(startX, y + dy);
                if (!grid.InBounds(side) || !grid.GetNode(side).IsStaticallyWalkable) continue;
                Box("SafetyLine", staticRoot, new Vector3(centerX, 0.006f, -y - dy * 0.53f), new Vector3(length, 0.01f, 0.06f), materials.floorMarkingYellow);
            }
        }

        private void BuildOneWayArrows(WarehouseGrid grid)
        {
            foreach (var p in grid.AllPositions())
            {
                int dir = grid.OneWayDirection(p);
                if (dir == 0 || p.X % 2 != 0) continue;
                Vector3 c = CellToWorld(p, 0.008f);
                // Chevron ">" (or "<") made of two thin bars.
                var a = Box("OneWayArrow", staticRoot, c + new Vector3(-0.06f * dir, 0f, 0.09f), new Vector3(0.32f, 0.01f, 0.06f), materials.floorMarkingYellow);
                a.transform.rotation = Quaternion.Euler(0f, dir > 0 ? 35f : -35f, 0f);
                var b = Box("OneWayArrow", staticRoot, c + new Vector3(-0.06f * dir, 0f, -0.09f), new Vector3(0.32f, 0.01f, 0.06f), materials.floorMarkingYellow);
                b.transform.rotation = Quaternion.Euler(0f, dir > 0 ? -35f : 35f, 0f);
            }
        }

        // =====================================================================
        //  Packages (inventory visualization)
        // =====================================================================

        private void BuildPackages()
        {
            var rnd = new System.Random(sim.Config.RandomSeed);
            foreach (var loc in sim.Inventory.Locations)
            {
                var boxes = new GameObject[MaxBoxesShown];
                Vector3 shelf = CellToWorld(loc.ShelfCell);
                // Boxes sit on the half of the shelf facing the aisle where the robot picks.
                float facing = loc.AccessCell.Y < loc.ShelfCell.Y ? 0.2f : -0.2f;
                for (int i = 0; i < MaxBoxesShown; i++)
                {
                    int level = i / 2;
                    float x = (i % 2 == 0 ? -0.22f : 0.22f);
                    float size = 0.32f + (float)rnd.NextDouble() * 0.08f;
                    var pos = shelf + new Vector3(x, (level == 0 ? 0.11f : 0.81f) + size / 2f, facing);
                    var box = Box("Package", staticRoot, pos, new Vector3(size, size * 0.85f, size), materials.package);
                    var tape = Box("Tape", box.transform, pos, Vector3.one, materials.packageTape);
                    tape.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                    tape.transform.localScale = new Vector3(0.2f, 0.02f, 1.01f);
                    boxes[i] = box;
                }
                packageBoxes[loc.Id] = boxes;
                RefreshPackages(loc);
            }
        }

        private void RefreshPackages(StorageLocation loc)
        {
            if (!packageBoxes.TryGetValue(loc.Id, out var boxes)) return;
            int shown = Mathf.Min(loc.Stock, MaxBoxesShown);
            for (int i = 0; i < boxes.Length; i++) boxes[i].SetActive(i < shown);
        }

        private void OnStockChanged(StorageLocation loc) => RefreshPackages(loc);

        // =====================================================================
        //  Lane barriers
        // =====================================================================

        private void OnLaneBlockChanged(GridPosition cell, bool blocked)
        {
            if (blocked)
            {
                if (barriers.ContainsKey(cell)) return;
                var root = new GameObject("LaneBarrier").transform;
                root.SetParent(dynamicRoot, false);
                root.position = CellToWorld(cell);
                Box("BarrierBase", root, root.position + Vector3.up * 0.02f, new Vector3(0.95f, 0.04f, 0.95f), materials.dockStripeDark);
                Box("BarrierBoard", root, root.position + Vector3.up * 0.45f, new Vector3(0.9f, 0.18f, 0.08f), materials.barrier);
                Box("BarrierBoardStripe", root, root.position + Vector3.up * 0.45f, new Vector3(0.3f, 0.185f, 0.085f), materials.floorMarkingWhite);
                Primitive(PrimitiveType.Cylinder, "Cone", root, root.position + new Vector3(-0.32f, 0.2f, 0f), new Vector3(0.18f, 0.2f, 0.18f), materials.barrier);
                Primitive(PrimitiveType.Cylinder, "Cone", root, root.position + new Vector3(0.32f, 0.2f, 0f), new Vector3(0.18f, 0.2f, 0.18f), materials.barrier);
                barriers[cell] = root.gameObject;
            }
            else if (barriers.TryGetValue(cell, out var go))
            {
                Destroy(go);
                barriers.Remove(cell);
            }
        }

        // =====================================================================
        //  Helpers
        // =====================================================================

        private static Vector3 FindWallDirection(WarehouseGrid grid, GridPosition p)
        {
            foreach (var o in GridPosition.CardinalOffsets)
            {
                var n = p.Offset(o);
                if (grid.InBounds(n) && grid.GetNode(n).Type == CellType.Wall)
                    return new Vector3(o.X, 0f, -o.Y);
            }
            return Vector3.forward;
        }

        public static GameObject Box(string name, Transform parent, Vector3 position, Vector3 scale, Material material, Vector3? facing = null)
        {
            return Primitive(PrimitiveType.Cube, name, parent, position, scale, material, facing);
        }

        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, Vector3? facing = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Static scenery never needs physics; picking uses grid math instead of raycasts.
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            if (facing.HasValue && facing.Value != Vector3.zero) go.transform.rotation = Quaternion.LookRotation(facing.Value, Vector3.up);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            return go;
        }
    }
}
