using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Controller rumble through SDL3 (Assets/Plugins: SDL3.dylib for macOS, SDL3.dll for Windows x64).
    /// Why SDL: the Input System only rumbles a PS4/PS5 pad on USB and, on Windows, Xbox pads. SDL also drives
    /// PS4/PS5 over Bluetooth, Xbox pads on macOS, the Switch Pro and the 8BitDo models that have motors.
    /// Buttons and sticks are still read by the Input System: SDL opens HID devices shared on macOS, and the
    /// Input System reads the PS4/PS5 Bluetooth reports that SDL switches the pads to when it rumbles them.
    /// If the library is missing (for example on an Intel-only or other platform) nothing breaks:
    /// Rumble returns false and ArenaGamepad falls back to Gamepad.SetMotorSpeeds.
    /// </summary>
    public static class ArenaRumble
    {
        const string Lib = "SDL3";
        const uint SDL_INIT_GAMEPAD = 0x00002000u; // implies joystick and events

        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SDL_Init(uint flags);
        [DllImport(Lib)] static extern void SDL_QuitSubSystem(uint flags);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SDL_SetHint(string name, string value);
        [DllImport(Lib)] static extern IntPtr SDL_GetError();
        [DllImport(Lib)] static extern void SDL_SetJoystickEventsEnabled([MarshalAs(UnmanagedType.U1)] bool enabled);
        [DllImport(Lib)] static extern void SDL_SetGamepadEventsEnabled([MarshalAs(UnmanagedType.U1)] bool enabled);
        [DllImport(Lib)] static extern void SDL_UpdateGamepads();
        [DllImport(Lib)] static extern IntPtr SDL_GetGamepads(out int count);
        [DllImport(Lib)] static extern void SDL_free(IntPtr mem);
        [DllImport(Lib)] static extern IntPtr SDL_OpenGamepad(uint instanceId);
        [DllImport(Lib)] static extern void SDL_CloseGamepad(IntPtr gamepad);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SDL_GamepadConnected(IntPtr gamepad);
        [DllImport(Lib)] static extern IntPtr SDL_GetGamepadName(IntPtr gamepad);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] static extern bool SDL_RumbleGamepad(IntPtr gamepad, ushort low, ushort high, uint durationMs);

        class Pad
        {
            public IntPtr handle;
            public string name;
            public bool reported; // first rumble result logged once, so a pad without motors shows up in the log
        }

        static bool tried, ready, hooked;
        static readonly Dictionary<uint, Pad> pads = new Dictionary<uint, Pad>();
        static float rescanTimer;

        /// <summary>True while SDL is loaded and at least one pad is open.</summary>
        public static bool HasPads => ready && pads.Count > 0;

        static bool EnsureInit()
        {
            if (tried) return ready;
            tried = true;
            // Batch runs (VerifyAll, animtest) have no controllers; skipping keeps them free of native side effects.
            if (Application.isBatchMode) return false;
            try
            {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                // On Windows, Unity already rumbles XInput (Xbox) pads, and SDL's RawInput/WGI/DirectInput backends
                // register for raw gamepad input or a helper window, which could take input away from Unity.
                // Keep SDL on its HIDAPI drivers only: PS4, PS5, Switch Pro, 8BitDo.
                SDL_SetHint("SDL_JOYSTICK_RAWINPUT", "0");
                SDL_SetHint("SDL_JOYSTICK_WGI", "0");
                SDL_SetHint("SDL_XINPUT_ENABLED", "0");
                SDL_SetHint("SDL_JOYSTICK_DIRECTINPUT", "0");
                SDL_SetHint("SDL_JOYSTICK_HIDAPI_XBOX", "0");
#endif
                if (!SDL_Init(SDL_INIT_GAMEPAD))
                {
                    Debug.LogWarning("[ArenaRumble] SDL_Init failed: " + Marshal.PtrToStringAnsi(SDL_GetError()));
                    return false;
                }
                // No event loop reads SDL's queue; SDL_UpdateGamepads below polls hotplug and state instead.
                SDL_SetJoystickEventsEnabled(false);
                SDL_SetGamepadEventsEnabled(false);
                ready = true;
                if (!hooked)
                {
                    // Subscribed once: Shutdown resets 'tried', so Init can run again in the same session.
                    hooked = true;
                    Application.quitting += Shutdown;
#if UNITY_EDITOR
                    // The native library stays loaded across script reloads; close it so the next Init starts clean.
                    UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
                    UnityEditor.EditorApplication.playModeStateChanged += s =>
                    {
                        if (s == UnityEditor.PlayModeStateChange.ExitingPlayMode) Shutdown();
                    };
#endif
                }
                Debug.Log("[ArenaRumble] SDL ready");
                Refresh();
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
            {
                Debug.LogWarning("[ArenaRumble] SDL not available, using Input System rumble only: " + e.Message);
                ready = false;
            }
            return ready;
        }

        /// <summary>Called every frame: lets SDL see new or removed pads.</summary>
        public static void Tick(float dt)
        {
            if (!EnsureInit()) return;
            SDL_UpdateGamepads();
            rescanTimer -= dt;
            if (rescanTimer <= 0f)
            {
                rescanTimer = 1f;
                Refresh();
            }
        }

        static void Refresh()
        {
            var removed = new List<uint>();
            foreach (var kv in pads)
                if (!SDL_GamepadConnected(kv.Value.handle)) removed.Add(kv.Key);
            foreach (var id in removed)
            {
                Debug.Log($"[ArenaRumble] pad removed: {pads[id].name}");
                SDL_CloseGamepad(pads[id].handle);
                pads.Remove(id);
            }

            IntPtr list = SDL_GetGamepads(out int count);
            if (list == IntPtr.Zero) return;
            for (int i = 0; i < count; i++)
            {
                uint id = (uint)Marshal.ReadInt32(list, i * 4);
                if (pads.ContainsKey(id)) continue;
                IntPtr handle = SDL_OpenGamepad(id);
                if (handle == IntPtr.Zero) continue;
                string name = Marshal.PtrToStringAnsi(SDL_GetGamepadName(handle)) ?? "pad";
                pads[id] = new Pad { handle = handle, name = name };
                Debug.Log($"[ArenaRumble] pad opened: {name}");
            }
            SDL_free(list);
        }

        /// <summary>Rumbles every open pad (single-player game). Returns true if at least one accepted it.</summary>
        public static bool Rumble(float low, float high, float durationSec)
        {
            if (!EnsureInit() || pads.Count == 0) return false;
            ushort lo = (ushort)(Mathf.Clamp01(low) * 65535f);
            ushort hi = (ushort)(Mathf.Clamp01(high) * 65535f);
            uint ms = (uint)Mathf.Max(0f, durationSec * 1000f);
            bool any = false;
            foreach (var pad in pads.Values)
            {
                bool ok = SDL_RumbleGamepad(pad.handle, lo, hi, ms);
                if (!pad.reported && (lo > 0 || hi > 0))
                {
                    pad.reported = true;
                    Debug.Log(ok
                        ? $"[ArenaRumble] rumble ok: {pad.name}"
                        : $"[ArenaRumble] rumble refused by {pad.name}: {Marshal.PtrToStringAnsi(SDL_GetError())}");
                }
                any |= ok;
            }
            return any;
        }

        public static void Stop()
        {
            if (!ready) return;
            foreach (var pad in pads.Values) SDL_RumbleGamepad(pad.handle, 0, 0, 0);
        }

        static void Shutdown()
        {
            if (!ready) return;
            Stop();
            foreach (var pad in pads.Values) SDL_CloseGamepad(pad.handle);
            pads.Clear();
            SDL_QuitSubSystem(SDL_INIT_GAMEPAD);
            ready = false;
            tried = false; // a later Play Mode session initialises again
        }
    }
}
