"""Generates the three documentation diagrams as standalone SVG files (render on GitHub).
Usage (from repository root): python3 Tools/analysis/make_diagrams.py"""
import math, html

FONT = "font-family='Segoe UI, Helvetica, Arial, sans-serif'"
INK, MUTED, LINE, FILL, ACCENT, CORE = "#111827", "#4b5563", "#374151", "#ffffff", "#1f4fbf", "#eef2fb"

class Svg:
    def __init__(s, w, h, title):
        s.w, s.h, s.parts = w, h, []
        s.parts.append(f"<rect width='{w}' height='{h}' fill='white'/>")
        s.parts.append(f"<text x='24' y='36' {FONT} font-size='20' font-weight='700' fill='{INK}'>{html.escape(title)}</text>")
    def box(s, x, y, w, h, title, sub=None, fill=FILL, stroke=LINE, bold=True, dash=False, r=8):
        d = " stroke-dasharray='6 4'" if dash else ""
        s.parts.append(f"<rect x='{x}' y='{y}' width='{w}' height='{h}' rx='{r}' fill='{fill}' stroke='{stroke}' stroke-width='1.6'{d}/>")
        lines = [title] + (sub if isinstance(sub, list) else ([sub] if sub else []))
        total = 18 + 15 * (len(lines) - 1)
        ty = y + h / 2 - total / 2 + 13
        for i, t in enumerate(lines):
            size, weight, color = (14, "700" if bold else "400", INK) if i == 0 else (11.5, "400", MUTED)
            s.parts.append(f"<text x='{x + w/2}' y='{ty + (0 if i == 0 else 4 + 15*i)}' text-anchor='middle' {FONT} font-size='{size}' font-weight='{weight}' fill='{color}'>{html.escape(t)}</text>")
        return (x, y, w, h)
    def group(s, x, y, w, h, label, bottom=False):
        s.parts.append(f"<rect x='{x}' y='{y}' width='{w}' height='{h}' rx='12' fill='#f9fafb' stroke='#9ca3af' stroke-width='1.2' stroke-dasharray='5 4'/>")
        ly = y + h - 10 if bottom else y + 22
        s.parts.append(f"<text x='{x+14}' y='{ly}' {FONT} font-size='12' font-weight='700' fill='{MUTED}' letter-spacing='1'>{html.escape(label)}</text>")
    def arrow(s, x1, y1, x2, y2, label=None, color=LINE, dash=False, lx=None, ly=None, curve=0):
        d = " stroke-dasharray='5 4'" if dash else ""
        if curve:
            mx, my = (x1 + x2) / 2, (y1 + y2) / 2
            nx, ny = -(y2 - y1), (x2 - x1)
            n = math.hypot(nx, ny) or 1
            cx, cy = mx + nx / n * curve, my + ny / n * curve
            s.parts.append(f"<path d='M{x1},{y1} Q{cx},{cy} {x2},{y2}' fill='none' stroke='{color}' stroke-width='1.6'{d} marker-end='url(#arrow)'/>")
            tx, ty = (lx, ly) if lx is not None else (0.25 * x1 + 0.5 * cx + 0.25 * x2, 0.25 * y1 + 0.5 * cy + 0.25 * y2)
        else:
            s.parts.append(f"<line x1='{x1}' y1='{y1}' x2='{x2}' y2='{y2}' stroke='{color}' stroke-width='1.6'{d} marker-end='url(#arrow)'/>")
            tx, ty = (lx, ly) if lx is not None else ((x1 + x2) / 2, (y1 + y2) / 2)
        if label:
            for i, part in enumerate(label.split("\n")):
                wpx = 6.4 * len(part) + 8
                yy = ty - 6 + i * 14
                s.parts.append(f"<rect x='{tx - wpx/2}' y='{yy - 11}' width='{wpx}' height='14' fill='white' opacity='0.92'/>")
                s.parts.append(f"<text x='{tx}' y='{yy}' text-anchor='middle' {FONT} font-size='11' fill='{MUTED}'>{html.escape(part)}</text>")
    def text(s, x, y, t, size=12, color=MUTED, anchor="start", weight="400"):
        s.parts.append(f"<text x='{x}' y='{y}' text-anchor='{anchor}' {FONT} font-size='{size}' font-weight='{weight}' fill='{color}'>{html.escape(t)}</text>")
    def save(s, path):
        defs = (f"<defs><marker id='arrow' viewBox='0 0 10 10' refX='9' refY='5' markerWidth='7' markerHeight='7' orient='auto-start-reverse'>"
                f"<path d='M0,0 L10,5 L0,10 z' fill='{LINE}'/></marker></defs>")
        open(path, "w").write(f"<svg xmlns='http://www.w3.org/2000/svg' width='{s.w}' height='{s.h}' viewBox='0 0 {s.w} {s.h}'>{defs}{''.join(s.parts)}</svg>")

