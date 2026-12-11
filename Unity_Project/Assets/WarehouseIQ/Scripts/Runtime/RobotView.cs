using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Visual representation of one RobotAgent. Reads the agent's state every frame and never
    /// changes it (the simulation is the single source of truth). Movement is smoothed because the
    /// simulation advances in fixed 0.1 s steps while the screen refreshes at 60+ fps.
    /// </summary>
    public sealed class RobotView : MonoBehaviour
    {
        [Header("Prefab parts (assigned by the scene builder)")]
        public Renderer statusLight;
        public Renderer accentStripe;
        public Renderer body;
        public GameObject carriedPackage;
        public Transform batteryFill;
        public Renderer batteryFillRenderer;
        public GameObject selectionRing;
        public LineRenderer pathLine;
        public Transform destinationMarker;

        public RobotAgent Agent { get; private set; }
        public Color RobotColor { get; private set; }

        private MaterialPropertyBlock block;
        private WarehouseView owner;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        public void Bind(RobotAgent agent, WarehouseView view)
        {
            Agent = agent;
            owner = view;
            name = agent.Name;
            RobotColor = Color.HSVToRGB((agent.Id * 0.161f + 0.55f) % 1f, 0.55f, 1f);
            block = new MaterialPropertyBlock();
            transform.position = TargetPosition();
            SetColor(accentStripe, RobotColor, 0.4f);
            // Tint the body with the robot's own color so each robot stands out from the gray floor.
            SetColor(body, Color.Lerp(Color.white, RobotColor, 0.6f), 0.15f);
            if (pathLine != null)
            {
                pathLine.positionCount = 0;
                pathLine.startColor = new Color(RobotColor.r, RobotColor.g, RobotColor.b, 0.95f);
                pathLine.endColor = new Color(RobotColor.r, RobotColor.g, RobotColor.b, 0.55f);
            }
            if (destinationMarker != null) destinationMarker.SetParent(transform.parent, true);
        }

        private Vector3 TargetPosition()
        {
            Vector3 from = WarehouseView.CellToWorld(Agent.Cell);
            Vector3 to = WarehouseView.CellToWorld(Agent.NextCell);
            return Vector3.Lerp(from, to, Agent.MoveProgress);
        }

        private void LateUpdate()
        {
            if (Agent == null) return;
            var gm = GameManager.Instance;
            float gameSpeed = gm != null ? gm.Speed : 1f;
            bool running = gm != null && gm.Phase == GamePhase.Playing;

            // ---- Smooth position and heading ----
            Vector3 target = TargetPosition();
            float maxStep = Agent.Speed * gameSpeed * 1.35f * Time.deltaTime;
            if (!running || (transform.position - target).sqrMagnitude > 2.25f) transform.position = target;
            else transform.position = Vector3.MoveTowards(transform.position, target, Mathf.Max(maxStep, 0.0001f));

            Vector3 heading = WarehouseView.CellToWorld(Agent.NextCell) - WarehouseView.CellToWorld(Agent.Cell);
            if (heading.sqrMagnitude > 0.01f)
            {
                var look = Quaternion.LookRotation(heading, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Mathf.Clamp01(Time.deltaTime * 10f * gameSpeed));
            }

            // ---- Status light, cargo, battery ----
            Color status = UITheme.StateColor(Agent.State, Agent.Battery);
            bool lowBlink = Agent.Battery <= 20f && Agent.State != RobotState.Charging && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.4f;
            SetColor(statusLight, lowBlink ? UITheme.Danger : status, 2.2f);
            if (carriedPackage != null) carriedPackage.SetActive(Agent.IsCarryingPackage);
            if (batteryFill != null)
            {
                float fraction = Mathf.Clamp01(Agent.Battery / 100f);
                batteryFill.localScale = new Vector3(Mathf.Max(0.02f, fraction), 1f, 1f);
                batteryFill.localPosition = new Vector3(-0.5f + fraction / 2f, 0f, 0f);
                SetColor(batteryFillRenderer, UITheme.BatteryColor(Agent.Battery), 0.6f);
            }

            bool selected = gm != null && gm.SelectedRobotId == Agent.Id;
            if (selectionRing != null) selectionRing.SetActive(selected);

            UpdatePath(gm != null && (gm.ShowPaths || selected));
        }

        private void UpdatePath(bool visible)
        {
            if (pathLine == null) return;
            var path = Agent.Path;
            int remaining = Agent.RemainingPathLength;
            if (!visible || remaining <= 0 || path.Count == 0)
            {
                pathLine.positionCount = 0;
                if (destinationMarker != null) destinationMarker.gameObject.SetActive(false);
                return;
            }
            int first = Agent.PathIndex + 1;
            pathLine.positionCount = remaining + 1;
            pathLine.SetPosition(0, transform.position + Vector3.up * 0.07f);
            for (int i = 0; i < remaining; i++)
                pathLine.SetPosition(i + 1, WarehouseView.CellToWorld(path[first + i], 0.07f));
            if (destinationMarker != null)
            {
                destinationMarker.gameObject.SetActive(true);
                destinationMarker.position = WarehouseView.CellToWorld(path[path.Count - 1], 0.05f);
                destinationMarker.rotation = Quaternion.Euler(0f, Time.unscaledTime * 90f, 0f);
            }
        }

        private void SetColor(Renderer r, Color color, float emission)
        {
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetColor(ColorId, color);
            block.SetColor(EmissionId, color * emission);
            r.SetPropertyBlock(block);
        }

        private void OnDestroy()
        {
            if (destinationMarker != null) Destroy(destinationMarker.gameObject);
        }
    }
}
