using System;
using System.Collections.Generic;
using UnityEngine;

public class BakeryWallCutaway : MonoBehaviour
{
    [SerializeField] private Transform focusTarget;
    [SerializeField] private float wallCutawayPadding = 0.5f;
    [SerializeField] private float focusHeight = 0.9f;

    private Renderer[] wallRenderers;
    private bool[] originalRendererStates;

    private void Awake()
    {
        if (focusTarget == null)
        {
            GameObject player = GameObject.Find("Player");
            if (player != null)
                focusTarget = player.transform;
        }

        List<Renderer> walls = new List<Renderer>();
        Renderer[] childRenderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer childRenderer in childRenderers)
        {
            if (childRenderer != null &&
                childRenderer.gameObject.name.StartsWith("PROP_Wall", StringComparison.OrdinalIgnoreCase))
            {
                walls.Add(childRenderer);
            }
        }

        wallRenderers = walls.ToArray();
        originalRendererStates = new bool[wallRenderers.Length];
        for (int i = 0; i < wallRenderers.Length; i++)
            originalRendererStates[i] = wallRenderers[i].enabled;
    }

    private void LateUpdate()
    {
        Camera activeCamera = Camera.main;
        if (activeCamera == null || focusTarget == null || !IsInteriorCamera(activeCamera))
        {
            RestoreWalls();
            return;
        }

        Vector3 cameraPosition = activeCamera.transform.position;
        Vector3 cameraForward = activeCamera.transform.forward;
        Vector3 focusPoint = focusTarget.position + Vector3.up * focusHeight;
        float focusDepth = Vector3.Dot(focusPoint - cameraPosition, cameraForward);
        if (focusDepth <= 0f)
        {
            RestoreWalls();
            return;
        }

        Plane[] cameraPlanes = GeometryUtility.CalculateFrustumPlanes(activeCamera);
        for (int i = 0; i < wallRenderers.Length; i++)
        {
            Renderer wall = wallRenderers[i];
            if (wall == null)
                continue;

            bool inCameraView = GeometryUtility.TestPlanesAABB(cameraPlanes, wall.bounds);
            float wallDepth = Vector3.Dot(wall.bounds.center - cameraPosition, cameraForward);
            bool inFrontOfPlayer = wallDepth > 0f && wallDepth < focusDepth - wallCutawayPadding;
            wall.enabled = originalRendererStates[i] && !(inCameraView && inFrontOfPlayer);
        }
    }

    private static bool IsInteriorCamera(Camera camera)
    {
        string cameraName = camera.name;
        return cameraName.IndexOf("overview_disabled", StringComparison.OrdinalIgnoreCase) >= 0 ||
               cameraName.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void RestoreWalls()
    {
        if (wallRenderers == null || originalRendererStates == null)
            return;

        for (int i = 0; i < wallRenderers.Length; i++)
        {
            if (wallRenderers[i] != null)
                wallRenderers[i].enabled = originalRendererStates[i];
        }
    }

    private void OnDisable()
    {
        RestoreWalls();
    }
}