def edge(b, side):
    x, y, w, h = b
    return {"t": (x + w/2, y), "b": (x + w/2, y + h), "l": (x, y + h/2), "r": (x + w, y + h/2)}[side]

# ---------------------------------------------------------------- Architecture
a = Svg(1180, 790, "WarehouseIQ - System Architecture")
a.text(24, 58, "Solid arrows = method calls / ownership.  Dashed arrows = C# events (event-driven updates to the presentation layer).")
a.group(20, 76, 1140, 168, "PRESENTATION LAYER  (WarehouseIQ.Runtime - Unity MonoBehaviours)")
ui = a.box(40, 110, 230, 110, "Player Interface", ["DashboardUI (IMGUI dashboard)", "keyboard + mouse input", "analytics panels, fleet cards"], fill="#fff")
gm = a.box(330, 110, 240, 110, "GameManager", ["game phases: menu / play /", "pause / results, sim speed,", "player commands, event log"], fill="#fff", stroke=ACCENT)
wv = a.box(630, 110, 230, 110, "WarehouseView + RobotView", ["builds 3D warehouse from grid", "smooth robot motion, A* path", "lines, stock boxes, barriers"])
sv = a.box(910, 110, 230, 110, "Save System", ["SaveManager (JSON profile)", "ReportExporter (CSV)", "AudioManager, CameraRig"])
a.group(20, 268, 1140, 500, "SIMULATION CORE  (WarehouseIQ.Core - plain C#, no Unity dependency, unit tested)", bottom=True)
sim = a.box(400, 300, 380, 70, "ShiftSimulation", ["fixed 0.1 s time step, owns all subsystems, raises events"], fill=CORE, stroke=ACCENT)
om = a.box(40, 410, 230, 92, "Order Management", ["OrderManager: Poisson arrivals,", "queue, deadlines, expedite"])
ts = a.box(330, 410, 240, 92, "Task Scheduler", ["ITaskScheduler (Strategy pattern)", "FIFO | Priority + Distance"])
fsm = a.box(630, 410, 230, 92, "Robot State Machine", ["RobotAgent x N + transition", "table (RobotStateMachine)"])
an = a.box(910, 410, 230, 92, "Analytics", ["AnalyticsTracker (metrics),", "ScoreCalculator, ShiftResult"])
inv = a.box(40, 560, 230, 88, "Inventory Management", ["InventoryManager: stock,", "reservations, picks, restock"])
bat = a.box(330, 560, 240, 88, "Battery Management", ["drain model (ShiftConfig),", "ChargingStation pads, eligibility"])
astar = a.box(630, 560, 230, 88, "A* Pathfinding", ["AStarPathfinder + MinHeap,", "DistanceField (BFS) cache"])
col = a.box(910, 560, 230, 88, "Collision Avoidance", ["ReservationTable: one robot", "per cell, deadlock handling"])
grid = a.box(330, 676, 530, 50, "Warehouse Grid", ["WarehouseGrid / GridNode: walls, shelves, one-way aisles, lane blocks"], fill=CORE)

