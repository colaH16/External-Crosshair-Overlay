using System;
using System.Diagnostics;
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
        OverlayConfig profile;

        // An editor can replace an equivalent snapshot while the same game is
        // still connected. Keep physical state, toggles and pending deadlines.
        internal void Rebind(OverlayConfig equivalent) { profile = equivalent; }
        int pressed;
        // A hold belongs to a physical button. All toggle buttons control one selection.
        public struct Entry
        {
            public long Due, Start, InputTicks;
            public int Delay;
            public bool Toggle;
        }

        readonly Entry[] waiting = new Entry[5];
        int pendingToggle = -1;
        public Entry NextEntry
        {
            get
            {
                Entry first = default(Entry);
                foreach (var entry in waiting)
                    if (entry.Due != 0 && (first.Due == 0 || entry.Due < first.Due)) first = entry;
                return first;
            }
        }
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
                if (IsPressed(i) && profile.MouseAction(i) == action &&
                    (action != InputAction.HoldAlternate || waiting[i].Due == 0)) return true;
            return false;
        }

        public bool Visible => !Disabled && !Holding(InputAction.HoldHide);
        public bool AlternateActive => profile.UseAlternate &&
            (AlternateSelected || Holding(InputAction.HoldAlternate));

        public void ResetAlternate()
        {
            AlternateSelected = false;
            CancelEntries();
        }

        public void CancelEntries()
        {
            for (int i = 0; i < waiting.Length; i++) CancelEntry(i);
        }

        public void CancelEntry(int i)
        {
            if (waiting[i].Due == 0) return;
            // Cancelling an unfulfilled hold must not turn it into a live hold.
            if (!waiting[i].Toggle) pressed &= ~(1 << (2 * i));
            if (pendingToggle == i) pendingToggle = -1;
            waiting[i] = default(Entry);
        }

        public void Toggle() { Disabled = !Disabled; }

        public void ToggleAlternate()
        {
            if (!profile.UseAlternate) return;
            // Keyboard toggles share the toggle selection, never a physical hold.
            if (pendingToggle >= 0) CancelEntry(pendingToggle);
            AlternateSelected = !AlternateSelected;
        }

        void Trigger(int i, long start, bool wasAlternate)
        {
            var action = profile.MouseAction(i);
            if (action == InputAction.ToggleHide) Toggle();
            if (!profile.UseAlternate || !NeedsAlternate(action)) return;

            bool toggle = action == InputAction.ToggleAlternate;
            if (toggle && pendingToggle >= 0) { CancelEntry(pendingToggle); return; }
            if (toggle && AlternateSelected) { AlternateSelected = false; return; }

            int delay = profile.DelayMs(i);
            if (delay == 0 || wasAlternate)
            {
                if (toggle) AlternateSelected = true;
                return;
            }
            if (toggle) pendingToggle = i;
            waiting[i] = new Entry { Toggle = toggle, Start = start, Delay = delay,
                Due = start + (delay * Stopwatch.Frequency + 999) / 1000 };
        }

        public void FinishInput(long start, long end)
        {
            for (int i = 0; i < waiting.Length; ++i)
                if (waiting[i].Due != 0 && waiting[i].Start == start) waiting[i].InputTicks = end - start;
        }

        // AC-046. Even if a wake-up is early or stale, only current deadlines count.
        public void Advance(long now)
        {
            for (int i = 0; i < waiting.Length; i++)
            {
                var entry = waiting[i];
                if (entry.Due == 0 || now < entry.Due) continue;
                if (entry.Toggle)
                {
                    AlternateSelected = profile.UseAlternate && profile.MouseAction(i) == InputAction.ToggleAlternate;
                    pendingToggle = -1;
                }
                waiting[i] = default(Entry);
            }
        }

        public void Buttons(int flags) => Buttons(flags, Stopwatch.GetTimestamp());

        public void Buttons(int flags, long start)
        {
            for (int i = 0; i < 5; ++i)
            {
                int bit = 1 << (2 * i);
                if ((flags & bit) != 0 && (pressed & bit) == 0)
                {
                    bool active = AlternateActive;
                    pressed |= bit;
                    Trigger(i, start, active);
                }
                if ((flags & (bit << 1)) != 0)
                {
                    pressed &= ~bit;
                    if (!waiting[i].Toggle) CancelEntry(i);
                }
            }
        }

        // AC-025/027: taking a snapshot must not manufacture a new down edge.
        public void Resume(int buttons)
        {
            Disabled = false;
            ResetAlternate();
            SyncButtons(buttons);
        }

        public void SyncButtons(int flags, bool acceptNew = true)
        {
            pressed = flags & (acceptNew ? 0x155 : pressed);
            for (int i = 0; i < waiting.Length; i++)
                if (!IsPressed(i) && !waiting[i].Toggle) CancelEntry(i);
        }
    }
}
