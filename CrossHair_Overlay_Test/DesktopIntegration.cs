using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using External_Crosshair_Overlay.Config;
using Forms = System.Windows.Forms;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "ExternalCrosshairOverlay";

        // False under WindowsSmoke.exe: no settings I/O, registry access or tray.
        static readonly bool OwnProcess =
            Assembly.GetEntryAssembly() == typeof(ECO_MainGUI).Assembly;
        static string QuotedExe => "\"" + typeof(ECO_MainGUI).Assembly.Location + "\"";
        static bool DocumentsArgument => Environment.GetCommandLineArgs()
            .Contains("--documents", StringComparer.OrdinalIgnoreCase);
        static string PreferencesFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ExternalCrosshairOverlay", Path.GetFileNameWithoutExtension(typeof(ECO_MainGUI).Assembly.Location) + ".settings.xml");

        AppPreferences startup = new AppPreferences();
        Forms.NotifyIcon tray;
        Action hideToTray;
        bool CanHideWindow => hideToTray != null && !exitRequested && !leaveApproved &&
            !profileDialog && IsWindowEnabled(new WindowInteropHelper(this).Handle);
        System.Drawing.Icon trayIcon;
        WindowState restoreState = WindowState.Normal;
        bool exitRequested, leaveApproved, overlayHiddenByTray, pauseDetection;

        bool LoadStartupPreferences()
        {
            if (!OwnProcess) { StartupPanel.IsEnabled = false; return true; }
            try { startup = AppPreferences.Load(PreferencesFile); }
            catch (Exception ex)
            {
                StartupPanel.IsEnabled = false;
                var location = AppPreferences.RecoveryLocation(DocumentsArgument, () => AskSessionLocation(ex));
                if (location == null) return false;
                startup.Location = location.Value;
                StartupStatus.Text = "앱 설정을 읽을 수 없어 이번 실행에서는 변경할 수 없습니다. 원본은 그대로 둡니다. " +
                    ex.GetBaseException().Message;
            }
            SyncPreferences();
            RefreshLogin();
            return true;
        }

        LocationPreference? AskSessionLocation(Exception ex)
        {
            var answer = MessageBox.Show(this,
                PreferencesFile + "\n" + ex.GetBaseException().Message +
                "\n\n앱 설정을 읽을 수 없습니다. 원본은 그대로 두며, 이번 실행에만 사용할 설정 위치를 선택하세요." +
                "\n\n예     ·  실행 파일 옆\n아니요  ·  문서 폴더\n취소   ·  종료",
                "앱 설정 읽기 실패", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
            if (answer == MessageBoxResult.Yes) return LocationPreference.Portable;
            if (answer == MessageBoxResult.No) return LocationPreference.Documents;
            return null;
        }

        void SyncPreferences()
        {
            StartTrayCheck.IsChecked = startup.StartInTray;
            MinTrayCheck.IsChecked = startup.MinimizeToTray;
            CloseTrayCheck.IsChecked = startup.CloseToTray;
            IdleSeconds.Text = startup.IdleSeconds.ToString();
            LocationChoice.SelectedIndex = (int)startup.Location;
        }

        void RefreshLogin()
        {
            try
            {
                string command;
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    command = key?.GetValue(RunName) as string;
                bool exists = command != null;
                bool current = exists &&
                    (command.Equals(QuotedExe, StringComparison.OrdinalIgnoreCase) ||
                     command.StartsWith(QuotedExe + " ", StringComparison.OrdinalIgnoreCase));
                bool legacy = current && !command.Substring(QuotedExe.Length)
                    .Split(' ').Contains(SingleInstance.LoginArgument, StringComparer.OrdinalIgnoreCase);
                LoginCheck.IsChecked = exists;
                RepairButton.Visibility = exists && (!current || legacy) ? Visibility.Visible : Visibility.Collapsed;
                LoginStatus.Text = legacy ? "중복 로그인 실행을 조용히 종료하려면 아래 복구 버튼으로 등록을 갱신하세요." :
                    exists && !current ? "등록된 경로가 현재 실행 파일과 다릅니다." : "";
            }
            catch (Exception ex) { LoginStatus.Text = "로그인 설정 확인 실패: " + ex.Message; }
        }

        void SetLogin(bool enable)
        {
            if (!OwnProcess) return;
            string error = null;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enable)
                    {
                        var command = QuotedExe + (DocumentsArgument ? " --documents" : "") + " " + SingleInstance.LoginArgument;
                        if (command.Length > 260)
                            throw new InvalidOperationException("경로가 너무 깁니다 (최대 260자).");
                        key.SetValue(RunName, command, RegistryValueKind.String);
                    }
                    else key.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex) { error = ex.Message; }
            RefreshLogin();
            if (error != null) LoginStatus.Text = "로그인 설정 변경 실패: " + error;
        }

        void LoginClicked(object sender, RoutedEventArgs e) => SetLogin(LoginCheck.IsChecked == true);
        void RepairLoginClicked(object sender, RoutedEventArgs e) => SetLogin(true);

        void StartupChanged(object sender, RoutedEventArgs e)
        {
            if (!OwnProcess || !StartupPanel.IsEnabled) return;
            try
            {
                var updated = AppPreferences.Load(PreferencesFile);
                updated.StartInTray = StartTrayCheck.IsChecked == true;
                updated.MinimizeToTray = MinTrayCheck.IsChecked == true;
                updated.CloseToTray = CloseTrayCheck.IsChecked == true;
                updated.Save(PreferencesFile);
                startup = updated;
                StartupStatus.Text = "시작 및 트레이 설정을 저장했습니다.";
            }
            catch (Exception ex) { SyncPreferences(); StartupStatus.Text = ConfigSaver.SaveFailureMessage(PreferencesFile, ex); }
        }

        // AC-050. Read the same embedded ICO as the window, even under a test host.
        // Pick the native small-icon size once instead of scaling an Explorer icon.
        static System.Drawing.Icon LoadTrayIcon(System.Drawing.Size size)
        {
            var source = new Uri("/ExternalCrosshairOverlay;component/Assets/Crosshair.ico", UriKind.Relative);
            using (var stream = Application.GetResourceStream(source).Stream)
                return new System.Drawing.Icon(stream, size);
        }

        // Call only after OnLoad has succeeded.
        void InitializeTray()
        {
            if (!OwnProcess || tray != null) return;
            try { trayIcon = LoadTrayIcon(Forms.SystemInformation.SmallIconSize); }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is Win32Exception)
            {
                // Keep the tray controls available if Windows cannot decode the resource.
                System.Diagnostics.Trace.TraceWarning("Tray icon: " + ex.Message);
            }

            var menu = new Forms.ContextMenuStrip();
            var game = new Forms.ToolStripMenuItem { Enabled = false };
            var visible = new Forms.ToolStripMenuItem("오버레이 표시");
            visible.Click += (s, e) =>
            {
                overlayHiddenByTray = !overlayHiddenByTray;
                UpdateVisibility();
            };
            menu.Items.Add("창 열기", null, (s, e) => ShowFromTray());
            menu.Items.Add(game);
            menu.Items.Add(visible);
            var automatic = new Forms.ToolStripMenuItem("자동 탐지 사용 (이번 실행)");
            automatic.Click += (s, e) =>
            {
                pauseDetection = !pauseDetection;
                observedWindow = IntPtr.Zero;
            };
            menu.Items.Add(automatic);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("종료", null, (s, e) => Dispatcher.BeginInvoke(new Action(ExitFromTray)));
            menu.Opening += (s, e) =>
            {
                game.Text = "게임: " + (target?.Game ?? target?.Title ?? "선택 없음").Replace("&", "&&");
                visible.Checked = !overlayHiddenByTray;
                automatic.Checked = !pauseDetection;
            };

            tray = new Forms.NotifyIcon
            {
                Icon = trayIcon ?? System.Drawing.SystemIcons.Application,
                Text = "External Crosshair Overlay",
                ContextMenuStrip = menu,
                Visible = true
            };
            hideToTray = Hide;
            tray.DoubleClick += (s, e) => ShowFromTray();
            StateChanged += TrayStateChanged;

            if (startup.StartInTray) Dispatcher.BeginInvoke(new Action(() =>
            {
                if (CanHideWindow && StartupPanel.IsEnabled) hideToTray();
            }));
        }

        void TrayStateChanged(object sender, EventArgs e)
        {
            if (WindowState != WindowState.Minimized) restoreState = WindowState;
            else if (startup.MinimizeToTray && CanHideWindow) hideToTray();
        }

        void ShowFromTray()
        {
            if (!IsWindowEnabled(new WindowInteropHelper(this).Handle)) return;
            Show();
            if (WindowState == WindowState.Minimized) WindowState = restoreState;
            Activate();
        }

        void ExitFromTray()
        {
            // A modal dialog is open: let the user finish it first.
            if (!IsWindowEnabled(new WindowInteropHelper(this).Handle)) { Activate(); return; }
            if (HasChanges || PendingLength) ShowFromTray();
            exitRequested = true;
            Close();
        }

        bool HideInsteadOfClose(CancelEventArgs e)
        {
            if (hideToTray == null || !startup.CloseToTray || exitRequested || leaveApproved) return false;
            e.Cancel = true;
            if (!CanHideWindow) return true;
            // WPF cannot hide during Closing. Keep the input/tracking session and HWND.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!CanHideWindow || !CanLeaveProfile(SaveReason.Tray)) return;
                SyncPreferences();
                ShowLocation();
                hideToTray();
            }));
            return true;
        }

        // WPF shutdown ignores Closing cancellation, so ask here.
        void TraySessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            if (e.Cancel || config == null) return;
            if (HasChanges || PendingLength) ShowFromTray();
            if (CanLeaveProfile()) leaveApproved = true;
            else e.Cancel = true;
        }

        void DisposeTray()
        {
            hideToTray = null;
            StateChanged -= TrayStateChanged;
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip?.Dispose();
                tray.Dispose();
                tray = null;
            }
            trayIcon?.Dispose();
            trayIcon = null;
        }
    }
}
