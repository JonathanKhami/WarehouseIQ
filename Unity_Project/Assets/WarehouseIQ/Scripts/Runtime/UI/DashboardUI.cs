using System.Collections.Generic;
using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    public enum OrdersTab { Pending, Active, Completed, Overdue }

    /// <summary>
    /// The operations dashboard, drawn with Unity's immediate-mode GUI (IMGUI). IMGUI was chosen
    /// because the whole interface can be generated from code (no hand-placed UI assets) and it runs
    /// identically in the editor, the macOS build and WebGL.
    ///
    /// Layout is designed for a 1600 x 900 "virtual" screen and uniformly scaled to the window height.
    /// All player input (keyboard, mouse picking, zoom, pan) is also handled here through IMGUI events,
    /// so the project does not depend on a particular Unity input backend.
    /// </summary>
    public sealed class DashboardUI : MonoBehaviour
    {
        public GameManager game;
        public CameraRig cameraRig;
        public WarehouseView warehouseView;

        public OrdersTab ActiveTab { get; set; } = OrdersTab.Pending;
        public bool ShowHelp { get; set; }

        private const float RefHeight = 900f;
        private float scale = 1f;
        private float vw = 1600f, vh = 900f;   // virtual screen size
        private Rect topBar, leftPanel, rightPanel, bottomPanel;
        private Vector2 orderScroll;
        private readonly HashSet<KeyCode> heldKeys = new HashSet<KeyCode>();
        private bool draggingCamera;
        private Vector2 lastDragPosition;
        private GridPosition? hoverCell;

        private ShiftSimulation Sim => game != null ? game.Simulation : null;

        // =====================================================================
        //  Frame loop
        // =====================================================================

        private void Update()
        {
            if (cameraRig == null || game == null) return;
            // Keyboard panning (keys tracked through IMGUI KeyDown/KeyUp events).
            Vector2 pan = Vector2.zero;
            if (heldKeys.Contains(KeyCode.W) || heldKeys.Contains(KeyCode.UpArrow)) pan.y += 1f;
            if (heldKeys.Contains(KeyCode.S) || heldKeys.Contains(KeyCode.DownArrow)) pan.y -= 1f;
            if (heldKeys.Contains(KeyCode.A) || heldKeys.Contains(KeyCode.LeftArrow)) pan.x -= 1f;
            if (heldKeys.Contains(KeyCode.D) || heldKeys.Contains(KeyCode.RightArrow)) pan.x += 1f;
            if (pan != Vector2.zero) cameraRig.Pan(pan.normalized, 12f * Time.unscaledDeltaTime);
        }

        private void OnGUI()
        {
            if (game == null) return;
            UITheme.EnsureInitialized();

            // Raw input in screen pixels, handled before the scaling matrix is applied.
            HandleInput(Event.current);

            scale = Screen.height / RefHeight;
            vw = Screen.width / scale;
            vh = RefHeight;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            ComputeLayout();

            if (game.Phase == GamePhase.MainMenu)
            {
                DrawMainMenu();
            }
            else if (!game.HideInterface)
            {
                DrawWorldLabels();
                DrawTopBar();
                DrawOrdersPanel();
                DrawAnalyticsPanel();
                DrawFleetPanel();
                if (game.Phase == GamePhase.Paused) DrawPausedBanner();
                if (game.LaneBlockMode) DrawLaneModeBanner();
                if (game.Phase == GamePhase.Results) DrawResults();
            }
            if (ShowHelp) DrawHelp();
            GUI.matrix = Matrix4x4.identity;
        }

        private void ComputeLayout()
        {
            topBar = new Rect(0, 0, vw, 60);
            leftPanel = new Rect(10, 70, 340, vh - 70 - 150);
            rightPanel = new Rect(vw - 360, 70, 350, vh - 70 - 150);
            bottomPanel = new Rect(10, vh - 140, vw - 20, 130);
            if (cameraRig != null)
            {
                var viewport = game.Phase == GamePhase.MainMenu || game.HideInterface
                    ? new Rect(0.03f, 0.03f, 0.94f, 0.94f)
                    : new Rect(leftPanel.xMax / vw + 0.005f, 150f / vh, (rightPanel.x - leftPanel.xMax) / vw - 0.01f, (vh - 70f - 150f) / vh);
                if (viewport != cameraRig.viewport) cameraRig.SetViewport(viewport);
            }
        }

        private bool PointOverPanels(Vector2 virtualPoint)
        {
            if (game.Phase == GamePhase.MainMenu || game.HideInterface) return true;
            return topBar.Contains(virtualPoint) || leftPanel.Contains(virtualPoint) ||
                   rightPanel.Contains(virtualPoint) || bottomPanel.Contains(virtualPoint) ||
                   game.Phase == GamePhase.Results;
        }

        // =====================================================================
        //  Input
        // =====================================================================

        private void HandleInput(Event e)
        {
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                heldKeys.Add(e.keyCode);
                HandleKey(e.keyCode);
            }
            else if (e.type == EventType.KeyUp)
            {
                heldKeys.Remove(e.keyCode);
            }

            if (game.Phase == GamePhase.MainMenu || cameraRig == null || Sim == null) return;
            Vector2 virtualMouse = e.mousePosition / Mathf.Max(0.01f, Screen.height / RefHeight);
            Vector2 screenPoint = new Vector2(e.mousePosition.x, Screen.height - e.mousePosition.y);

            if (e.type == EventType.ScrollWheel && !PointOverPanels(virtualMouse))
            {
                cameraRig.Zoom(e.delta.y > 0 ? 1.08f : 1f / 1.08f);
                e.Use();
            }
            else if (e.type == EventType.MouseDown && (e.button == 1 || e.button == 2) && !PointOverPanels(virtualMouse))
            {
                draggingCamera = true;
                lastDragPosition = e.mousePosition;
            }
            else if (e.type == EventType.MouseUp && (e.button == 1 || e.button == 2))
            {
                draggingCamera = false;
            }
            else if (e.type == EventType.MouseDrag && draggingCamera)
            {
                Vector2 delta = e.mousePosition - lastDragPosition;
                lastDragPosition = e.mousePosition;
                cameraRig.Pan(new Vector2(-delta.x, delta.y), 0.03f / Mathf.Max(0.5f, Screen.height / RefHeight));
            }
            else if (e.type == EventType.MouseDown && e.button == 0 && !PointOverPanels(virtualMouse) && game.Phase != GamePhase.Results)
            {
                if (cameraRig.ScreenToGround(screenPoint, out var ground))
                {
                    if (game.LaneBlockMode) game.ToggleLaneBlock(WarehouseView.WorldToCell(ground));
                    else game.SelectRobot(PickRobot(ground));
                    e.Use();
                }
            }

            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.Repaint)
            {
                hoverCell = null;
                if (game.LaneBlockMode && !PointOverPanels(virtualMouse) && cameraRig.ScreenToGround(screenPoint, out var g))
                {
                    var cell = WarehouseView.WorldToCell(g);
                    if (Sim.Grid.InBounds(cell)) hoverCell = cell;
                }
                if (warehouseView != null)
                {
                    bool valid = hoverCell.HasValue && Sim.Grid.GetNode(hoverCell.Value).Type == CellType.Floor &&
                                 Sim.Grid.OneWayDirection(hoverCell.Value) == 0;
                    warehouseView.ShowCursor(hoverCell, valid);
                }
            }
        }

        private int PickRobot(Vector3 ground)
        {
            if (warehouseView == null) return -1;
            int best = -1;
            float bestDistance = 0.8f;
            foreach (var view in warehouseView.RobotViews)
            {
                var p = view.transform.position;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ground.x, ground.z));
                if (d < bestDistance) { bestDistance = d; best = view.Agent.Id; }
            }
            return best;
        }

        private void HandleKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.H:
                case KeyCode.F1:
                    ShowHelp = !ShowHelp;
                    return;
                case KeyCode.Escape:
                    if (ShowHelp) ShowHelp = false;
                    else if (game.LaneBlockMode) game.LaneBlockMode = false;
                    else if (game.SelectedRobotId > 0) game.SelectRobot(-1);
                    return;
                case KeyCode.M:
                    if (game.audioManager != null) game.audioManager.ToggleMute();
                    return;
            }
            if (game.Phase == GamePhase.MainMenu)
            {
                if (key == KeyCode.Return || key == KeyCode.KeypadEnter) game.StartShift();
                return;
            }
            switch (key)
            {
                case KeyCode.Space: game.TogglePause(); break;
                case KeyCode.R: game.RestartShift(); break;
                case KeyCode.Alpha1: game.SetSpeedIndex(0); break;
                case KeyCode.Alpha2: game.SetSpeedIndex(1); break;
                case KeyCode.Alpha3: game.SetSpeedIndex(2); break;
                case KeyCode.Alpha4: game.SetSpeedIndex(3); break;
                case KeyCode.Alpha5: game.SetSpeedIndex(4); break;
                case KeyCode.P: game.ShowPaths = !game.ShowPaths; break;
                case KeyCode.B: game.LaneBlockMode = !game.LaneBlockMode; break;
                case KeyCode.U: game.HideInterface = !game.HideInterface; break;
                case KeyCode.C: game.SendSelectedRobotToCharge(); break;
                case KeyCode.Tab:
                    game.ChangeStrategy(game.SelectedStrategy == SchedulingStrategy.FirstInFirstOut
                        ? SchedulingStrategy.PriorityDistance : SchedulingStrategy.FirstInFirstOut);
                    break;
                case KeyCode.LeftBracket: CycleRobot(-1); break;
                case KeyCode.RightBracket: CycleRobot(1); break;
            }
        }

        private void CycleRobot(int direction)
        {
            if (Sim == null || Sim.Robots.Count == 0) return;
            int count = Sim.Robots.Count;
            int current = game.SelectedRobotId > 0 ? game.SelectedRobotId - 1 : (direction > 0 ? -1 : 0);
            int next = ((current + direction) % count + count) % count;
            game.SelectRobot(Sim.Robots[next].Id);
        }

        // =====================================================================
        //  Top bar
        // =====================================================================

        private void DrawTopBar()
        {
            UITheme.Fill(topBar, UITheme.Panel);
            UITheme.Fill(new Rect(0, topBar.yMax - 2, vw, 2), UITheme.Yellow);

            // Brand
            UITheme.Fill(new Rect(14, 12, 36, 36), UITheme.Yellow);
            UITheme.Label(new Rect(14, 12, 36, 36), "<b>IQ</b>", UITheme.Centered, UITheme.Background);
            UITheme.Label(new Rect(60, 9, 240, 24), "<b>WarehouseIQ</b>", UITheme.Title, UITheme.Text);
            UITheme.Label(new Rect(60, 34, 260, 18), "DC-7 Operations Console", UITheme.SmallMuted);

            var sim = Sim;
            if (sim == null) return;

            // Shift clock
            float x = 290;
            UITheme.Label(new Rect(x, 8, 200, 14), "SHIFT TIME REMAINING", UITheme.KpiLabel);
            Color clockColor = sim.TimeRemaining < 60f ? UITheme.Warning : UITheme.Text;
            UITheme.Label(new Rect(x, 22, 90, 26), GameManager.FormatClock(sim.TimeRemaining), UITheme.KpiValue, clockColor);
            UITheme.Label(new Rect(x + 86, 26, 120, 18), sim.Config.Difficulty.ToString().ToUpperInvariant(), UITheme.Header, UITheme.Yellow);
            UITheme.ProgressBar(new Rect(x, 48, 190, 4), sim.Time / sim.Config.ShiftDuration, UITheme.Accent);

            // Controls, laid out right-to-left from the edge.
            float right = vw - 12;
            float h = 34, y = 13;

            right -= 58;
            if (GUI.Button(new Rect(right, y, 58, h), "Menu", UITheme.Button)) { game.ReturnToMenu(); return; }
            right -= 46;
            if (GUI.Button(new Rect(right, y, 42, h), "?", ShowHelp ? UITheme.ButtonActive : UITheme.Button)) ShowHelp = !ShowHelp;
            right -= 98;
            if (GUI.Button(new Rect(right, y, 94, h), "Block Lane", game.LaneBlockMode ? UITheme.ButtonActive : UITheme.Button))
                game.LaneBlockMode = !game.LaneBlockMode;
            right -= 74;
            if (GUI.Button(new Rect(right, y, 70, h), "Paths", game.ShowPaths ? UITheme.ButtonActive : UITheme.Button))
                game.ShowPaths = !game.ShowPaths;

            right -= 16 + 236;
            UITheme.Label(new Rect(right, 0, 236, 13), "SCHEDULING", UITheme.KpiLabel);
            bool fifo = sim.Scheduler.Strategy == SchedulingStrategy.FirstInFirstOut;
            if (GUI.Button(new Rect(right, y, 76, h), "FIFO", fifo ? UITheme.ButtonActive : UITheme.Button))
                game.ChangeStrategy(SchedulingStrategy.FirstInFirstOut);
            if (GUI.Button(new Rect(right + 78, y, 158, h), "Priority + Distance", !fifo ? UITheme.ButtonActive : UITheme.Button))
                game.ChangeStrategy(SchedulingStrategy.PriorityDistance);

            right -= 16 + 5 * 42;
            UITheme.Label(new Rect(right, 0, 200, 13), "SIM SPEED", UITheme.KpiLabel);
            string[] labels = { "0.5x", "1x", "2x", "4x", "8x" };
            for (int i = 0; i < labels.Length; i++)
                if (GUI.Button(new Rect(right + i * 42, y, 40, h), labels[i], game.SpeedIndex == i ? UITheme.ButtonActive : UITheme.Button))
                    game.SetSpeedIndex(i);

            right -= 16 + 84;
            if (GUI.Button(new Rect(right, y, 84, h), "Restart", UITheme.Button)) game.RestartShift();
            right -= 92;
            bool paused = game.Phase == GamePhase.Paused;
            if (GUI.Button(new Rect(right, y, 88, h), paused ? "Resume" : "Pause", paused ? UITheme.ButtonPrimary : UITheme.Button))
                game.TogglePause();

            // Status pill
            if (right - 110 > 500)
            {
                string status = game.Phase == GamePhase.Results ? "SHIFT ENDED" : paused ? "PAUSED" : "LIVE";
                Color statusColor = game.Phase == GamePhase.Results ? UITheme.AccentDark : paused ? UITheme.Warning : UITheme.Success;
                UITheme.PillLabel(new Rect(right - 96, 22, 84, 18), status, statusColor);
            }
        }

        // =====================================================================
        //  Left panel: orders + inventory
        // =====================================================================

        private void DrawPanelFrame(Rect r, string title)
        {
            UITheme.Fill(r, UITheme.Panel);
            UITheme.Fill(new Rect(r.x, r.y, r.width, 30), UITheme.PanelHeader);
            UITheme.Fill(new Rect(r.x, r.y, 3, 30), UITheme.Yellow);
            UITheme.Label(new Rect(r.x + 12, r.y, r.width - 20, 30), title, UITheme.Header, UITheme.Text);
        }

        private void DrawOrdersPanel()
        {
            var sim = Sim;
            if (sim == null) return;
            var r = leftPanel;
            DrawPanelFrame(r, "ORDER MANAGEMENT");

            var all = sim.Orders.AllOrders;
            var lists = new Dictionary<OrdersTab, List<WarehouseOrder>>
            {
                { OrdersTab.Pending, new List<WarehouseOrder>(sim.Orders.PendingOrders) },
                { OrdersTab.Active, new List<WarehouseOrder>() },
                { OrdersTab.Completed, new List<WarehouseOrder>() },
                { OrdersTab.Overdue, new List<WarehouseOrder>() }
            };
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var o = all[i];
                if (o.Status == OrderStatus.Assigned || o.Status == OrderStatus.InTransit) lists[OrdersTab.Active].Add(o);
                if (o.Status == OrderStatus.Completed) lists[OrdersTab.Completed].Add(o);
                if (o.IsOverdueAt(sim.Time)) lists[OrdersTab.Overdue].Add(o);
            }
            // Pending: most urgent first, so the player sees what needs attention.
            lists[OrdersTab.Pending].Sort((a, b) => a.Deadline.CompareTo(b.Deadline));

            float tabW = (r.width - 20) / 4f;
            string[] names = { "Pending", "Active", "Done", "Overdue" };
            for (int i = 0; i < 4; i++)
            {
                var tab = (OrdersTab)i;
                var tr = new Rect(r.x + 10 + i * tabW, r.y + 38, tabW - 4, 36);
                if (GUI.Button(tr, "", ActiveTab == tab ? UITheme.ButtonActive : UITheme.Button)) ActiveTab = tab;
                Color countColor = tab == OrdersTab.Overdue && lists[tab].Count > 0 ? UITheme.Danger : UITheme.Text;
                UITheme.Label(new Rect(tr.x, tr.y + 3, tr.width, 18), "<b>" + lists[tab].Count + "</b>", UITheme.Centered, countColor);
                UITheme.Label(new Rect(tr.x, tr.y + 19, tr.width, 14), names[i], UITheme.Centered, ActiveTab == tab ? Color.white : UITheme.TextMuted);
            }

            var list = lists[ActiveTab];
            var listArea = new Rect(r.x + 10, r.y + 82, r.width - 20, r.height - 82 - 150);
            UITheme.Fill(listArea, UITheme.PanelInset);
            const float rowH = 46f;
            var content = new Rect(0, 0, listArea.width - 16, Mathf.Max(listArea.height, list.Count * rowH));
            orderScroll = GUI.BeginScrollView(listArea, orderScroll, content, false, false);
            if (list.Count == 0)
                UITheme.Label(new Rect(10, 10, content.width - 20, 20), "No " + names[(int)ActiveTab].ToLowerInvariant() + " orders.", UITheme.SmallMuted);
            int firstVisible = Mathf.Max(0, Mathf.FloorToInt(orderScroll.y / rowH));
            int lastVisible = Mathf.Min(list.Count - 1, firstVisible + Mathf.CeilToInt(listArea.height / rowH) + 1);
            for (int i = firstVisible; i <= lastVisible; i++) DrawOrderRow(new Rect(0, i * rowH, content.width, rowH - 3), list[i], sim);
            GUI.EndScrollView();

            DrawInventory(new Rect(r.x + 10, r.yMax - 142, r.width - 20, 132), sim);
        }

        private void DrawOrderRow(Rect row, WarehouseOrder o, ShiftSimulation sim)
        {
            bool high = o.Priority == OrderPriority.High;
            bool overdue = o.IsOverdueAt(sim.Time);
            UITheme.Fill(row, new Color(0.07f, 0.11f, 0.19f, 1f));
            UITheme.Fill(new Rect(row.x, row.y, 3, row.height), high ? UITheme.Danger : UITheme.Accent);

            UITheme.Label(new Rect(row.x + 10, row.y + 4, 90, 18), o.Code, UITheme.BodyBold);
            if (high) UITheme.PillLabel(new Rect(row.x + 92, row.y + 6, o.ExpeditedByPlayer ? 66 : 40, 14), o.ExpeditedByPlayer ? "EXPEDITED" : "HIGH", UITheme.Danger);
            string route = o.PackageLocation.Id + "  >  Dock " + (o.DestinationDockIndex + 1);
            string who = o.AssignedRobotId > 0 && !o.IsCompleted ? "   AMR-" + o.AssignedRobotId.ToString("00") : "";
            UITheme.Label(new Rect(row.x + 10, row.y + 23, 210, 16), route + who, UITheme.SmallMuted);

            string timeText;
            Color timeColor;
            if (o.IsCompleted)
            {
                timeText = o.FulfillmentTime.ToString("0") + "s" + (o.WasDeliveredLate ? " late" : "");
                timeColor = o.WasDeliveredLate ? UITheme.Warning : UITheme.Success;
            }
            else
            {
                float left = o.Deadline - sim.Time;
                timeText = overdue ? "+" + GameManager.FormatClock(-left) : GameManager.FormatClock(left);
                timeColor = overdue ? UITheme.Danger : left < 20f ? UITheme.Warning : UITheme.Text;
            }

            bool canExpedite = !o.IsCompleted && !high;
            float timeX = canExpedite ? row.xMax - 128 : row.xMax - 66;
            UITheme.Label(new Rect(timeX, row.y + 4, 56, 18), timeText, UITheme.RightAligned, timeColor);
            if (!o.IsCompleted)
            {
                float used = Mathf.Clamp01((sim.Time - o.CreatedAt) / Mathf.Max(1f, o.DeadlineWindow));
                UITheme.ProgressBar(new Rect(timeX, row.y + 28, 56, 4), used, overdue ? UITheme.Danger : used > 0.75f ? UITheme.Warning : UITheme.Success);
            }
            if (canExpedite && GUI.Button(new Rect(row.xMax - 66, row.y + 9, 60, 24), "Expedite", UITheme.ButtonSmall))
                game.ExpediteOrder(o.Id);
        }

        private void DrawInventory(Rect r, ShiftSimulation sim)
        {
            var inv = sim.Inventory;
            UITheme.Fill(r, UITheme.PanelInset);
            UITheme.Label(new Rect(r.x + 10, r.y + 6, r.width, 16), "INVENTORY", UITheme.Header);
            int locations = inv.Locations.Count;
            int stock = inv.TotalStock, available = inv.TotalAvailable, empty = inv.EmptyLocations;
            float colW = (r.width - 20) / 3f;
            KpiSmall(new Rect(r.x + 10, r.y + 26, colW, 40), "UNITS IN STOCK", stock.ToString());
            KpiSmall(new Rect(r.x + 10 + colW, r.y + 26, colW, 40), "UNRESERVED", available.ToString());
            KpiSmall(new Rect(r.x + 10 + 2 * colW, r.y + 26, colW, 40), "PICKED", inv.TotalPicked.ToString());
            UITheme.Label(new Rect(r.x + 10, r.y + 72, r.width - 20, 16),
                "Storage slots occupied: " + (locations - empty) + " / " + locations, UITheme.SmallMuted);
            UITheme.ProgressBar(new Rect(r.x + 10, r.y + 92, r.width - 20, 8), (locations - empty) / (float)Mathf.Max(1, locations), UITheme.Accent);
            int delivered = sim.Analytics.Completed;
            UITheme.Label(new Rect(r.x + 10, r.y + 106, r.width - 20, 16),
                "Packages delivered: " + delivered + "    Reserved for orders: " + (stock - available), UITheme.SmallMuted);
        }

        private void KpiSmall(Rect r, string label, string value)
        {
            UITheme.Label(new Rect(r.x, r.y, r.width, 14), label, UITheme.KpiLabel);
            UITheme.Label(new Rect(r.x, r.y + 14, r.width, 24), value, UITheme.KpiValue);
        }

        // =====================================================================
        //  Right panel: analytics
        // =====================================================================

        private void DrawAnalyticsPanel()
        {
            var sim = Sim;
            if (sim == null) return;
            var r = rightPanel;
            DrawPanelFrame(r, "REAL-TIME ANALYTICS");
            var m = sim.Analytics.Snapshot();

            float tileW = (r.width - 26) / 3f, tileH = 50f;
            float x0 = r.x + 10, y0 = r.y + 38;
            var tiles = new (string label, string value, Color color, float? bar)[]
            {
                ("RECEIVED", m.OrdersReceived.ToString(), UITheme.Text, null),
                ("COMPLETED", m.OrdersCompleted.ToString(), UITheme.Success, null),
                ("PENDING", m.OrdersPending.ToString(), m.OrdersPending > 8 ? UITheme.Warning : UITheme.Text, null),
                ("OVERDUE", m.OrdersOverdue.ToString(), m.OrdersOverdue > 0 ? UITheme.Danger : UITheme.Text, null),
                ("ACTIVE ROBOTS", m.ActiveRobots + " / " + sim.Robots.Count, UITheme.Text, null),
                ("AVG BATTERY", m.AverageBattery.ToString("0") + "%", UITheme.BatteryColor(m.AverageBattery), m.AverageBattery / 100f),
                ("FULFILL TIME", m.OrdersCompleted > 0 ? m.AverageFulfillmentTime.ToString("0.0") + "s" : "--", UITheme.Text, null),
                ("THROUGHPUT", m.ThroughputPerMinute.ToString("0.0") + "/min", UITheme.Text, null),
                ("UTILIZATION", m.Utilization.ToString("0") + "%", UITheme.Text, m.Utilization / 100f),
                ("COMPLETION", m.CompletionRate.ToString("0") + "%", m.CompletionRate >= sim.Config.TargetCompletionRate ? UITheme.Success : UITheme.Warning, m.CompletionRate / 100f),
                ("ON TIME", m.OrdersCompleted > 0 ? m.OnTimeRate.ToString("0") + "%" : "--", m.OnTimeRate >= sim.Config.TargetOnTimeRate || m.OrdersCompleted == 0 ? UITheme.Success : UITheme.Danger, m.OnTimeRate / 100f),
                ("SCORE", m.Score.ToString("N0"), UITheme.Yellow, null),
            };
            for (int i = 0; i < tiles.Length; i++)
            {
                int col = i % 3, row = i / 3;
                var tr = new Rect(x0 + col * (tileW + 3), y0 + row * (tileH + 3), tileW, tileH);
                UITheme.Fill(tr, UITheme.PanelInset);
                UITheme.Label(new Rect(tr.x + 8, tr.y + 5, tr.width - 10, 12), tiles[i].label, UITheme.KpiLabel);
                UITheme.Label(new Rect(tr.x + 8, tr.y + 18, tr.width - 10, 24), tiles[i].value, UITheme.KpiValue, tiles[i].color);
                if (tiles[i].bar.HasValue)
                    UITheme.ProgressBar(new Rect(tr.x + 8, tr.yMax - 7, tr.width - 16, 3), tiles[i].bar.Value, tiles[i].color, UITheme.Line);
            }

            float y = y0 + 4 * (tileH + 3) + 6;
            DrawTargets(new Rect(r.x + 10, y, r.width - 20, 56), m, sim);
            y += 62;
            DrawThroughputChart(new Rect(r.x + 10, y, r.width - 20, 118), sim);
            y += 124;
            DrawEventLog(new Rect(r.x + 10, y, r.width - 20, r.yMax - y - 10));
        }

        private void DrawTargets(Rect r, MetricsSnapshot m, ShiftSimulation sim)
        {
            UITheme.Fill(r, UITheme.PanelInset);
            UITheme.Label(new Rect(r.x + 8, r.y + 4, r.width, 14), "SHIFT TARGETS", UITheme.KpiLabel);
            float half = (r.width - 24) / 2f;
            TargetBar(new Rect(r.x + 8, r.y + 20, half, 30), "Delivered", m.CompletionRate, sim.Config.TargetCompletionRate, m.OrdersReceived > 0);
            TargetBar(new Rect(r.x + 16 + half, r.y + 20, half, 30), "On time", m.OnTimeRate, sim.Config.TargetOnTimeRate, m.OrdersCompleted > 0);
        }

        private void TargetBar(Rect r, string name, float value, float target, bool hasData)
        {
            bool ok = value >= target;
            Color c = !hasData ? UITheme.TextMuted : ok ? UITheme.Success : UITheme.Danger;
            UITheme.Label(new Rect(r.x, r.y, r.width, 14), name + "  " + (hasData ? value.ToString("0") + "%" : "--") + "  (goal " + target.ToString("0") + "%)", UITheme.Small, c);
            var bar = new Rect(r.x, r.y + 18, r.width, 7);
            UITheme.ProgressBar(bar, value / 100f, c, UITheme.Line);
            UITheme.Fill(new Rect(bar.x + bar.width * target / 100f - 1, bar.y - 2, 2, bar.height + 4), UITheme.Yellow);
        }

        /// <summary>Bar chart of deliveries per 30 s window, built from the analytics history samples.</summary>
        private void DrawThroughputChart(Rect r, ShiftSimulation sim)
        {
            UITheme.Fill(r, UITheme.PanelInset);
            UITheme.Label(new Rect(r.x + 8, r.y + 4, r.width, 14), "DELIVERIES PER 30 S   <color=#3D7BFF>-- avg fleet battery</color>", UITheme.KpiLabel);
            var history = sim.Analytics.History;
            const int bucketSamples = 6; // 6 samples x 5 s = 30 s
            int buckets = Mathf.CeilToInt(sim.Config.ShiftDuration / (AnalyticsTracker.SampleInterval * bucketSamples));
            var chart = new Rect(r.x + 8, r.y + 22, r.width - 16, r.height - 30);
            UITheme.Fill(new Rect(chart.x, chart.yMax, chart.width, 1), UITheme.Line);
            float barW = chart.width / buckets;
            var values = new int[buckets];
            int maxValue = 4;
            for (int b = 0; b < buckets; b++)
            {
                int start = b * bucketSamples, end = Mathf.Min(history.Count - 1, (b + 1) * bucketSamples);
                if (start >= history.Count) break;
                values[b] = history[end].OrdersCompleted - history[start].OrdersCompleted;
                maxValue = Mathf.Max(maxValue, values[b]);
            }
            for (int b = 0; b < buckets; b++)
            {
                float h = chart.height * values[b] / maxValue;
                UITheme.Fill(new Rect(chart.x + b * barW + 1, chart.yMax - h, barW - 2, h), UITheme.Accent);
            }
            // Battery overlay as dots (0-100% mapped to chart height).
            for (int i = 0; i < history.Count; i += 2)
            {
                float t = history[i].Time / sim.Config.ShiftDuration;
                float by = chart.yMax - chart.height * history[i].AverageBattery / 100f;
                UITheme.Fill(new Rect(chart.x + t * chart.width - 1, by - 1, 3, 3), new Color(0.44f, 0.66f, 1f, 1f));
            }
            UITheme.Label(new Rect(chart.xMax - 40, chart.y, 40, 12), "max " + maxValue, UITheme.SmallMuted);
        }

        private void DrawEventLog(Rect r)
        {
            if (r.height < 30) return;
            UITheme.Fill(r, UITheme.PanelInset);
            UITheme.Label(new Rect(r.x + 8, r.y + 4, r.width, 14), "OPERATIONS LOG", UITheme.KpiLabel);
            var log = game.EventLog;
            int lines = Mathf.Min(log.Count, Mathf.FloorToInt((r.height - 22) / 16f));
            for (int i = 0; i < lines; i++)
            {
                string line = log[i];
                Color c = line.Contains("OVERDUE") || line.Contains("Cannot") ? UITheme.Danger
                        : line.Contains("low battery") ? UITheme.Warning
                        : line.Contains("delivered") ? UITheme.Text : UITheme.TextMuted;
                UITheme.Label(new Rect(r.x + 8, r.y + 20 + i * 16, r.width - 16, 16), line, UITheme.Small, c);
            }
        }

        // =====================================================================
        //  Bottom panel: fleet cards + selected robot
        // =====================================================================

        private void DrawFleetPanel()
        {
            var sim = Sim;
            if (sim == null) return;
            var r = bottomPanel;
            UITheme.Fill(r, UITheme.Panel);
            UITheme.Fill(new Rect(r.x, r.y, 3, r.height), UITheme.Yellow);
            UITheme.Label(new Rect(r.x + 12, r.y + 6, 300, 16), "ROBOT FLEET   <color=#5A6A85>click a card or robot to inspect</color>", UITheme.Header, UITheme.Text);

            float detailW = Mathf.Min(470f, r.width * 0.34f);
            float cardsW = r.width - detailW - 24;
            int n = sim.Robots.Count;
            float cardW = Mathf.Min(190f, (cardsW - (n - 1) * 6) / n);
            for (int i = 0; i < n; i++)
                DrawRobotCard(new Rect(r.x + 12 + i * (cardW + 6), r.y + 26, cardW, r.height - 34), sim.Robots[i], sim);

            DrawRobotDetail(new Rect(r.xMax - detailW - 8, r.y + 8, detailW, r.height - 16), sim);
        }

        private void DrawRobotCard(Rect r, RobotAgent robot, ShiftSimulation sim)
        {
            bool selected = game.SelectedRobotId == robot.Id;
            if (GUI.Button(r, "", selected ? UITheme.ButtonActive : UITheme.Button)) game.SelectRobot(selected ? -1 : robot.Id);
            var view = warehouseView != null ? warehouseView.FindRobotView(robot.Id) : null;
            Color robotColor = view != null ? view.RobotColor : UITheme.Text;
            UITheme.Fill(new Rect(r.x, r.y, r.width, 3), robotColor);
            UITheme.Label(new Rect(r.x + 8, r.y + 7, 80, 18), robot.Name, UITheme.BodyBold);
            Color sc = UITheme.StateColor(robot.State, robot.Battery);
            UITheme.PillLabel(new Rect(r.xMax - 82, r.y + 9, 74, 15), UITheme.ShortState(robot.State), sc * 0.75f);

            UITheme.Label(new Rect(r.x + 8, r.y + 30, 60, 14), "BATTERY", UITheme.KpiLabel);
            UITheme.Label(new Rect(r.xMax - 48, r.y + 28, 40, 16), Mathf.RoundToInt(robot.Battery) + "%", UITheme.RightAligned, UITheme.BatteryColor(robot.Battery));
            UITheme.ProgressBar(new Rect(r.x + 8, r.y + 46, r.width - 16, 6), robot.Battery / 100f, UITheme.BatteryColor(robot.Battery), UITheme.Line);

            string task = robot.CurrentOrder != null ? robot.CurrentOrder.Code + (robot.IsCarryingPackage ? " (loaded)" : "")
                        : robot.LogicalState == RobotState.ReturningToCharger || robot.State == RobotState.Charging
                            ? (robot.AssignedCharger != null ? "Charger " + (robot.AssignedCharger.Index + 1) : "Charger queue")
                            : "No task";
            UITheme.Label(new Rect(r.x + 8, r.y + 58, r.width - 16, 16), task, UITheme.Small);
            UITheme.Label(new Rect(r.x + 8, r.y + 74, r.width - 16, 14), "Delivered " + robot.OrdersDelivered + "  |  " + robot.CellsTravelled + " m", UITheme.SmallMuted);
        }

        private void DrawRobotDetail(Rect r, ShiftSimulation sim)
        {
            UITheme.Fill(r, UITheme.PanelInset);
            var robot = game.SelectedRobot;
            if (robot == null)
            {
                UITheme.Label(new Rect(r.x + 12, r.y + 10, r.width - 20, 18), "ROBOT DETAILS", UITheme.KpiLabel);
                UITheme.Label(new Rect(r.x + 12, r.y + 34, r.width - 24, 18), "Select a robot to see its task, route and statistics.", UITheme.SmallMuted);
                UITheme.Label(new Rect(r.x + 12, r.y + 54, r.width - 24, 18), "Tip: press [ and ] to cycle robots, C to send one to charge.", UITheme.SmallMuted);
                return;
            }
            UITheme.Label(new Rect(r.x + 12, r.y + 6, 200, 20), "<b>" + robot.Name + "</b>   " + RobotStateMachine.DisplayName(robot.State), UITheme.Body, UITheme.StateColor(robot.State, robot.Battery));
            UITheme.Label(new Rect(r.x + 12, r.y + 26, r.width - 150, 16), robot.StatusDetail, UITheme.Small);
            float util = AnalyticsTracker.SafeRatio(robot.BusyTime, sim.Time) * 100f;
            string destination = robot.Destination.HasValue ? robot.Destination.Value.ToString() : "-";
            UITheme.Label(new Rect(r.x + 12, r.y + 46, r.width - 150, 16),
                "Cell " + robot.Cell + "   Destination " + destination + "   Path " + robot.RemainingPathLength + " cells", UITheme.SmallMuted);
            UITheme.Label(new Rect(r.x + 12, r.y + 64, r.width - 150, 16),
                "Speed " + robot.Speed.ToString("0.0") + " cells/s   Utilization " + util.ToString("0") + "%   Re-routes " + robot.Reroutes, UITheme.SmallMuted);
            UITheme.Label(new Rect(r.x + 12, r.y + 82, r.width - 150, 16),
                "Charge visits " + robot.ChargeVisits + "   Waiting " + robot.WaitingTime.ToString("0") + "s   Carrying: " + (robot.IsCarryingPackage ? "yes" : "no"), UITheme.SmallMuted);

            bool canCharge = robot.State != RobotState.Charging && robot.LogicalState != RobotState.ReturningToCharger && !robot.ChargeRequested;
            GUI.enabled = canCharge && game.Phase != GamePhase.Results;
            if (GUI.Button(new Rect(r.xMax - 132, r.y + 10, 122, 34), robot.ChargeRequested ? "Charge queued" : "Send to Charger", UITheme.ButtonPrimarySmall))
                game.SendSelectedRobotToCharge();
            GUI.enabled = true;
            if (GUI.Button(new Rect(r.xMax - 132, r.y + 52, 122, 26), "Deselect", UITheme.Button)) game.SelectRobot(-1);
        }

        // =====================================================================
        //  World-space labels (robots, docks, chargers)
        // =====================================================================

        private void DrawWorldLabels()
        {
            var sim = Sim;
            if (sim == null || cameraRig == null) return;
            for (int i = 0; i < sim.Docks.Count; i++)
                WorldTag(WarehouseView.CellToWorld(sim.Docks[i], 0.2f), "DOCK " + (i + 1), new Color(0.1f, 0.2f, 0.45f, 0.9f), 52);
            foreach (var c in sim.Chargers)
                WorldTag(WarehouseView.CellToWorld(c.Cell, 0.2f), "CHG " + (c.Index + 1), new Color(0.08f, 0.35f, 0.2f, 0.9f), 44);
            if (warehouseView == null) return;
            foreach (var view in warehouseView.RobotViews)
            {
                var robot = view.Agent;
                bool selected = robot.Id == game.SelectedRobotId;
                Color bg = UITheme.StateColor(robot.State, robot.Battery) * 0.7f;
                bg.a = 0.92f;
                WorldTag(view.transform.position + Vector3.up * 1.25f, robot.Id.ToString("00") + (selected ? "  " + Mathf.RoundToInt(robot.Battery) + "%" : ""), bg, selected ? 56 : 24);
            }
        }

        private void WorldTag(Vector3 world, string text, Color background, float width)
        {
            Vector3 sp = cameraRig.Camera.WorldToScreenPoint(world);
            if (sp.z < 0) return;
            var p = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
            var rect = new Rect(p.x - width / 2f, p.y - 8, width, 15);
            if (leftPanel.Overlaps(rect) || rightPanel.Overlaps(rect) || bottomPanel.Overlaps(rect) || topBar.Overlaps(rect)) return;
            UITheme.Fill(rect, background);
            GUI.Label(rect, text, UITheme.WorldLabel);
        }

        // =====================================================================
        //  Overlays: paused, lane mode, results, help, main menu
        // =====================================================================

        private void DrawPausedBanner()
        {
            var rect = new Rect((leftPanel.xMax + rightPanel.x) / 2f - 160, 82, 320, 40);
            UITheme.Fill(rect, new Color(0.98f, 0.74f, 0.16f, 0.95f));
            UITheme.Label(rect, "<b>PAUSED</b>  -  press Space to resume", UITheme.Centered, UITheme.Background);
        }

        private void DrawLaneModeBanner()
        {
            var rect = new Rect((leftPanel.xMax + rightPanel.x) / 2f - 230, game.Phase == GamePhase.Paused ? 128 : 82, 460, 40);
            UITheme.Fill(rect, new Color(0.92f, 0.45f, 0.1f, 0.95f));
            UITheme.Label(rect, "<b>LANE CONTROL</b>  -  click a floor lane to close / reopen it  (Esc to exit)", UITheme.Centered, Color.white);
        }

        private void DrawResults()
        {
            var res = game.LastResult;
            if (res == null) return;
            UITheme.Fill(new Rect(0, 0, vw, vh), new Color(0f, 0f, 0f, 0.55f));
            var card = new Rect(vw / 2f - 400, 80, 800, 700);
            UITheme.Fill(card, UITheme.Panel);
            UITheme.Outline(card, UITheme.Line, 1f);
            Color banner = res.Won ? UITheme.Success : UITheme.Danger;
            UITheme.Fill(new Rect(card.x, card.y, card.width, 86), banner * 0.85f);
            UITheme.Label(new Rect(card.x, card.y + 10, card.width, 40), res.Won ? "SHIFT TARGETS MET" : "SHIFT TARGETS MISSED", UITheme.CenteredBig, Color.white);
            UITheme.Label(new Rect(card.x, card.y + 52, card.width, 22), res.Rating + "   |   " + res.Difficulty + " difficulty   |   " + UITheme.StrategyLabel(res.Strategy) + " scheduling", UITheme.Centered, Color.white);

            float y = card.y + 104;
            UITheme.Label(new Rect(card.x + 40, y, 300, 20), "FINAL SCORE", UITheme.KpiLabel);
            UITheme.Label(new Rect(card.x + 40, y + 16, 300, 44), "<size=40><b>" + res.FinalScore.ToString("N0") + "</b></size>", UITheme.Body, UITheme.Yellow);
            if (game.LastResultWasHighScore)
                UITheme.PillLabel(new Rect(card.x + 260, y + 30, 130, 22), "NEW HIGH SCORE", UITheme.Yellow * 0.9f);
            var profile = game.Profile;
            UITheme.Label(new Rect(card.x + 440, y + 4, 320, 18), "Best score " + profile.HighScore.ToString("N0") + "    Shifts won " + profile.ShiftsWon + " / " + profile.ShiftsPlayed, UITheme.SmallMuted);
            UITheme.Label(new Rect(card.x + 440, y + 22, 320, 18), "Best completion " + profile.BestCompletionRate.ToString("0") + "%    Best avg delivery " + (profile.BestAverageDeliveryTime > 0 ? profile.BestAverageDeliveryTime.ToString("0.0") + "s" : "--"), UITheme.SmallMuted);

            y += 76;
            var rows = new (string, string, string, bool?)[]
            {
                ("Orders received", res.OrdersReceived.ToString(), "", null),
                ("Orders completed", res.OrdersCompleted.ToString(), "", null),
                ("Missed orders (not delivered)", res.OrdersMissed.ToString(), "", null),
                ("Completion rate", res.CompletionRate.ToString("0.0") + "%", "goal " + res.TargetCompletionRate.ToString("0") + "%", res.CompletionRate >= res.TargetCompletionRate),
                ("On-time rate", res.OnTimeRate.ToString("0.0") + "%", "goal " + res.TargetOnTimeRate.ToString("0") + "%", res.OnTimeRate >= res.TargetOnTimeRate),
                ("Late deliveries", res.LateDeliveries.ToString(), "", null),
                ("Average delivery time", res.AverageDeliveryTime.ToString("0.0") + " s", "", null),
                ("Throughput", res.ThroughputPerMinute.ToString("0.00") + " orders/min", "", null),
                ("Robot utilization", res.Utilization.ToString("0.0") + "%", "", null),
                ("Distance travelled", res.TotalCellsTravelled + " m", "", null),
                ("Re-routes / side-steps", res.Reroutes + " / " + res.Sidesteps, "", null),
            };
            for (int i = 0; i < rows.Length; i++)
            {
                var rr = new Rect(card.x + 40, y + i * 26, card.width - 80, 24);
                UITheme.Fill(rr, i % 2 == 0 ? UITheme.PanelInset : new Color(0.06f, 0.09f, 0.16f, 1f));
                UITheme.Label(new Rect(rr.x + 12, rr.y, 320, 24), rows[i].Item1, UITheme.Body);
                UITheme.Label(new Rect(rr.x + 330, rr.y, 200, 24), "<b>" + rows[i].Item2 + "</b>", UITheme.Body);
                if (rows[i].Item4.HasValue)
                {
                    bool ok = rows[i].Item4.Value;
                    UITheme.PillLabel(new Rect(rr.xMax - 150, rr.y + 4, 140, 16), (ok ? "PASS  " : "FAIL  ") + rows[i].Item3, ok ? UITheme.Success * 0.8f : UITheme.Danger * 0.85f);
                }
            }
            y += rows.Length * 26 + 14;

            UITheme.Label(new Rect(card.x + 40, y, 400, 16), "PER-ROBOT DELIVERIES", UITheme.KpiLabel);
            y += 18;
            float colW = (card.width - 80) / Mathf.Max(1, res.Robots.Count);
            for (int i = 0; i < res.Robots.Count; i++)
            {
                var rs = res.Robots[i];
                var cr = new Rect(card.x + 40 + i * colW, y, colW - 6, 40);
                UITheme.Fill(cr, UITheme.PanelInset);
                UITheme.Label(new Rect(cr.x + 8, cr.y + 3, cr.width, 16), "AMR-" + rs.RobotId.ToString("00") + "  <b>" + rs.OrdersDelivered + "</b>", UITheme.Small);
                UITheme.Label(new Rect(cr.x + 8, cr.y + 20, cr.width, 16), rs.CellsTravelled + " m, " + rs.ChargeVisits + " charge", UITheme.SmallMuted);
            }

            float by = card.yMax - 62;
            if (GUI.Button(new Rect(card.x + 40, by, 220, 44), "Restart Shift", UITheme.ButtonPrimary)) game.RestartShift();
            if (GUI.Button(new Rect(card.x + 272, by, 200, 44), "Change Settings", UITheme.Button)) game.ReturnToMenu();
            if (GUI.Button(new Rect(card.x + 484, by, 276, 44), "Export Shift Report (CSV)", UITheme.Button)) game.ExportReport();
            if (!string.IsNullOrEmpty(game.LastExportPath))
                UITheme.Label(new Rect(card.x + 40, by - 22, card.width - 80, 16), "Saved: " + game.LastExportPath, UITheme.SmallMuted);
        }

        private void DrawHelp()
        {
            var r = new Rect(vw / 2f - 330, 110, 660, 560);
            UITheme.Fill(new Rect(0, 0, vw, vh), new Color(0f, 0f, 0f, 0.45f));
            UITheme.Fill(r, UITheme.Panel);
            UITheme.Outline(r, UITheme.Yellow, 2f);
            UITheme.Label(new Rect(r.x + 24, r.y + 14, 400, 30), "<b>Operations Manual</b>", UITheme.Title);
            string[] lines =
            {
                "<b>Goal</b>  Deliver enough orders on time before the shift ends (see SHIFT TARGETS).",
                "",
                "<b>Space</b>  Pause / resume                <b>R</b>  Restart shift",
                "<b>1 - 5</b>  Simulation speed 0.5x to 8x   <b>Tab</b>  Switch scheduling strategy",
                "<b>Left click</b>  Select a robot            <b>[ / ]</b>  Cycle through robots",
                "<b>C</b>  Send selected robot to a charger   <b>P</b>  Show / hide A* routes",
                "<b>B</b>  Lane control: click lanes to close or reopen them",
                "<b>Mouse wheel</b>  Zoom    <b>Right-drag / WASD</b>  Pan camera",
                "<b>U</b>  Hide the interface (photo mode)    <b>M</b>  Mute audio    <b>H</b>  This help",
                "",
                "<b>Expedite</b> an order in the queue to make it high priority.",
                "<b>Status colors</b>:  <color=#1A9A40>green</color> working,  <color=#F0A010>yellow</color> waiting for traffic,",
                "<color=#FF6A10>orange</color> heading to charge,  <color=#2A70FF>blue</color> charging,  grey idle,  <color=#E02020>red blink</color> low battery.",
                "Narrow aisles are <b>one-way</b> (yellow arrows) so robots never meet head-on.",
                "Robots will not take an order unless their battery can cover the whole trip",
                "plus the drive to a charger and a safety reserve.",
            };
            for (int i = 0; i < lines.Length; i++)
                UITheme.Label(new Rect(r.x + 24, r.y + 60 + i * 26, r.width - 48, 24), lines[i], UITheme.Body);
            if (GUI.Button(new Rect(r.xMax - 140, r.yMax - 54, 116, 36), "Close", UITheme.ButtonActive)) ShowHelp = false;
        }

        private void DrawMainMenu()
        {
            UITheme.Fill(new Rect(0, 0, vw, vh), new Color(0.02f, 0.035f, 0.07f, 0.45f));
            var card = new Rect(vw / 2f - 520, 90, 1040, 720);
            UITheme.Fill(card, UITheme.Panel);
            UITheme.Fill(new Rect(card.x, card.y, card.width, 4), UITheme.Yellow);

            UITheme.Fill(new Rect(card.x + 40, card.y + 36, 64, 64), UITheme.Yellow);
            UITheme.Label(new Rect(card.x + 40, card.y + 36, 64, 64), "<size=28><b>IQ</b></size>", UITheme.Centered, UITheme.Background);
            UITheme.Label(new Rect(card.x + 124, card.y + 34, 600, 44), "<size=40><b>WarehouseIQ</b></size>", UITheme.Body);
            UITheme.Label(new Rect(card.x + 126, card.y + 80, 600, 22), "Autonomous Logistics Simulator", UITheme.Subtitle);
            UITheme.Label(new Rect(card.x + 40, card.y + 120, 960, 40),
                "You are the new operations manager of Distribution Center 7. Direct a fleet of autonomous robots, keep their batteries\ncharged, clear the order queue and hit your service targets before the shift ends.", UITheme.Body, UITheme.TextMuted);

            // ---- Difficulty ----
            float y = card.y + 180;
            UITheme.Label(new Rect(card.x + 40, y, 300, 16), "SHIFT DIFFICULTY", UITheme.KpiLabel);
            y += 22;
            var difficulties = new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };
            for (int i = 0; i < 3; i++)
            {
                var d = difficulties[i];
                var c = ShiftConfig.ForDifficulty(d);
                var br = new Rect(card.x + 40 + i * 210, y, 200, 104);
                bool active = game.SelectedDifficulty == d;
                if (GUI.Button(br, "", active ? UITheme.ButtonActive : UITheme.Button)) game.SelectedDifficulty = d;
                UITheme.Label(new Rect(br.x + 14, br.y + 8, 180, 24), "<b>" + d + "</b>", UITheme.Body, Color.white);
                UITheme.Label(new Rect(br.x + 14, br.y + 32, 180, 16), c.RobotCount + " robots, ~" + Mathf.RoundToInt(c.ExpectedOrderCount) + " orders", UITheme.Small);
                UITheme.Label(new Rect(br.x + 14, br.y + 50, 180, 16), "Deadlines " + c.NormalDeadline + "s / " + c.HighPriorityDeadline + "s (urgent)", UITheme.Small);
                UITheme.Label(new Rect(br.x + 14, br.y + 68, 180, 16), "Goal: " + c.TargetCompletionRate + "% delivered,", UITheme.Small);
                UITheme.Label(new Rect(br.x + 14, br.y + 84, 180, 16), c.TargetOnTimeRate + "% on time", UITheme.Small);
            }

            // ---- Strategy ----
            y += 124;
            UITheme.Label(new Rect(card.x + 40, y, 300, 16), "TASK SCHEDULING STRATEGY", UITheme.KpiLabel);
            y += 22;
            var strategies = new[] { SchedulingStrategy.FirstInFirstOut, SchedulingStrategy.PriorityDistance };
            string[] desc =
            {
                "Oldest order first, first free robot.\nSimple and predictable; ignores urgency.",
                "Scores every robot/order pair by priority,\nurgency, distance and battery margin."
            };
            string[] titles = { "First In, First Out", "Priority + Distance" };
            for (int i = 0; i < 2; i++)
            {
                var br = new Rect(card.x + 40 + i * 315, y, 305, 86);
                bool active = game.SelectedStrategy == strategies[i];
                if (GUI.Button(br, "", active ? UITheme.ButtonActive : UITheme.Button)) game.SelectedStrategy = strategies[i];
                UITheme.Label(new Rect(br.x + 14, br.y + 8, 280, 22), "<b>" + titles[i] + "</b>", UITheme.Body, Color.white);
                var style = new GUIStyle(UITheme.Small) { wordWrap = true, alignment = TextAnchor.UpperLeft };
                UITheme.Label(new Rect(br.x + 14, br.y + 34, 280, 44), desc[i], style);
            }

            // ---- Start ----
            y += 110;
            if (GUI.Button(new Rect(card.x + 40, y, 300, 58), "START SHIFT", UITheme.ButtonPrimary)) game.StartShift();
            UITheme.Label(new Rect(card.x + 356, y + 6, 300, 20), "Press Enter to start", UITheme.SmallMuted);
            UITheme.Label(new Rect(card.x + 356, y + 26, 300, 20), "Press H in-game for the operations manual", UITheme.SmallMuted);
