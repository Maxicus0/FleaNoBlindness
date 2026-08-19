using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace CentipedeVisionBlockerMod;

[BepInPlugin("com.fleanoblindness.plugin", "Flea No Blindness", "1.0.0")]
public sealed class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log { get; private set; } = null!;

    private void Awake()
    {
        Log = Logger;
        new Harmony("com.fleanoblindness.plugin").PatchAll();
        Log.LogInfo($"Flea No Blindness v1.0.0 loaded.");
    }
}

[HarmonyPatch]
internal static class CentipedePatch
{
    private sealed class State
    {
        public Transform VisualRoot = null!;

        public Vector3 OriginalPosition;
        public Quaternion OriginalRotation;
        public Vector3 OriginalScale;
    }
    private static readonly Vector3 VisualOffset = new(0f, -0.05f, 0f);

    private static readonly BindingFlags InstanceFlags =
        BindingFlags.Instance |
        BindingFlags.Public |
        BindingFlags.NonPublic;

    private static readonly FieldInfo ClingingToPlayerField =
        typeof(CentipedeAI).GetField(
            "clingingToPlayer",
            InstanceFlags);

    private static readonly FieldInfo ClingingToLocalClientField =
        typeof(CentipedeAI).GetField(
            "clingingToLocalClient",
            InstanceFlags);

    private static readonly Dictionary<int, State> States = new(8);

    [HarmonyPatch(typeof(CentipedeAI), "LateUpdate")]
    [HarmonyPostfix]
    private static void LateUpdatePostfix(CentipedeAI __instance)
    {
        if (__instance == null)
            return;

        var networkManager = GameNetworkManager.Instance;
        var localPlayer = networkManager?.localPlayerController;

        if (localPlayer == null)
            return;

        if (IsClingingToLocalPlayer(__instance, localPlayer))
        {
            MoveVisualDown(__instance, localPlayer);
        }
        else
        {
            Restore(__instance);
        }
    }

    [HarmonyPatch(typeof(CentipedeAI), "StopClingingToPlayer")]
    [HarmonyPostfix]
    private static void StopClingingPostfix(CentipedeAI __instance)
    {
        if (__instance != null)
            Restore(__instance);
    }

    [HarmonyPatch(typeof(CentipedeAI), "OnDestroy")]
    [HarmonyPrefix]
    private static void OnDestroyPrefix(CentipedeAI __instance)
    {
        if (__instance != null)
            Restore(__instance);
    }

    private static bool IsClingingToLocalPlayer(
        CentipedeAI centipede,
        PlayerControllerB localPlayer)
    {
        if (centipede == null || localPlayer == null)
            return false;

        if (ClingingToPlayerField != null)
        {
            var clingingPlayer =
                ClingingToPlayerField.GetValue(centipede) as PlayerControllerB;

            if (clingingPlayer == localPlayer)
                return true;
        }

        if (ClingingToLocalClientField != null &&
            ClingingToLocalClientField.GetValue(centipede) is bool clinging &&
            clinging)
        {
            return true;
        }

        return false;
    }

    private static void MoveVisualDown(
        CentipedeAI centipede,
        PlayerControllerB localPlayer)
    {
        var centipedeTransform = centipede.transform;
        var instanceId = centipede.GetInstanceID();

        if (!States.TryGetValue(instanceId, out var state))
        {
            var visualRoot = FindBestVisualRoot(centipedeTransform);

            if (visualRoot == null)
                return;

            state = new State
            {
                VisualRoot = visualRoot,
                OriginalPosition = visualRoot.position,
                OriginalRotation = visualRoot.rotation,
                OriginalScale = visualRoot.localScale
            };

            States.Add(instanceId, state);
        }

        var visual = state.VisualRoot;

        if (visual == null)
        {
            States.Remove(instanceId);
            return;
        }
        visual.position =
            localPlayer.transform.TransformPoint(VisualOffset);
    }

    private static void Restore(CentipedeAI centipede)
    {
        if (centipede == null)
            return;

        var instanceId = centipede.GetInstanceID();

        if (!States.TryGetValue(instanceId, out var state))
            return;

        if (state.VisualRoot != null)
        {
            state.VisualRoot.position = state.OriginalPosition;
            state.VisualRoot.rotation = state.OriginalRotation;
            state.VisualRoot.localScale = state.OriginalScale;
        }

        States.Remove(instanceId);
    }

    private static Transform FindBestVisualRoot(Transform root)
    {
        if (root == null)
            return null!;

        var bestRoot = root;
        var bestRendererCount = CountRenderers(root);

        var stack = new Stack<Transform>(16);
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();

            if (current == null)
                continue;

            var rendererCount = CountRenderers(current);

            if (rendererCount > bestRendererCount)
            {
                bestRendererCount = rendererCount;
                bestRoot = current;
            }

            for (var i = 0; i < current.childCount; i++)
            {
                stack.Push(current.GetChild(i));
            }
        }

        return bestRoot;
    }

    private static int CountRenderers(Transform root)
    {
        if (root == null)
            return 0;

        return root.GetComponentsInChildren<Renderer>(true).Length;
    }
}