using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace DuelPrep
{
    /// <summary>Gamepad input and rumble. Input System gamepads, with a HID fallback for 8BitDo on macOS; rumble goes through ArenaRumble (SDL3) first.</summary>
    public class ArenaGamepad
    {
        public const float Deadzone = 0.25f;
        const float TriggerThreshold = 0.45f;

        public enum ControllerType
        {
            Xbox,
            PlayStation,
            Switch
        }

        public struct PromptLabels
        {
            public string deviceLabel;
            public string jump;
            public string attack;
            public string dodge;
            public string parry;
            public string dash;
            public string skill;
            public string start;
            public string select;
        }

        public bool UsingGamepad { get; private set; }
        public bool IsConnected { get; private set; }
        public ControllerType CurrentType { get; private set; } = ControllerType.Xbox;

        bool prevLt, prevRt;
        float rumbleTimer;
        int activeRumbleLevel;
        bool loggedDevices;

        static ControllerType DetectTypeFromName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return ControllerType.Xbox;
            string s = raw.ToLowerInvariant();
            if (s.Contains("dualsense") || s.Contains("dualshock") || s.Contains("playstation")
                || s.Contains("sony") || s.Contains("ps4") || s.Contains("ps5") || s.Contains("wireless controller"))
                return ControllerType.PlayStation;
            if (s.Contains("switch") || s.Contains("nintendo") || s.Contains("joy-con") || s.Contains("pro controller"))
                return ControllerType.Switch;
            return ControllerType.Xbox;
        }

        public PromptLabels GetLabels()
        {
            switch (CurrentType)
            {
                case ControllerType.PlayStation:
                    return new PromptLabels
                    {
                        deviceLabel = "PLAYSTATION",
                        jump = "×",
                        attack = "□",
                        dodge = "○ / R2",
                        parry = "L1 / L2",
                        dash = "R1",
                        skill = "△",
                        start = "Options",
                        select = "Share"
                    };
                case ControllerType.Switch:
                    return new PromptLabels
                    {
                        deviceLabel = "SWITCH",
                        jump = "B",
                        attack = "Y",
                        dodge = "A / ZR",
                        parry = "L / ZL",
                        dash = "R",
                        skill = "X",
                        start = "+",
                        select = "-"
                    };
                default:
                    return new PromptLabels
                    {
                        deviceLabel = "XBOX",
                        jump = "A",
                        attack = "X",
                        dodge = "B / RT",
                        parry = "LB / LT",
                        dash = "RB",
                        skill = "Y",
                        start = "Start",
                        select = "Back"
                    };
            }
        }

        public struct FrameButtons
        {
            public bool jumpDown;
            public bool attackDown;
            public bool dodgeDown;
            public bool parryDown;
            public bool dashDown;
            public bool fatalDrawDown;
            public bool restartDown;
            public bool introDown;
            public bool skipDown;
        }

#if ENABLE_INPUT_SYSTEM
        InputDevice FindFallbackHidController()
        {
            if (Joystick.current != null) return Joystick.current;
            var devs = InputSystem.devices;
            for (int i = 0; i < devs.Count; i++)
            {
                var d = devs[i];
                if (d == null || !d.enabled) continue;
                if (d is Keyboard || d is Pointer || d is Gamepad) continue;
                string n = (d.displayName + " " + d.description.product).ToLowerInvariant();
                if (n.Contains("controller") || n.Contains("gamepad") || n.Contains("8bitdo") || n.Contains("joystick") || n.Contains("xbox") || n.Contains("dual"))
                    return d;
            }
            return null;
        }

        void LogDevicesOnce()
        {
            if (loggedDevices) return;
            loggedDevices = true;
            var list = new List<string>();
            foreach (var d in InputSystem.devices)
                if (!(d is Keyboard) && !(d is Pointer))
                    list.Add($"{d.displayName}[{d.layout}]");
            Debug.Log($"[ArenaGamepad] Gamepad.current={(Gamepad.current != null ? Gamepad.current.displayName : "null")} | Non-KB devices: {(list.Count > 0 ? string.Join(", ", list) : "none")}");
        }
#endif

        public FrameButtons PollButtons()
        {
            var b = new FrameButtons();
#if ENABLE_INPUT_SYSTEM
            LogDevicesOnce();
            var gp = Gamepad.current;
            if (gp != null)
            {
                IsConnected = true;
                CurrentType = DetectTypeFromName(gp.displayName + " " + gp.description.product + " " + gp.description.manufacturer);
                Vector2 stick = gp.leftStick.ReadValue();
                Vector2 dpad = gp.dpad.ReadValue();
                bool up = stick.y > Deadzone || dpad.y > 0.5f;
                bool down = stick.y < -Deadzone || dpad.y < -0.5f;

                bool ltNow = gp.leftTrigger.ReadValue() >= TriggerThreshold;
                bool rtNow = gp.rightTrigger.ReadValue() >= TriggerThreshold;
                bool ltDown = ltNow && !prevLt;
                bool rtDown = rtNow && !prevRt;
                prevLt = ltNow;
                prevRt = rtNow;

                b.jumpDown = gp.buttonSouth.wasPressedThisFrame;
                b.attackDown = gp.buttonWest.wasPressedThisFrame;
                b.dodgeDown = gp.buttonEast.wasPressedThisFrame || rtDown;
                b.parryDown = gp.leftShoulder.wasPressedThisFrame || ltDown;
                b.dashDown = gp.rightShoulder.wasPressedThisFrame;
                b.fatalDrawDown = gp.buttonNorth.wasPressedThisFrame;

                b.restartDown = gp.startButton.wasPressedThisFrame;
                b.introDown = gp.selectButton.wasPressedThisFrame;
                b.skipDown = b.jumpDown || b.restartDown;

                if (b.jumpDown || b.attackDown || b.dodgeDown || b.parryDown || b.dashDown
                    || b.fatalDrawDown
                    || b.restartDown || b.introDown
                    || stick.sqrMagnitude > Deadzone * Deadzone || dpad.sqrMagnitude > 0.25f)
                {
                    UsingGamepad = true;
                }
                return b;
            }

            // Fallback: generic HID joystick
            var hid = FindFallbackHidController();
            if (hid != null)
            {
                IsConnected = true;
                CurrentType = DetectTypeFromName(hid.displayName + " " + hid.description.product + " " + hid.description.manufacturer);
                ReadHidAxes(hid, out float hx, out bool up, out bool down);
                var btns = new List<ButtonControl>();
                foreach (var c in hid.allControls)
                {
                    if (c is ButtonControl bc && !c.synthetic && !(c.parent is DpadControl) && !(c.parent is StickControl))
                        btns.Add(bc);
                }
                bool BtnDown(int idx) => idx >= 0 && idx < btns.Count && btns[idx].wasPressedThisFrame;

                // HID button order: 0 A, 1 B, 2/3 X, 3/4 Y, 4/6 LB, 5/7 RB
                b.jumpDown = BtnDown(0);
                b.dodgeDown = BtnDown(1) || BtnDown(9);
                b.attackDown = BtnDown(2) || BtnDown(3);
                if (BtnDown(4) && btns.Count > 10) // 8BitDo D-Input shifts Y to 4, LB to 6, RB to 7
                    b.fatalDrawDown = true;
                b.parryDown = BtnDown(6) || BtnDown(8);
                b.dashDown = BtnDown(7);
                b.introDown = BtnDown(10);
                b.restartDown = BtnDown(11);
                b.skipDown = b.jumpDown || b.restartDown;

                if (b.jumpDown || b.attackDown || b.dodgeDown || b.parryDown || b.dashDown
                    || b.fatalDrawDown || b.restartDown
                    || Mathf.Abs(hx) > Deadzone || up || down)
                    UsingGamepad = true;
                return b;
            }
#endif
            // Fallback 2: Legacy Unity InputManager joystick
            return PollLegacyButtons();
        }

        FrameButtons PollLegacyButtons()
        {
            var b = new FrameButtons();
            string[] names = Input.GetJoystickNames();
            bool any = false;
            string firstName = null;
            for (int i = 0; i < names.Length; i++)
                if (!string.IsNullOrEmpty(names[i])) { any = true; firstName = names[i]; break; }
            IsConnected = any;
            if (!any) return b;
            CurrentType = DetectTypeFromName(firstName);

            float vy = Input.GetAxisRaw("Vertical");
            bool up = vy > Deadzone;
            bool down = vy < -Deadzone;

            b.jumpDown = Input.GetKeyDown(KeyCode.JoystickButton0);
            b.dodgeDown = Input.GetKeyDown(KeyCode.JoystickButton1);
            b.attackDown = Input.GetKeyDown(KeyCode.JoystickButton2);
            b.fatalDrawDown = Input.GetKeyDown(KeyCode.JoystickButton3);
            b.parryDown = Input.GetKeyDown(KeyCode.JoystickButton4);
            b.dashDown = Input.GetKeyDown(KeyCode.JoystickButton5);
            b.introDown = Input.GetKeyDown(KeyCode.JoystickButton6);
            b.restartDown = Input.GetKeyDown(KeyCode.JoystickButton7);
            b.skipDown = b.jumpDown || b.restartDown;

            if (b.jumpDown || b.attackDown || b.dodgeDown || b.parryDown || b.dashDown
                || b.fatalDrawDown || b.restartDown)
                UsingGamepad = true;
            return b;
        }

#if ENABLE_INPUT_SYSTEM
        void ReadHidAxes(InputDevice hid, out float moveX, out bool holdUp, out bool holdDown)
        {
            moveX = 0f; holdUp = false; holdDown = false;
            if (hid is Joystick joy)
            {
                Vector2 st = joy.stick.ReadValue();
                Vector2 hat = joy.hatswitch != null ? joy.hatswitch.ReadValue() : Vector2.zero;
                if (st.x > Deadzone || hat.x > 0.5f) moveX = 1f;
                else if (st.x < -Deadzone || hat.x < -0.5f) moveX = -1f;
                holdUp = st.y > Deadzone || hat.y > 0.5f;
                holdDown = st.y < -Deadzone || hat.y < -0.5f;
                return;
            }
            foreach (var c in hid.allControls)
            {
                if (c is StickControl sc)
                {
                    Vector2 v = sc.ReadValue();
                    if (Mathf.Abs(v.x) > Deadzone) moveX = v.x > 0f ? 1f : -1f;
                    if (v.y > Deadzone) holdUp = true;
                    if (v.y < -Deadzone) holdDown = true;
                    break;
                }
                if (c is DpadControl dc)
                {
                    Vector2 v = dc.ReadValue();
                    if (v.x > 0.5f) moveX = 1f;
                    else if (v.x < -0.5f) moveX = -1f;
                    if (v.y > 0.5f) holdUp = true;
                    if (v.y < -0.5f) holdDown = true;
                }
            }
        }
#endif

        public void ReadAxes(out float moveX, out bool holdUp, out bool holdDown)
        {
            moveX = 0f;
            holdUp = false;
            holdDown = false;
#if ENABLE_INPUT_SYSTEM
            var gp = Gamepad.current;
            if (gp != null)
            {
                Vector2 stick = gp.leftStick.ReadValue();
                Vector2 dpad = gp.dpad.ReadValue();

                if (dpad.x > 0.5f || stick.x > Deadzone) moveX = 1f;
                else if (dpad.x < -0.5f || stick.x < -Deadzone) moveX = -1f;

                holdUp = dpad.y > 0.5f || stick.y > Deadzone;
                holdDown = dpad.y < -0.5f || stick.y < -Deadzone;
                return;
            }
            var hid = FindFallbackHidController();
            if (hid != null)
            {
                ReadHidAxes(hid, out moveX, out holdUp, out holdDown);
                return;
            }
#endif
            if (!IsConnected) return;
            float hx = Input.GetAxisRaw("Horizontal");
            float vy = Input.GetAxisRaw("Vertical");
            if (hx > Deadzone) moveX = 1f;
            else if (hx < -Deadzone) moveX = -1f;
            holdUp = vy > Deadzone;
            holdDown = vy < -Deadzone;
        }

        public void NotifyKeyboardUsed()
        {
            UsingGamepad = false;
        }

        /// <summary>Rumble level 1 (light hit) to 7 (slam).</summary>
        public void VibrateLevel(int level)
        {
            level = Mathf.Clamp(level, 1, 7);
            if (rumbleTimer > 0f && level < activeRumbleLevel) return;
            activeRumbleLevel = level;
            switch (level)
            {
                case 1: PulseRumble(0.35f, 0.50f, 5f / 60f); break;
                case 2: PulseRumble(0.45f, 0.60f, 10f / 60f); break;
                case 3: PulseRumble(0.55f, 0.75f, 10f / 60f); break;
                case 4: PulseRumble(0.65f, 0.75f, 20f / 60f); break;
                case 5: PulseRumble(0.75f, 0.85f, 20f / 60f); break;
                case 6: PulseRumble(0.85f, 1.00f, 20f / 60f); break;
                case 7: PulseRumble(1.00f, 1.00f, 25f / 60f); break;
            }
        }

        public void PulseRumble(float lowFreq, float highFreq, float durationSec)
        {
            if (!UsingGamepad) return;
            // SDL first: it reaches pads the Input System cannot rumble (Bluetooth PlayStation, Xbox on macOS, Switch Pro, 8BitDo).
            bool sdl = ArenaRumble.Rumble(lowFreq, highFreq, durationSec);
#if ENABLE_INPUT_SYSTEM
            var gp = Gamepad.current;
            if (gp != null && (!sdl || UnityRumblesItself(gp)))
                gp.SetMotorSpeeds(Mathf.Clamp01(lowFreq), Mathf.Clamp01(highFreq));
#endif
            rumbleTimer = Mathf.Max(rumbleTimer, durationSec);
        }

#if ENABLE_INPUT_SYSTEM
        // On Windows SDL is kept off XInput (see ArenaRumble), so Xbox pads still need the Input System's rumble.
        // Elsewhere, when SDL rumbled a pad, sending the Input System's command too would hit the same pad twice.
        static bool UnityRumblesItself(Gamepad gp)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return gp is UnityEngine.InputSystem.XInput.XInputController;
#else
            return false;
#endif
        }
#endif

        public void TickRumble(float dt)
        {
            ArenaRumble.Tick(dt); // every frame, so SDL notices pads plugged in or switched on mid-fight
            if (rumbleTimer <= 0f) return;
            rumbleTimer -= dt;
            if (rumbleTimer <= 0f)
                StopRumble();
        }

        public void StopRumble()
        {
            rumbleTimer = 0f;
            activeRumbleLevel = 0;
            ArenaRumble.Stop();
#if ENABLE_INPUT_SYSTEM
            var gp = Gamepad.current;
            if (gp != null) gp.SetMotorSpeeds(0f, 0f);
#endif
        }
    }
}
