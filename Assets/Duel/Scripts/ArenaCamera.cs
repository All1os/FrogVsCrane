using UnityEngine;

namespace DuelPrep
{
    /// <summary>Keeps both fighters in frame; shake and zoom on big hits.</summary>
    public class ArenaCamera : MonoBehaviour
    {
        public Camera mainCam;
        public float baseOrthoSize = 5.625f; // 360px / 2 / 32 PPU
        public float arenaMinX = -22.5f;
        public float arenaMaxX = 22.5f;
        public float arenaMinY = -3.8f;
        public float arenaMaxY = 16.5f;

        Vector3 currentPos;
        Vector3 fluteStartPosition;
        float fluteStartSize;
        float shakeX, shakeY;
        float shakeRateX = 0.5f, shakeRateY = 0.5f;

        float zoom = 1f;
        float zoomTarget = 1f;
        float zoomStartRate = 0.2f;
        float zoomRestoreRate = 0.12f;
        int zoomStallFrames;
        int zoomPhase; // 0 = idle, 1 = zoom in, 2 = stall, 3 = restore

        public void Init(Camera cam)
        {
            mainCam = cam;
            currentPos = new Vector3(0f, 3.0f, -10f);
            ResetCamera(Vector2.zero);
        }

        public void ResetCamera(Vector2 focus)
        {
            shakeX = shakeY = 0f;
            zoom = zoomTarget = 1f;
            zoomStallFrames = 0;
            zoomPhase = 0;
            currentPos = new Vector3(focus.x, 3.1f, -10f);
            ApplyToCamera(0f, 0f);
        }

        public void AddShake(float sxPx, float syPx, float rateX = 0.5f, float rateY = 0.5f)
        {
            // Reference shake in pixels -> convert to world units at PPU=32
            shakeX = Mathf.Max(shakeX, sxPx / BossFightDatabase.PPU);
            shakeY = Mathf.Max(shakeY, syPx / BossFightDatabase.PPU);
            shakeRateX = Mathf.Max(0.1f, rateX);
            shakeRateY = Mathf.Max(0.1f, rateY);
        }

        public void TriggerZoom(float target, int stallFrames = 12, float startRate = 0.2f, float restoreRate = 0.1f)
        {
            if (target >= 0.999f) return;
            zoomTarget = Mathf.Clamp(target, 0.55f, 1f);
            zoomStallFrames = Mathf.Max(0, stallFrames);
            zoomStartRate = startRate;
            zoomRestoreRate = restoreRate;
            zoomPhase = 1;
        }

        public void Step60Hz(Vector2 playerPos, Vector2 bossPos, bool bossPresent)
        {
            Vector2 target;
            if (bossPresent)
            {
                // Frame between player and boss, slightly favoring player
                target = Vector2.Lerp(playerPos, bossPos, 0.42f);
                target.y = Mathf.Max(2.9f, target.y + 1.4f);
            }
            else
            {
                target = new Vector2(playerPos.x, Mathf.Max(2.9f, playerPos.y + 1.4f));
            }

            // Smooth follow
            currentPos.x = Mathf.Lerp(currentPos.x, target.x, 0.12f);
            currentPos.y = Mathf.Lerp(currentPos.y, target.y, 0.10f);

            // Zoom state machine
            if (zoomPhase == 1)
            {
                zoom = Mathf.Lerp(zoom, zoomTarget, zoomStartRate);
                if (Mathf.Abs(zoom - zoomTarget) < 0.01f)
                {
                    zoom = zoomTarget;
                    zoomPhase = 2;
                }
            }
            else if (zoomPhase == 2)
            {
                if (zoomStallFrames > 0) zoomStallFrames--;
                else zoomPhase = 3;
            }
            else if (zoomPhase == 3)
            {
                zoom = Mathf.Lerp(zoom, 1f, zoomRestoreRate);
                if (Mathf.Abs(zoom - 1f) < 0.005f)
                {
                    zoom = 1f;
                    zoomPhase = 0;
                }
            }

            // Shake decay
            float ox = shakeX > 0.005f ? Random.Range(-shakeX, shakeX) : 0f;
            float oy = shakeY > 0.005f ? Random.Range(-shakeY, shakeY) : 0f;
            shakeX = Mathf.MoveTowards(shakeX, 0f, shakeRateX / BossFightDatabase.PPU);
            shakeY = Mathf.MoveTowards(shakeY, 0f, shakeRateY / BossFightDatabase.PPU);

            ApplyToCamera(ox, oy);
        }

        public void BeginFluteShot()
        {
            // Pick up the actual outgoing shot so there is no cut on the first flute note.
            fluteStartPosition = mainCam.transform.position;
            fluteStartSize = mainCam.orthographicSize;
            zoomPhase = 0;
            shakeX = shakeY = 0f;
        }

        public void FrameFlute(Vector2 hero, float progress, float afterSolo, float breath)
        {
            float size = Mathf.Lerp(fluteStartSize, fluteStartSize * 0.5f, progress);
            zoom = size / baseOrthoSize;
            Vector3 close = new Vector3(hero.x + 0.15f, hero.y + 0.30f, -10f);
            currentPos = Vector3.Lerp(fluteStartPosition, close, progress);
            // Ease the sway in after the last note. The played audio controls its amplitude.
            float amplitude = Mathf.SmoothStep(0f, 1f, afterSolo / 2f) * (0.06f + 0.14f * breath);
            currentPos.x += amplitude * Mathf.Sin(afterSolo * 0.92f);
            currentPos.y += amplitude * 0.55f * Mathf.Sin(afterSolo * 1.17f);
            ApplyToCamera(0f, 0f);
        }

        void ApplyToCamera(float shakeOffsetX, float shakeOffsetY)
        {
            if (!mainCam) return;
            float ortho = baseOrthoSize * zoom;
            // Wider framing on narrow screens
            mainCam.orthographicSize = ortho;
            float halfW = ortho * mainCam.aspect;
            float halfH = ortho;

            float cx = Mathf.Clamp(currentPos.x, arenaMinX + halfW, arenaMaxX - halfW);
            float cy = Mathf.Clamp(currentPos.y, arenaMinY + halfH, arenaMaxY - halfH);
            if (arenaMinX + halfW > arenaMaxX - halfW) cx = 0f;

            mainCam.transform.position = new Vector3(cx + shakeOffsetX, cy + shakeOffsetY, -10f);
        }
    }
}