a.arrow(*edge(ui, "r"), *edge(gm, "l"), "commands")
a.arrow(*edge(gm, "r"), *edge(wv, "l"), "Build()")
a.parts.append(f"<polyline points='{gm[0]+220},{gm[1]} {gm[0]+220},{gm[1]-6} {sv[0]+115},{gm[1]-6} {sv[0]+115},{sv[1]}' fill='none' stroke='{LINE}' stroke-width='1.6' marker-end='url(#arrow)'/>")
a.text(sv[0] + 105, 98, "save profile / export CSV", 11, anchor="end")
a.arrow(gm[0] + 120, gm[1] + gm[3], sim[0] + 120, sim[1], "creates / Advance(dt)", lx=gm[0] + 105, ly=262)
a.arrow(sim[0] + 300, sim[1], wv[0] + 60, wv[1] + wv[3], "events: OrderCompleted,\nStateChanged, ShiftEnded", dash=True, lx=sim[0] + 330, ly=258)
a.arrow(sim[0] + 360, sim[1], sv[0] + 120, sv[1] + sv[3], "ShiftResult", dash=True, lx=sv[0] + 95, ly=286)
a.parts.append(f"<polyline points='{ui[0]+60},{ui[1]+ui[3]} {ui[0]+60},{sim[1]+48} {sim[0]-2},{sim[1]+48}' fill='none' stroke='{LINE}' stroke-width='1.6' stroke-dasharray='5 4' marker-end='url(#arrow)'/>")
a.text(ui[0] + 72, sim[1] + 40, "dashboard reads live metrics", 11)
a.arrow(sim[0] + 40, sim[1] + sim[3], *edge(om, "t"), "1. Update(t)")
a.arrow(sim[0] + 150, sim[1] + sim[3], *edge(ts, "t"), "2. Assign")
a.arrow(sim[0] + 250, sim[1] + sim[3], *edge(fsm, "t"), "3. Tick")
a.arrow(sim[0] + 350, sim[1] + sim[3], *edge(an, "t"), "4. sample")
a.arrow(*edge(om, "r"), *edge(ts, "l"), "pending\norders")
a.arrow(*edge(ts, "r"), *edge(fsm, "l"), "AssignOrder")
a.arrow(*edge(om, "b"), *edge(inv, "t"), "reserve unit")
a.arrow(ts[0] + 120, ts[1] + ts[3], *edge(bat, "t"), "battery check")
a.arrow(fsm[0] + 115, fsm[1] + fsm[3], *edge(astar, "t"), "FindPath")
a.arrow(fsm[0] + 200, fsm[1] + fsm[3], col[0] + 40, col[1], "TryReserve")
a.arrow(fsm[0], fsm[1] + fsm[3] - 10, inv[0] + inv[2], inv[1] + 20, "collect", lx=600, ly=518)
a.arrow(fsm[0] + 30, fsm[1] + fsm[3], bat[0] + bat[2], bat[1] + 20, "drain / charge", lx=655, ly=550)
a.arrow(*edge(astar, "b"), grid[0] + grid[2] - 60, grid[1], "walkable cells")
a.save("Documentation/Architecture_Diagram.svg")

# ---------------------------------------------------------------- State machine
m = Svg(1120, 720, "Robot Finite State Machine (RobotStateMachine transition table)")
m.text(24, 58, "Green = order work (counted as busy time). Two-headed arrows: Waiting stores a ResumeState and returns to it when the next cell is free.")
W, H = 200, 62
pos = {
    "Idle": (170, 150), "TravelingToInventory": (480, 150), "CollectingPackage": (790, 150),
    "Parking": (170, 330), "Waiting": (480, 330), "DeliveringPackage": (790, 330),
    "Charging": (170, 510), "ReturningToCharger": (480, 510),
}
fills = {"TravelingToInventory": "#e8f5ec", "CollectingPackage": "#e8f5ec", "DeliveringPackage": "#e8f5ec",
         "Waiting": "#fff7e0", "ReturningToCharger": "#fdeee3", "Charging": "#e6effd"}
