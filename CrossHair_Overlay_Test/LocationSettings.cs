using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI
    {
        bool idleHidden;

        void UpdateIdle()
        {
            bool hide = target != null && startup.IdleSeconds > 0 &&
                IdleTime.HideAfter(startup.IdleSeconds, IdleTime.Milliseconds());
            SetIdleHidden(hide);
        }

        void SetIdleHidden(bool hide)
        {
            if (hide == idleHidden) return;
            idleHidden = hide;
            input.WakeOnMouseActivity = hide ? (Action<long>)WakeFromIdle : null;
            UpdateVisibility();
        }

        void WakeFromIdle(long start)
        {
            if (!idleHidden) return;
            SetIdleHidden(false);
            if (state.Visible) RecordChange(start);
        }

        void SaveIdle(object sender, RoutedEventArgs e)
        {
            if (!OwnProcess || !StartupPanel.IsEnabled) return;
            int seconds;
            if (!int.TryParse(IdleSeconds.Text, out seconds) || seconds < 0 || seconds > 86400)
            {
                Status.Text = "유휴 시간은 0~86400초로 입력하세요.";
                return;
            }
            try
            {
                var updated = AppPreferences.Load(PreferencesFile);
                updated.IdleSeconds = seconds;
                updated.Save(PreferencesFile);
                startup = updated;
                UpdateIdle();
                Status.Text = seconds == 0 ? "유휴 숨김 꺼짐" : seconds + "초 동안 입력이 없으면 숨깁니다.";
            }
            catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        }

        static ConfigSaver ResolveStore(LocationPreference preference)
        {
            string exe = System.Windows.Forms.Application.ExecutablePath;
            var portable = new ConfigSaver(exe, false);
            if (!OwnProcess) return portable;
            bool documents = ConfigLocation.UseDocuments(DocumentsArgument, preference,
                () => portable.HasData, () =>
                {
                    try { return new ConfigSaver(exe, true).HasData; }
                    catch (DirectoryNotFoundException) { return false; }
                });
            return documents ? new ConfigSaver(exe, true) : portable;
        }

        void ShowLocation()
        {
            FullPath.Text = PathText.Text = store.FilePath;
            PathText.ToolTip = store.FilePath;
            LocationChoice.SelectedIndex = DocumentsArgument ? (int)LocationPreference.Documents : (int)startup.Location;
            LocationChoice.IsEnabled = ApplyLocation.IsEnabled = StartupPanel.IsEnabled && !DocumentsArgument;
            IdlePanel.IsEnabled = StartupPanel.IsEnabled;
            LocationHint.Text = DocumentsArgument ? "--documents로 실행 중입니다. 위치를 변경하려면 인자 없이 실행하세요." :
                "자동 선택은 실행 파일 옆, 문서 폴더 순으로 설정을 찾습니다. 없으면 실행 파일 옆에 저장합니다.";
        }

        void OpenFolder(object sender, RoutedEventArgs e)
        {
            if (!OwnProcess) return;
            try
            {
                string path = Path.GetDirectoryName(store.FilePath);
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex) { Status.Text = "폴더 열기 실패  ·  " + ex.GetBaseException().Message; }
        }

        void SwitchLocation(object sender, RoutedEventArgs e)
        {
            if (!OwnProcess || profileDialog || !LocationChoice.IsEnabled || LocationChoice.SelectedIndex < 0) return;
            profileDialog = true;
            try
            {
                var preference = (LocationPreference)LocationChoice.SelectedIndex;
                var destination = ResolveStore(preference);
                OverlayConfig next = null;
                if (destination.IsDocuments != store.IsDocuments)
                {
                    if (PendingLength || HasChanges)
                    {
                        Status.Text = "현재 편집을 저장한 뒤 위치를 바꾸세요.";
                        return;
                    }
                    string path = destination.FilePath + "\n현재 연결을 해제합니다. 원본 설정은 그대로 둡니다.\n";
                    if (destination.HasData)
                    {
                        if (MessageBox.Show(this, path + "대상 위치의 기존 설정을 사용할까요?",
                            "설정 위치 변경", MessageBoxButton.OKCancel, MessageBoxImage.Question,
                            MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                        if (!File.Exists(destination.FilePath) && !OfferRecovery(destination)) return;
                    }
                    else if (File.Exists(store.FilePath))
                    {
                        var answer = MessageBox.Show(this, path + "현재 설정을 복사할까요? ‘아니요’를 누르면 새 설정으로 시작합니다.",
                            "설정 위치 변경", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                        if (answer == MessageBoxResult.Cancel) return;
                        if (answer == MessageBoxResult.Yes) store.CopyTo(destination);
                    }
                    else if (MessageBox.Show(this, path + "새 설정으로 시작할까요?", "설정 위치 변경",
                        MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;

                    try { next = destination.Load("Default"); }
                    catch (InvalidOperationException ex) when (!(ex is UnsupportedConfigVersionException) && destination.HasBackup)
                    {
                        if (!OfferRecovery(destination)) return;
                        next = destination.Load("Default");
                    }
                }
                var updated = AppPreferences.Load(PreferencesFile);
                updated.Location = preference;
                updated.Save(PreferencesFile);
                startup = updated;
                if (next != null)
                {
                    store = destination;
                    target = null;
                    observedWindow = IntPtr.Zero;
                    LoadProfile(next);
                    Reload(null, null);
                }
                Status.Text = "설정 위치를 저장했습니다.";
            }
            catch (Exception ex) { Status.Text = "위치 변경 실패  ·  " + ex.GetBaseException().Message; }
            finally { profileDialog = false; ShowLocation(); }
        }
    }
}
