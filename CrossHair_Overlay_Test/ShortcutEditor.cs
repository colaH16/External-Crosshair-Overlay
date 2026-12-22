using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace External_Crosshair_Overlay
{
    public partial class ShortcutEditor : Window
    {
        readonly string[] names;
        readonly InputAction[] actions;
        Shortcut[] rows;
        readonly ShortcutBindings draft;
        int key, modifiers;
        public Shortcut[] Result => draft.ToArray();

        public ShortcutEditor(string profile, Shortcut[] shortcuts, string[] names)
        {
            InitializeComponent();
            this.names = names;
            Heading.Text = profile;
            draft = new ShortcutBindings(shortcuts);
            actions = Enum.GetValues(typeof(InputAction)).Cast<InputAction>()
                .Where(a => a == InputAction.ToggleHide || a == InputAction.ToggleAlternate || a >= InputAction.Adjust)
                .ToArray();
            ActionList.ItemsSource = actions.Select(a => names[(int)a]).ToArray();
            ActionList.SelectedIndex = 0;
            RefreshList();
        }

        internal static string Label(int vk, int flags)
        {
            var keyName = KeyInterop.KeyFromVirtualKey(vk);
            string label = vk == 0xBB ? "=" : vk == 0xBD ? "-" : keyName.ToString();
            return ((flags & 1) != 0 ? "Ctrl+" : "") + ((flags & 2) != 0 ? "Shift+" : "") +
                ((flags & 4) != 0 ? "Alt+" : "") + label;
        }

        void RefreshList()
        {
            BindingsList.SelectedIndex = -1;
            rows = Result;
            BindingsList.ItemsSource = rows.Select(s => Label(s.Key, s.Modifiers) + "     ·     " + names[(int)s.Action]).ToArray();
            ReplaceButton.IsEnabled = DeleteButton.IsEnabled = false;
            key = modifiers = 0;
            Capture.Text = "여기를 눌러 키 입력";
            Hint.Text = "동작과 키를 정한 뒤 추가하세요. 기존 항목을 고르면 변경하거나 삭제할 수 있습니다.";
        }

        void SelectBinding(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            int index = BindingsList.SelectedIndex;
            if (index < 0) return;
            var current = rows[index];
            ActionList.SelectedIndex = Array.IndexOf(actions, current.Action);
            key = current.Key;
            modifiers = current.Modifiers;
            Capture.Text = Label(key, modifiers);
            ReplaceButton.IsEnabled = DeleteButton.IsEnabled = true;
        }

        void CaptureKey(object sender, KeyEventArgs e)
        {
            var k = e.Key == Key.System ? e.SystemKey :
                e.Key == Key.ImeProcessed ? e.ImeProcessedKey :
                e.Key == Key.DeadCharProcessed ? e.DeadCharProcessedKey : e.Key;
            if (k == Key.Tab || k == Key.Escape || (Keyboard.Modifiers & ModifierKeys.Windows) != 0) return;
            e.Handled = true;
            int vk = KeyInterop.VirtualKeyFromKey(k);
            if (vk == 0 || vk >= 0xA0 && vk <= 0xA5 || vk >= 0x10 && vk <= 0x12) return;
            key = vk;
            var mods = Keyboard.Modifiers;
            modifiers = ((mods & ModifierKeys.Control) != 0 ? 1 : 0) |
                ((mods & ModifierKeys.Shift) != 0 ? 2 : 0) | ((mods & ModifierKeys.Alt) != 0 ? 4 : 0);
            Capture.Text = Label(key, modifiers);
        }

        void Add(object sender, RoutedEventArgs e) => Assign(false);
        void Replace(object sender, RoutedEventArgs e) => Assign(true);

        void Assign(bool replace)
        {
            if (key == 0 || ActionList.SelectedIndex < 0) { Hint.Text = "동작과 키를 먼저 선택하세요."; return; }
            var old = replace ? rows[BindingsList.SelectedIndex] : null;
            bool same = old != null && old.Key == key && old.Modifiers == modifiers;
            if (!same && draft.Lookup(key, modifiers) != InputAction.None)
            {
                Hint.Text = "이미 사용 중인 조합입니다. 기존 항목을 변경하거나 삭제하세요.";
                return;
            }
            if (same) draft.Delete(old.Key, old.Modifiers);
            InputAction conflict;
            if (!draft.TryAdd(key, modifiers, actions[ActionList.SelectedIndex], out conflict))
            {
                if (same) draft.TryAdd(old.Key, old.Modifiers, old.Action, out conflict);
                Hint.Text = "사용할 수 없는 조합입니다.";
                return;
            }
            if (old != null && !same) draft.Delete(old.Key, old.Modifiers);
            RefreshList();
        }

        void Remove(object sender, RoutedEventArgs e)
        {
            var old = rows[BindingsList.SelectedIndex];
            draft.Delete(old.Key, old.Modifiers);
            RefreshList();
        }

        void Accept(object sender, RoutedEventArgs e) { DialogResult = true; }
    }

    public partial class ECO_MainGUI
    {
        void ApplyShortcuts(Shortcut[] result)
        {
            // The editor returns the map in chord order. Preserve legacy/default
            // ordering when nothing actually changed, including a canceled edit.
            var before = new ShortcutBindings(config.Shortcuts).ToArray();
            if (before.Length == result.Length && before.Zip(result, (a, b) =>
                a.Key == b.Key && a.Modifiers == b.Modifiers && a.Action == b.Action).All(x => x)) return;
            config.Shortcuts = result;
            RefreshEditor(Config.SettingSections.Keyboard);
            Status.Text = "단축키를 적용했습니다. 저장하면 다음 실행에도 사용합니다.";
        }

        void EditShortcuts(object sender, RoutedEventArgs e)
        {
            if (!ReadyToEdit()) return;
            profileDialog = true;
            try
            {
                var editor = new ShortcutEditor(ProfileName, config.Shortcuts, ActionNames) { Owner = this };
                if (editor.ShowDialog() != true) return;
                ApplyShortcuts(editor.Result);
            }
            finally { profileDialog = false; }
        }
    }
}