subs = {"Idle": "awaiting orders", "Parking": "driving to home bay", "TravelingToInventory": "A* route to shelf access cell",
        "CollectingPackage": "1.5 s pick, stock - 1", "DeliveringPackage": "A* route to dock, 1.0 s unload",
        "ReturningToCharger": "nearest free charging pad", "Charging": "+3 %/s until 90 %", "Waiting": "next cell held by another robot"}
B = {k: m.box(x, y, W, H, k, subs[k], fill=fills.get(k, "#ffffff")) for k, (x, y) in pos.items()}
def side(k, sd): return edge(B[k], sd)
def poly(points, label=None, lx=0, ly=0, both=False):
    pts = " ".join(f"{x},{y}" for x, y in points)
    start = " marker-start='url(#arrow)'" if both else ""
    m.parts.append(f"<polyline points='{pts}' fill='none' stroke='{LINE}' stroke-width='1.6' marker-end='url(#arrow)'{start}/>")
    if label: m.text(lx, ly, label, 11, MUTED, "middle")
def both(k1, s1, k2, s2, label, lx, ly):
    x1, y1 = side(k1, s1); x2, y2 = side(k2, s2)
    poly([(x1, y1), (x2, y2)], label, lx, ly, both=True)
m.arrow(*side("Idle", "r"), *side("TravelingToInventory", "l"), "order assigned")
m.arrow(*side("TravelingToInventory", "r"), *side("CollectingPackage", "l"), "arrived at shelf")
m.arrow(*side("CollectingPackage", "b"), *side("DeliveringPackage", "t"), "package picked")
x, y, w, h = B["DeliveringPackage"]; ix, iy, iw, ih = B["Idle"]
poly([(x + w, y + 31), (x + w + 40, y + 31), (x + w + 40, 112), (ix + iw/2, 112), (ix + iw/2, iy)], "delivered (battery OK)", 640, 106)
m.arrow(x + 40, y + h, B["ReturningToCharger"][0] + W, B["ReturningToCharger"][1] + 20, "delivered and\nbattery <= 25 %", lx=830, ly=470)
m.arrow(ix + 60, iy + ih, B["Parking"][0] + 60, B["Parking"][1], "not at bay", lx=196, ly=280)
m.arrow(B["Parking"][0] + 140, B["Parking"][1], ix + 140, iy + ih, "arrived", lx=338, ly=280)
m.arrow(*side("Parking", "r"), B["TravelingToInventory"][0] + 12, B["TravelingToInventory"][1] + H, "order assigned", lx=430, ly=300)
m.arrow(ix + 100, iy + ih, B["ReturningToCharger"][0] + 40, B["ReturningToCharger"][1], "low battery or player\n'Send to Charger'", lx=372, ly=452)
m.arrow(*side("ReturningToCharger", "l"), *side("Charging", "r"), "reached pad")
cx, cy, cw, ch = B["Charging"]
poly([(cx, cy + 31), (110, cy + 31), (110, iy + 31), (ix, iy + 31)], "battery >= 90 %", 110, 424)
both("TravelingToInventory", "b", "Waiting", "t", "blocked / resume", 580, 296)
both("Waiting", "r", "DeliveringPackage", "l", "blocked / resume", 735, 352)
both("Waiting", "b", "ReturningToCharger", "t", "blocked / resume", 580, 476)
m.text(24, 640, "Deadlock handling while Waiting: after 1.2 s re-plan a detour that treats other robots as walls (then as costly cells); after 3.5 s side-step into any free", 12)
m.text(24, 658, "neighbor and re-plan; repeat every 3.5 s. In a head-on meeting only the robot with the larger ID yields. Narrow aisles are one-way, which removes most head-on cases.", 12)
m.text(24, 676, "Also legal (not drawn): Parking <-> Waiting; Parking -> ReturningToCharger (player request); TravelingToInventory or Waiting -> Idle when a pickup is unreachable for 12 s", 12)
m.text(24, 694, "(order returned to the queue). CollectingPackage cannot be interrupted. Any transition not in the table throws an exception, which the tests check.", 12)
m.save("Documentation/Robot_State_Machine.svg")