#if !UNITY_WEBGL
            if (GUI.Button(new Rect(card.x + 40, y + 72, 140, 34), "Quit", UITheme.Button)) Application.Quit();
#endif

            // ---- Records ----
            var rec = new Rect(card.x + 700, card.y + 202, 300, 300);
            UITheme.Fill(rec, UITheme.PanelInset);
            UITheme.Label(new Rect(rec.x + 16, rec.y + 12, 260, 16), "SERVICE RECORD", UITheme.KpiLabel);
            var p = game.Profile;
            RecordLine(rec, 0, "High score", p.HighScore.ToString("N0"));
            RecordLine(rec, 1, "Best completion rate", p.BestCompletionRate.ToString("0.0") + "%");
            RecordLine(rec, 2, "Best avg delivery", p.BestAverageDeliveryTime > 0 ? p.BestAverageDeliveryTime.ToString("0.0") + " s" : "--");
            RecordLine(rec, 3, "Shifts played", p.ShiftsPlayed.ToString());
            RecordLine(rec, 4, "Shifts won", p.ShiftsWon.ToString());
            if (p.History.Count > 0)
            {
                var last = p.History[0];
                UITheme.Label(new Rect(rec.x + 16, rec.y + 210, 270, 16), "LAST SHIFT", UITheme.KpiLabel);
                UITheme.Label(new Rect(rec.x + 16, rec.y + 228, 270, 18), last.Difficulty + ", " + UITheme.StrategyLabel(last.Strategy) + ": " + (last.Won ? "won" : "lost"), UITheme.Small);
                UITheme.Label(new Rect(rec.x + 16, rec.y + 246, 270, 18), last.OrdersCompleted + "/" + last.OrdersReceived + " orders, score " + last.FinalScore.ToString("N0"), UITheme.Small);
            }
            UITheme.Label(new Rect(card.x + 40, card.yMax - 34, 960, 18), "CSI 3380 Project 3  |  Unity + C#  |  A* pathfinding, FSM robots, scheduling, analytics", UITheme.SmallMuted);
        }

        private static void RecordLine(Rect rec, int index, string label, string value)
        {
            float y = rec.y + 40 + index * 32;
            UITheme.Label(new Rect(rec.x + 16, y, 170, 22), label, UITheme.Body, UITheme.TextMuted);
            UITheme.Label(new Rect(rec.x + 170, y, 114, 22), value, UITheme.RightAligned);
        }
    }
}
