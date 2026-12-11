"""Builds the strategy comparison chart and paired-seed table from Performance_Data/strategy_comparison_runs.csv.
Usage (from repository root): python3 Tools/analysis/make_comparison_chart.py"""
import csv, statistics as st
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

DATA = "Performance_Data/"
rows = list(csv.DictReader(open(DATA + "strategy_comparison_runs.csv")))
D = ["Easy", "Normal", "Hard"]
S = [("FirstInFirstOut", "FIFO", "#f47230"), ("PriorityDistance", "Priority + Distance", "#257de0")]

def get(d, s, f): return [float(r[f]) for r in rows if r["difficulty"] == d and r["strategy"] == s]
def ontime(d, s): return [int(r["on_time_deliveries"]) / max(1, int(r["orders_completed"])) * 100 for r in rows if r["difficulty"] == d and r["strategy"] == s]
def win(d, s):
    v = [r["won"] == "true" for r in rows if r["difficulty"] == d and r["strategy"] == s]
    return [100 * sum(v) / len(v)]

metrics = [("Orders completed per shift", lambda d, s: get(d, s, "orders_completed")),
           ("On-time delivery rate (%)", ontime),
           ("Average delivery time (s)", lambda d, s: get(d, s, "avg_delivery_s")),
           ("Shifts meeting both targets (%)", win)]
plt.rcParams.update({"font.family": "DejaVu Sans", "font.size": 10, "axes.edgecolor": "#9c9c9c"})
fig, axes = plt.subplots(1, 4, figsize=(15, 4.4))
for ax, (title, fn) in zip(axes, metrics):
    w = 0.36
    for i, (key, label, color) in enumerate(S):
        means = [st.mean(fn(d, key)) for d in D]
        multi = len(fn(D[0], key)) > 1
        sds = [st.pstdev(fn(d, key)) for d in D] if multi else None
        xs = [j + (i - 0.5) * (w + 0.02) for j in range(3)]
        ax.bar(xs, means, w, color=color, label=label, yerr=sds, error_kw=dict(ecolor="#555", lw=1, capsize=3), edgecolor="white", linewidth=2)
        for x, m in zip(xs, means):
            ax.text(x, m * 0.5, f"{m:.0f}", ha="center", va="center", color="white", fontsize=8.5, fontweight="bold")
    ax.set_xticks(range(3)); ax.set_xticklabels(D); ax.set_title(title, fontsize=10.5, loc="left")
    ax.spines[["top", "right"]].set_visible(False); ax.grid(axis="y", color="#e6e6e6"); ax.set_axisbelow(True)
handles, labels = axes[0].get_legend_handles_labels()
fig.legend(handles, labels, frameon=False, loc="upper right", ncol=2, fontsize=10)
fig.suptitle("Scheduling strategy comparison: 30 seeded shifts per difficulty and strategy (bar = mean, whisker = ±1 SD)", fontsize=11.5, x=0.01, ha="left")
fig.text(0.01, 0.01, "Same layout, robot count, starting batteries and seeded order stream for both strategies; no player input. Target rate is one proportion per group, so it has no whiskers.", fontsize=8.5, color="#555")
fig.tight_layout(rect=(0, 0.04, 1, 0.92))
fig.savefig(DATA + "strategy_comparison_chart.png", dpi=160)
fig.savefig(DATA + "strategy_comparison_chart.svg")

out = ["difficulty,metric,mean_priority_minus_fifo,seeds_priority_better,seeds_tied,seeds_fifo_better"]
for d in D:
    for f, better in [("orders_completed", 1), ("avg_delivery_s", -1), ("cells_travelled", -1), ("overdue_or_late", -1), ("final_score", 1)]:
        a = {r["seed"]: float(r[f]) for r in rows if r["difficulty"] == d and r["strategy"] == "FirstInFirstOut"}
        b = {r["seed"]: float(r[f]) for r in rows if r["difficulty"] == d and r["strategy"] == "PriorityDistance"}
        diffs = [b[k] - a[k] for k in a]
        pb = sum(1 for x in diffs if x * better > 0); tie = sum(1 for x in diffs if x == 0)
        out.append(f"{d},{f},{st.mean(diffs):.2f},{pb},{tie},{len(diffs) - pb - tie}")
open(DATA + "strategy_paired_comparison.csv", "w").write("\n".join(out) + "\n")