# ---------------------------------------------------------------- Order fulfillment flow
f = Svg(1180, 560, "Order Fulfillment Flow - from customer order to shipping dock")
steps = [
    ("1. Order generated", ["Poisson arrival at rate", "lambda(t) = l0 (1 + g t/T)"]),
    ("2. Stock reserved", ["random location with", "Available = Stock - Reserved > 0"]),
    ("3. Queued (Pending)", ["priority, deadline, dock;", "player may Expedite"]),
    ("4. Robot selected", ["scheduler every 0.5 s:", "battery check + strategy"]),
    ("5. Drive to shelf", ["A* path, cell reservations,", "waits / re-routes if blocked"]),
    ("6. Collect package", ["1.5 s; Stock - 1, Reserved - 1", "order -> InTransit"]),
    ("7. Deliver to dock", ["A* path with 30 % more drain", "while carrying"]),
    ("8. Completed", ["points scored, metrics updated,", "robot -> Idle or charger"]),
]
bw, bh, gap = 250, 92, 34
coords = []
for i, (t, sub) in enumerate(steps):
    row, col_ = divmod(i, 4)
    if row == 1: col_ = 3 - col_
    x = 40 + col_ * (bw + gap); y = 90 + row * 190
    fill = "#e8f5ec" if i in (5, 6) else ("#eef2fb" if i == 3 else "#ffffff")
    coords.append(f.box(x, y, bw, bh, t, sub, fill=fill))
for i in range(7):
    a1, a2 = coords[i], coords[i + 1]
    if i == 3: f.arrow(a1[0] + bw/2, a1[1] + bh, a2[0] + bw/2, a2[1])
    elif i < 3: f.arrow(*edge(a1, "r"), *edge(a2, "l"))
    else: f.arrow(*edge(a1, "l"), *edge(a2, "r"))
b3, b4, b5 = coords[2], coords[3], coords[4]
f.parts.append(f"<polyline points='{b5[0]+40},{b5[1]} {b5[0]+40},{b5[1]-62} {b3[0]+b3[2]/2},{b5[1]-62} {b3[0]+b3[2]/2},{b3[1]+b3[3]}' fill='none' stroke='{LINE}' stroke-width='1.6' stroke-dasharray='5 4' marker-end='url(#arrow)'/>")
f.text(b3[0] + b3[2]/2 - 12, b5[1] - 82, "back to queue: robot sent to charge,", 11, anchor="end")
f.text(b3[0] + b3[2]/2 - 12, b5[1] - 68, "or pickup unreachable for 12 s", 11, anchor="end")
f.text(b4[0] + b4[2]/2 + 12, b4[1] + b4[3] + 22, "no eligible robot:", 11)
f.text(b4[0] + b4[2]/2 + 12, b4[1] + b4[3] + 36, "order stays Pending", 11)
f.text(40, 430, "Deadline: created + 90 s (normal) or + 55 s (high priority) on Normal difficulty. A late delivery still completes the order but earns half points.", 12)
f.text(40, 450, "Overdue (past deadline and undelivered) orders cost 40 points each on the live score. The inventory reservation in step 2 is what guarantees that", 12)
f.text(40, 470, "two robots can never be sent for the same physical package.", 12)
f.text(40, 505, "Order states:  Pending -> Assigned -> InTransit -> Completed        (Assigned -> Pending when an order is released back to the queue)", 13, INK, weight="700")
f.save("Documentation/Order_Fulfillment_Flow.svg")
print("ok")
