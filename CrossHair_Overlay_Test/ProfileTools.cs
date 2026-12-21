using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ImportSettings : Window
    {
        readonly ConfigSaver store;
        public OverlayConfig SourceProfile { get; private set; }
        public SettingSections Sections { get; private set; }

        public ImportSettings(ConfigSaver store, string destination)
        {
            InitializeComponent();
            this.store = store;
            Destination.Text = (destination == "Default" ? "기본 설정" : destination) + "에 적용";
            Sources.ItemsSource = new[] { "Default" }.Concat(store.SavedGames())
                .Where(game => !string.Equals(game, destination, StringComparison.OrdinalIgnoreCase))
                .Select(game => new { Game = game, Title = game == "Default" ? "기본 설정" : game }).ToArray();
            Sources.SelectedValuePath = "Game";
            if (Sources.Items.Count > 0) Sources.SelectedIndex = 0;
            else { Hint.Text = "가져올 저장된 게임이 없습니다."; Accept.IsEnabled = false; }
        }

        void ChooseSource(object sender, SelectionChangedEventArgs e)
        {
            string game = Sources.SelectedValue as string;
            SourceProfile = null;
            Accept.IsEnabled = false;
            Alternate.IsChecked = false;
            if (game == null) return;
            try
            {
                SourceProfile = store.Load(game, game != "Default");
                Alternate.IsEnabled = SourceProfile.Alternate != null;
                Alternate.Content = Alternate.IsEnabled
                    ? "보조 모양 및 사용 여부 (" + (SourceProfile.UseAlternate ? "켜짐" : "꺼짐") + ")"
                    : "보조 모양 없음";
                Accept.IsEnabled = true;
                Hint.Text = "선택한 항목의 미저장 값도 교체됩니다. 원본은 유지되며 저장 버튼을 눌러야 파일에 반영됩니다.";
            }
            catch (Exception ex) { Hint.Text = ex.GetBaseException().Message; }
        }

        void Confirm(object sender, RoutedEventArgs e)
        {
            Sections = SettingSections.None;
            if (Primary.IsChecked == true) Sections |= SettingSections.Primary;
            if (Alternate.IsChecked == true && Alternate.IsEnabled) Sections |= SettingSections.Alternate;
            if (MouseSettings.IsChecked == true) Sections |= SettingSections.Mouse;
            if (KeyboardSettings.IsChecked == true) Sections |= SettingSections.Keyboard;
            if (Offset.IsChecked == true) Sections |= SettingSections.Offset;
            if (Sections == SettingSections.None) { Hint.Text = "가져올 항목을 선택하세요."; return; }
            if (SourceProfile != null) DialogResult = true;
        }
    }

    public partial class ECO_MainGUI
    {
        bool profileDialog;
        string ProfileName => SameGame("Default") ? "기본 설정" : config.Game;

        bool ReadyToEdit()
        {
            if (profileDialog || !SaveProfile.IsEnabled) return false;
            if (ColorsValid && !PendingLength) return true;
            Status.Text = "색상과 선 길이를 확인하고 Tab을 눌러 입력을 마쳐 주세요.";
            return false;
        }

        void ImportProfile(object sender, RoutedEventArgs e)
        {
            if (!ReadyToEdit()) return;
            profileDialog = true;
            try
            {
                var dialog = new ImportSettings(store, config.Game) { Owner = this };
                if (dialog.ShowDialog() != true) return;
                ApplyImport(dialog.SourceProfile, dialog.Sections);
            }
            catch (Exception ex) { Status.Text = "가져오기 실패  ·  " + ex.GetBaseException().Message; }
            finally { profileDialog = false; }
        }

        // AC-035. Keep the active editor, connection and last saved snapshot.
        void ApplyImport(OverlayConfig source, SettingSections sections)
        {
            config.ImportSettings(source, sections);
            RefreshEditor(sections);
            string sourceName = source.Game == "Default" ? "기본 설정" : source.Game;
            Status.Text = sourceName + " → " + ProfileName + "  ·  가져온 설정을 확인하고 저장하세요.";
        }

        void RefreshEditor(SettingSections sections)
        {
            if ((sections & (SettingSections.Mouse | SettingSections.Alternate)) != 0)
            {
                entryTimer.Stop();
                state.ResetAlternate();
                testing?.ResetAlternate();
            }
            loading = true;
            try
            {
                if ((sections & SettingSections.Primary) != 0) pictures[0] = ReadImage(config.Image);
                if ((sections & SettingSections.Alternate) != 0)
                    pictures[1] = config.UseAlternate ? ReadImage(config.Alternate?.Image) : null;
                editingAlternate &= config.UseAlternate;
                EnableAlternate.IsChecked = config.UseAlternate;
                EditorChoice.IsEnabled = config.UseAlternate;
                EditorChoice.SelectedIndex = editingAlternate ? 1 : 0;
                HideUnfocused.IsChecked = config.HideWhenUnfocused;
                LoadMouseRows();
                LoadStyle(Editing);
            }
            finally { loading = false; }
            Apply();
            UpdateTargetActions();
        }

        void ShowProfileActions(object sender, RoutedEventArgs e)
        {
            ManageButton.ContextMenu.PlacementTarget = ManageButton;
            ManageButton.ContextMenu.IsOpen = true;
        }

        // AC-040. Resets are edits. Only an explicitly confirmed deletion writes now.
        void ResetSection(object sender, RoutedEventArgs e)
        {
            if (!ReadyToEdit()) return;
            var item = (MenuItem)sender;
            if (MessageBox.Show(this, ProfileName + " · " + item.Header + "\n선택한 항목의 미저장 값도 초기화합니다.",
                "초기화", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            ApplyReset((string)item.Tag);
        }

        void ApplyReset(string section)
        {
            SettingSections changed;
            switch (section)
            {
                case "Primary": config.CopyFrom(new SightStyle()); changed = SettingSections.Primary; break;
                case "Alternate": config.Alternate = new SightStyle(); changed = SettingSections.Alternate; break;
                case "Input": config.ResetInputSettings(); changed = SettingSections.Mouse | SettingSections.Keyboard; break;
                case "All":
                    config.CopyFrom(new SightStyle());
                    config.UseAlternate = false;
                    config.Alternate = null;
                    config.OffsetX = config.OffsetY = 0;
                    config.ResetInputSettings();
                    changed = SettingSections.All;
                    break;
                default: return;
            }
            RefreshEditor(changed);
            Status.Text = ProfileName + "  ·  초기화한 설정을 확인하고 저장하세요.";
        }

        void DeleteProfile(object sender, RoutedEventArgs e)
        {
            if (SameGame("Default") || !SaveProfile.IsEnabled || !savedTargets.ContainsKey(config.Game)) return;
            if (MessageBox.Show(this, config.Game + "의 저장된 설정과 미저장 편집을 삭제하고 연결을 해제할까요?\n다른 게임과 기본 설정은 유지됩니다.",
                "게임 설정 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                var defaults = store.Load("Default");
                store.DeleteGame(config.Game);
                target = null;
                LoadProfile(defaults);
                Reload(null, null);
                Status.Text = "게임 설정을 삭제했습니다.";
            }
            catch (Exception ex) { Status.Text = "삭제 실패  ·  " + ex.GetBaseException().Message; }
        }
    }
}
