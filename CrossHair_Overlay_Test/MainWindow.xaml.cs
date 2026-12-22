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
        // AC-031/039. The editor owns one draft. The attached window retains a
        // separate saved snapshot when a different profile is being edited.
        OverlayConfig config, applied;
        bool creating;
        OverlayConfig Output => target == null || applied == null || SameGame(applied.Game) ||
            (creating && SameGame(target.Game)) ? config : applied;
        bool EditingOutput => ReferenceEquals(Output, config);
        bool editingAlternate;
        bool updatingTargets;
        Dictionary<string, Target> gameRows;
        readonly HashSet<string> detectionTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IntPtr observedWindow;
        bool activationQueued;
        // Retry only sharing/lock violations, on the existing tracking tick.
        static readonly int[] RetryDelaysMs = { 100, 200, 400, 800 };
        Target retryTarget;
        int retryCount;
        long retryDue;
        ConfigSaver listedStore;
        long reloadDue;
        int reloadDelayMs;
        Func<IntPtr> activationWindow = GetForegroundWindow;
        SightStyle Editing => config.Style(editingAlternate);
        RawInput input;
        Target target;
        InputState state = new InputState();
        bool loading = true, adjusting, focused;
        ShortcutBindings bindings = new ShortcutBindings(null);

        string savedSnapshot;
        Func<MessageBoxResult> askBeforeLeaving = null; // Optional WindowsSmoke prompt substitute.
        Action<string> showSaveError;

        public ECO_MainGUI()
        {
            InitializeComponent();
            CreateMouseRows();
            ArmText.TextChanged += (s, e) => { HideCopyNotice(); QueueDraftStatus(); };
            copyNoticeTimer.Tick += (s, e) => HideCopyNotice();
            Pages.SizeChanged += (s, e) => HideCopyNotice();
            Pages.SelectionChanged += (s, e) => { if (e.OriginalSource == Pages) HideCopyNotice(); };
            entryTimer.Tick += EntryDue;
            Deactivated += (s, args) =>
            {
                HideCopyNotice();
                if (testing != null) SetTestMode(false);
            };
            // Read our own assembly even when the window is hosted by WindowsSmoke.exe.
            var assembly = typeof(ECO_MainGUI).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            var build = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "OverlayBuild")?.Value;
            var label = string.IsNullOrEmpty(build) || build == "local" ? "로컬 빌드" : "빌드 #" + build;
            Title += $"  v{version} · {label}";
            showSaveError = message => MessageBox.Show(this, message, "저장 실패", MessageBoxButton.OK, MessageBoxImage.Warning);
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
            // A short window cannot stack the unscaled preview and a usable editor.
            // Keep the preview fixed and let just the settings scroll in both axes.
            bool compact = e.NewSize.Width < 920 && e.NewSize.Height < 405;
            bool side = compact || e.NewSize.Width >= 920;
            foreach (var scroll in new[] { ShapeScroll, InputScroll, GeneralScroll })
            {
                ((FrameworkElement)scroll.Content).Width = compact ? 550 : double.NaN;
                scroll.HorizontalScrollBarVisibility = compact
                    ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            }
            DockPanel.SetDock(PreviewArea, side ? Dock.Left : Dock.Top);
            PreviewArea.Margin = side ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 10);
            PreviewArea.Width = compact ? 260 : side ? Math.Min(e.NewSize.Width - 630, e.NewSize.Width * .43) : double.NaN;
            PreviewArea.Height = side ? double.NaN : Math.Min(300, Math.Max(260, e.NewSize.Height - 155));
        }

        void OnLoad(object sender, RoutedEventArgs e)
        {
            if (input != null) return; // Reopening from the tray keeps this session alive.
            try
            {
                if (!LoadStartupPreferences()) { Close(); return; }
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
                RetryReload();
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
            HideCopyNotice();
            entryTimer.Stop();
            target = null;
            input?.Dispose();
            overlay.Close();
        }

        bool HasChanges => creating || InvalidDelay || !ColorsValid || savedSnapshot != ConfigSaver.Snapshot(config);

        // AC-039. Alt+Tab can leave the text in the editor before LostFocus
        // updates the slider. Do not commit or discard it on activation.
        bool PendingLength => ArmText.GetBindingExpression(TextBox.TextProperty)?.IsDirty == true ||
            Validation.GetHasError(ArmText);

        static bool SharingViolation(Exception ex)
        {
            var io = ex.GetBaseException() as IOException;
            return io != null && (io.HResult == unchecked((int)0x80070020) ||
                io.HResult == unchecked((int)0x80070021));
        }

        // Retry list reads independently of the bounded retries for a specific HWND.
        // This runs on the tracking tick, never on the raw input path.
        void RetryReload()
        {
            if (reloadDue == 0 || Stopwatch.GetTimestamp() < reloadDue || profileDialog || loading ||
                !IsWindowEnabled(new WindowInteropHelper(this).Handle)) return;
            Reload(null, null);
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
                bool locked = SharingViolation(ex);
                reloadDelayMs = locked ? Math.Min(5000, Math.Max(200, reloadDelayMs * 2)) : 0;
                reloadDue = locked ? Stopwatch.GetTimestamp() + reloadDelayMs * Stopwatch.Frequency / 1000 : 0;
                Status.Text = locked ? "설정 파일 사용 중  ·  게임 목록을 다시 확인합니다." :
                    "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                Status.ToolTip = Status.Text;
                // Do not replace a known list with an empty one. Never carry a
                // previous location's registrations over to a new store.
                if (listedStore != store)
                {
                    listedStore = store;
                    BindTargets(list, RunningWindows());
                }
                return;
            }
            if (reloadDue != 0)
            {
                retryTarget = null;
                observedWindow = IntPtr.Zero;
                Status.Text = "게임 목록을 다시 불러왔습니다.";
            }
            reloadDue = 0;
            reloadDelayMs = 0;
            listedStore = store;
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
            // A detection rule with no saved profile is not an editor.
            list.RemoveAll(x => !x.HasProfile);
            var selectedGame = DetectionGames.SelectedItem as string;
            var names = gameRows.Keys.Concat(windows.Select(w => w.Game))
                .Concat(target == null ? new string[0] : new[] { target.Game })
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(detectionTargets.Contains)
                .ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
            DetectionGames.ItemsSource = names;
            SelectManagedGame(selectedGame ?? target?.Game ?? config.Game);
            if (DetectionGames.SelectedIndex < 0 && names.Length > 0) DetectionGames.SelectedIndex = 0;
            foreach (var window in windows)
            {
                Target profile;
                if (gameRows.TryGetValue(window.Game, out profile) && profile.HasProfile) profile.AddCandidate(window);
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
            bool changed = rows.RemoveAll(x => x.Temporary && !SameGame(x.Game)) > 0;
            var current = rows.FirstOrDefault(x => !x.IsWindow && SameGame(x.Game));
            // New dedicated drafts have no saved row yet.
            if (current == null)
            {
                current = new Target { Game = config.Game, Title = config.Game + "  ·  저장 전", Temporary = true };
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
            if (item != null && item.IsWindow) SelectManagedGame(item.Game);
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
            bool pending = item != null && item.IsWindow;
            Pages.IsEnabled = SaveProfile.IsEnabled = ManageButton.IsEnabled = !pending;
            RevertProfile.IsEnabled = !pending;
            ImportButton.IsEnabled = !pending && (!SameGame("Default") || gameRows.Values.Any(row => row.HasProfile));
            var actions = ManageButton.ContextMenu.Items;
            ((MenuItem)actions[1]).IsEnabled = config.HasAlternateStyle;
            Target current;
            bool known = gameRows.TryGetValue(config.Game, out current);
            ((MenuItem)actions[actions.Count - 1]).IsEnabled = !creating && known && current.HasProfile;
            UpdateDetection();
            UpdateProfileLabels();
            SaveProfile.ToolTip = pending ? "먼저 선택한 창에 연결하세요." : SaveLabel.Text;
            ConnectSaved.Visibility = item != null && item.Windows.Count != 0
                ? Visibility.Visible : Visibility.Collapsed;
            bool window = item != null && item.IsWindow;
            OpenTarget.IsEnabled = item != null && (window || target != null);
            OpenTarget.Content = window ? "연결" : target == null ? "편집 중" : "연결 해제";
            OpenTarget.Visibility = !window && target == null ? Visibility.Collapsed : Visibility.Visible;
            OpenTarget.ToolTip = window ? "이 창에 연결합니다." :
                target == null ? "선택한 설정을 편집 중입니다." : "연결을 해제하고 편집만 합니다.";
        }

        void ConnectProfile(object sender, RoutedEventArgs e)
        {
            var profile = Targets.SelectedItem as Target;
            if (profile == null || profile.Windows.Count == 0) return;
            if (profile.Windows.Count == 1)
            {
                Open(profile.Windows[0]);
                return;
            }
            // No implicit first choice. Closing the menu has no effect on the editor.
            var menu = new ContextMenu { PlacementTarget = ConnectSaved,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var candidate in profile.Windows)
            {
                var entry = new MenuItem { Header = new TextBlock { Text = candidate.Title } };
                entry.Click += (s, args) => Open(candidate);
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }

        void Attach(object sender, RoutedEventArgs e)
        {
            var item = Targets.SelectedItem as Target;
            if (item != null && item.IsWindow) { Open(item); return; }
            if (target == null) return;
            Disconnect();
            SelectCurrent();
            Status.Text = "게임 연결을 해제했습니다.";
        }

        void Disconnect()
        {
            target = null;
            applied = null;
            SetConnection(true);
            ApplyOutput();
            UpdateVisibility();
            overlay.Track(IntPtr.Zero, Output.Reach);
        }

        void EditAppliedClicked(object sender, RoutedEventArgs e)
        {
            if (target != null && !EditingOutput)
                EditProfile(Output.Game);
        }

        // A manual profile selection never changes the connected HWND.
        void EditProfile(string game, bool create = false)
        {
            if (!create && SameGame(game)) { SelectCurrent(); return; }
            if (!CanLeaveProfile(SaveReason.Switch)) { SelectCurrent(); return; }
            try
            {
                var next = store.LoadImportSource(create ? "Default" : game);
                if (create) next.Game = game;
                LoadProfile(next, create: create);
                Status.Text = create ? game + " 전용 설정 편집 중  ·  저장하면 생성됩니다." :
                    ProfileName + " 편집 중";
            }
            catch (Exception ex) { Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message; }
            SelectCurrent();
        }

        void Open(Target item, Func<IntPtr> activeWindow = null)
        {
            if (item == null) return;
            if (!item.IsWindow) { EditProfile(item.Game); return; }
            bool automatic = activeWindow != null;
            if (!automatic) retryTarget = null;
            if (!item.Alive)
            {
                Status.Text = "게임이 종료되었습니다. 목록을 새로 고쳐 주세요.";
                SelectCurrent();
                return;
            }

            OverlayConfig source;
            try
            {
                source = store.LoadApplied(item.Game, automatic);
                retryTarget = null;
                if (source == null) return;
            }
            catch (Exception ex)
            {
                if (automatic && SharingViolation(ex) && retryCount < RetryDelaysMs.Length)
                {
                    retryTarget = item;
                    retryDue = Stopwatch.GetTimestamp() + RetryDelaysMs[retryCount++] * Stopwatch.Frequency / 1000;
                    Status.Text = "설정 파일이 사용 중입니다. 자동 연결을 다시 시도합니다.";
                    return;
                }
                retryTarget = null;
                Status.Text = "설정 읽기 실패  ·  " + ex.GetBaseException().Message;
                SelectCurrent();
                return;
            }
            if (!item.Alive || (automatic && activeWindow() != item.Handle))
            {
                SelectCurrent();
                return;
            }

            bool follow = !PendingLength && !HasChanges;
            var baseline = follow ? ConfigSaver.Snapshot(source) : null;
            bool loadEditor = follow && (!SameGame(source.Game) || savedSnapshot != baseline);
            bool differentWindow = !item.Matches(target);
            target = item;
            applied = source;
            if (loadEditor)
            {
                // Never let the live editor mutate the fallback snapshot.
                LoadProfile(ConfigSaver.RestoreSnapshot(baseline), reconnect: true);
            }
            else
            {
                SetConnection(differentWindow);
                ApplyOutput();
                UpdateOffsets();
                UpdateVisibility();
                Track();
                Status.Text = EditingOutput ? "게임 창에 연결했습니다." :
                    "저장되지 않은 변경 사항이 있습니다. 게임에는 저장된 프로필을 적용합니다. 위치 조정은 적용 설정을 편집할 때 가능합니다.";
            }

            Target row;
            if (automatic && target != null && gameRows.TryGetValue(item.Game, out row) && row.HasProfile)
            {
                // The process may have launched since the last manual refresh.
                row.Windows.RemoveAll(x => !x.Alive);
                if (!row.Windows.Any(x => x.Matches(item)))
                {
                    row.AddCandidate(item);
                    updatingTargets = true;
                    try { Targets.Items.Refresh(); }
                    finally { updatingTargets = false; }
                }
            }
            SelectManagedGame(item.Game);
            SelectCurrent();
        }

        OverlayConfig boundOutput;

        void SetConnection(bool force = false)
        {
            if (target == null) applied = null;
            var output = Output;
            if (force || !ReferenceEquals(boundOutput, output))
            {
                // Changing only the editor must not simulate a focus change.
                // Compare on profile transitions, never in the raw input handler.
                bool sameSource = !force && target != null && boundOutput != null &&
                    ConfigSaver.Snapshot(boundOutput) == ConfigSaver.Snapshot(output);
                boundOutput = output;
                if (sameSource)
                {
                    state.Rebind(output);
                    if (!EditingOutput) adjusting = false;
                }
                else
                {
                    focused = target != null && GetForegroundWindow() == target.Handle;
                    state = new InputState(output);
                    bindings = new ShortcutBindings(output.Shortcuts);
                    SetTestMode(false);
                    ResetInput();
                    SetIdleHidden(false);
                }
            }
            UpdateProfileLabels();
        }

        void LoadProfile(OverlayConfig value, bool create = false, bool reconnect = false)
        {
            loading = true;
            ClearSaveFailure();
            config = value;
            creating = create;
            SetConnection(reconnect);
            string status = target == null ? ProfileName + " 편집 중" : "게임 창에 연결했습니다.";
            editingAlternate = false;
            HideUnfocused.IsChecked = config.HideWhenUnfocused;
            EnableAlternate.IsChecked = config.UseAlternate;
            EditorChoice.SelectedIndex = 0;
            EditorChoice.IsEnabled = config.UseAlternate;
            LoadMouseRows();
            LoadStyle(value);
            // A discarded invalid edit may survive if both profiles have the same
            // slider value. Same-game attach/detach never reloads the profile.
            ArmText.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            loading = false;
            Apply();
            savedSnapshot = ConfigSaver.Snapshot(config);
            UpdateDraftStatus();
            Status.Text = status;
        }

        void PresetChanged(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            loading = true;
            if (!ColorsValid || PendingLength || (sender == EnableAlternate && InvalidDelay))
            {
                // Do not carry an unfinished length into the other preset.
                EditorChoice.SelectedIndex = editingAlternate ? 1 : 0;
                EnableAlternate.IsChecked = config.UseAlternate;
                loading = false;
                if (CheckDelays()) Status.Text = "색상과 선 길이를 확인하고 Tab을 눌러 입력을 마쳐 주세요.";
                return;
            }
            if (sender == EnableAlternate)
            {
                if (EnableAlternate.IsChecked == true)
                {
                    config.EnableAlternate();
                }
                else
                {
                    config.UseAlternate = false;
                    if (EditingOutput)
                    {
                        state.ResetAlternate();
                        entryTimer.Stop();
                    }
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
            CopyPrimaryButton.Visibility = editingAlternate ? Visibility.Visible : Visibility.Collapsed;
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
            bindings.SyncHeld(Output.Shortcuts, RawInput.IsDown);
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
            if (pauseDetection || hwnd != retryTarget?.Handle) retryTarget = null;
            if (profileDialog || !tracker.IsEnabled) return;
            if (hwnd == observedWindow && (retryTarget == null || Stopwatch.GetTimestamp() < retryDue)) return;
            // Only cache a completed lookup. Hidden startup windows and transient
            // failures must be eligible on the next tracking tick, even at the same HWND.
            observedWindow = IntPtr.Zero;
            if (activationQueued) return;
            activationQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                activationQueued = false;
                if (profileDialog || !tracker.IsEnabled || loading || !IsWindowEnabled(new WindowInteropHelper(this).Handle)) return;
                IntPtr current = activationWindow();
                if (current != retryTarget?.Handle) retryTarget = null;
                if (current == IntPtr.Zero || !IsWindowVisible(current)) return;
                if (retryTarget != null)
                {
                    if (Stopwatch.GetTimestamp() < retryDue) return;
                    observedWindow = current;
                    // AutoConnect rechecks focus, HWND/PID and registration before attaching.
                    AutoConnect(retryTarget, activationWindow);
                    return;
                }
                int pid, self;
                GetWindowThreadProcessId(new WindowInteropHelper(this).Handle, out self);
                if (GetWindowThreadProcessId(current, out pid) == 0) return;
                // Resuming a manually connected game also follows its real profile.
                // This is not a new attachment and never enables detection.
                if (current == target?.Handle && pid == target.Id)
                {
                    observedWindow = current;
                    if (!EditingOutput && !PendingLength && !HasChanges &&
                        activationWindow() == current && target.Alive)
                    {
                        LoadProfile(ConfigSaver.RestoreSnapshot(ConfigSaver.Snapshot(applied)));
                        SelectCurrent();
                    }
                    return;
                }
                if (pauseDetection || pid == self || detectionTargets.Count == 0)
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
            if (!candidate.Matches(retryTarget)) retryCount = 0;
            retryTarget = null;
            if (pauseDetection || !detectionTargets.Contains(candidate.Game) || (candidate.Matches(target) && EditingOutput) ||
                candidate.Handle != activeWindow() || !candidate.Alive) return;
            Open(candidate, activeWindow);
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
                overlay.Track(target.Handle, Output.Style(state.AlternateActive).Reach);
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
            bindings.SyncHeld(Output.Shortcuts, RawInput.IsDown);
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
                Disconnect();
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
            overlay.Track(target?.Handle ?? IntPtr.Zero, Output.Style(state.AlternateActive).Reach);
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
            HideCopyNotice();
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
            Arm.IsEnabled = Editing.Reach == Reach.Fixed;
            if (testing == null) Preview.Apply(Editing, true);
            else ShowTrial();
            ApplyOutput();
            UpdateOffsets();
            UpdateVisibility();
            Track();
            RefreshSaveFailure();
            if (!CheckDelays()) return;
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
                    // A new override started as a copy of Default. Discard it even
                    // if the settings file has become unreadable since creation.
                    var restored = ConfigSaver.RestoreSnapshot(savedSnapshot);
                    if (creating) restored.Game = "Default";
                    LoadProfile(restored);
                    SelectCurrent();
                }
                ClearSaveFailure();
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

        // Keep the result of a save attempt separate from transient connection status.
        string writeFailure;

        string ValidationIssue()
        {
            int index = Array.IndexOf(invalidDelay, true);
            if (index >= 0) return DelayError(index);
            if (PendingLength) return "모양 탭에서 한쪽 길이를 확인하세요. 허용 범위는 1~4096 px입니다.";
            if (!ColorsValid) return "모양 탭에서 색상을 #RRGGBB 형식으로 입력하세요.";
            return null;
        }

        void ClearSaveFailure()
        {
            writeFailure = null;
            SaveFailure.Visibility = Visibility.Collapsed;
            SaveFailureDetail.Text = "";
        }

        void LengthCommitted(object sender, DataTransferEventArgs e) => RefreshSaveFailure();

        void RefreshSaveFailure()
        {
            UpdateDraftStatus();
            if (loading || SaveFailure.Visibility != Visibility.Visible) return;
            SaveFailureDetail.Text = ValidationIssue() ?? writeFailure ?? "변경 사항을 반영하려면 다시 저장하세요.";
        }

        bool TrySave(bool confirmed = false)
        {
            if (profileDialog) return false;
            CommitLength();
            string issue = ValidationIssue();
            if (issue != null)
            {
                Status.Text = "저장 실패  ·  " + ProfileName;
                SaveFailureDetail.Text = issue;
                SaveFailure.Visibility = Visibility.Visible;
                UpdateDraftStatus();
                if (confirmed) FocusInvalidField();
                return false;
            }
            if (!confirmed && !HasChanges && File.Exists(store.FilePath))
            {
                ClearSaveFailure();
                Status.Text = "저장할 변경 사항이 없습니다.";
                return true;
            }
            if (!confirmed && NeedsConfirmation &&
                AskProfile(SaveReason.Direct) != MessageBoxResult.Yes) return false;
            // AC-036. Prepare both snapshots before committing. A failed write
            // must not advance the baseline or mark a new draft as saved.
            string nextSnapshot;
            OverlayConfig nextApplied = applied;
            try
            {
                nextSnapshot = ConfigSaver.Snapshot(config);
                if (target != null && EditingOutput)
                    nextApplied = ConfigSaver.RestoreSnapshot(nextSnapshot);
                store.SaveEditor(config, creating);
            }
            catch (Exception ex)
            {
                var detail = ConfigSaver.SaveFailureMessage(store.FilePath, ex);
                writeFailure = "파일 저장 오류 · " + detail.Split('\n')[0];
                Status.Text = "저장 실패  ·  " + ProfileName;
                SaveFailureDetail.Text = writeFailure;
                SaveFailure.Visibility = Visibility.Visible;
                showSaveError(detail);
                return false;
            }
            ClearSaveFailure();
            savedSnapshot = nextSnapshot;
            applied = nextApplied;
            creating = false;
            UpdateProfileLabels();
            Status.Text = "저장 완료  ·  " + SavingName;
            Reload(null, null);
            return true;
        }

        void ApplyOutput()
        {
            bool alternate = state.AlternateActive;
            var output = Output;
            overlay.Sight.Apply(output.Style(alternate), profile: output);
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
            ProcessGameButtons(flags, start);
        }

        void ProcessGameButtons(int flags, long start)
        {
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
        // Releases remain effective outside the game when focus loss does not mask it.
        bool CanRecordChange => !overlayHiddenByTray && !idleHidden &&
            target != null && overlay.IsVisible && (focused || !Output.HideWhenUnfocused);

        void RecordChange(long start)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            if (CanRecordChange) CurrentBatch.Record(elapsed);
        }

        void UpdateVisibility()
        {
            bool visible = !idleHidden && !overlayHiddenByTray && state.Visible && (focused || !Output.HideWhenUnfocused);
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
            else if (action == InputAction.ToggleAlternate && Output.UseAlternate)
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
                if (!EditingOutput)
                {
                    Status.Text = "편집 중인 프로필과 적용된 프로필이 다릅니다. ‘적용 설정 편집’을 눌러 위치를 조정하세요.";
                    return;
                }
                adjusting = !adjusting;
                UpdateVisibility();
                if (visible) RecordChange(start);
            }
            else if (adjusting && EditingOutput && !profileDialog)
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
                QueueDraftStatus();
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
