using External_Crosshair_Overlay.Config;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI : Window
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, System.Text.StringBuilder title, int size);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

        class Target
        {
            public string Title { get; set; }
            public string Game { get; set; }
            public IntPtr Handle { get; set; }
            public int Id { get; set; }
            public bool Auto { get; set; }
            public bool HasProfile { get; set; } = true;
            public string Detail => (!HasProfile ? " · 기본값" : "") + (!Auto ? " · 수동" : "");
            public readonly List<Target> Windows = new List<Target>();
            public void AddCandidate(Target window)
            {
                Windows.Add(window);
                Title = Game + " (실행 중)" + Detail;
            }
            public bool Matches(Target window) => window != null && IsWindow &&
                Handle == window.Handle && Id == window.Id;

            public bool Temporary { get; set; }
            public bool IsWindow => Handle != IntPtr.Zero;
            public string Group => IsWindow ? "실행 중인 창" : "저장된 게임";
            public bool Alive
            {
                get
                {
                    int pid;
                    return GetWindowThreadProcessId(Handle, out pid) != 0 && pid == Id;
                }
            }
        }

        readonly OverlayCrosshair overlay = new OverlayCrosshair();
        readonly DispatcherTimer tracker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        ConfigSaver store;
        OverlayConfig config;
        readonly BitmapSource[] pictures = new BitmapSource[2];
        bool editingAlternate;
        bool updatingTargets;
        Dictionary<string, Target> gameRows;
        readonly HashSet<string> detectionTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IntPtr observedWindow;
        bool activationQueued;
        Func<IntPtr> activationWindow = GetForegroundWindow;
        SightStyle Editing => config.Style(editingAlternate);
        BitmapSource picture
        {
            get => pictures[editingAlternate ? 1 : 0];
            set => pictures[editingAlternate ? 1 : 0] = value;
        }
        RawInput input;
        Target target;
        InputState state = new InputState();
        bool loading = true, adjusting, focused;
        ShortcutBindings bindings = new ShortcutBindings(null);

        string savedSnapshot;
        Func<MessageBoxResult> askBeforeLeaving;

        public ECO_MainGUI()
        {
            InitializeComponent();
            CreateMouseRows();
            entryTimer.Tick += EntryDue;
            Deactivated += (s, args) => { if (testing != null) SetTestMode(false); };
            // Read our own assembly even when the window is hosted by WindowsSmoke.exe.
            var assembly = typeof(ECO_MainGUI).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>().Version;
            var build = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "OverlayBuild")?.Value;
            var label = string.IsNullOrEmpty(build) || build == "local" ? "로컬 빌드" : "빌드 #" + build;
            Title += $"  v{version} · {label}";
            askBeforeLeaving = () => MessageBox.Show(this,
                Profile.Text + "의 변경 사항을 저장할까요?\n\n예     ·  저장\n아니요  ·  변경 버리기\n취소   ·  편집 계속",
                "저장하지 않은 변경", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            var area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            Width = Math.Min(Width, Math.Floor(area.Width / dpi.DpiScaleX));
            Height = Math.Min(Height, Math.Floor(area.Height / dpi.DpiScaleY));
        }

        void LayoutPanels(object sender, SizeChangedEventArgs e)
        {
            // Reserve enough room for the full color editors. Narrow windows stack
            // the preview above them without scaling the reticle itself.
            bool side = e.NewSize.Width >= 920;
            DockPanel.SetDock(PreviewArea, side ? Dock.Left : Dock.Top);
            PreviewArea.Margin = side ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 10);
            PreviewArea.Width = side ? Math.Min(e.NewSize.Width - 630, e.NewSize.Width * .43) : double.NaN;
            PreviewArea.Height = side ? double.NaN : Math.Min(300, Math.Max(260, e.NewSize.Height - 165));
        }

        void OnLoad(object sender, RoutedEventArgs e)
        {
            if (input != null) return; // Reopening from the tray keeps this session alive.
            try
            {
                LoadStartupPreferences();
                store = ResolveStore(startup.Location);
                ShowLocation();
                input = new RawInput(new WindowInteropHelper(this).Handle, Buttons, OnKey, WindowChanged, ResyncButtons);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "시작 실패");
                Close();
                return;
            }
            OverlayConfig initial;
            try
            {
                if (!File.Exists(store.FilePath) && store.HasBackup) OfferRecovery();
                initial = store.Load("Default");
            }
            catch (Exception ex)
            {
                if (ex is InvalidOperationException && !(ex is UnsupportedConfigVersionException) &&
                    store.HasBackup && OfferRecovery())
                {
                    try { initial = store.Load("Default"); }
                    catch (Exception retry) { MessageBox.Show(this, retry.Message, "복구 후 읽기 실패"); Close(); return; }
                }
                else
                {
                    MessageBox.Show(this, store.FilePath + "\n" + ex.GetBaseException().Message, "설정 읽기 실패");
                    initial = new OverlayConfig();
                }
            }
            LoadProfile(initial);
            Reload(null, null);
            tracker.Tick += (s, args) =>
            {
                UpdateIdle();
                Track();
                ObserveWindow(activationWindow());
            };
            tracker.Start();
            ObserveWindow(activationWindow());
            // Session ending can still occur if the tray cannot be initialized.
            if (OwnProcess) Application.Current.SessionEnding += TraySessionEnding;
            try { InitializeTray(); }
            catch (Exception ex)
            {
                DisposeTray();
                Status.Text = "트레이 시작 실패  ·  " + ex.GetBaseException().Message;
            }
        }

        void OnClosingWindow(object sender, CancelEventArgs e)
        {
            if (HideInsteadOfClose(e)) return;
            if (config != null && !leaveApproved && !CanLeaveProfile())
            {
                e.Cancel = true;
                exitRequested = false;
                return;
            }
            if (OwnProcess) Application.Current.SessionEnding -= TraySessionEnding;
            DisposeTray();
            tracker.Stop();
            entryTimer.Stop();
            target = null;
            input?.Dispose();
            overlay.Close();
        }

        bool HasChanges => !ColorsValid || savedSnapshot != ConfigSaver.Snapshot(config);

        // AC-039. Alt+Tab can leave the text in the editor before LostFocus
        // updates the slider. Do not commit or discard it on activation.
        bool PendingLength => ArmText.GetBindingExpression(TextBox.TextProperty)?.IsDirty == true ||
            Validation.GetHasError(ArmText);

        bool CanLeaveProfile()
        {
            if (!PendingLength && !HasChanges) return true;
            var answer = askBeforeLeaving();
            return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && TrySave());
        }

        void Reload(object sender, RoutedEventArgs e)
        {
            Status.ToolTip = null;
            var list = new List<Target> { new Target { Title = "기본 설정", Game = "Default" } };
            try
            {
                foreach (var game in store.Games())
                {
                    var row = new Target { Game = game.Game, Auto = game.Enabled, HasProfile = game.HasProfile };
                    row.Title = row.Game + row.Detail;
                    list.Add(row);
                }
            }
            catch (Exception ex)
            {
                Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                Status.ToolTip = Status.Text;
            }
            BindTargets(list, RunningWindows());
        }

        delegate bool WindowCallback(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);

        List<Target> RunningWindows()
        {
            int self;
            GetWindowThreadProcessId(new WindowInteropHelper(this).Handle, out self);
            return EnumerateTargets(pid => pid != self);
        }

        // AC-043. One process can own several independent game windows. Only
        // enumerate on list refresh, never during a keyboard/mouse event.
        static List<Target> EnumerateTargets(Func<int, bool> includeProcess)
        {
            const uint Owner = 4;
            const int ExtendedStyle = -20, ToolWindow = 0x80;
            var handles = new List<IntPtr>();
            EnumWindows((handle, data) => { handles.Add(handle); return true; }, IntPtr.Zero);
            var names = new Dictionary<int, string>();
            var windows = new List<Target>();
            var caption = new System.Text.StringBuilder(512);
            foreach (IntPtr handle in handles)
            {
                int pid;
                if (GetWindowThreadProcessId(handle, out pid) == 0 || !includeProcess(pid) ||
                    !IsWindowVisible(handle) || GetWindow(handle, Owner) != IntPtr.Zero ||
                    (GetWindowLong(handle, ExtendedStyle) & ToolWindow) != 0) continue;
                caption.Clear();
                if (GetWindowText(handle, caption, caption.Capacity) == 0) continue;
                string title = caption.ToString();
                if (string.IsNullOrWhiteSpace(title)) continue;
                string game;
                if (!names.TryGetValue(pid, out game))
                {
                    try
                    {
                        using (var process = Process.GetProcessById(pid)) game = process.ProcessName + ".exe";
                        names.Add(pid, game);
                    }
                    catch (ArgumentException) { continue; } // Process exited during refresh.
                    catch (InvalidOperationException) { continue; }
                    catch (Win32Exception) { continue; }
                }
                var candidate = new Target { Id = pid, Handle = handle, Game = game,
                    Title = game + "  ·  " + title + "  (" + pid + ")" };
                if (candidate.Alive) windows.Add(candidate);
            }
            return windows;
        }

        void BindTargets(List<Target> list, List<Target> windows)
        {
            gameRows = list.Skip(1).ToDictionary(x => x.Game, StringComparer.OrdinalIgnoreCase);
            detectionTargets.Clear();
            foreach (var row in gameRows.Values)
                if (row.Auto) detectionTargets.Add(row.Game);
            foreach (var window in windows)
            {
                Target profile;
                if (gameRows.TryGetValue(window.Game, out profile)) profile.AddCandidate(window);
                else list.Add(window);
            }
            var view = new ListCollectionView(list);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Target.Group)));
            // Rebuilding the list after save is not a request to open a profile.
            updatingTargets = true;
            try { Targets.ItemsSource = view; }
            finally { updatingTargets = false; }
            SelectCurrent();
        }

        void SelectCurrent()
        {
            var view = (ListCollectionView)Targets.ItemsSource;
            var rows = (List<Target>)view.SourceCollection;
            bool changed = rows.RemoveAll(x => x.Temporary && (!SameGame(x.Game) || target != null)) > 0;
            var current = rows.FirstOrDefault(x => target != null
                ? x.Matches(target) || (!x.IsWindow && SameGame(x.Game))
                : !x.IsWindow && SameGame(x.Game));
            // A game can close before its first save. Keep that editor selectable until we leave it.
            if (current == null && target == null)
            {
                current = new Target { Game = config.Game, Title = config.Game + "  ·  미저장", Temporary = true };
                rows.Insert(1, current);
                changed = true;
            }
            updatingTargets = true;
            try
            {
                if (changed) view.Refresh();
                Targets.SelectedItem = current;
            }
            finally { updatingTargets = false; }
            UpdateTargetActions();
        }

        bool SameGame(string game) => string.Equals(config.Game, game, StringComparison.OrdinalIgnoreCase);

        void TargetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updatingTargets || config == null) return;
            var item = Targets.SelectedItem as Target;
            if (item != null && !item.IsWindow && !SameGame(item.Game))
            {
                // Open handles Save/Discard/Cancel and restores the selection on failure.
                Open(item);
                return;
            }
            UpdateTargetActions();
        }

        void UpdateTargetActions()
        {
            var item = Targets.SelectedItem as Target;
            // An unregistered window needs an explicit connection before it can be edited.
            bool pending = item != null && item.IsWindow && !item.Matches(target);
            Pages.IsEnabled = SaveProfile.IsEnabled = ManageButton.IsEnabled = !pending;
            RevertProfile.IsEnabled = !pending;
            ImportButton.IsEnabled = !pending && (!SameGame("Default") || gameRows.Values.Any(row => row.HasProfile));
            var actions = ManageButton.ContextMenu.Items;
            ((MenuItem)actions[1]).IsEnabled = config.Alternate != null;
            Target current;
            bool known = gameRows.TryGetValue(config.Game, out current);
            ((MenuItem)actions[actions.Count - 1]).IsEnabled = known && current.HasProfile;
            AutoDetect.Visibility = SameGame("Default") ? Visibility.Collapsed : Visibility.Visible;
            AutoDetect.IsEnabled = !pending;
            AutoDetect.IsChecked = known && current.Auto;
            if (!SameGame("Default"))
                Profile.Text = config.Game + (known && !current.HasProfile ? " · 기본값" : "") +
                    (target == null ? "  ·  편집" : "  ·  연결됨");
            SaveProfile.ToolTip = pending ? "먼저 선택한 창에 연결하세요." : SaveLabel.Text;
            ConnectSaved.Visibility = item != null && item.Windows.Count != 0
                ? Visibility.Visible : Visibility.Collapsed;
            bool window = item != null && item.IsWindow;
            OpenTarget.IsEnabled = item != null && (window || target != null);
            OpenTarget.Content = window ? "연결" : target == null ? "편집 중" : "편집";
            OpenTarget.ToolTip = window ? "이 창에 연결해 설정을 편집합니다." :
                target == null ? "선택한 설정을 편집 중입니다." : "연결을 해제하고 편집만 합니다.";
        }

        void ConnectProfile(object sender, RoutedEventArgs e)
        {
            var profile = Targets.SelectedItem as Target;
            if (profile == null || profile.Windows.Count == 0) return;
            if (profile.Windows.Count == 1)
            {
                Open(profile.Windows[0], true);
                return;
            }
            // No implicit first choice. Closing the menu has no effect on the editor.
            var menu = new ContextMenu { PlacementTarget = ConnectSaved,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var candidate in profile.Windows)
            {
                var entry = new MenuItem { Header = new TextBlock { Text = candidate.Title } };
                entry.Click += (s, args) => Open(candidate, true);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }

        void Attach(object sender, RoutedEventArgs e) => Open(Targets.SelectedItem as Target);

        void Open(Target item, bool saved = false, Func<IntPtr> activeWindow = null)
        {
            if (item == null) return;
            bool same = SameGame(item.Game);
            if (same && target != null && item.Handle == target.Handle && item.Id == target.Id && item.Alive)
                return;
            if (item.IsWindow && !item.Alive)
            {
                Status.Text = "게임이 종료되었습니다. 목록을 새로 고쳐 주세요.";
                SelectCurrent();
                return;
            }
            bool automatic = activeWindow != null;
            if (!same && automatic && (PendingLength || HasChanges))
            {
                Status.Text = item.Game + " 자동 연결 보류  ·  " + (PendingLength
                    ? "선 길이를 확인하고 Tab을 누른 뒤 저장하세요."
                    : Profile.Text + " 변경 사항을 먼저 저장하세요.");
                return;
            }
            if (!same && !automatic && !CanLeaveProfile())
            {
                SelectCurrent();
                return;
            }
            OverlayConfig next = config;
            if (automatic || !same)
            {
                try
                {
                    if (automatic)
                    {
                        var detected = store.LoadDetected(item.Game);
                        if (detected == null) return;
                        if (!same) next = detected;
                    }
                    else next = store.Load(item.Game, saved || !item.IsWindow && item.Game != "Default");
                }
                catch (Exception ex)
                {
                    Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                    Status.ToolTip = Status.Text;
                    SelectCurrent();
                    return;
                }
            }
            // The window may have closed during a save prompt.
            if (item.IsWindow && !item.Alive)
            {
                Status.Text = "게임이 종료되었습니다. 목록을 새로 고쳐 주세요.";
                SelectCurrent();
                return;
            }
            // Loading the profile may have outlived the activation that requested it.
            if (automatic && activeWindow() != item.Handle) return;
            target = item.IsWindow ? item : null;
            if (!same) LoadProfile(next, automatic);
            else
            {
                SetConnection();
                ApplyOutput();
                UpdateOffsets();
                UpdateVisibility();
                Track();
            }
            if (automatic && target != null)
            {
                // The process may have launched since the last manual refresh.
                var row = gameRows[item.Game];
                row.Windows.RemoveAll(x => !x.Alive);
                if (!row.Windows.Any(x => x.Matches(item)))
                {
                    row.AddCandidate(item);
                    updatingTargets = true;
                    try { Targets.Items.Refresh(); }
                    finally { updatingTargets = false; }
                }
            }
            SelectCurrent();
        }

        void SetConnection()
        {
            focused = target != null && GetForegroundWindow() == target.Handle;
            state = new InputState(config);
            bindings = new ShortcutBindings(config.Shortcuts);
            SetTestMode(false);
            ResetInput();
            SetIdleHidden(false);
            SaveLabel.Text = (config.Game == "Default" ? "기본 설정" : config.Game) + " 저장";
            Profile.Text = config.Game == "Default" ? "기본 설정" :
                config.Game + (target == null ? "  ·  편집" : "  ·  연결됨");
            Status.Text = target != null ? "게임 창에 연결했습니다." :
                config.Game == "Default" ? "새 게임은 기본 설정을 사용합니다." : "게임 실행 없이 설정을 편집합니다.";
        }

        void LoadProfile(OverlayConfig value, bool automatic = false)
        {
            loading = true;
            config = value;
            SetConnection();
            string status = Status.Text;
            editingAlternate = false;
            HideUnfocused.IsChecked = config.HideWhenUnfocused;
            EnableAlternate.IsChecked = config.UseAlternate;
            EditorChoice.SelectedIndex = 0;
            EditorChoice.IsEnabled = config.UseAlternate;
            LoadMouseRows();
            pictures[0] = ReadImage(value.Image, automatic);
            pictures[1] = value.UseAlternate ? ReadImage(value.Alternate?.Image, automatic) : null;
            if (automatic && ((pictures[0] == null && !string.IsNullOrWhiteSpace(value.Image)) ||
                (value.UseAlternate && pictures[1] == null && !string.IsNullOrWhiteSpace(value.Alternate?.Image))))
                status = value.Game + " 연결됨  ·  이미지 읽기 실패, 기본 도형을 사용합니다.";
            LoadStyle(value);
            // A discarded invalid edit may survive if both profiles have the same
            // slider value. Same-game attach/detach never reloads the profile.
            ArmText.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            loading = false;
            Apply();
            savedSnapshot = ConfigSaver.Snapshot(config);
            Status.Text = status;
        }

        void PresetChanged(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            loading = true;
            if (!ColorsValid || PendingLength)
            {
                // Do not carry an unfinished length into the other preset.
                EditorChoice.SelectedIndex = editingAlternate ? 1 : 0;
                EnableAlternate.IsChecked = config.UseAlternate;
                loading = false;
                Status.Text = "색상과 선 길이를 확인하고 Tab을 눌러 입력을 마쳐 주세요.";
                return;
            }
            if (sender == EnableAlternate)
            {
                if (EnableAlternate.IsChecked == true)
                {
                    if (config.Alternate == null) pictures[1] = pictures[0];
                    else if (pictures[1] == null) pictures[1] = ReadImage(config.Alternate.Image);
                    config.EnableAlternate();
                }
                else
                {
                    config.UseAlternate = false;
                    state.ResetAlternate();
                    entryTimer.Stop();
                }
                LoadMouseRows();
                EditorChoice.IsEnabled = config.UseAlternate;
                EditorChoice.SelectedIndex = config.UseAlternate ? 1 : 0;
            }
            editingAlternate = config.UseAlternate && EditorChoice.SelectedIndex == 1;
            LoadStyle(Editing);
            UpdateTargetActions();
            loading = false;
            Apply();
        }

        void LoadStyle(SightStyle value)
        {
            PreviewTitle.Text = editingAlternate ? "미리보기  ·  보조" : "미리보기  ·  기본";
            Mode.SelectedIndex = (int)value.Reach;
            Arm.Value = value.Length;
            Weight.Value = value.Thickness;
            Gap.Value = value.Gap;
            Dot.Value = value.DotSize;
            ShowDot.IsChecked = value.ShowDot;
            DotKind.SelectedIndex = (int)value.Shape;
            RingWidth.Value = value.RingThickness;
            ShowLeftArm.IsChecked = value.ShowLeftArm;
            ShowRightArm.IsChecked = value.ShowRightArm;
            ShowTopArm.IsChecked = value.ShowTopArm;
            ShowBottomArm.IsChecked = value.ShowBottomArm;
            ShowLineOutline.IsChecked = value.ShowLineOutline;
            ShowDotOutline.IsChecked = value.ShowDotOutline;
            LineAlpha.Value = value.LineOpacity * 100;
            EdgeAlpha.Value = value.LineOutlineOpacity * 100;
            DotAlpha.Value = value.DotOpacity * 100;
            RimAlpha.Value = value.DotOutlineOpacity * 100;
            Alpha.Value = value.ImageOpacity * 100;
            Scale.Value = value.ImageScale * 100;
            LineBorder.Value = value.OutlineThickness;
            DotBorder.Value = value.DotOutlineThickness;
            LineFill.Value = value.Color;
            LineEdge.Value = value.OutlineColor;
            LinkDotColors.IsChecked = value.LinkDotColors;
            DotFill.Value = value.EffectiveDotColor;
            DotEdge.Value = value.EffectiveDotOutlineColor;
        }

        void ResetInput()
        {
            entryTimer.Stop();
            state.Resume(RawInput.CurrentButtons());
            bindings.SyncHeld(config.Shortcuts, RawInput.IsDown);
            adjusting = false;
        }

        void WindowChanged(IntPtr hwnd)
        {
            ForegroundChanged(hwnd);
            ObserveWindow(hwnd);
        }

        // AC-039. Coalesce WinEvent notifications. Recheck the actual foreground
        // window on the dispatcher, outside both WM_INPUT and the native callback.
        void ObserveWindow(IntPtr hwnd)
        {
            if (pauseDetection || profileDialog || !tracker.IsEnabled || hwnd == observedWindow) return;
            // Only cache a completed lookup. Hidden startup windows and transient
            // failures must be eligible on the next tracking tick, even at the same HWND.
            observedWindow = IntPtr.Zero;
            if (activationQueued) return;
            activationQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                activationQueued = false;
                if (pauseDetection || profileDialog || !tracker.IsEnabled || loading || !IsWindowEnabled(new WindowInteropHelper(this).Handle)) return;
                IntPtr current = activationWindow();
                if (current == IntPtr.Zero || !IsWindowVisible(current)) return;
                int pid, self;
                GetWindowThreadProcessId(new WindowInteropHelper(this).Handle, out self);
                if (GetWindowThreadProcessId(current, out pid) == 0) return;
                if (pid == self || detectionTargets.Count == 0 || (current == target?.Handle && pid == target.Id))
                {
                    observedWindow = current;
                    return;
                }
                string game;
                try
                {
                    using (var process = Process.GetProcessById(pid)) game = process.ProcessName + ".exe";
                }
                catch (ArgumentException) { return; }
                catch (InvalidOperationException) { return; }
                catch (Win32Exception) { return; }
                observedWindow = current;
                if (!detectionTargets.Contains(game)) return;
                var caption = new System.Text.StringBuilder(512);
                GetWindowText(current, caption, caption.Capacity);
                AutoConnect(new Target { Handle = current, Id = pid, Game = game,
                    Title = game + "  ·  " + caption + "  (" + pid + ")" }, activationWindow);
            }));
        }

        void AutoConnect(Target candidate, Func<IntPtr> activeWindow)
        {
            if (!detectionTargets.Contains(candidate.Game) || candidate.Matches(target) ||
                candidate.Handle != activeWindow() || !candidate.Alive) return;
            Open(candidate, true, activeWindow);
        }

        void ForegroundChanged(IntPtr hwnd)
        {
            if (target == null || config == null) return;
            bool next = hwnd == target.Handle && GetForegroundWindow() == target.Handle;
            if (next == focused) return;
            focused = next;
            if (focused)
            {
                ResetInput();
                ApplyOutput();
                overlay.Track(target.Handle, config.Style(state.AlternateActive).Reach);
            }
            else
            {
                entryTimer.Stop();
                state.CancelEntries();
            }
            UpdateVisibility();
        }

        void ResyncButtons()
        {
            if (testing != null)
            {
                testing.SyncButtons(RawInput.CurrentButtons());
                ScheduleEntry();
                ShowTrial();
                return;
            }
            if (target == null || config == null) return;
            ForegroundChanged(GetForegroundWindow());
            bindings.SyncHeld(config.Shortcuts, RawInput.IsDown);
            state.SyncButtons(RawInput.CurrentButtons(), focused);
            ScheduleEntry();
            ApplyOutput();
            Track();
            UpdateVisibility();
        }

        void Track()
        {
            if (target != null && !target.Alive)
            {
                var selected = Targets.SelectedItem as Target;
                // Only unregistered windows can be selected without opening an editor.
                // A different saved row may be transient during the save prompt.
                bool restoreCandidate = selected != null && selected.IsWindow && !selected.Matches(target);
                target = null;
                SetTestMode(false);
                Profile.Text = config.Game + "  ·  연결 종료";
                Reload(null, null);
                if (restoreCandidate)
                {
                    var previous = Targets.Items.Cast<Target>().FirstOrDefault(x => x.Matches(selected));
                    if (previous != null) Targets.SelectedItem = previous;
                }
                adjusting = false;
                Status.Text = "게임이 종료되었습니다. 현재 설정은 저장할 수 있습니다.";
            }
            if (target != null) ForegroundChanged(GetForegroundWindow());
            overlay.Track(target?.Handle ?? IntPtr.Zero, config.Style(state.AlternateActive).Reach);
        }

        void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => Apply();
        void Changed(object sender, RoutedEventArgs e) => Apply();

        void AAChanged(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            Editing.DotAntialias = DotAA.IsChecked == true;
            Apply();
        }

        void UpdateDotColors()
        {
            bool linked = LinkDotColors.IsChecked == true;
            bool unlinking = Editing.LinkDotColors && !linked;
            Editing.LinkDotColors = linked;
            DotFill.IsEnabled = DotEdge.IsEnabled = !linked;
            if (linked || unlinking)
            {
                // Updating the HEX controls raises ValueChanged. Do not write the
                // displayed pair back to the saved pair, including during unlink.
                loading = true;
                try
                {
                    DotFill.Value = Editing.EffectiveDotColor;
                    DotEdge.Value = Editing.EffectiveDotOutlineColor;
                }
                finally { loading = false; }
            }
            else
            {
                if (DotFill.Valid) Editing.DotColor = DotFill.Value;
                if (DotEdge.Valid) Editing.DotOutlineColor = DotEdge.Value;
            }
            LinkDotColors.IsEnabled = linked || (DotFill.Valid && DotEdge.Valid);
        }

        bool ColorsValid => LineFill.Valid && LineEdge.Valid && DotFill.Valid && DotEdge.Valid;

        void Apply()
        {
            if (loading) return;
            config.HideWhenUnfocused = HideUnfocused.IsChecked == true;
            Editing.Reach = (Reach)Mode.SelectedIndex;
            Editing.Length = (int)Arm.Value;
            Editing.Thickness = (int)Weight.Value;
            Editing.Gap = (int)Gap.Value;
            Editing.DotSize = (int)Dot.Value;
            Editing.ShowDot = ShowDot.IsChecked == true;
            Editing.Shape = (DotShape)DotKind.SelectedIndex;
            Editing.RingThickness = (int)RingWidth.Value;
            DotAA.IsChecked = Editing.EffectiveAA;
            RingPanel.Visibility = Editing.Shape == DotShape.Ring ? Visibility.Visible : Visibility.Collapsed;
            Editing.ShowLeftArm = ShowLeftArm.IsChecked == true;
            Editing.ShowRightArm = ShowRightArm.IsChecked == true;
            Editing.ShowTopArm = ShowTopArm.IsChecked == true;
            Editing.ShowBottomArm = ShowBottomArm.IsChecked == true;
            Editing.ShowLineOutline = ShowLineOutline.IsChecked == true;
            Editing.ShowDotOutline = ShowDotOutline.IsChecked == true;
            Editing.OutlineThickness = (int)LineBorder.Value;
            Editing.DotOutlineThickness = (int)DotBorder.Value;
            if (LineFill.Valid) Editing.Color = LineFill.Value;
            if (LineEdge.Valid) Editing.OutlineColor = LineEdge.Value;
            UpdateDotColors();
            if (LineAlpha.Value != Editing.LineOpacity * 100) Editing.LineOpacity = LineAlpha.Value / 100;
            if (EdgeAlpha.Value != Editing.LineOutlineOpacity * 100) Editing.LineOutlineOpacity = EdgeAlpha.Value / 100;
            if (DotAlpha.Value != Editing.DotOpacity * 100) Editing.DotOpacity = DotAlpha.Value / 100;
            if (RimAlpha.Value != Editing.DotOutlineOpacity * 100) Editing.DotOutlineOpacity = RimAlpha.Value / 100;
            if (Alpha.Value != Editing.ImageOpacity * 100) Editing.ImageOpacity = Alpha.Value / 100;
            Editing.ImageScale = Scale.Value / 100;
            Arm.IsEnabled = Editing.Reach == Reach.Fixed;
            Lines.IsEnabled = picture == null;
            ImageAlphaPanel.Visibility = ScalePanel.Visibility = picture == null ? Visibility.Collapsed : Visibility.Visible;
            PictureName.Text = picture == null ? "기본 십자선" : Path.GetFileName(Editing.Image);
            if (testing == null) Preview.Apply(Editing, picture, true);
            else ShowTrial();
            ApplyOutput();
            UpdateOffsets();
            UpdateVisibility();
            Track();
            Status.Text = ColorsValid ? "변경된 설정  ·  저장하면 다음 실행에도 적용됩니다."
                : "색상을 #RRGGBB 형식으로 입력하세요.";
        }

        void RevertClicked(object sender, RoutedEventArgs e)
        {
            if (!profileDialog && RevertProfile.IsEnabled) RevertEdits();
        }

        bool RevertEdits()
        {
            if (config == null || savedSnapshot == null) return false;
            try
            {
                if (PendingLength || HasChanges)
                {
                    var restored = ConfigSaver.RestoreSnapshot(savedSnapshot);
                    LoadProfile(restored, true);
                    SelectCurrent();
                }
                else
                {
                    // A rejected delay may still be displayed even when the model is clean.
                    for (int i = 0; i < delayFields.Length; i++) ShowDelay(i);
                }
                Status.Text = ProfileName + "  ·  마지막 저장 또는 불러오기 상태로 돌아왔습니다.";
                return true;
            }
            catch (Exception ex)
            {
                Status.Text = "되돌리기 실패  ·  " + ex.GetBaseException().Message;
                return false;
            }
        }

        void Save(object sender, RoutedEventArgs e)
        {
            if (SaveProfile.IsEnabled) TrySave();
        }

        bool TrySave()
        {
            if (PendingLength)
            {
                ArmText.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                if (PendingLength) { Status.Text = "선 길이를 확인하세요."; return false; }
            }
            if (!ColorsValid)
            {
                Status.Text = "색상을 #RRGGBB 형식으로 입력하세요.";
                return false;
            }
            try
            {
                store.Save(config);
                savedSnapshot = ConfigSaver.Snapshot(config);
                Status.Text = "저장 완료  ·  " + config.Game;
                Reload(null, null);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, store.FilePath + "\n" + ex.GetBaseException().Message +
                    "\n쓰기 가능한 폴더로 옮기거나 --documents 옵션으로 실행하세요.", "저장 실패");
                return false;
            }
        }

        void ChooseImage(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog {
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            var selected = ReadImage(dlg.FileName);
            if (selected == null) return;
            picture = selected;
            Editing.Image = dlg.FileName;
            Apply();
        }

        BitmapSource ReadImage(string file, bool quiet = false)
        {
            if (string.IsNullOrWhiteSpace(file)) return null;
            try
            {
                using (var stream = File.OpenRead(file))
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = stream;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }
            catch (Exception ex)
            {
                if (!quiet) MessageBox.Show(this, ex.Message, "이미지 읽기 실패");
                return null;
            }
        }

        void ResetImage(object sender, RoutedEventArgs e)
        {
            picture = null;
            Editing.Image = "";
            Apply();
        }

        void ApplyOutput()
        {
            bool alternate = state.AlternateActive;
            overlay.Sight.Apply(config.Style(alternate), pictures[alternate ? 1 : 0], false, config);
        }

        // AC-046. Use a one-shot dispatcher wake-up, independent of window tracking.
        // Pending input (including a release or a second click) precedes this callback.
        readonly DispatcherTimer entryTimer = new DispatcherTimer(DispatcherPriority.Background);
        long scheduledDue;

        void ScheduleEntry(long? inputStart = null)
        {
            var current = testing ?? state;
            long due = current.NextEntry.Due;
            if (due == 0)
            {
                if (entryTimer.IsEnabled) entryTimer.Stop();
                return;
            }
            if (!entryTimer.IsEnabled || due != scheduledDue)
            {
                entryTimer.Stop();
                scheduledDue = due;
                double remaining = (due - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency;
                entryTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, Math.Ceiling(remaining)));
                entryTimer.Start();
            }
            if (inputStart.HasValue) current.FinishInput(inputStart.Value, Stopwatch.GetTimestamp());
        }

        void EntryDue(object sender, EventArgs args)
        {
            long wake = Stopwatch.GetTimestamp();
            entryTimer.Stop();
            if (testing == null)
            {
                if (target == null || !target.Alive) { Track(); return; }
                ForegroundChanged(GetForegroundWindow());
                if (!focused) return;
            }
            else if (GetForegroundWindow() != new WindowInteropHelper(this).Handle)
            {
                SetTestMode(false);
                return;
            }

            CompleteEntry(wake);
        }

        void CompleteEntry(long wake)
        {
            var current = testing ?? state;
            var entry = current.NextEntry;
            if (entry.Due == 0) return;
            if (wake < entry.Due) { ScheduleEntry(); return; }
            bool alternate = current.AlternateActive;
            current.Advance(wake);
            bool changed = current.AlternateActive != alternate;
            if (testing != null)
            {
                if (changed && current.Visible) ShowTrial(wake, entry);
                else ShowTrial();
            }
            else if (changed)
            {
                ApplyOutput();
                Track();
                long end = Stopwatch.GetTimestamp();
                if (current.Visible && CanRecordChange)
                    CurrentBatch.RecordDelayed(entry, wake, end);
            }
            ScheduleEntry();
        }

        void Buttons(int flags, long start)
        {
            // While idle the mask suppresses intermediate visibility and samples.
            ProcessButtons(flags, start);
            if (idleHidden) WakeFromIdle(start);
        }

        void ProcessButtons(int flags, long start)
        {
            if (config == null) return;
            if (target == null)
            {
                if (testing != null && GetForegroundWindow() == new WindowInteropHelper(this).Handle)
                    TrialButtons(PreviewArea.IsMouseOver ? flags : flags & 0x2AA, start);
                return;
            }
            // A release after switching windows must still clear a held action.
            ForegroundChanged(GetForegroundWindow());
            if (!focused) flags &= 0x2AA;
            bool before = state.Visible, alternate = state.AlternateActive;
            state.Buttons(flags, start);
            ScheduleEntry(start);
            if (alternate != state.AlternateActive)
            {
                ApplyOutput();
                Track();
            }
            if (before != state.Visible) UpdateVisibility();
            if (before != state.Visible || (before && alternate != state.AlternateActive)) RecordChange(start);
        }

        // Tray/idle masking hides the reticle but leaves its host window visible.
        // A normal hide toggle still counts as a visible change.
        bool CanRecordChange => !overlayHiddenByTray && !idleHidden &&
            focused && target != null && overlay.IsVisible;

        void RecordChange(long start)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            if (CanRecordChange) CurrentBatch.Record(elapsed);
        }

        void UpdateVisibility()
        {
            bool visible = !idleHidden && !overlayHiddenByTray && state.Visible && (focused || !config.HideWhenUnfocused);
            overlay.Sight.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
            overlay.Adjust.Visibility = adjusting && visible ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnKey(int key, bool down, long start)
        {
            // While idle the mask suppresses intermediate visibility and samples.
            ProcessKey(key, down, start);
            if (idleHidden) WakeFromIdle(start);
        }

        void ProcessKey(int key, bool down, long start)
        {
            if (!down) { bindings.Release(key); return; }
            if (target == null) return;
            ForegroundChanged(GetForegroundWindow());
            if (!focused) return;
            int modifiers = (RawInput.IsDown(0x11) ? ShortcutBindings.Ctrl : 0) |
                (RawInput.IsDown(0x10) ? ShortcutBindings.Shift : 0) |
                (RawInput.IsDown(0x12) ? ShortcutBindings.Alt : 0);
            ApplyShortcut(bindings.Press(key, modifiers), start);
        }

        void ApplyShortcut(InputAction action, long start)
        {
            bool visible = state.Visible;
            if (action == InputAction.ToggleHide)
            {
                state.Toggle();
                UpdateVisibility();
                if (visible != state.Visible) RecordChange(start);
            }
            else if (action == InputAction.ToggleAlternate && config.UseAlternate)
            {
                bool previous = state.AlternateActive;
                state.ToggleAlternate();
                ScheduleEntry();
                if (previous == state.AlternateActive) return;
                ApplyOutput();
                Track();
                if (visible) RecordChange(start);
            }
            else if (action == InputAction.Adjust)
            {
                adjusting = !adjusting;
                UpdateVisibility();
                if (visible) RecordChange(start);
            }
            else if (adjusting)
            {
                int x = config.OffsetX, y = config.OffsetY;
                switch (action)
                {
                    case InputAction.Left: config.OffsetX--; break;
                    case InputAction.Up: config.OffsetY--; break;
                    case InputAction.Right: config.OffsetX++; break;
                    case InputAction.Down: config.OffsetY++; break;
                    case InputAction.FastLeft: config.OffsetX -= 10; break;
                    case InputAction.FastUp: config.OffsetY -= 10; break;
                    case InputAction.FastRight: config.OffsetX += 10; break;
                    case InputAction.FastDown: config.OffsetY += 10; break;
                    default: return;
                }
                config.OffsetX = OverlayConfig.LimitOffset(config.OffsetX);
                config.OffsetY = OverlayConfig.LimitOffset(config.OffsetY);
                if (x == config.OffsetX && y == config.OffsetY) return;
                UpdateOffsets();
                if (visible) RecordChange(start);
            }
        }

        void Recenter(object sender, RoutedEventArgs e)
        {
            config.OffsetX = config.OffsetY = 0;
            Apply();
        }

        void UpdateOffsets()
        {
            Offsets.Text = $"중앙 위치   X {config.OffsetX} px    Y {config.OffsetY} px";
            overlay.Help.Text = Offsets.Text + "    ·    위치 조정 모드";
            overlay.Sight.InvalidateVisual();
        }
    }
}
