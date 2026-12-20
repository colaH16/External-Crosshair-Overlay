using System;
using System.Collections.Generic;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public enum InputAction
    {
        None, HoldHide, ToggleHide, HoldAlternate, ToggleAlternate, Adjust,
        Left, Right, Up, Down, FastLeft, FastRight, FastUp, FastDown
    }

    public sealed class Shortcut
    {
        public int Key { get; set; }
        public int Modifiers { get; set; }
        public InputAction Action { get; set; }

        public Shortcut() { }
        public Shortcut(int key, InputAction action, int modifiers = 0)
        {
            Key = key;
            Action = action;
            Modifiers = modifiers;
        }

        public static Shortcut[] Defaults() => new[] {
            new Shortcut(0xBB, InputAction.ToggleHide), new Shortcut(0xBD, InputAction.Adjust),
            new Shortcut(0x25, InputAction.Left), new Shortcut(0x27, InputAction.Right),
            new Shortcut(0x26, InputAction.Up), new Shortcut(0x28, InputAction.Down),
            new Shortcut('A', InputAction.FastLeft), new Shortcut('D', InputAction.FastRight),
            new Shortcut('W', InputAction.FastUp), new Shortcut('S', InputAction.FastDown)
        };
    }

    public sealed class InputState
    {
        readonly OverlayConfig profile;
        int pressed;
        public bool Disabled { get; private set; }
        public bool AlternateSelected { get; private set; }
        public bool HideOnRightClick
        {
            get => profile.HideOnRightClick;
            set => profile.HideOnRightClick = value;
        }

        public InputState() : this(new OverlayConfig()) { }
        public InputState(OverlayConfig profile) { this.profile = profile; }

        public static bool NeedsAlternate(InputAction action) =>
            action == InputAction.HoldAlternate || action == InputAction.ToggleAlternate;

        public bool IsPressed(int i) => (pressed & (1 << (2 * i))) != 0;

        public bool Holding(InputAction action)
        {
            for (int i = 0; i < 5; ++i)
                if (IsPressed(i) && profile.MouseAction(i) == action) return true;
            return false;
        }

        public bool Visible => !Disabled && !Holding(InputAction.HoldHide);
        public bool AlternateActive => profile.UseAlternate &&
            (AlternateSelected || Holding(InputAction.HoldAlternate));

        public void ResetAlternate() { AlternateSelected = false; }

        public void Toggle() { Disabled = !Disabled; }

        void Trigger(InputAction action)
        {
            if (action == InputAction.ToggleHide) Toggle();
            if (action == InputAction.ToggleAlternate && profile.UseAlternate)
                AlternateSelected = !AlternateSelected;
        }

        // RAWMOUSE has a down/up bit pair for each button. A repeated down is not a new click.
        public void Buttons(int flags)
        {
            for (int i = 0; i < 5; ++i)
            {
                int bit = 1 << (2 * i);
                if ((flags & bit) != 0 && (pressed & bit) == 0)
                {
                    pressed |= bit;
                    Trigger(profile.MouseAction(i));
                }
                if ((flags & (bit << 1)) != 0) pressed &= ~bit;
            }
        }

        // AC-025/027: taking a snapshot must not manufacture a new down edge.
        public void Resume(int buttons)
        {
            Disabled = false;
            AlternateSelected = false;
            SyncButtons(buttons);
        }

        public void SyncButtons(int flags) { pressed = flags & 0x155; }
    }
}
