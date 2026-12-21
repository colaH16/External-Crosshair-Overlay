using System.Collections.Generic;

namespace External_Crosshair_Overlay
{
    public sealed class ShortcutBindings
    {
        public const int Ctrl = 1, Shift = 2, Alt = 4;
        const int ModifierCount = 8;

        readonly InputAction[] map = new InputAction[256 * ModifierCount];
        readonly bool[] held = new bool[256];

        // null = legacy config (use defaults); empty = everything unassigned.
        // Invalid entries are dropped; the first binding of a chord wins.
        public ShortcutBindings(Shortcut[] saved)
        {
            foreach (Shortcut s in saved ?? Shortcut.Defaults())
            {
                InputAction conflict;
                if (s != null) TryAdd(s.Key, s.Modifiers, s.Action, out conflict);
            }
        }

        public InputAction Lookup(int key, int modifiers)
        {
            return IsValidChord(key, modifiers) ? map[Index(key, modifiers)] : InputAction.None;
        }

        // Call for every key-down. Toggles fire once per physical press; movement repeats.
        public InputAction Press(int key, int modifiers)
        {
            if (key < 0 || key > 255) return InputAction.None;
            bool repeat = held[key];
            held[key] = true;
            InputAction action = Lookup(key, modifiers);
            bool toggle = action == InputAction.ToggleHide || action == InputAction.ToggleAlternate
                || action == InputAction.Adjust;
            return repeat && toggle ? InputAction.None : action;
        }

        public void Release(int key)
        {
            if (key >= 0 && key <= 255) held[key] = false;
        }

        // Suppress held toggles on focus return, without generating a new action.
        public void SyncHeld(Shortcut[] shortcuts, System.Func<int, bool> down)
        {
            ResetKeys();
            foreach (var s in shortcuts ?? Shortcut.Defaults())
                if (s != null && IsValidChord(s.Key, s.Modifiers)) held[s.Key] = down(s.Key);
        }

        public void ResetKeys()
        {
            System.Array.Clear(held, 0, held.Length);
        }

        // On failure, conflict is the other action using the chord, or None if the input is invalid.
        public bool TryAdd(int key, int modifiers, InputAction action, out InputAction conflict)
        {
            conflict = InputAction.None;
            if (!IsValidChord(key, modifiers) || !IsExposed(action)) return false;
            InputAction current = map[Index(key, modifiers)];
            if (current != InputAction.None && current != action)
            {
                conflict = current;
                return false;
            }
            map[Index(key, modifiers)] = action;
            return true;
        }

        // Moves an existing binding to a new chord. A failure leaves the old binding intact.
        public bool TryReplace(int oldKey, int oldModifiers, int newKey, int newModifiers,
            out InputAction conflict)
        {
            conflict = InputAction.None;
            InputAction action = Lookup(oldKey, oldModifiers);
            if (action == InputAction.None) return false;
            if (!TryAdd(newKey, newModifiers, action, out conflict)) return false;
            if (oldKey != newKey || oldModifiers != newModifiers) Delete(oldKey, oldModifiers);
            return true;
        }

        public bool Delete(int key, int modifiers)
        {
            if (Lookup(key, modifiers) == InputAction.None) return false;
            map[Index(key, modifiers)] = InputAction.None;
            return true;
        }

        // Fresh copies for saving, ordered by key and then modifiers.
        public Shortcut[] ToArray()
        {
            var result = new List<Shortcut>();
            for (int i = 0; i < map.Length; i++)
                if (map[i] != InputAction.None)
                    result.Add(new Shortcut(i / ModifierCount, map[i], i % ModifierCount));
            return result.ToArray();
        }

        static int Index(int key, int modifiers)
        {
            return key * ModifierCount + modifiers;
        }

        static bool IsValidChord(int key, int modifiers)
        {
            if (key <= 0 || key >= 255 || modifiers < 0 || modifiers >= ModifierCount) return false;
            if (key == 1 || key == 2 || (key >= 4 && key <= 6)) return false;   // mouse
            if (key >= 0x10 && key <= 0x12) return false;                       // Shift, Ctrl, Alt
            if (key >= 0xA0 && key <= 0xA5) return false;                       // left/right variants
            return key != 0x5B && key != 0x5C;                                  // Windows keys
        }

        static bool IsExposed(InputAction action)
        {
            return action == InputAction.ToggleHide || action == InputAction.ToggleAlternate
                || (action >= InputAction.Adjust && action <= InputAction.FastDown);
        }
    }
}
