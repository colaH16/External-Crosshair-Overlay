using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ImportSettings : Window
    {
        readonly ConfigSaver store;
        sealed class SourceChoice
        {
            public string Game { get; set; }
            public string Title => Game == "Default" ? "기본 설정" : Game;
        }
        public OverlayConfig SourceProfile { get; private set; }
        public SettingSections Sections { get; private set; }

        public ImportSettings(ConfigSaver store, string destination)
        {
            InitializeComponent();
            this.store = store;
            Destination.Text = (destination == "Default" ? "기본 설정" : destination) + "에 적용";
            Sources.ItemsSource = new[] { "Default" }.Concat(store.SavedGames())
                .Where(game => !string.Equals(game, destination, StringComparison.OrdinalIgnoreCase))
                .Select(game => new SourceChoice { Game = game }).ToArray();
            if (Sources.Items.Count > 0) Sources.SelectedIndex = 0;
            else { Hint.Text = "가져올 저장된 게임이 없습니다."; Accept.IsEnabled = false; }
        }

        void ChooseSource(object sender, SelectionChangedEventArgs e)
        {
            string game = (Sources.SelectedItem as SourceChoice)?.Game;
            SourceProfile = null;
            Accept.IsEnabled = false;
            Alternate.IsChecked = false;
            if (game == null) return;
            try
            {
                SourceProfile = store.LoadImportSource(game);
                Alternate.IsEnabled = SourceProfile.HasAlternateStyle;
                Alternate.Content = Alternate.IsEnabled
                    ? "보조 모양 및 사용 여부 (" + (SourceProfile.UseAlternate ? "켜짐" : "꺼짐") + ")"
                    : "보조 모양 없음";
                Accept.IsEnabled = true;
                Hint.Text = "선택한 항목의 저장하지 않은 값도 교체됩니다. 원본은 유지되며 저장 버튼을 눌러야 파일에 반영됩니다.";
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

        // AC-049. Copy the primary appearance into the alternate draft. No file writes.
        Func<bool> confirmCopy = null; // Optional WindowsSmoke prompt substitute.
        readonly DispatcherTimer copyNoticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

        void CopyPrimaryClicked(object sender, RoutedEventArgs e)
        {
            if (profileDialog || loading || !editingAlternate || !SaveProfile.IsEnabled || !config.HasAlternateStyle) return;

            // Shape fields only. An unfinished ADS delay neither blocks nor changes here.
            TextBox field;
            string issue = ShapeIssue(out field);
            if (issue != null)
            {
                HideCopyNotice();
                Status.Text = issue;
                field.BringIntoView();
                field.Focus();
                return;
            }

            if (config.Alternate.HasSameAppearance(config))
            {
                ShowCopyNotice();
                return;
            }

            HideCopyNotice();
            profileDialog = true;
            try
            {
                bool confirmed = confirmCopy?.Invoke() ?? MessageBox.Show(this,
                    "기본 모양을 보조 모양에 복사할까요?\n저장하지 않은 변경 사항을 포함해 현재 보조 모양을 덮어씁니다.",
                    "기본 → 보조 복사", MessageBoxButton.OKCancel, MessageBoxImage.Question,
                    MessageBoxResult.Cancel) == MessageBoxResult.OK;
                if (!confirmed) return;
            }
            finally { profileDialog = false; }

            config.Alternate.CopyFrom(config);
            // None: SettingSections.Alternate would also reload the mouse rows and reset ADS.
            RefreshEditor(SettingSections.None);
            if (!InvalidDelay) Status.Text = "기본 모양을 보조 모양에 복사했습니다.";
        }

        string ShapeIssue(out TextBox field)
        {
            field = ArmText;
            if (Validation.GetHasError(ArmText)) return "보조 모양의 한쪽 길이를 1~4096 px로 입력하세요.";
            if (PendingLength) return "보조 모양의 한쪽 길이에서 Tab을 눌러 입력을 마쳐 주세요.";

            string name;
            if (!LineFill.Valid) { field = LineFill.Hex; name = "선 색상"; }
            else if (!LineEdge.Valid) { field = LineEdge.Hex; name = "십자선 외곽선 색상"; }
            else if (!DotFill.Valid) { field = DotFill.Hex; name = "점 색상"; }
            else if (!DotEdge.Valid) { field = DotEdge.Hex; name = "점 외곽선 색상"; }
            else { field = null; return null; }
            return "보조 모양의 " + name + "을 #RRGGBB 형식으로 입력하세요.";
        }

        void ShowCopyNotice()
        {
            copyNoticeTimer.Stop();
            // Anchor after the last actual tab, including when the preview leaves a narrow editor.
            var right = GeneralTab.TranslatePoint(new Point(GeneralTab.ActualWidth, 0), Pages);
            double space = Pages.ActualWidth - right.X;
            CopyNotice.Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Blue;
            CopyNotice.Text = "기본 모양과 보조 모양이 이미 같습니다.";
            CopyNotice.Visibility = Visibility.Visible;
            var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
            CopyNotice.Measure(unbounded);
            if (CopyNotice.DesiredSize.Width + 12 > space)
            {
                CopyNotice.Text = "이미 같습니다.";
                CopyNotice.Measure(unbounded);
            }
            Canvas.SetLeft(CopyNotice, right.X + Math.Max(4, (space - CopyNotice.DesiredSize.Width) / 2));
            Canvas.SetTop(CopyNotice, right.Y + Math.Max(0, (GeneralTab.ActualHeight - CopyNotice.DesiredSize.Height) / 2));
            copyNoticeTimer.Start();
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(CopyNotice)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        void HideCopyNotice()
        {
            if (!copyNoticeTimer.IsEnabled) return;
            copyNoticeTimer.Stop();
            CopyNotice.Visibility = Visibility.Hidden;
        }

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
                if (ReplacesMouseRows(dialog.Sections) && !CheckDelays()) return;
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

        static bool ReplacesMouseRows(SettingSections sections) =>
            (sections & (SettingSections.Mouse | SettingSections.Alternate)) != 0;

        void RefreshEditor(SettingSections sections)
        {
            if (EditingOutput && ReplacesMouseRows(sections))
            {
                entryTimer.Stop();
                state.ResetAlternate();
                testing?.ResetAlternate();
            }
            if (EditingOutput && (sections & SettingSections.Keyboard) != 0)
            {
                bindings = new ShortcutBindings(config.Shortcuts);
                bindings.SyncHeld(config.Shortcuts, RawInput.IsDown);
                adjusting = false;
            }
            loading = true;
            try
            {
                editingAlternate &= config.UseAlternate;
                EnableAlternate.IsChecked = config.UseAlternate;
                EditorChoice.IsEnabled = config.UseAlternate;
                EditorChoice.SelectedIndex = editingAlternate ? 1 : 0;
                HideUnfocused.IsChecked = config.HideWhenUnfocused;
                if (ReplacesMouseRows(sections)) LoadMouseRows();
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
            if ((string)item.Tag != "Primary" && !CheckDelays()) return;
            if (MessageBox.Show(this, ProfileName + " · " + item.Header + "\n선택한 항목의 저장하지 않은 값도 초기화합니다.",
                "초기화", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            ApplyReset((string)item.Tag);
        }

        void ApplyReset(string section)
        {
            SettingSections changed;
            switch (section)
            {
                case "Primary": config.CopyFrom(new SightStyle()); changed = SettingSections.Primary; break;
                case "Alternate":
                    if (!config.HasAlternateStyle) return;
                    config.Alternate.CopyFrom(new SightStyle());
                    changed = SettingSections.Alternate;
                    break;
                case "Input": config.ResetInputSettings(); changed = SettingSections.Mouse | SettingSections.Keyboard; break;
                case "All":
                    config.ResetAllStyles();
                    config.OffsetX = config.OffsetY = 0;
                    config.ResetInputSettings();
                    changed = SettingSections.All;
                    break;
                default: return;
            }
            RefreshEditor(changed);
            Status.Text = ProfileName + "  ·  초기화한 설정을 확인하고 저장하세요.";
        }

        void SelectManagedGame(string game)
        {
            DetectionGames.SelectedItem = DetectionGames.Items.Cast<string>().FirstOrDefault(
                name => string.Equals(name, game, StringComparison.OrdinalIgnoreCase));
        }

        void DetectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetection();

        void UpdateDetection()
        {
            var game = DetectionGames.SelectedItem as string;
            AutoDetect.IsEnabled = game != null;
            AutoDetect.IsChecked = game != null && detectionTargets.Contains(game);
            Target row;
            CreateProfile.IsEnabled = game != null && !(creating && SameGame(game)) &&
                (!gameRows.TryGetValue(game, out row) || !row.HasProfile);
        }

        void CreateProfileClicked(object sender, RoutedEventArgs e)
        {
            var game = DetectionGames.SelectedItem as string;
            if (game != null && CreateProfile.IsEnabled) EditProfile(game, true);
        }

        void ToggleDetection(object sender, RoutedEventArgs e)
        {
            var game = DetectionGames.SelectedItem as string;
            if (!AutoDetect.IsEnabled || game == null) return;
            try
            {
                bool enabled = AutoDetect.IsChecked == true;
                store.SetDetection(game, enabled);
                Reload(null, null);
                Status.Text = game + (enabled ? " 자동 탐지 켜짐" : " 자동 탐지 꺼짐");
            }
            catch (Exception ex)
            {
                UpdateTargetActions();
                ShowStorageError("자동 탐지 저장 실패", store.FilePath, ex);
            }
        }

        void DeleteProfile(object sender, RoutedEventArgs e)
        {
            Target row;
            if (creating || !SaveProfile.IsEnabled || !gameRows.TryGetValue(config.Game, out row) || !row.HasProfile) return;
            string effect = row.Auto ? "자동 탐지는 계속 사용합니다." : "자동 탐지는 꺼진 상태로 유지됩니다.";
            if (MessageBox.Show(this, config.Game + "의 전용 설정과 저장하지 않은 변경 사항을 모두 지우고 기본 설정을 따를까요?\n" + effect,
                "게임 설정 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { RemoveOverride(); }
            catch (Exception ex) { ShowStorageError("삭제 실패", store.FilePath, ex); }
        }

        void RemoveOverride()
        {
            var defaults = store.Load("Default");
            string game = config.Game;
            store.DeleteGame(game);
            if (target != null && SameGame(target.Game))
                applied = ConfigSaver.RestoreSnapshot(ConfigSaver.Snapshot(defaults));
            LoadProfile(defaults);
            Reload(null, null);
            Status.Text = game + "  ·  기본 설정을 사용합니다. 기본 설정 저장은 다른 기본값 사용 게임에도 반영됩니다.";
        }

        void StorageMenu(object sender, RoutedEventArgs e)
        {
            var menu = StorageButton.ContextMenu;
            menu.PlacementTarget = StorageButton;
            menu.IsOpen = true;
        }

        void StorageOpening(object sender, RoutedEventArgs e)
        {
            var items = StorageButton.ContextMenu.Items;
            var backup = (MenuItem)items[0];
            try { backup.IsChecked = store.BackupEnabled; backup.IsEnabled = true; }
            catch (Exception ex) { backup.IsEnabled = false; Status.Text = ex.GetBaseException().Message; }
            ((MenuItem)items[1]).IsEnabled = store.HasBackup;
        }

        void ChangeBackup(object sender, RoutedEventArgs e)
        {
            var item = (MenuItem)sender;
            try
            {
                store.SetBackup(item.IsChecked);
                Status.Text = item.IsChecked ? "직전 정상 설정 백업 켜짐" : "백업 꺼짐  ·  기존 백업은 유지합니다.";
            }
            catch (Exception ex)
            {
                item.IsChecked = !item.IsChecked;
                ShowStorageError("백업 설정 저장 실패", store.FilePath, ex);
            }
        }

        bool OfferRecovery(ConfigSaver source = null)
        {
            source = source ?? store;
            if (MessageBox.Show(this, "직전 정상 설정으로 복구할까요? 손상된 파일은 별도로 보존합니다.\n" +
                source.FilePath + ".bak", "설정 복구", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            try { source.RestoreBackup(); return true; }
            catch (Exception ex)
            {
                MessageBox.Show(this, ConfigSaver.SaveFailureMessage(source.FilePath + ".bak → " + source.FilePath, ex),
                    "복구 실패", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        void RecoverSettings(object sender, RoutedEventArgs e)
        {
            if (PendingLength || HasChanges) { Status.Text = "편집을 마친 뒤 복구하세요."; return; }
            if (!OfferRecovery()) return;
            try
            {
                var restored = store.Load("Default");
                target = null;
                LoadProfile(restored);
                Reload(null, null);
                Status.Text = "설정을 복구했습니다.";
            }
            catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        }
    }
}
