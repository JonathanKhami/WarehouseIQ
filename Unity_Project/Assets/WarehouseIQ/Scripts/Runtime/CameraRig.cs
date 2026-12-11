using UnityEngine;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Isometric orthographic camera. FrameWarehouse() fits the whole floor inside the free area
    /// between the dashboard panels (the "viewport" rectangle below), so nothing important is hidden
    /// behind the UI. The player can then zoom and pan.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        public float pitch = 52f;
        public float yaw = 28f;
        public float zoom = 1f;
        public const float MinZoom = 0.45f;
        public const float MaxZoom = 1.6f;

        /// <summary>Normalized screen rectangle (0..1, origin bottom-left) not covered by panels.</summary>
        public Rect viewport = new Rect(0.215f, 0.15f, 0.56f, 0.78f);

        private Camera cam;
        private Vector3 focus;
        private Vector3 panOffset;
        private float baseSize = 10f;
        private float boundsWidth = 30f, boundsDepth = 16f;

        public Camera Camera => cam != null ? cam : (cam = GetComponent<Camera>());

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
        }

        public void FrameWarehouse(int gridWidth, int gridHeight)
        {
            boundsWidth = gridWidth;
            boundsDepth = gridHeight;
            focus = new Vector3((gridWidth - 1) / 2f, 0f, -(gridHeight - 1) / 2f);
            panOffset = Vector3.zero;
            zoom = 1f;
            Apply();
        }

        public void SetViewport(Rect normalized)
        {
            viewport = normalized;
            Apply();
        }

        public void Zoom(float factor)
        {
            zoom = Mathf.Clamp(zoom * factor, MinZoom, MaxZoom);
            Apply();
        }

        public void Pan(Vector2 screenDirection, float amount)
        {
            // Move along the ground in the camera's screen directions.
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            panOffset += (right * screenDirection.x + forward * screenDirection.y) * amount * zoom;
            panOffset.x = Mathf.Clamp(panOffset.x, -boundsWidth * 0.5f, boundsWidth * 0.5f);
            panOffset.z = Mathf.Clamp(panOffset.z, -boundsDepth * 0.5f, boundsDepth * 0.5f);
            Apply();
        }

        private void Apply()
        {
            if (Camera == null) return;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.rotation = rotation;

            // Project the 4 floor corners (plus shelf height) into camera space to measure the footprint.
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            float halfW = boundsWidth / 2f, halfD = boundsDepth / 2f;
            foreach (var h in new[] { 0f, 1.5f })
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                var corner = new Vector3(sx * halfW, h, sz * halfD);
                float cx = Vector3.Dot(corner, right), cy = Vector3.Dot(corner, up);
                minX = Mathf.Min(minX, cx); maxX = Mathf.Max(maxX, cx);
                minY = Mathf.Min(minY, cy); maxY = Mathf.Max(maxY, cy);
            }
            float footprintW = maxX - minX, footprintH = maxY - minY;
            float aspect = Camera.aspect;
            baseSize = Mathf.Max(footprintH / (2f * viewport.height), footprintW / (2f * aspect * viewport.width)) * 1.03f;
            float size = baseSize * zoom;
            Camera.orthographicSize = size;

            // Shift the camera so the floor center lands in the middle of the free viewport.
            float footprintCenterX = (minX + maxX) / 2f, footprintCenterY = (minY + maxY) / 2f;
            float vcx = viewport.x + viewport.width / 2f, vcy = viewport.y + viewport.height / 2f;
            float shiftX = footprintCenterX - (vcx - 0.5f) * 2f * size * aspect;
            float shiftY = footprintCenterY - (vcy - 0.5f) * 2f * size;
            Vector3 target = focus + panOffset;
            transform.position = target + right * shiftX + up * shiftY - (rotation * Vector3.forward) * 60f;
            Camera.nearClipPlane = 0.1f;
            Camera.farClipPlane = 200f;
        }

        private int lastWidth, lastHeight;

        private void LateUpdate()
        {
            // Re-frame when the window is resized.
            if (Screen.width != lastWidth || Screen.height != lastHeight)
            {
                lastWidth = Screen.width;
                lastHeight = Screen.height;
                Apply();
            }
        }

        /// <summary>Intersects a screen-space ray with the floor plane (y = 0).</summary>
        public bool ScreenToGround(Vector2 screenPoint, out Vector3 ground)
        {
            var ray = Camera.ScreenPointToRay(screenPoint);
            ground = Vector3.zero;
            if (Mathf.Abs(ray.direction.y) < 1e-5f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f) return false;
            ground = ray.origin + ray.direction * t;
            return true;
        }
    }
}
