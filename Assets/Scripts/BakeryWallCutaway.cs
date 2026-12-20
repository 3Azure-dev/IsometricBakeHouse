using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Hides only the walls that block the view of the player in the Player Isometric Camera.
// Hidden walls still cast shadows, so the room lighting does not jump.
public class BakeryWallCutaway : MonoBehaviour
{
    [SerializeField] private Transform focusTarget;
    [Tooltip("How far (in world units) a wall must be in front of the player before it can be hidden")]
    [SerializeField] private float depthPadding = 1f;
    [SerializeField] private float focusHeight = 0.9f;
    [Tooltip("Size of the clear area around the player on screen (0.1 = 10% of the screen)")]
    [SerializeField] private float screenRadius = 0.12f;

    private Renderer[] wallRenderers;
    private ShadowCastingMode[] originalShadowModes;

    private void Awake()
    {
        if (focusTarget == null)
        {
            GameObject player = GameObject.Find("Player");
            if (player != null)
                focusTarget = player.transform;
        }

        List<Renderer> walls = new List<Renderer>();
        foreach (Renderer childRenderer in GetComponentsInChildren<Renderer>(true))
        {
            if (childRenderer != null &&
                childRenderer.gameObject.name.StartsWith("PROP_Wall", StringComparison.OrdinalIgnoreCase))
            {
                walls.Add(childRenderer);
            }
        }

        wallRenderers = walls.ToArray();
        originalShadowModes = new ShadowCastingMode[wallRenderers.Length];
        for (int i = 0; i < wallRenderers.Length; i++)
            originalShadowModes[i] = wallRenderers[i].shadowCastingMode;
    }

    private void LateUpdate()
    {
        Camera activeCamera = FindInteriorCamera();
        if (activeCamera == null || focusTarget == null)
        {
            RestoreWalls();
            return;
        }

        Vector3 cameraPosition = activeCamera.transform.position;
        Vector3 cameraForward = activeCamera.transform.forward;
        Vector3 focusPoint = focusTarget.position + Vector3.up * focusHeight;
        float focusDepth = Vector3.Dot(focusPoint - cameraPosition, cameraForward);
        Vector2 playerOnScreen = activeCamera.WorldToViewportPoint(focusPoint);

        for (int i = 0; i < wallRenderers.Length; i++)
        {
            Renderer wall = wallRenderers[i];
            if (wall == null) continue;

            float wallDepth = Vector3.Dot(wall.bounds.center - cameraPosition, cameraForward);
            bool inFrontOfPlayer = wallDepth < focusDepth - depthPadding;
            bool blocksPlayer = inFrontOfPlayer && CoversPoint(activeCamera, wall.bounds, playerOnScreen);

            SetHidden(i, blocksPlayer);
        }
    }

    // Does the wall's box on screen overlap the clear area around the player?
    private bool CoversPoint(Camera cam, Bounds bounds, Vector2 point)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector2 screenMin = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 screenMax = new Vector2(float.MinValue, float.MinValue);

        for (int x = 0; x < 2; x++)
        for (int y = 0; y < 2; y++)
        for (int z = 0; z < 2; z++)
        {
            Vector3 corner = new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
            Vector2 p = cam.WorldToViewportPoint(corner);
            screenMin = Vector2.Min(screenMin, p);
            screenMax = Vector2.Max(screenMax, p);
        }

        return point.x + screenRadius > screenMin.x && point.x - screenRadius < screenMax.x &&
               point.y + screenRadius > screenMin.y && point.y - screenRadius < screenMax.y;
    }

    private void SetHidden(int index, bool hidden)
    {
        Renderer wall = wallRenderers[index];
        wall.shadowCastingMode = hidden ? ShadowCastingMode.ShadowsOnly : originalShadowModes[index];
    }

    // Only the Player camera cuts walls away. The two overview cameras always show every wall.
    private static Camera FindInteriorCamera()
    {
        foreach (Camera cam in Camera.allCameras)
        {
            if (cam.name.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
                return cam;
        }
        return null;
    }

    private void RestoreWalls()
    {
        if (wallRenderers == null) return;

        for (int i = 0; i < wallRenderers.Length; i++)
        {
            if (wallRenderers[i] != null)
                SetHidden(i, false);
        }
    }

    private void OnDisable()
    {
        RestoreWalls();
    }
}
