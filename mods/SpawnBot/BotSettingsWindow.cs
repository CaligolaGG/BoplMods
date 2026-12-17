using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace SpawnBot;

/// <summary>
/// The bot settings window (IMGUI): right-click SpawnBot in the character select ability grid (keyboard and mouse
/// player) to open it. Size, movement and perma jump are saved to the config file at once and used by the next bots
/// (movement and perma jump also by the bots already out).
/// </summary>
internal sealed class BotSettingsWindow : MonoBehaviour
{
    private const int WindowId = 0x5B07;
    private const float Width = 460f;

    private static BotSettingsWindow _instance;
    private static int _closedOnFrame = -1;

    private bool _open;
    private string _size;
    private string _movement;
    private bool _permaJump;
    private string _message;
    private Rect _window;
    private Texture2D _backdrop;
    private readonly List<Behaviour> _disabledEventSystems = new();

    /// <summary>True while open, and for the frame it closed in (the key or click that closed it must not reach the menu).</summary>
    internal static bool BlocksMenuInput => (_instance != null && _instance._open) || Time.frameCount == _closedOnFrame;

    internal static void Open()
    {
        if (_instance == null)
        {
            // Own GameObject: the plugin's one is destroyed by the game before the main menu.
            var go = new GameObject("SpawnBot.SettingsWindow");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<BotSettingsWindow>();
        }
        _instance.Show();
    }

    private void Show()
    {
        _size = Plugin.BotSize.Value.ToString(CultureInfo.InvariantCulture);
        _movement = Plugin.BotMovement.Value.ToString(CultureInfo.InvariantCulture);
        _permaJump = Plugin.BotPermaJump.Value;
        _message = null;
        _window = default;
        _open = true;
        SetMenuEventSystems(false);
    }

    private void Close()
    {
        _open = false;
        _closedOnFrame = Time.frameCount;
        SetMenuEventSystems(true);
    }

    private void Update()
    {
        if (_open && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
    }

    private void OnDisable()
    {
        if (_open)
            Close();
    }

    private void OnGUI()
    {
        if (!_open)
            return;

        // Laid out for 720p, scaled up on bigger screens.
        float scale = Mathf.Max(1f, Screen.height / 720f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Screen.width / scale, height = Screen.height / scale;

        if (_backdrop == null)
        {
            _backdrop = new Texture2D(1, 1) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            _backdrop.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
            _backdrop.Apply();
        }
        GUI.DrawTexture(new Rect(0, 0, width, height), _backdrop);

        if (_window.width <= 0f)
            _window = new Rect((width - Width) / 2f, (height - 260f) / 2f, Width, 260f);
        _window = GUI.ModalWindow(WindowId, _window, DrawWindow, "SpawnBot: bot settings");
    }

    private void DrawWindow(int id)
    {
        GUILayout.Label("Used by the bots spawned from now on (movement and jump also by the ones already out).");
        GUILayout.Space(6f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Size", GUILayout.Width(120f));
        _size = GUILayout.TextField(_size, GUILayout.Width(80f));
        GUILayout.Label($"3 = normal ({BotBrain.MinSize}-{BotBrain.MaxSize})");
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Movement", GUILayout.Width(120f));
        _movement = GUILayout.TextField(_movement, GUILayout.Width(80f));
        GUILayout.Label("distance before turning (0 = still)");
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("Perma jump", GUILayout.Width(120f));
        _permaJump = GUILayout.Toggle(_permaJump, _permaJump ? " on" : " off");
        GUILayout.EndHorizontal();

        GUILayout.FlexibleSpace();
        if (!string.IsNullOrEmpty(_message))
            GUILayout.Label(_message);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Apply"))
            Apply();
        if (GUILayout.Button("Apply & close") && Apply())
            Close();
        if (GUILayout.Button("Close (Esc)"))
            Close();
        GUILayout.EndHorizontal();

        GUI.DragWindow();
    }

    /// <returns>False if a value isn't valid (nothing is changed then).</returns>
    private bool Apply()
    {
        if (!int.TryParse(_size.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ||
            size < BotBrain.MinSize || size > BotBrain.MaxSize)
        {
            _message = $"Size must be a whole number from {BotBrain.MinSize} to {BotBrain.MaxSize}.";
            return false;
        }
        if (!float.TryParse(_movement.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float movement) ||
            movement < 0f || movement > 200f)
        {
            _message = "Movement must be a number from 0 to 200.";
            return false;
        }

        Plugin.BotSize.Value = size;
        Plugin.BotMovement.Value = movement;
        Plugin.BotPermaJump.Value = _permaJump;
        _size = size.ToString(CultureInfo.InvariantCulture);
        _movement = movement.ToString(CultureInfo.InvariantCulture);
        _message = "Saved.";
        Plugin.Log.LogInfo($"Bot settings: size {size}, movement {movement}, perma jump {_permaJump}.");
        return true;
    }

    /// <summary>Stops the menu's uGUI from receiving clicks (e.g. an ability under the window) while open.</summary>
    private void SetMenuEventSystems(bool enabled)
    {
        if (!enabled)
        {
            foreach (EventSystem system in FindObjectsOfType<EventSystem>())
            {
                if (system.enabled)
                {
                    system.enabled = false;
                    _disabledEventSystems.Add(system);
                }
            }
            return;
        }
        foreach (Behaviour system in _disabledEventSystems)
        {
            if (system != null)
                system.enabled = true;
        }
        _disabledEventSystems.Clear();
    }
}

/// <summary>Right-click SpawnBot in the character select ability grid to open the bot settings.</summary>
[HarmonyPatch(typeof(AbilityGrid), nameof(AbilityGrid.Update))]
internal static class OpenBotSettingsOnRightClickPatch
{
    private static void Postfix(AbilityGrid __instance)
    {
        if (BotSettingsWindow.BlocksMenuInput || !__instance.usesKeyboardAndMouse)
            return;
        if (Mouse.current == null || !Mouse.current.rightButton.wasPressedThisFrame)
            return;
        // Hovering an entry selects it, so the selection is the entry under the mouse.
        int index = __instance.SelectedIcon + 1;
        if (index >= 0 && index < __instance.abilityIcons.sprites.Count &&
            __instance.abilityIcons.sprites[index].name == AbilityRegistration.AbilityName)
            BotSettingsWindow.Open();
    }
}

/// <summary>
/// While the window is open, typing in it must not drive the menu (WASD navigate, Enter/Space confirm, Esc goes
/// back...): the character select scripts that read the keyboard are skipped.
/// </summary>
[HarmonyPatch]
internal static class BlockMenuInputWhileOpenPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var targets = new (System.Type Type, string Method)[]
        {
            (typeof(AbilityGrid), "Update"),
            (typeof(CharacterSelectBox), "Update"),
            (typeof(CharacterSelectBox), "LateUpdate"),
            (typeof(CharacterSelectHandler), "Update"),
            (typeof(CharSelectClickToJoin), "LateUpdate"),
            (typeof(SelectAbility), "Update"),
            (typeof(SelectColor), "Update"),
            (typeof(TeamSelector), "Update"),
            (typeof(ReadyButton), "Update"),
        };
        foreach (var (type, method) in targets)
        {
            MethodInfo m = AccessTools.DeclaredMethod(type, method);
            if (m != null)
                yield return m;
            else
                Plugin.Log.LogWarning($"Input blocker: {type.Name}.{method} not found (game update?).");
        }
    }

    private static bool Prefix() => !BotSettingsWindow.BlocksMenuInput;
}
